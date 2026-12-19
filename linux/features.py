"""Inline formatting for GTK text tags. Never interpret HTML or load remote content."""
import re

TOKEN = re.compile(r"`[^`]+`|\*\*[^*]+\*\*|__[^_]+__|(?<!\w)\*[^*]+\*(?!\w)|(?<!\w)_[^_]+_(?!\w)|~~[^~]+~~")


DELIMITERS = re.compile(r"(?m)^[ \t]*```[^\n]*(?:\n(?s:.*?)(?:^[ \t]*```[^\n]*|(?![\s\S])))?|`[^`\n]+`|(?<!\\)(?:\\\[(?s:.{1,1200}?)\\\]|\\\((?s:.{1,1200}?)\\\)|\$\$(?s:.{1,1200}?)\$\$|(?<!\$)\$(?![\s$])(?:\\\$|[^$\n]){1,1200}?(?<![\s\\])\$(?![\d$]))")
PLACEHOLDER = re.compile(r"\uE000([0-9]+)\uE001")


LIVE_INLINE = re.compile(
    r"(?<!\w)(?:(?P<bold>\*\*[^*]*\*?|__[^_]*_?)|(?P<strike>~~[^~]*~?))\Z|" +
    TOKEN.pattern + r"|(?P<code>`[^`]*)\Z|(?<!\w)(?P<italic>\*[^*\s][^*]*|_[^_\s][^_]*)\Z")


def markdown(source, live=False):
    formulas = []

    def protect(match):
        if match.lastgroup == "pending":
            return ""
        raw = match.group()
        if raw.lstrip().startswith("`") or len(formulas) >= 128:
            return raw
        formulas.append(raw)
        return f"\uE000{len(formulas)-1}\uE001"

    masked = (LIVE_TOKENS if live else DELIMITERS).sub(protect, source.replace("\r", "").replace("\uE000", "\uFFFD"))
    for segment, style in _markdown(masked, live):
        pos = 0
        for match in PLACEHOLDER.finditer(segment):
            if match.start() > pos:
                yield segment[pos:match.start()], style
            raw = formulas[int(match[1])]
            yield raw, "display" if raw.startswith((r"\[", "$$")) else "math"
            pos = match.end()
        if pos < len(segment):
            yield segment[pos:], style


def _markdown(source, live):
    fenced = False
    first = True
    lines = source.split("\n")
    for i, line in enumerate(lines):
        partial = live and i == len(lines) - 1
        if line.lstrip().startswith("```"):
            fenced = not fenced
            continue
        if not first:
            yield "\n", "plain"
        first = False
        if fenced:
            yield line, "code"
            continue
        style = "plain"
        heading = re.match(r"^#{1,6} +", line)
        if heading:
            line, style = line[heading.end():], "heading"
        elif line.startswith("> "):
            line, style = "│  " + line[2:], "quote"
        else:
            line = re.sub(r"^(\s*)[-*+] +", r"\1•  ", line)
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


# Preserve the same math and code boundaries as the final Markdown pass.
LIVE_TOKENS = re.compile(DELIMITERS.pattern +
    r"|`[^`\n]*(?=\n|\Z)|(?P<pending>(?<!\\)(?:\\\Z|(?:\\\[|\\\(|\$\$)(?s:.{0,1200})\Z|(?<!\$)\$(?![\s\d$])[^$\n]{0,1200}\Z))")


class LiveMarkdown:
    """Retain each rendered end offset, including images and literal fallbacks."""
    def __init__(self, start):
        self.source = ""
        self.previous = []
        self.ends = [start]

    def update(self, value, truncate, insert, final=False):
        self.source = value if final else self.source + value
        current = list(markdown(self.source, live=not final))
        first = skip = 0
        for old, new in zip(self.previous, current):
            if old != new:
                if old[1] == new[1] and old[1] not in ("display", "math") and new[0].startswith(old[0]):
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
