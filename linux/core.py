"""Connection, image requests and region geometry. No GUI dependencies."""
import base64
import ipaddress
import json
import os
from pathlib import Path
import subprocess
import tempfile
from urllib import error, parse, request

PRESETS = {
    "OpenAI": ("https://api.openai.com/v1/chat/completions", "gpt-4.1-mini"),
    "OpenRouter": ("https://openrouter.ai/api/v1/chat/completions", "openai/gpt-4.1-mini"),
    "Ollama": ("http://127.0.0.1:11434/v1/chat/completions", "llama3.2-vision"),
    "Custom": ("", ""),
}
PROMPTS = {
    "Explain": "Explain what’s in this screenshot.",
    "Read text": "Transcribe the visible text exactly, preserving line breaks.",
    "Translate": "Translate the visible text into English, preserving the layout.",
    "Debug": "Explain the visible error and suggest a fix.",
}
CONFIG = Path(os.environ.get("XDG_CONFIG_HOME") or Path.home() / ".config") / "glance/connection.json"


def validate(name, url, model):
    u = parse.urlsplit(url)
    if not u.hostname or u.username is not None or u.fragment or u.query or u.port == 0:
        raise ValueError("Enter a full endpoint without credentials, query or fragment.")
    try:
        local = ipaddress.ip_address(u.hostname).is_loopback
    except ValueError:
        local = u.hostname == "localhost"
    if u.scheme != "https" and not (local and u.scheme == "http"):
        raise ValueError("Use HTTPS or loopback HTTP.")
    if name not in PRESETS or (name != "Custom" and PRESETS[name][0] != url):
        raise ValueError("Check the provider and endpoint.")
    if not model.strip():
        raise ValueError("Enter a vision model ID.")
    return u.netloc


def save(name, url, model):
    validate(name, url, model)
    CONFIG.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile("w", dir=CONFIG.parent, delete=False) as f:
        json.dump([name, url, model], f)
    os.replace(f.name, CONFIG)


def secret(url, key=None):
    args = ["secret-tool", "lookup"] if key is None else [
        "secret-tool", "store", "--label=Glance " + parse.urlsplit(url).hostname]
    try:
        result = subprocess.run(args + ["application", "glance", "endpoint", url],
                                input=key, capture_output=True, text=True, timeout=30)
    except (OSError, subprocess.TimeoutExpired):
        if key is None:
            return ""
        raise ValueError("Keyring unavailable. Uncheck Remember and retry.") from None
    if key is not None and result.returncode:
        raise ValueError("Unlock your keyring or uncheck Remember.")
    return result.stdout.strip() if not result.returncode else ""


def crop_bounds(start, end, width, height, shown_w, shown_h):
    def axis(a, b, size, shown):
        lo, hi = sorted((a, b))
        return max(0, round(lo * size / shown)), min(size, round(hi * size / shown))
    x, right = axis(start[0], end[0], width, shown_w)
    y, bottom = axis(start[1], end[1], height, shown_h)
    if right - x >= 3 and bottom - y >= 3:
        return x, y, right - x, bottom - y


class NoRedirect(request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def ask(connection, key, prompt, png):
    name, url, model = connection
    validate(*connection)
    if name in ("OpenAI", "OpenRouter") and not key:
        raise ValueError("Enter the API key in Connection.")
    content = [
        {"type": "text", "text": prompt},
        {"type": "image_url", "image_url": {
            "url": "data:image/png;base64," + base64.b64encode(png).decode("ascii")}},
    ]
    body = {"model": model, "stream": False, "messages": [{"role": "user", "content": content}]}
    req = request.Request(url, json.dumps(body).encode(), {"Content-Type": "application/json"})
    if key:
        req.add_unredirected_header("Authorization", "Bearer " + key)
    try:
        with request.build_opener(NoRedirect()).open(req, timeout=120) as response:
            text = json.load(response)["choices"][0]["message"]["content"]
        if not isinstance(text, str) or not text.strip():
            raise ValueError
        return text
    except error.HTTPError as exc:
        raise ValueError(f"HTTP {exc.code}. Check your access, model and quota.") from None
    except (OSError, error.URLError):
        raise ValueError("Cannot reach the model. Check the endpoint and network.") from None
    except (KeyError, IndexError, TypeError, ValueError):
        raise ValueError("Expected a text reply from a vision model.") from None
