"""Local opt-in history. Only retention preferences and file dates are unencrypted."""
import base64
import json
import os
import subprocess
import tempfile
import time
import uuid
from contextlib import contextmanager
import core


def folder():
    return core.CONFIG.parent / "history"


def options():
    try:
        item = json.loads((folder() / "preferences.json").read_text())
        if (item["mode"] in (0, 1, 2) and item["days"] in (7, 30, 90)
                and isinstance(item["incognito"], bool)):
            return item
    except (ValueError, TypeError, OSError, KeyError):
        pass
    return dict(mode=0, days=30, incognito=False)


def atomic(path, data):
    folder().mkdir(mode=0o700, parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=folder(), delete=False) as out:
        try:
            out.write(data)
            out.flush()
            os.fsync(out.fileno())
        except Exception:
            os.unlink(out.name)
            raise
    try:
        os.replace(out.name, path)
    finally:
        if os.path.exists(out.name):
            os.unlink(out.name)


@contextmanager
def key_lock():
    import fcntl
    folder().mkdir(mode=0o700, parents=True, exist_ok=True)
    with (folder() / ".lock").open("a") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        yield


def get_key():
    from cryptography.fernet import Fernet
    attrs = ["application", "glance", "purpose", "history-v1"]
    with key_lock():
        result = subprocess.run(["secret-tool", "lookup", *attrs], capture_output=True, timeout=30)
        if not result.returncode and result.stdout.strip():
            return result.stdout.strip()
        if any(folder().glob("*.chat")) or result.returncode != 1 or result.stderr:
            raise ValueError("Unlock the history key in your desktop keyring.")
        key = Fernet.generate_key()
        subprocess.run(["secret-tool", "store", "--label=Glance history", *attrs],
                       input=key, capture_output=True, check=True, timeout=30)
        return key


def cipher():
    try:
        from cryptography.fernet import Fernet
        return Fernet(get_key())
    except (ImportError, OSError, ValueError, subprocess.SubprocessError):
        raise ValueError("Unlock your keyring and install libsecret-tools and python3-cryptography.") from None


def configure(mode, days, incognito):
    if mode not in (0, 1, 2) or days not in (7, 30, 90):
        raise ValueError("Invalid history options.")
    if mode and not incognito:
        cipher()
    atomic(folder() / "preferences.json", json.dumps(dict(mode=mode, days=days, incognito=incognito)).encode())
    prune()


def prune():
    cutoff = time.time() - options()["days"] * 86400
    for path in folder().glob("*.chat"):
        try:
            if path.stat().st_mtime <= cutoff:
                path.unlink(missing_ok=True)
        except FileNotFoundError:
            pass


def clear():
    for path in folder().glob("*.chat"):
        path.unlink(missing_ok=True)


def save(record, connection, png, private=False):
    prefs = options()
    if private or prefs["incognito"] or not prefs["mode"]:
        return False
    prune()
    path = record.get("path")
    if path and (not path.exists() or record["connection"][:2] != list(connection[:2])):
        raise ValueError("Saved chat unavailable.")
    if not path:
        path = folder() / (uuid.uuid4().hex + ".chat")
    entry = dict(connection=list(connection), turns=record["turns"],
                 image=base64.b64encode(png).decode("ascii") if prefs["mode"] == 2 and png else None)
    encrypted = cipher().encrypt(json.dumps(entry).encode())
    atomic(path, encrypted)
    record.update(path=path, connection=list(connection))
    return True


def read(path, box=None):
    try:
        item = json.loads((box or cipher()).decrypt(path.read_bytes()))
        item.update(path=path, updated=path.stat().st_mtime)
        return item
    except Exception:
        raise ValueError("Cannot decrypt this saved chat.") from None


def entries():
    prune()
    paths = list(folder().glob("*.chat"))
    if not paths:
        return [], 0
    box = cipher()
    records = []
    failed = 0
    for path in paths:
        try:
            item = read(path, box)
            item["image"] = bool(item["image"])
            records.append(item)
        except ValueError:
            failed += 1
    return sorted(records, key=lambda x: x["updated"], reverse=True), failed


def transcript(item):
    return "\n\n".join(text for pair in item["turns"] for text in pair)
