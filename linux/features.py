"""Inline formatting for GTK text tags. Never interpret HTML or load remote content."""
import re

TOKEN = re.compile(r"`[^`]+`|\*\*[^*]+\*\*|__[^_]+__|(?<!\w)\*[^*]+\*(?!\w)|(?<!\w)_[^_]+_(?!\w)|~~[^~]+~~")


def markdown(source):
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
