"""Local math layout for the GTK reply buffer. No TeX subprocess or network."""
import atexit
import json
import os
from pathlib import Path
import re
import select
import subprocess
import time

_worker = None
_retry_after = 0


def _stop():
    global _worker
    if _worker is not None:
        _worker.kill()
        _worker.wait()
        try:
            _worker.stdin.close()
        except BrokenPipeError:
            pass
        _worker.stdout.close()
        _worker = None


atexit.register(_stop)


def _mathjax(source, display, color, width):
    """Render one request at a time on the GTK thread with a bounded local worker."""
    global _retry_after
    if time.monotonic() < _retry_after:
        return None
    for attempt in range(2):
        try:
            if _worker is not None and _worker.poll() is not None:
                _stop()
            return _render_once(source, display, color, width)
        except (ValueError, OSError, subprocess.SubprocessError):
            _stop()
    _retry_after = time.monotonic() + 10
    return None


def _render_once(source, display, color, width):
    global _worker
    if _worker is None:
        engine = Path(__file__).with_name("engine.js")
        if not engine.is_file():
            engine = engine.parent.parent / "obj/math/engine.js"
        _worker = subprocess.Popen(
            ["/usr/bin/node", "--max-old-space-size=96", str(engine)],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
            env={"PATH": "/usr/bin:/bin"})
    payload = json.dumps([source, display, 20 if display else 16, width, color])
    _worker.stdin.write(payload.encode("ascii") + b"\n")
    _worker.stdin.flush()
    deadline = time.monotonic() + 2.5
    result = bytearray()
    while not result.endswith(b"\n"):
        remaining = deadline-time.monotonic()
        if remaining <= 0 or not select.select([_worker.stdout], [], [], remaining)[0]:
            raise TimeoutError()
        data = os.read(_worker.stdout.fileno(), 65536)
        if not data or len(result) + len(data) > 4000000:
            raise ValueError("Invalid math response")
        result.extend(data)
    if result.strip() == b"RESTART":
        raise OSError("Math worker exhausted")
    svg = json.loads(result)
    if not svg:
        return None
    from gi.repository import GdkPixbuf, GLib
    try:
        loader = GdkPixbuf.PixbufLoader.new_with_type("svg")
        loader.write(svg.encode("utf-8"))
        loader.close()
        return loader.get_pixbuf()
    except GLib.Error:
        return None

_parser = None


def _cases(body, parse, width):
    """Lay out values and conditions separately, with a single full-height brace."""
    import numpy as np

    rows = []
    widths = [0, 0]
    height = 0
    for line in re.split(r"\\\\\s*(?:\[[0-9.]+(?:pt|em|ex)\])?", body):
        if not line.strip():
            continue
        fields = re.split(r"(?<!\\)&", line)
        if len(fields) > 2 or len(rows) >= 32:
            raise ValueError("Invalid cases layout")
        cells = [parse(field.strip()) for field in fields if field.strip()]
        row_height = max(cell.shape[0] for cell in cells)
        for i, cell in enumerate(cells):
            widths[i] = max(widths[i], cell.shape[1])
        rows.append((cells, row_height))
        height += row_height + 12
    brace = parse(r"\{")
    h, bw = brace.shape
    w = sum(widths) + bw + 16
    if not rows or height > 4096 or w > min(16000, width / .24):
        raise ValueError("Invalid cases size")
    result = np.zeros((max(height, h), w), dtype=np.uint8)
    # Stretch the straight stems, keeping the tips and center cusp sharp.
    stems = np.ones(h, dtype=int)
    stems[h//4] += max(0, height-h)//2
    stems[3*h//4] += max(0, height-h+1)//2
    result[:, :bw] = np.repeat(brace, stems, axis=0)
    y = (result.shape[0]-height)//2 + 6
    for cells, row_height in rows:
        x = bw + 4
        for i, cell in enumerate(cells):
            ch, cw = cell.shape
            top = y + (row_height-ch)//2
            result[top:top+ch, x:x+cw] = cell
            x += widths[i] + 12
        y += row_height + 12
    return result


def render(raw, display, color, width):
    n = 1 if raw.startswith("$") and not display else 2
    image = _mathjax(raw[n:-n], display, color, width)
    if image is not None:
        return image
    from gi.repository import GdkPixbuf, GLib
    import numpy as np
    from matplotlib.font_manager import FontProperties
    from matplotlib.mathtext import MathTextParser

    global _parser
    if _parser is None:
        _parser = MathTextParser("agg")
    body = re.sub(r"\s+", " ", raw[n:-n].strip())
    body = re.sub(r"\\[dt]frac\b", r"\\frac", body)
    if len(body) > 1200 or "$" in body or width < 32:
        raise ValueError("Invalid formula")
    depth = 0
    for c in body:
        depth += (c == "{") - (c == "}")
        if abs(depth) > 32:
            raise ValueError("Expression too deeply nested")
    pieces = []
    prop = FontProperties(size=15 if display else 12)

    def parse(text):
        # Mathtext requires braced fractions and the long comparison names.
        text = re.sub(r"\\frac\s*([0-9A-Za-z])\s*([0-9A-Za-z])", r"\\frac{\1}{\2}", text)
        text = re.sub(r"\\(le|ge)(?![a-zA-Z])", r"\\\1q", text)
        return np.asarray(_parser.parse("$" + text + "$", dpi=192, prop=prop).image)

    pattern = r"(\\begin\{d?cases\}.*?\\end\{d?cases\}|\\boxed\{(?:[^{}]|\{[^{}]*\})*\})"
    for piece in re.split(pattern, body):
        if not piece.strip():
            continue
        if piece.startswith(r"\begin{") and r"\end{" in piece:
            content = piece[piece.index("}")+1:piece.rindex(r"\end{")]
            pieces.append(_cases(content, parse, width))
            continue
        boxed = piece.startswith(r"\boxed{")
        text = piece[7:-1] if boxed else piece
        pixels = parse(text)
        if boxed:
            pixels = np.pad(np.pad(pixels, 6), 2, constant_values=255)
        pieces.append(pixels)
    h = max(p.shape[0] for p in pieces) + (20 if display else 4)
    w = sum(p.shape[1] + 4 for p in pieces) + 4
    scale = min(.5, width / w)
    if scale < .24 or h > 4096:
        raise ValueError("Formula too large")
    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = list(bytes.fromhex(color.lstrip("#")))
    x = 4
    for p in pieces:
        y = (h - p.shape[0]) // 2
        rgba[y:y+p.shape[0], x:x+p.shape[1], 3] = p
        x += p.shape[1] + 4
    image = GdkPixbuf.Pixbuf.new_from_bytes(GLib.Bytes.new(rgba.tobytes()),
                                            GdkPixbuf.Colorspace.RGB, True, 8, w, h, w*4)
    return image.scale_simple(round(w*scale), round(h*scale), GdkPixbuf.InterpType.BILINEAR)
