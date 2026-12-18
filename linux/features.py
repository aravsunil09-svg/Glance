"""Inline formatting for GTK text tags. Never interpret HTML or load remote content."""
import re

TOKEN = re.compile(r"`[^`]+`|\*\*[^*]+\*\*|__[^_]+__|(?<!\w)\*[^*]+\*(?!\w)|(?<!\w)_[^_]+_(?!\w)|~~[^~]+~~")


DELIMITERS = re.compile(r"(?m)^[ \t]*```[^\n]*(?:\n(?s:.*?)(?:^[ \t]*```[^\n]*|(?![\s\S])))?|`[^`\n]+`|(?<!\\)(?:\\\[(?s:.{1,1200}?)\\\]|\\\((?s:.{1,1200}?)\\\)|\$\$(?s:.{1,1200}?)\$\$|(?<!\$)\$(?![\s$])(?:\\\$|[^$\n]){1,1200}?(?<![\s\\])\$(?![\d$]))")
PLACEHOLDER = re.compile(r"\uE000([0-9]+)\uE001")


def markdown(source):
    formulas = []

    def protect(match):
        raw = match.group()
        if raw.lstrip().startswith("`") or len(formulas) >= 128:
            return raw
        formulas.append(raw)
        return f"\uE000{len(formulas)-1}\uE001"

    masked = DELIMITERS.sub(protect, source.replace("\r", "").replace("\uE000", "\uFFFD"))
    for segment, style in _markdown(masked):
        pos = 0
        for match in PLACEHOLDER.finditer(segment):
            if match.start() > pos:
                yield segment[pos:match.start()], style
            raw = formulas[int(match[1])]
            yield raw, "display" if raw.startswith((r"\[", "$$")) else "math"
            pos = match.end()
        if pos < len(segment):
            yield segment[pos:], style


def _markdown(source):
    fenced = False
    first = True
    for line in source.replace("\r", "").split("\n"):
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
        for match in TOKEN.finditer(line):
            if match.start() > pos:
                yield line[pos:match.start()], style
            v = match.group()
            n = 2 if v[0] != "`" and v[0] == v[1] else 1
            kind = {"`": "code", "~": "strike"}.get(v[0], "bold" if n == 2 else "italic")
            yield v[n:-n], kind
            pos = match.end()
        if pos < len(line):
            yield line[pos:], style


# Preserve the same math and code boundaries as the final Markdown pass.
LIVE_TOKENS = re.compile(DELIMITERS.pattern +
    r"|`[^`\n]*(?=\n|\Z)|(?P<pending>(?<!\\)(?:\\\Z|(?:\\\[|\\\(|\$\$)(?s:.{0,1200})\Z|(?<!\$)\$(?![\s\d$])[^$\n]{0,1200}\Z))")


class LiveMath:
    """Track offsets in the plain tail, independent of preceding GTK images."""
    def __init__(self):
        self.tail = ""
        self.written = 0
        self.count = 0

    def feed(self, batch):
        batch = batch.replace("\r", "")
        self.tail += batch
        source = self.tail
        consumed = 0
        visible = len(source)
        if any(ch in source for ch in ("\\", "$")):
            for match in LIVE_TOKENS.finditer(source):
                if match.group().lstrip().startswith("`"):
                    continue
                if self.count >= 128:
                    break
                if match.lastgroup == "pending":
                    visible = match.start()
                    break
                if match.start() < self.written:
                    yield "remove", self.written - match.start()
                elif match.start() > self.written:
                    yield "text", source[self.written:match.start()]
                yield "formula", match.group()
                consumed = self.written = match.end()
                self.count += 1
        if visible > self.written:
            yield "text", source[self.written:visible]
        self.written = max(visible, self.written) - consumed
        self.tail = source[consumed:]
