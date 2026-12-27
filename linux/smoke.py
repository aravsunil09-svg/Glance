"""Exercise GTK windows with synthetic data under xvfb-run."""
from unittest.mock import patch
import tempfile
from pathlib import Path
import time
import threading
import cairo
import core
import archive
from cryptography.fernet import Fernet
import themes
import equations
import features

math_temp = tempfile.TemporaryDirectory()
core.CONFIG = Path(math_temp.name) / "settings"
for tex in (r"\begin{pmatrix}1&2\\3&4\end{pmatrix}", r"\ce{2H2 + O2 -> 2H2O}",
            r"\begin{aligned}x&=a+b\\y&=c\end{aligned}", r"\braket{\psi|\phi}"):
    bitmap = equations._mathjax(tex, True, "#FAFAFA", 280)
    assert bitmap and 10 < bitmap.get_width() <= 280 and bitmap.get_height() > 12, tex
    assert max(bitmap.get_pixels()[3::4]) > 0
assert equations._mathjax(r"\includegraphics{file}", True, "#FAFAFA", 280) is None
print("GTK MathJax matrix, chemistry, alignment and braket passed")
equations._worker.kill()
equations._worker.wait()
derivation = r"""\begin{aligned}
I&=\pi\int_0^{\pi/2}
\left[x-\left(x+\frac{\pi}{2}
\right)\right]f(x)\,dx\\
&=-\frac{\pi^2}{2}\int_0^{\pi/2}
\frac{\sin x\cos x}{\sin^4x+
\cos^4x}\,dx.
\end{aligned}"""
bitmap = equations._mathjax(derivation, True, "#FAFAFA", 280)
assert bitmap and 100 < bitmap.get_width() <= 280 and bitmap.get_height() > 65
assert equations._mathjax(r"\privateExample{secret123}", True, "#FAFAFA", 280) is None
events = equations.log_path().read_text()
assert "unexpected-exit" in events and "exit=-9" in events and "recovered" in events
assert "unknown-command" in events and "privateExample" not in events and "secret123" not in events
print("GTK MathJax restart and diagnostic privacy passed")

for expr in (r"\[I=\int_1^{e^{37}}\frac{\pi\sin(\pi\ln x)}{x}\,dx\]",
             r"\(x=1\Rightarrow u=0\)", r"$$-\cos(37\pi)+\cos(0)=1+1=\boxed{2}$$"):
    (raw, style), = features.markdown(expr)
    formula = equations.render(raw, style == "display", "#FAFAFA", 290)
    assert 20 < formula.get_width() <= 290 and formula.get_height() > 10
cases = r"""\[
\lfloor 2x\rfloor=
\begin{cases}
-1,&-\frac12\le x<0\\
0,&0\le x<\frac12\\
1,&\frac12\le x<1
\end{cases}
\]"""
(raw, style), = features.markdown(cases, live=True)
assert style == "display" and raw == cases
piecewise = equations.render(raw, True, "#FAFAFA", 280)
assert 100 < piecewise.get_width() <= 280 and piecewise.get_height() > 75
print("GTK piecewise floor function and equation rendering passed")
from glance import bindings, mouse_binding, Gdk, Glance, Gtk, GLib, GdkPixbuf, CSS, opaque_image, draw_selection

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
    assert core.close_delay() == 3
    core.CONFIG.with_name("auto-close.txt").write_text("0")
    assert core.close_delay() == 0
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
    alpha = image.add_alpha(False, 0, 0, 0)
    alpha.fill(0x73ebbf60)
    assert not opaque_image(alpha).get_has_alpha()
    surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, 500, 300)
    cr = cairo.Context(surface)
    draw_selection(cr, image, (90, 90), (10, 10), app.theme)
    data = bytes(surface.get_data())
    for x, y in [(10, 10), (50, 50), (89, 89)]:
        offset = y * surface.get_stride() + x * 4
        assert data[offset:offset+4] == bytes.fromhex("bfeb73ff")
    assert data[:4] != bytes.fromhex("bfeb73ff")
    print("Opaque crop and exterior shading passed")
    app.select(image)
    click("Use entire preview")
    def customize(dialog, tabs, name, prompt, icons):
        try:
            tabs[3].clicked()
            name.set_text("Tasks")
            prompt.set_text("List tasks.\nKeep dates.")
            for icon in icons.values():
                icon.clicked()
            icons["Checklist"].clicked()
            next(b for b in buttons(dialog) if b.get_label() == "Save actions").clicked()
        except Exception:
            dialog.response(Gtk.ResponseType.CANCEL)
            raise
        return False

    app.edit_actions(customize)
    assert core.actions()[3] == ["Tasks", "List tasks.\nKeep dates.", "Checklist"]
    print("GTK action icon editor and persistence passed")
    import json
    from types import SimpleNamespace
    def mouse(number, state=0):
        return SimpleNamespace(type=Gdk.EventType.BUTTON_PRESS, button=number, state=state)
    assert mouse_binding(mouse(8)) == "MB4"
    assert mouse_binding(mouse(9, Gdk.ModifierType.CONTROL_MASK)) == "Ctrl + MB5"
    assert all(mouse_binding(mouse(i)) is None for i in range(1, 8))
    saved_keys = bindings(True)
    saved_keys[:2] = ["MB4", "Ctrl + MB5"]
    core.CONFIG.with_name("bindings.json").write_text(json.dumps(saved_keys))
    assert bindings() == saved_keys
    print("GTK mouse shortcut validation and persistence passed")
    for name, question, _ in core.actions():
        with patch("core.ask", return_value="OK") as ask:
            i = [a[0] for a in core.actions()].index(name)
            if i == 3:
                app.review(image, preset=core.actions()[i])
                assert app.pending
            else:
                app.review(image)
                if i < 2:
                    assert not app.mouse_press(None, mouse(9))
                    assert app.mouse_press(None, mouse(8) if i == 0 else mouse(9, Gdk.ModifierType.CONTROL_MASK))
                else:
                    assert app.dispatch(bindings()[i])
            click(name)
            deadline = time.monotonic() + 5
            while app.pending and time.monotonic() < deadline:
                Gtk.main_iteration_do(False)
            assert not app.pending
            # Wait for actual allocations, not pending X11 configure requests.
            stable_since = None
            while time.monotonic() < deadline:
                Gtk.main_iteration_do(False)
                width = app.window.get_allocated_width()
                height = app.window.get_allocated_height()
                if width == 384 and height > width:
                    stable_since = stable_since or time.monotonic()
                    if time.monotonic() - stable_since >= .08:
                        break
                else:
                    stable_since = None
                time.sleep(.002)
            else:
                raise AssertionError((width, height))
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
    # Interrupt from a local mouse binding and a separately launched desktop command.
    from glance import forward_capture
    for slot in (1, -1, 2):
        app.review(image)
        stopped = threading.Event()
        def blocked(connection, key, question, png, history, update, cancel, **kwargs):
            update("partial")
            if cancel.wait(5):
                update("late")
                stopped.set()
            return "discard me"

        with patch("core.ask", side_effect=blocked), patch.object(app, "capture") as capture:
            click("Explain")
            assert app.pending and app.generation
            generation = app.generation
            if slot == 1:
                assert app.mouse_press(None, mouse(9, Gdk.ModifierType.CONTROL_MASK))
            else:
                result = []
                def forward():
                    for _ in range(30):
                        if forward_capture(slot):
                            result.append(True)
                            return
                        time.sleep(.02)
                sender = threading.Thread(target=forward, daemon=True)
                sender.start()
                deadline = time.monotonic()+4
                while sender.is_alive() and time.monotonic() < deadline:
                    Gtk.main_iteration_do(False)
                    time.sleep(.002)
                assert result == [True], "desktop shortcut did not reach the active reply"
            assert stopped.wait(2) and generation.is_set() and not app.pending
            assert app.preset == (None if slot == -1 else core.actions()[slot])
            capture.assert_called_once_with()
            assert not app.interrupt(3)
            deadline = time.monotonic()+.1
            while time.monotonic()<deadline:
                Gtk.main_iteration_do(False)
                time.sleep(.002)
            assert "Copy" not in [b.get_label() for b in buttons(app.window) if b.get_visible()]
    app.preset = None
    print("GTK mouse and desktop shortcuts interrupt generation and discard late replies")
    app.review(image)
    ready = threading.Event()
    changes = []
    view = next(w.get_child() for w in app.window.get_child().get_children()
                if isinstance(w, Gtk.ScrolledWindow))
    buf = view.get_buffer()
    buf.connect("changed", lambda current: changes.append(current.get_char_count()))
    def stream(connection, key, question, png, history, update, **kwargs):
        assert ready.wait(6)
        for i in range(600):
            update("stream ")
            if i % 30 == 0:
                time.sleep(.018)
        return "stream " * 600

    with patch("core.ask", side_effect=stream):
        click("Explain")
        area = app.window.get_display().get_monitor_at_window(app.window.get_window()).get_workarea()
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline and tuple(app.window.get_size()) != (384, 384):
            Gtk.main_iteration_do(False)
            time.sleep(.002)
        assert tuple(app.window.get_size()) == (384, 384), app.window.get_size()
        ready.set()
        while time.monotonic() < deadline and (app.pending or app.window.get_size()[1] != area.height-32):
            Gtk.main_iteration_do(False)
            time.sleep(.002)
        width, height = app.window.get_size()
        assert height == area.height-32, (width, height, area.height)
        assert 374 <= width <= 384 and height > width, (width, height)
        assert app.window.get_position()[0] == area.x + area.width-width-16
        assert buf.get_text(*buf.get_bounds(), True).endswith("stream " * 600)
        assert 1 < len(changes) < 100, changes
        print("GTK streaming sidebar placement and growth passed,", len(changes), "buffer changes")
    print("GTK one-click requests, duplicate protection and responses passed")

    app.review(image)
    buf = next(w.get_child().get_buffer() for w in app.window.get_child().get_children()
               if isinstance(w, Gtk.ScrolledWindow))
    release = threading.Event()

    table = "| Name | Value |\n| --- | ---: |\n| Sample | $x$ |\n\n"
    def stream_math(connection, key, question, png, history, update, **kwargs):
        update(table + r"**First** \(\frac{1}{2}\) then ")
        assert release.wait(8)
        update("more")
        return table + r"**First** \(\frac{1}{2}\) then more"

    with patch("core.ask", side_effect=stream_math):
        click("Explain")
        deadline = time.monotonic() + 6
        while time.monotonic() < deadline and not buf.get_slice(*buf.get_bounds(), True).endswith(" then "):
            Gtk.main_iteration_do(False)
            time.sleep(.002)
        assert app.pending and buf.get_slice(*buf.get_bounds(), True).endswith("First \ufffc then ")
        first = buf.get_slice(*buf.get_bounds(), True).rindex("First")
        assert buf.get_iter_at_offset(first).has_tag(buf.get_tag_table().lookup("bold"))
        snapshot = buf.get_slice(*buf.get_bounds(), True)
        assert "┼" in snapshot and "Sample" in snapshot and snapshot.count("\ufffc") == 2
        assert buf.get_iter_at_offset(snapshot.rindex("Name")).has_tag(buf.get_tag_table().lookup("grid-header"))
        release.set()
        while app.pending and time.monotonic() < deadline:
            Gtk.main_iteration_do(False)
            time.sleep(.002)
        assert buf.get_slice(*buf.get_bounds(), True).endswith("First \ufffc then more")
        assert buf.get_slice(*buf.get_bounds(), True) == snapshot + "more"
        print("GTK live Markdown table, bold and both equations visible before completion")

    with patch.object(archive, "get_key", return_value=Fernet.generate_key()):
        archive.configure(1, 7, False)
        saved = {"turns": [["First prompt", "unique reply"]]}
        archive.save(saved, app.connection, None)

        def resume(dialog, search, results, button):
            try:
                search.set_text("UNIQUE")
                assert results.get_active() == 0
                button.clicked()
            except Exception:
                dialog.response(Gtk.ResponseType.CANCEL)
                raise
            return False

        app.history_dialog(inspect=resume)
        prompt = next(w for box in app.window.get_child().get_children() if isinstance(box, Gtk.Box)
                      for w in box.get_children() if isinstance(w, Gtk.Entry))
        core.CONFIG.with_name("auto-close.txt").write_text("2")
        prompt.set_text("Follow up")
        with patch("core.ask", return_value="Second reply") as ask:
            click("Send")
            deadline = time.monotonic()+5
            while app.pending and time.monotonic() < deadline:
                Gtk.main_iteration_do(False)
            assert ask.call_args.args[3] is None
            assert ask.call_args.args[4][0][1] == "unique reply"
            assert len(archive.read(saved["path"])["turns"]) == 2
        archive.clear()
        assert not archive.entries()[0]
        print("GTK history search, resume, text-only follow-up and clear passed")
        prompt.set_text("draft")
        deadline = time.monotonic() + 2.3
        while time.monotonic() < deadline:
            Gtk.main_iteration_do(False)
            time.sleep(.01)
        assert app.window.get_visible()
        prompt.set_text("")
        # The real window's destroy handler exits the GTK main loop.
        watchdog = GLib.timeout_add(3500, Gtk.main_quit)
        Gtk.main()
        assert not app.window.get_visible()
        GLib.source_remove(watchdog)
        print("GTK auto-close protects drafts and dismisses idle overlay")
