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
