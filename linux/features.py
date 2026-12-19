"""Inline formatting for GTK text tags. Never interpret HTML or load remote content."""
import re
import itertools
import textwrap

TOKEN = re.compile(r"`[^`]+`|\*\*[^*]+\*\*|__[^_]+__|(?<!\w)\*[^*]+\*(?!\w)|(?<!\w)_[^_]+_(?!\w)|~~[^~]+~~")


ENVIRONMENT = r"(?:equation|align|alignat|flalign|gather|multline|aligned|alignedat|gathered|[pbBvV]?matrix|smallmatrix|array|d?cases|split)\*?"
DELIMITERS = re.compile(r"(?m)^[ \t]*```[^\n]*(?:\n(?s:.*?)(?:^[ \t]*```[^\n]*|(?![\s\S])))?|`[^`\n]+`|(?<!\\)(?:\\begin\{(?P<env>" + ENVIRONMENT + r")\}(?s:.{1,4096}?)\\end\{(?P=env)\}|\\\[(?s:.{1,4096}?)\\\]|\\\((?s:.{1,4096}?)\\\)|\$\$(?s:.{1,4096}?)\$\$|(?<!\$)\$(?![\s$])(?:\\\$|[^$\n]){1,4096}?(?<![\s\\])\$(?![\d$]))")
PLACEHOLDER = re.compile(r"\uE000([0-9]+)\uE001")


LIVE_INLINE = re.compile(
    r"(?<!\w)(?:(?P<bold>\*\*[^*]*\*?|__[^_]*_?)|(?P<strike>~~[^~]*~?))\Z|" +
    TOKEN.pattern + r"|(?P<code>`[^`]*)\Z|(?<!\w)(?P<italic>\*[^*\s][^*]*|_[^_\s][^_]*)\Z")


def markdown(source, live=False, columns=32):
    formulas = []

    def protect(match):
        if match.lastgroup == "pending":
            return ""
        raw = match.group()
        if raw.lstrip().startswith("`") or len(formulas) >= 128:
            return raw
        if raw.startswith(r"\begin{"):
            raw = r"\[" + raw + r"\]"
        formulas.append(raw)
        return f"\uE000{len(formulas)-1}\uE001"

    masked = (LIVE_TOKENS if live else DELIMITERS).sub(protect, source.replace("\r", "").replace("\uE000", "\uFFFD"))
    for segment, style in _markdown(masked, live, columns):
        pos = 0
        for match in PLACEHOLDER.finditer(segment):
            if match.start() > pos:
                yield segment[pos:match.start()], style
            raw = formulas[int(match[1])]
            yield raw, style if style.startswith("cell:") else "display" if raw.startswith((r"\[", "$$")) else "math"
            pos = match.end()
        if pos < len(segment):
            yield segment[pos:], style


def _markdown(source, live, columns):
    header = None
    skip = -1
    fenced = False
    first = True
    lines = source.split("\n")
    for i, line in enumerate(lines):
        if i == skip:
            continue
        partial = live and i == len(lines) - 1
        if line.lstrip().startswith("```"):
            header = None
            fenced = not fenced
            continue
        if not first:
            yield "\n", "plain"
        first = False
        if fenced:
            yield line, "code"
            continue
        if header:
            values = _cells(line)
            if partial and line.strip() == "|":
                continue
            if values or (partial and line.strip()):
                yield from _row(values or [line.strip()], header, align, columns, partial)
                continue
            header = None
        if "|" in line and i+1 < len(lines) and "-" in lines[i+1]:
            marks = _cells(lines[i+1])
            labels = _cells(line)
            if (labels and marks and len(labels) <= 64 and len(labels) == len(marks)
                    and all(re.fullmatch(r":?-+:?", m) for m in marks)):
                header, skip = labels, i+1
                align = [("center" if m.startswith(":") else "right") if m.endswith(":")
                         else "left" for m in marks]
                yield from _row(header, header, align, columns, False, True)
                continue
        style = "plain"
        heading = re.match(r"^#{1,6} +", line)
        if heading:
            line, style = line[heading.end():], "heading"
        elif line.startswith("> "):
            line, style = "│  " + line[2:], "quote"
        else:
            line = re.sub(r"^(\s*)[-*+] +", r"\1•  ", line)
        yield from _inline(line, style, partial)


def _inline(line, style, partial):
    pos = 0
    for match in (LIVE_INLINE if partial else TOKEN).finditer(line):
        if match.start() > pos:
            yield line[pos:match.start()], style
        v = match.group()
        if match.lastgroup:
            pair = match.lastgroup in ("bold", "strike")
            value = v[2:].rstrip(v[0]) if pair else v[1:]
            if value:
                yield value, match.lastgroup
            pos = match.end()
            continue
        n = 2 if v[0] != "`" and v[0] == v[1] else 1
        kind = {"`": "code", "~": "strike"}.get(v[0], "bold" if n == 2 else "italic")
        yield v[n:-n], kind
        pos = match.end()
    if pos < len(line):
        yield line[pos:], style





# Split only structural pipes. TeX is already masked by markdown().
def _cells(line):
    if "|" not in line:
        return None
    parts = [""]
    for token in re.findall(r"\\.|\x60[^\x60]*\x60|[^\\|\x60]+|.", line.strip()):
        if token == "|":
            parts.append("")
        else:
            parts[-1] += token.replace(r"\|", "|")
    if len(parts) == 1:
        return None
    return [p.strip() for p in parts[int(not parts[0]):len(parts)-int(not parts[-1])]]


def _cell(value, width, alignment, header, partial):
    # Wrap after parsing so styling can cross a line break.
    chars, styles = [], []
    for text, kind in _inline(value.replace("\t", " "), "header" if header else "plain", partial):
        for part in re.split(r"(\uE000[0-9]+\uE001)", text):
            if PLACEHOLDER.fullmatch(part):
                if chars:
                    yield from _wrap(chars, styles, width, alignment)
                    chars, styles = [], []
                yield [(part, f"cell:{width}:{alignment}")]
            else:
                chars.extend(part)
                styles.extend([kind] * len(part))
    if chars:
        yield from _wrap(chars, styles, width, alignment)
    elif not value:
        yield [(" " * width, "grid")]


def _wrap(chars, styles, width, alignment):
    text = "".join(chars)
    pos = 0
    for line in textwrap.wrap(text, width, break_on_hyphens=False, replace_whitespace=False):
        pos = text.index(line, pos)
        gap = width - len(line)
        left = gap if alignment == "right" else gap // 2 if alignment == "center" else 0
        spans = []
        if left:
            spans.append((" " * left, "grid"))
        for kind, group in itertools.groupby(styles[pos:pos+len(line)]):
            end = pos + len(list(group))
            spans.append((text[pos:end], "grid-" + kind))
            pos = end
        if gap > left:
            spans.append((" " * (gap-left), "grid"))
        yield spans


def _row(values, header, align, columns, partial, title=False):
    count = len(header)
    width = (columns - 3 * (count-1)) // count
    if width < 5:
        # Wide tables become labelled records without dropping any columns.
        if title:
            yield from _inline(" · ".join(header), "bold", False)
            yield "\n", "plain"
        else:
            for i, (label, value) in enumerate(zip(header, values)):
                yield from _inline(label + ": ", "bold", False)
                yield from _inline(value, "plain", partial and i == len(values)-1)
                yield "\n", "plain"
        yield "─" * columns, "grid"
        return
    cells = [_cell(values[i] if i < len(values) else "", width, align[i], title,
                   partial and i == len(values)-1) for i in range(count)]
    for j, row in enumerate(itertools.zip_longest(*cells)):
        if j:
            yield "\n", "plain"
        for i, spans in enumerate(row):
            if i:
                yield " │ ", "grid"
            yield from spans or [(" " * width, "grid")]
    if title:
        yield "\n", "plain"
        yield "─┼─".join(["─" * width] * count), "grid"

# Preserve the same math and code boundaries as the final Markdown pass.
LIVE_TOKENS = re.compile(DELIMITERS.pattern +
    r"|`[^`\n]*(?=\n|\Z)|(?P<pending>(?<!\\)(?:\\\Z|(?:\\begin\{" + ENVIRONMENT + r"\}|\\\[|\\\(|\$\$)(?s:.{0,4096})\Z|(?<!\$)\$(?![\s\d$])[^$\n]{0,4096}\Z))")


class LiveMarkdown:
    """Retain each rendered end offset, including images and literal fallbacks."""
    def __init__(self, start, columns=32):
        self.columns = columns
        self.source = ""
        self.previous = []
        self.ends = [start]

    def update(self, value, truncate, insert, final=False):
        self.source = value if final else self.source + value
        current = list(markdown(self.source, live=not final, columns=self.columns))
        first = skip = 0
        for old, new in zip(self.previous, current):
            if old != new:
                if old[1] == new[1] and old[1] not in ("display", "math") and not old[1].startswith("cell:") and new[0].startswith(old[0]):
                    skip = len(old[0])
                break
            first += 1
        if first == len(current) == len(self.previous):
            return
        offset = self.ends[first + bool(skip)]
        if offset < self.ends[-1]:
            truncate(offset)
        del self.ends[first+1:]
        for text, style in current[first:]:
            self.ends.append(insert(text[skip:], style))
            skip = 0
        self.previous = current
