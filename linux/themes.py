"""Platform-independent palette values shared with the Windows themes.json format."""
import copy
import json
import os
import re
import tempfile

import core

PRESETS = {
    "Twilight": "#0C122F #19244A #FF9088 #68D1FF #C3AEFF #6FE1CA",
    "Aurora": "#061E25 #123841 #77EAC0 #74DBFF #C2BCFF #FFE08C",
    "Bloom": "#25132F #43234B #FFACCF #D4ADFF #FFBB86 #84E0DB",
    "Paper": "#F4F1EB #E4DFD6 #993A43 #1B5C86 #72417C #256354",
    "Liquid Glass": "#111F2C #334957 #B6F6ED #D6F3FF #C6D6FF #C2F3F0",
}
LABELS = ("Background", "Buttons", "Send / Explain", "Read text", "Translate", "Debug")


def preset(name):
    liquid = name == "Liquid Glass"
    return {"Colors": PRESETS[name].split(), "Opacity": 90 if liquid else (100 if name == "Paper" else 96),
            "Skyline": not liquid and name != "Paper", "Liquid": liquid}


def check(book):
    if not isinstance(book, dict) or type(book.get("Active")) != int or not 0 <= book["Active"] < 3:
        return False
    if not isinstance(book.get("Slots"), list) or len(book["Slots"]) != 3:
        return False
    for theme in book["Slots"]:
        if not isinstance(theme, dict) or type(theme.get("Skyline")) != bool:
            return False
        if type(theme.get("Liquid", False)) != bool:
            return False
        if type(theme.get("Opacity")) != int or not 70 <= theme["Opacity"] <= 100:
            return False
        colors = theme.get("Colors")
        if not isinstance(colors, list) or len(colors) != 6 or not all(
                isinstance(c, str) and re.fullmatch("#[0-9a-fA-F]{6}", c) for c in colors):
            return False
    return True


def shared(theme):
    if not check({"Slots": [theme]*3, "Active": 0}):
        raise ValueError("Invalid palette")
    return {key: theme.get(key, False) for key in ("Colors", "Opacity", "Liquid", "Skyline")}


def read_shared(path):
    with open(path, "rb") as stream:
        raw = stream.read(4097)
    if len(raw) > 4096:
        raise ValueError("Theme too large")
    theme = json.loads(raw.decode("utf-8-sig"))
    clean = shared(theme)
    if set(theme) != set(clean):
        raise ValueError("Unexpected fields")
    return clean


def load():
    try:
        book = json.loads(core.CONFIG.with_name("themes.json").read_text(encoding="utf-8-sig"))
        if check(book):
            return book
    except (OSError, ValueError):
        pass
    return {"Active": 0, "Slots": [preset(name) for name in list(PRESETS)[:3]]}


def save(book, slot, draft):
    new = copy.deepcopy(book)
    new["Active"] = slot
    new["Slots"][slot] = copy.deepcopy(draft)
    if not check(new):
        raise ValueError("Invalid theme.")
    path = core.CONFIG.with_name("themes.json")
    path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile("w", dir=path.parent, delete=False) as tmp:
        json.dump(new, tmp)
    try:
        os.replace(tmp.name, path)
    finally:
        if os.path.exists(tmp.name):
            os.unlink(tmp.name)
    return new


def rgb(color):
    return tuple(int(color[i:i+2], 16) / 255 for i in (1, 3, 5))


def mix(a, b, t):
    return "#" + "".join(f"{round((x*(1-t)+y*t)*255):02X}" for x, y in zip(rgb(a), rgb(b)))


def luma(color):
    return sum(weight * (v/12.92 if v <= .04045 else ((v+.055)/1.055)**2.4)
               for v, weight in zip(rgb(color), (.2126, .7152, .0722)))


def text_on(bg):
    return "#0A0D18" if luma(bg) > .179 else "#FFFFFF"


def visible(fg, bg):
    x, y = sorted((luma(fg)+.05, luma(bg)+.05))
    return fg if y / x >= 3 else text_on(bg)


def css(theme):
    ink, surface, primary, sky, translate, debug = theme["Colors"]
    fg = text_on(surface)
    r, g, b = [round(c*255) for c in rgb(ink)]
    base = f"""
    .glass {{ background: rgba({r},{g},{b},{theme['Opacity']/100}); color: {text_on(ink)};
              border: 1px solid {mix(ink,sky,.35)}; border-radius: 11px; }}
    .glass.solid {{ background: {ink}; border-radius: 0; }}
    .glass label {{ color: inherit; }}
    .glass .title {{ font: bold 22px monospace; color: {text_on(ink)}; }}
    .glass .hint {{ color: {visible(sky,ink)}; font: bold 14px monospace; }}
    .glass button, .glass entry, .glass textview text {{
        background: {surface}; color: {fg}; border: none;
        border-radius: 10px; padding: 9px 12px; box-shadow: none; text-shadow: none;
    }}
    .glass textview.reply, .glass textview.reply text {{ font: 16px sans-serif; padding: 0; background: {surface}; }}
    .glass button:hover, .glass button:focus {{ background: {mix(surface,fg,.09)}; }}
    .glass button.primary {{ background: {primary}; color: {text_on(primary)}; font-weight: bold; }}
    .glass button.primary:hover {{ background: {mix(primary,text_on(primary),.09)}; }}
    .glass button.dismiss {{ padding: 0; }}
    .glass button:disabled {{ opacity: 0.5; }}
    .glass button.quick {{ padding: 12px 5px; }}
    .glass button.quick image {{ color: {visible(primary,surface)}; margin: 0 0 6px; }}
    .glass button.quick:nth-child(2) image {{ color: {visible(sky,surface)}; }}
    .glass button.quick:nth-child(3) image {{ color: {visible(translate,surface)}; }}
    .glass button.quick:nth-child(4) image {{ color: {visible(debug,surface)}; }}
    .glass entry:focus {{ background: {mix(surface,fg,.055)}; }}
    .glass entry placeholder {{ color: {mix(fg,surface,.28)}; }}
    """
    if not theme.get("Liquid"):
        return base.encode()

    def rgba(color, alpha):
        channels = ",".join(str(round(v*255)) for v in rgb(color))
        return f"rgba({channels},{alpha})"

    return (base + f"""
    .glass {{
        background-image: radial-gradient(ellipse at top left, {rgba(primary,.23)}, transparent 62%),
                          radial-gradient(ellipse at bottom right, {rgba(translate,.19)}, transparent 68%);
        border-radius: 24px; border-color: rgba(255,255,255,.27);
    }}
    .glass.solid {{ border-radius: 0; }}
    .glass .title {{ font: 600 22px sans-serif; }}
    .glass .hint {{ font: 500 14px sans-serif; }}
    .glass button, .glass entry {{
        border-radius: 19px;
        background-color: {rgba(surface,.58)};
        background-image: linear-gradient(to bottom, rgba(255,255,255,.17), rgba(255,255,255,.03) 28%,
                                           transparent 78%, rgba(255,255,255,.05));
        box-shadow: inset 0 1px rgba(255,255,255,.35), inset 0 -1px rgba(255,255,255,.14);
    }}
    .glass button.quick {{ border-radius: 21px; }}
    .glass button:hover, .glass button:focus, .glass entry:focus {{
        background-color: {mix(surface,fg,.08)};
    }}
    .glass button.primary {{ background-color: {primary}; color: {text_on(primary)}; }}
    .glass button.primary:hover {{ background-color: {mix(primary,text_on(primary),.09)}; }}
    .glass button.preset {{ padding: 8px 10px; }}
    """).encode()
