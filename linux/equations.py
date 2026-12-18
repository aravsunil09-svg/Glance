"""Local math layout for the GTK reply buffer. No TeX subprocess or network."""
import re

_parser = None


def render(raw, display, color, width):
    from gi.repository import GdkPixbuf, GLib
    import numpy as np
    from matplotlib.font_manager import FontProperties
    from matplotlib.mathtext import MathTextParser

    global _parser
    if _parser is None:
        _parser = MathTextParser("agg")
    n = 1 if raw.startswith("$") and not display else 2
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
    for piece in re.split(r"(\\boxed\{(?:[^{}]|\{[^{}]*\})*\})", body):
        if not piece.strip():
            continue
        boxed = piece.startswith(r"\boxed{")
        text = piece[7:-1] if boxed else piece
        result = _parser.parse("$" + text + "$", dpi=192, prop=prop)
        pixels = np.asarray(result.image)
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
