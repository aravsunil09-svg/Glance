"""Exercise GTK windows with synthetic data under xvfb-run."""
from unittest.mock import patch
import tempfile
from pathlib import Path
import time
import core
from glance import Glance, Gtk, GdkPixbuf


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
    assert "Sign in with ChatGPT" in [b.get_label() for b in buttons(app.window) if b.get_visible()]
    app.connection = ["Ollama", *core.PRESETS["Ollama"]]
    image = GdkPixbuf.Pixbuf.new(GdkPixbuf.Colorspace.RGB, False, 8, 500, 300)
    image.fill(0x73ebbfff)
    app.select(image)
    click("Use entire preview")
    click("Read text")
    with patch("core.ask", return_value="OK") as ask:
        click("Send")
        deadline = time.monotonic() + 5
        while app.pending and time.monotonic() < deadline:
            Gtk.main_iteration_do(False)
        assert not app.pending
        assert ask.call_args.args[2] == core.PROMPTS["Read text"]
        assert ask.call_args.args[3].startswith(b"\x89PNG")
        assert "Done" in [b.get_label() for b in buttons(app.window)]
    print("GTK review, image encoding and response passed")
