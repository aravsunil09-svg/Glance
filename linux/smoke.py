"""Exercise GTK windows with synthetic data under xvfb-run."""
from unittest.mock import patch
import tempfile
from pathlib import Path
import time
import core
import themes
from glance import Glance, Gtk, GdkPixbuf, CSS

style = Gtk.CssProvider()
style.load_from_data(CSS)
style.load_from_data(themes.css(themes.preset("Liquid Glass")))


def buttons(widget):
    if isinstance(widget, Gtk.Button):
        yield widget
    elif isinstance(widget, Gtk.Container):
        for child in widget.get_children():
            yield from buttons(child)


def click(name):
    next(b for b in buttons(app.window) if b.get_label() == name).clicked()


with tempfile.TemporaryDirectory() as directory:
    core.CONFIG = Path(directory) / "settings"
    app = Glance()
    click('Set up Glance')
    assert "Sign in with ChatGPT" in [b.get_label() for b in buttons(app.window) if b.get_visible()]
    def glass(dialog):
        try:
            next(b for b in buttons(dialog) if b.get_label() == "Liquid Glass").clicked()
        finally:
            dialog.response(Gtk.ResponseType.OK)
        return False

    app.edit_themes(glass)
    assert app.theme == themes.preset("Liquid Glass")
    assert themes.load()["Slots"][0]["Liquid"]
    print("GTK Liquid Glass preview and persistence passed")

    def pick(dialog):
        try:
            for name in ("Slot 3", "Bloom"):
                next(b for b in buttons(dialog) if b.get_label() == name).clicked()
            return False
        finally:
            dialog.response(Gtk.ResponseType.OK)

    def cancel(dialog):
        try:
            next(b for b in buttons(dialog) if b.get_label() == "Paper").clicked()
            return False
        finally:
            dialog.response(Gtk.ResponseType.CANCEL)

    app.edit_themes(pick)
    assert themes.load()["Active"] == 2
    assert app.theme == themes.preset("Bloom")
    app.edit_themes(cancel)
    assert app.theme == themes.preset("Bloom")
    print("GTK theme preview, saving and cancellation passed")
    app.connection = ["Ollama", *core.PRESETS["Ollama"]]
    image = GdkPixbuf.Pixbuf.new(GdkPixbuf.Colorspace.RGB, False, 8, 500, 300)
    image.fill(0x73ebbfff)
    app.select(image)
    click("Use entire preview")
    for name, question in core.PROMPTS.items():
        app.review(image)
        with patch("core.ask", return_value="OK") as ask:
            click(name)
            click(name)
            deadline = time.monotonic() + 5
            while app.pending and time.monotonic() < deadline:
                Gtk.main_iteration_do(False)
            assert not app.pending
            ask.assert_called_once()
            assert ask.call_args.args[2] == question
            assert ask.call_args.args[3].startswith(b"\x89PNG")
            ask.reset_mock()
            prompt = next(w for box in app.window.get_child().get_children() if isinstance(box, Gtk.Box)
                          for w in box.get_children() if isinstance(w, Gtk.Entry))
            prompt.set_text("Follow up")
            click("Send")
            while app.pending and time.monotonic() < deadline:
                Gtk.main_iteration_do(False)
            assert ask.call_args.args[4] == ((question, "OK"),)
            assert "Done" in [b.get_label() for b in buttons(app.window)]
    print("GTK one-click requests, duplicate protection and responses passed")
