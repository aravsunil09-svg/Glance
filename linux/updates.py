"""Opt-in stable release downloads. Installation stays with the desktop package handler."""
import hashlib
import json
import os
from pathlib import Path
import re
import tempfile
import threading
import time
import urllib.request
import core

VERSION = "1.3.10"
REPO = "aravsunil09-svg/Glance"
DEBIAN = Path(__file__).resolve().parent == Path("/usr/lib/glance-overlay")


def asset(release, debian):
    tag = release.get("tag_name", "")
    if (release.get("draft") is not False or release.get("prerelease") is not False
            or not re.fullmatch(r"v[0-9]+\.[0-9]+\.[0-9]+", tag)):
        return None
    version = tag[1:]
    if tuple(map(int, version.split("."))) <= tuple(map(int, VERSION.split("."))):
        return None
    name = f"glance-overlay_{version}_all.deb" if debian else f"Glance-{version}-linux.tar.gz"
    for item in release["assets"]:
        if item["name"] == name and re.fullmatch("sha256:[0-9a-f]{64}", item.get("digest") or ""):
            return name, item["digest"]
    raise ValueError("Missing release digest")


def fetch(url):
    req = urllib.request.Request(url, headers={"User-Agent": "Glance/" + VERSION})
    with urllib.request.urlopen(req, timeout=25) as response:
        data = response.read(8388609)
        if not data or len(data) > 8388608:
            raise ValueError("Invalid download size")
        return data


def verified(data, digest):
    return bool(data) and "sha256:" + hashlib.sha256(data).hexdigest() == digest


def check():
    release = json.loads(fetch(f"https://api.github.com/repos/{REPO}/releases/latest"))
    choice = asset(release, DEBIAN)
    if not choice:
        return None
    name, digest = choice
    folder = core.CONFIG.parent / "updates"
    folder.mkdir(mode=0o700, parents=True, exist_ok=True)
    path = folder / name
    if path.is_file() and path.stat().st_size <= 8388608 and verified(path.read_bytes(), digest):
        return path
    data = fetch(f"https://github.com/{REPO}/releases/download/{release['tag_name']}/{name}")
    if not verified(data, digest):
        raise ValueError("Bad checksum")
    with tempfile.NamedTemporaryFile(dir=folder, delete=False) as tmp:
        tmp.write(data)
    os.replace(tmp.name, path)
    return path


def flag():
    return core.CONFIG.with_name("auto-update")


def daily():
    from gi.repository import GLib, Gio
    try:
        if not flag().exists() or time.time() - flag().stat().st_mtime < 86400:
            return True
        flag().touch()
    except OSError:
        return True

    def worker():
        try:
            path = check()
            if path and flag().exists():
                GLib.idle_add(offer, path)
        except Exception:
            pass

    def offer(path):
        if not core.closing.is_set() and flag().exists():
            from gi.repository import Gtk
            dialog = Gtk.MessageDialog(text="Glance update ready", buttons=Gtk.ButtonsType.CANCEL)
            dialog.format_secondary_text(path.name + " was downloaded and verified.")
            dialog.add_button("Open installer" if DEBIAN else "Open archive", Gtk.ResponseType.OK)
            if dialog.run() == Gtk.ResponseType.OK:
                try:
                    Gio.AppInfo.launch_default_for_uri(path.resolve().as_uri(), None)
                except GLib.Error:
                    Gio.AppInfo.launch_default_for_uri(path.parent.resolve().as_uri(), None)
            dialog.destroy()
        return False
    threading.Thread(target=worker, daemon=True).start()
    return True


def settings(owner):
    from gi.repository import Gtk, GLib, Gio
    dialog = Gtk.Dialog(title="Glance updates", transient_for=owner, modal=True)
    panel = dialog.get_content_area()
    panel.set_border_width(18)
    panel.set_spacing(12)
    panel.add(Gtk.Label(label="Glance " + VERSION + "   /   Stable releases"))
    toggle = Gtk.CheckButton(label="Download verified updates daily from GitHub", active=flag().exists())
    panel.add(toggle)
    note = Gtk.Label(label="Your desktop handles installation.", wrap=True, max_width_chars=45)
    panel.add(note)
    button = Gtk.Button(label="Check for updates")
    panel.add(button)
    dialog.add_button("Close", Gtk.ResponseType.CLOSE)
    alive = True

    def toggle_auto(widget):
        try:
            if widget.get_active():
                flag().parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                flag().touch()
                manual(None)
            else:
                flag().unlink(missing_ok=True)
        except OSError:
            note.set_text("Could not save update settings.")

    def finish(path, error):
        if alive:
            button.set_sensitive(True)
            note.set_text(error or ("Verified " + path.name if path else "No newer stable release."))
            if path:
                try:
                    Gio.AppInfo.launch_default_for_uri(path.resolve().as_uri(), None)
                except GLib.Error:
                    note.set_text("Open " + str(path))
        return False

    def manual(_):
        if not button.get_sensitive():
            return
        button.set_sensitive(False)
        note.set_text("Checking GitHub…")
        def worker():
            try:
                GLib.idle_add(finish, check(), None)
            except Exception:
                GLib.idle_add(finish, None, "Could not fetch or verify the update.")
        threading.Thread(target=worker, daemon=True).start()

    toggle.connect("toggled", toggle_auto)
    button.connect("clicked", manual)
    dialog.show_all()
    dialog.run()
    alive = False
    dialog.destroy()
