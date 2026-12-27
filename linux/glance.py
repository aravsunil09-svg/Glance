#!/usr/bin/python3
"""Glance Linux desktop client. Start from a desktop shortcut."""
import json
import base64
import re
import datetime
import archive
import os
import sys
import subprocess
import shutil
import threading
import uuid

import cairo
import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import Gtk, Gdk, GdkPixbuf, GLib, Gio
import core

PORTAL = "org.freedesktop.portal.Desktop"
REQUEST = "org.freedesktop.portal.Request"
import themes
import features
import equations
import updates
gi.require_version("Pango", "1.0")
from gi.repository import Pango


# A desktop shortcut starts a separate process. Forward just the slot number
# to the active reply so that its existing session and unsaved key can be reused.
REPLY_BUS = "io.github.glance.ActiveReply"
REPLY_PATH = "/io/github/glance/ActiveReply"
REPLY_METHOD = Gio.DBusNodeInfo.new_for_xml(
    f'<node><interface name="{REPLY_BUS}"><method name="Capture">'
    '<arg type="i" direction="in"/><arg type="b" direction="out"/>'
    '</method></interface></node>')


def forward_capture(slot):
    try:
        bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
        reply = bus.call_sync(REPLY_BUS, REPLY_PATH, REPLY_BUS, "Capture",
                              GLib.Variant("(i)", (slot,)), GLib.VariantType.new("(b)"),
                              Gio.DBusCallFlags.NO_AUTO_START, 2000, None)
        return reply.unpack()[0]
    except GLib.Error:
        return False


def binding(event):
    key = Gdk.keyval_to_lower(event.keyval)
    mods = event.state & (Gdk.ModifierType.CONTROL_MASK | Gdk.ModifierType.SHIFT_MASK | Gdk.ModifierType.MOD1_MASK)
    if Gdk.KEY_F1 <= key <= Gdk.KEY_F11 or (mods and (Gdk.KEY_a <= key <= Gdk.KEY_z or
                                                     Gdk.KEY_0 <= key <= Gdk.KEY_9 or key == Gdk.KEY_space)):
        return Gtk.accelerator_name(key, mods)


# GDK reserves 4–7 for scrolling. Back and Forward are buttons 8 and 9.
def mouse_binding(event):
    if event.button not in (8, 9) or event.type != Gdk.EventType.BUTTON_PRESS:
        return None
    masks = Gdk.ModifierType
    if event.state & (masks.SUPER_MASK | masks.MOD4_MASK):
        return None
    return "".join(label for mask, label in (
        (masks.CONTROL_MASK, "Ctrl + "), (masks.MOD1_MASK, "Alt + "),
        (masks.SHIFT_MASK, "Shift + ")) if event.state & mask) + f"MB{event.button-4}"


def mouse_name(key):
    return re.fullmatch(r"(?:Ctrl \+ )?(?:Alt \+ )?(?:Shift \+ )?MB[45]", key) is not None


def bindings(reset=False):
    if not reset:
        try:
            saved = json.loads(core.CONFIG.with_name("bindings.json").read_text())
            if (isinstance(saved, list) and len(saved) == len(set(saved)) == 6
                    and all(isinstance(k, str) and (mouse_name(k) or Gtk.accelerator_parse(k)[0]) for k in saved)):
                return saved
        except (OSError, ValueError, TypeError):
            pass
    return [Gtk.accelerator_name(*Gtk.accelerator_parse(k))
            for k in ("<Alt>1", "<Alt>2", "<Alt>3", "<Alt>4", "<Control>r", "<Control><Shift>c")]


CSS = themes.css(themes.preset("Twilight"))


def skyline(widget, cr, theme):
    if not theme["Skyline"]:
        return
    ink, surface, primary, accent = theme["Colors"][:4]
    import cairo
    import random
    width = widget.get_allocated_width()
    cr.translate((width - 300) / 2, 0)
    sky = cairo.LinearGradient(0, 0, 0, 58)
    for y, color in [(0, ink), (.48, themes.mix(ink, accent, .34)), (.78, primary), (1, surface)]:
        sky.add_color_stop_rgb(y, *themes.rgb(color))
    cr.rectangle(0, 0, 300, 58)
    cr.set_source(sky)
    cr.fill()
    rng = random.Random(32)
    cr.set_source_rgba(.7, .89, 1, .7)
    for _ in range(55):
        cr.rectangle(rng.randrange(300), rng.randrange(34), 1, 1)
    cr.fill()
    cr.set_source_rgb(1, .93, .8)
    cr.arc(150, 45, 8, 0, 6.29)
    cr.fill()
    cr.set_source_rgb(.56, .87, 1)
    cr.rectangle(130, 14, 40, 1)
    cr.rectangle(150, 7, 1, 15)
    cr.fill()
    for rgb, heights in [(themes.rgb(themes.mix(surface, primary, .2)), [31,18,32,28,42,47,39,24,34,18,35]),
                         (themes.rgb(ink), [24,31,28,43,47,54,49,37,40,29,22])]:
        cr.set_source_rgb(*rgb)
        cr.move_to(0, 58)
        for i, y in enumerate(heights):
            cr.line_to(i * 30, y)
        cr.line_to(300, 58)
        cr.fill()
    shade = cairo.LinearGradient(0, 0, 300, 0)
    for x, alpha in [(0,1),(.2,.88),(.44,0),(.6,0),(1,1)]:
        shade.add_color_stop_rgba(x,*themes.rgb(ink),alpha)
    cr.set_source(shade)
    cr.rectangle(0, 0, 300, 58)
    cr.fill()


def row():
    return Gtk.Box(spacing=7)


def add(box, widget, expand=False):
    box.pack_start(widget, expand, True, 0)
    return widget


def label(box, text, title=False):
    widget = add(box, Gtk.Label(label=text, xalign=0))
    widget.set_line_wrap(True)
    widget.set_max_width_chars(54)
    if title:
        widget.get_style_context().add_class("title")
    return widget


def button(box, text, callback, primary=False):
    widget = add(box, Gtk.Button(label=text))
    if primary:
        widget.get_style_context().add_class("primary")
    widget.connect("clicked", lambda *_: callback())
    return widget


def action_image(name, color):
    surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, 26, 26)
    cr = cairo.Context(surface)
    cr.translate(13, 13)
    cr.set_source_rgb(*themes.rgb(color))
    cr.set_line_width(1.8)
    cr.set_line_join(cairo.LINE_JOIN_ROUND)
    cr.set_line_cap(cairo.LINE_CAP_ROUND)
    for path in core.ICONS[name]:
        if len(path) == 3:
            cr.arc(*path, 0, 6.28318530718)
        else:
            cr.move_to(*path[:2])
            for index in range(2, len(path), 2):
                cr.line_to(*path[index:index+2])
        cr.stroke()
    return Gtk.Image.new_from_surface(surface)


def resize(image, max_width, max_height):
    w, h = image.get_width(), image.get_height()
    ratio = min(1, max_width / w, max_height / h)
    return image.scale_simple(max(1, round(w * ratio)), max(1, round(h * ratio)),
                              GdkPixbuf.InterpType.BILINEAR)


def opaque_image(image):
    if not image.get_has_alpha():
        return image
    w, h = image.get_width(), image.get_height()
    rgb = GdkPixbuf.Pixbuf.new(GdkPixbuf.Colorspace.RGB, False, 8, w, h)
    rgb.fill(0x070c21ff)
    image.composite(rgb, 0, 0, w, h, 0, 0, 1, 1, GdkPixbuf.InterpType.NEAREST, 255)
    return rgb


def draw_selection(cr, shown, start, end, theme):
    Gdk.cairo_set_source_pixbuf(cr, shown, 0, 0)
    cr.paint()
    if not start or not end:
        return
    x, right = sorted((start[0], end[0]))
    y, bottom = sorted((start[1], end[1]))
    if x == right or y == bottom:
        return
    # Only the exterior gets shaded. Keep the border outside the crop too.
    cr.save()
    cr.rectangle(0, 0, shown.get_width(), shown.get_height())
    cr.rectangle(right, y, x - right, bottom - y)
    cr.clip()
    cr.set_source_rgba(0, 0, 0, .42)
    cr.paint()
    cr.rectangle(x - 1, y - 1, right - x + 2, bottom - y + 2)
    cr.set_source_rgb(*themes.rgb(theme["Colors"][3]))
    cr.set_line_width(2)
    cr.stroke()
    cr.restore()


def expire_history():
    try:
        archive.prune()
    except OSError:
        pass
    return True


class Glance:
    def __init__(self, action=None):
        self.preset = core.actions()[action] if action is not None else None
        expire_history()
        GLib.timeout_add_seconds(3600, expire_history)
        self.window = Gtk.Window(title="Glance")
        self.window.set_keep_above(True)
        self.window.set_decorated(False)
        screen = self.window.get_screen()
        self.window.get_style_context().add_class("glass")
        if screen.is_composited() and screen.get_rgba_visual():
            self.window.set_visual(screen.get_rgba_visual())
        else:
            self.window.get_style_context().add_class("solid")
        self.window.set_position(Gtk.WindowPosition.CENTER)
        self.generation = None
        self.reply_bus = None
        self.window.connect("destroy", lambda *_: self.stop_generation())
        self.window.connect("destroy", lambda *_: core.closing.set())
        self.window.connect("destroy", lambda *_: Gtk.main_quit())
        self.window.connect("key-press-event", self.keyboard)
        self.window.add_events(Gdk.EventMask.BUTTON_PRESS_MASK)
        self.window.connect("button-press-event", self.mouse_press)
        self.themes = themes.load()
        self.style = Gtk.CssProvider()
        Gtk.StyleContext.add_provider_for_screen(screen, self.style, 600)
        self.apply_theme(self.themes["Slots"][self.themes["Active"]])
        self.connection = None
        self.key = ""
        self.pending = False
        self.subscription = None
        try:
            values = json.loads(core.CONFIG.read_text())
            core.validate(*values)
            self.connection = values
            self.key = "" if values[0] == core.PLAN else core.secret(values[1])
        except (OSError, ValueError, TypeError, AttributeError):
            pass
        if "--history" in sys.argv:
            GLib.idle_add(self.history_dialog, True)
        elif not self.connection:
            box = self.page("Welcome to Glance")
            label(box, "1    Connect your ChatGPT plan, a hosted API or a local model.")
            label(box, "2    Run glance or bind it to a desktop shortcut. Drag to select a region.")
            label(box, "3    Review the crop. Click an action to send it, then ask follow-ups.")
            button(box, "Set up Glance", lambda: self.settings(self.capture), True)
            self.window.show_all()
        elif "--settings" not in sys.argv:
            self.capture()
        else:
            self.settings(self.window.destroy)

    dispatch = None

    def action_shortcuts(self, rebind):
        dialog = Gtk.Dialog(title="Action shortcuts", transient_for=self.window, modal=True)
        panel = dialog.get_content_area()
        panel.set_spacing(10)
        panel.set_border_width(16)
        label(panel, "Bind a command in your desktop or mouse settings. For MB4 / MB5 inside Glance, choose In-window shortcuts.")
        command = ("glance" if os.path.abspath(__file__) == "/usr/lib/glance-overlay/glance.py"
                   else "/usr/bin/python3 " + GLib.shell_quote(os.path.abspath(__file__)))
        def copy(value):
            clipboard = Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD)
            clipboard.set_text(value, -1)
            clipboard.store()
            note.set_text("Copied. Paste into a custom desktop shortcut.")
        for i, (name, _, _) in enumerate(core.actions(), 1):
            line = add(panel, row())
            label(line, name)
            value = command + " --action " + str(i)
            entry = add(line, Gtk.Entry(text=value, editable=False), True)
            entry.set_tooltip_text(value)
            button(line, "Copy", lambda v=value: copy(v))
        note = label(panel, "Esc cancels selection without sending.")
        button(panel, "In-window shortcuts", self.shortcuts)
        dialog.add_button("Close", Gtk.ResponseType.CLOSE)
        dialog.add_button("Keyboard settings", Gtk.ResponseType.OK)
        dialog.show_all()
        open_settings = dialog.run() == Gtk.ResponseType.OK
        dialog.destroy()
        if open_settings:
            rebind()

    def shortcuts(self):
        dialog = Gtk.Dialog(title="Overlay shortcuts", transient_for=self.window, modal=True)
        panel = dialog.get_content_area()
        panel.set_spacing(10)
        panel.set_border_width(16)
        keys = bindings()
        buttons = []
        index = None

        def refresh():
            nonlocal index
            index = None
            valid = len(set(keys)) == 6
            for b, key in zip(buttons, keys):
                b.set_label(key if mouse_name(key) else Gtk.accelerator_get_label(*Gtk.accelerator_parse(key)))
            note.set_text("Choose a shortcut to change." if valid else "Each shortcut must be unique.")
            save.set_sensitive(valid)

        def record(i):
            nonlocal index
            refresh()
            index = i
            buttons[i].set_label("Press shortcut…")
            note.set_text("Press keys or click MB4 / MB5 over this window.")
            save.set_sensitive(False)

        def mouse(_, event):
            value = mouse_binding(event)
            if index is None or not value:
                return False
            keys[index] = value
            refresh()
            return True

        def press(_, event):
            if index is None:
                return False
            value = binding(event)
            if value:
                keys[index] = value
            elif event.keyval != Gdk.KEY_Escape:
                note.set_text("Use a modifier with a letter or digit, or F1–F11.")
                return True
            refresh()
            return True

        for i, name in enumerate([a[0] for a in core.actions()] + ["Retake", "Copy answer"]):
            line = add(panel, row())
            label(line, name)
            buttons.append(button(line, "", lambda j=i: record(j)))
        note = label(panel, "")
        def reset():
            keys[:] = bindings(True)
            refresh()
        button(panel, "Reset defaults", reset)
        dialog.add_button("Cancel", Gtk.ResponseType.CANCEL)
        save = dialog.add_button("Save", Gtk.ResponseType.OK)
        dialog.connect("key-press-event", press)
        dialog.add_events(Gdk.EventMask.BUTTON_PRESS_MASK)
        dialog.connect("button-press-event", mouse)
        refresh()
        dialog.show_all()
        while dialog.run() == Gtk.ResponseType.OK:
            try:
                core.CONFIG.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                core.CONFIG.with_name("bindings.json").write_text(json.dumps(keys))
                break
            except OSError:
                note.set_text("Could not save shortcuts.")
        dialog.destroy()

    def mouse_press(self, _, event):
        key = mouse_binding(event)
        return bool(key and self.dispatch and self.dispatch(key))

    def keyboard(self, _, event):
        if self.dispatch and self.dispatch(binding(event)):
            return True
        if event.keyval == Gdk.KEY_Escape:
            self.window.destroy()
            return True
        return False

    def page(self, title="Glance", width=480):
        self.dispatch = None
        self.window.hide()
        self.window.set_position(Gtk.WindowPosition.CENTER)
        old = self.window.get_child()
        if old:
            old.destroy()
        self.window.resize(width, 1)
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=12, margin=18)
        self.window.add(box)
        banner = add(box, Gtk.Overlay())
        sky = Gtk.DrawingArea()
        sky.set_size_request(320, 58)
        sky.connect("draw", lambda w, cr: skyline(w, cr, self.theme))
        banner.add(sky)
        header = row()
        header.set_valign(Gtk.Align.CENTER)
        banner.add_overlay(header)
        handle = add(header, Gtk.EventBox(visible_window=False), True)
        handle.connect("button-press-event", lambda _, e: self.window.begin_move_drag(
            e.button, int(e.x_root), int(e.y_root), e.time) if e.button == 1 else None)
        heading = Gtk.Box(spacing=9)
        handle.add(heading)
        add(heading, Gtk.Image.new_from_icon_name("view-fullscreen-symbolic", Gtk.IconSize.LARGE_TOOLBAR))
        label(heading, title, True)
        close = add(header, Gtk.Button())
        close.add(Gtk.Image.new_from_icon_name("window-close-symbolic", Gtk.IconSize.BUTTON))
        close.set_size_request(38, 38)
        close.get_style_context().add_class("dismiss")
        close.get_accessible().set_name("Close")
        close.connect("clicked", lambda *_: self.window.destroy())
        close.set_tooltip_text("Close (Esc)")
        return box

    def apply_theme(self, theme):
        self.theme = theme
        self.style.load_from_data(themes.css(theme))
        self.window.queue_draw()

    def edit_themes(self, inspect=None):
        import copy
        dialog = Gtk.Dialog(title="Themes", transient_for=self.window, modal=True)
        dialog.set_keep_above(True)
        dialog.set_resizable(False)
        dialog.get_style_context().add_class("glass")
        screen = dialog.get_screen()
        if screen.is_composited() and screen.get_rgba_visual():
            dialog.set_visual(screen.get_rgba_visual())
        else:
            dialog.get_style_context().add_class("solid")
        box = dialog.get_content_area()
        box.set_spacing(10)
        box.set_border_width(16)
        banner = add(box, Gtk.DrawingArea())
        banner.set_size_request(410, 58)
        banner.connect("draw", lambda w, cr: skyline(w, cr, self.theme))
        label(box, "Saved themes")
        slots = add(box, row())
        slots.set_homogeneous(True)
        label(box, "Start from a preset")
        presets = add(box, row())
        presets.set_homogeneous(False)
        grid = add(box, Gtk.Grid(column_spacing=10, row_spacing=9, column_homogeneous=True))
        options = add(box, row())
        label(options, "Opacity (%)")
        opacity = add(options, Gtk.Scale.new_with_range(Gtk.Orientation.HORIZONTAL, 70, 100, 2), True)
        opacity.set_digits(0)
        landscape = add(options, Gtk.CheckButton(label="Skyline"))
        note = label(box, "Switching slots discards unsaved changes.")
        bottom = add(box, row())
        def share(export):
            action = Gtk.FileChooserAction.SAVE if export else Gtk.FileChooserAction.OPEN
            picker = Gtk.FileChooserDialog(title="Glance theme", transient_for=dialog, action=action)
            picker.add_button("Cancel", Gtk.ResponseType.CANCEL)
            picker.add_button("Export" if export else "Import", Gtk.ResponseType.OK)
            if export:
                picker.set_current_name("Glance-theme.json")
                picker.set_do_overwrite_confirmation(True)
            try:
                if picker.run() == Gtk.ResponseType.OK:
                    if export:
                        with open(picker.get_filename(), "w", encoding="utf8") as f:
                            json.dump(themes.shared(draft), f)
                        note.set_text("Theme exported.")
                    else:
                        show(themes.read_shared(picker.get_filename()))
                        note.set_text("Preview imported. Save & apply to keep it.")
            except (ValueError, OSError, RecursionError):
                note.set_text("Could not export." if export else "Select a valid Glance theme file.")
            finally:
                picker.destroy()

        button(bottom, "Cancel", lambda: dialog.response(Gtk.ResponseType.CANCEL))
        button(bottom, "Import", lambda: share(False))
        button(bottom, "Export", lambda: share(True))
        button(bottom, "Save & apply", lambda: dialog.response(Gtk.ResponseType.OK), True)
        slot = self.themes["Active"]
        pickers = []
        draft = {}
        loading = False

        def update(*args):
            if loading:
                return
            draft["Colors"] = ["#" + "".join(f"{round(v*255):02X}" for v in
                               (c.red, c.green, c.blue)) for c in [picker.get_rgba() for picker in pickers]]
            draft["Opacity"] = round(opacity.get_value())
            draft["Skyline"] = landscape.get_active()
            self.apply_theme(draft)
            dialog.queue_draw()

        def show(theme):
            nonlocal loading, draft
            loading = True
            draft = copy.deepcopy(theme)
            for picker, color in zip(pickers, draft["Colors"]):
                rgba = Gdk.RGBA()
                rgba.parse(color)
                picker.set_rgba(rgba)
            opacity.set_value(draft["Opacity"])
            landscape.set_active(draft["Skyline"])
            for i, item in enumerate(slots.get_children()):
                ctx = item.get_style_context()
                if i == slot:
                    ctx.add_class("primary")
                else:
                    ctx.remove_class("primary")
            loading = False
            update()

        def select(index):
            nonlocal slot
            slot = index
            show(self.themes["Slots"][index])

        for i in range(3):
            button(slots, "Slot " + str(i+1), lambda n=i: select(n))
        for name in themes.PRESETS:
            button(presets, name, lambda n=name: show(themes.preset(n))).get_style_context().add_class("preset")
        for i, name in enumerate(themes.LABELS):
            cell = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=3)
            grid.attach(cell, i%3, i//3, 1, 1)
            label(cell, name)
            picker = add(cell, Gtk.ColorButton(title=name, use_alpha=False))
            picker.connect("color-set", update)
            pickers.append(picker)
        opacity.connect("value-changed", update)
        landscape.connect("toggled", update)
        select(slot)
        dialog.show_all()
        if inspect:
            GLib.idle_add(inspect, dialog)
        try:
            while dialog.run() == Gtk.ResponseType.OK:
                try:
                    self.themes = themes.save(self.themes, slot, draft)
                    break
                except (OSError, ValueError):
                    note.set_text("Could not write themes.json. Check folder access.")
        finally:
            dialog.destroy()
            self.apply_theme(self.themes["Slots"][self.themes["Active"]])

    def edit_actions(self, inspect=None):
        dialog = Gtk.Dialog(title="Quick actions", transient_for=self.window, modal=True)
        dialog.get_style_context().add_class("glass")
        box = dialog.get_content_area()
        box.set_margin_start(18)
        box.set_margin_end(18)
        box.set_margin_bottom(14)
        box.set_spacing(8)
        label(box, "Quick actions", True)
        draft = core.actions()
        current = 0
        tabs = add(box, row())
        tabs.set_homogeneous(True)
        label(box, "Button label")
        name = add(box, Gtk.Entry(max_length=10))
        note = label(box, "Prompt")
        scroll = add(box, Gtk.ScrolledWindow())
        scroll.set_size_request(420, 80)
        field = Gtk.TextView(wrap_mode=Gtk.WrapMode.WORD_CHAR, top_margin=6, left_margin=8)
        scroll.add(field)
        prompt = field.get_buffer()
        chosen = label(box, "Icon")
        grid = add(box, Gtk.Grid(column_spacing=6, row_spacing=6, column_homogeneous=True))
        colors = self.theme["Colors"]
        buttons = []
        icons = {}

        def paint(widget, icon, slot, selected):
            style = widget.get_style_context()
            if selected:
                style.add_class("primary")
            else:
                style.remove_class("primary")
            color = themes.text_on(colors[2]) if selected else themes.visible(colors[slot+2], colors[1])
            widget.set_image(action_image(icon, color))
            widget.set_always_show_image(True)

        def render():
            for i, (title, _, icon) in enumerate(draft):
                buttons[i].set_label(title or "…")
                paint(buttons[i], icon, i, i == current)
            chosen.set_text("Icon    /    " + draft[current][2])
            for icon, widget in icons.items():
                paint(widget, icon, current, icon == draft[current][2])

        def show(index):
            nonlocal current
            current = index
            name.set_text(draft[index][0])
            prompt.set_text(draft[index][1])
            note.set_text("Prompt")
            render()

        def choose(icon):
            draft[current][2] = icon
            render()

        def change_name(*_):
            draft[current][0] = name.get_text().strip()
            buttons[current].set_label(draft[current][0] or "…")

        def change_prompt(*_):
            draft[current][1] = prompt.get_text(*prompt.get_bounds(), True).strip()

        for i in range(4):
            tab = button(tabs, "", lambda index=i: show(index))
            tab.set_image_position(Gtk.PositionType.TOP)
            buttons.append(tab)
        for i, icon in enumerate(core.ICONS):
            item = Gtk.Button()
            item.set_tooltip_text(icon)
            item.get_accessible().set_name(icon)
            item.connect("clicked", lambda _, value=icon: choose(value))
            grid.attach(item, i % 6, i // 6, 1, 1)
            icons[icon] = item

        name.connect("changed", change_name)
        prompt.connect("changed", change_prompt)
        show(0)

        def reset():
            draft[:] = core.default_actions()
            show(0)

        def save():
            for i, (title, text, _) in enumerate(draft):
                if not title or not text:
                    show(i)
                    note.set_text("Fill in both fields.")
                    return
            try:
                core.actions(draft)
                dialog.response(Gtk.ResponseType.OK)
            except (ValueError, OSError) as exc:
                note.set_text(str(exc))

        footer = add(box, row())
        button(footer, "Reset all", reset)
        button(footer, "Cancel", lambda: dialog.response(Gtk.ResponseType.CANCEL))
        button(footer, "Save actions", save, True)
        dialog.show_all()
        if inspect:
            GLib.idle_add(inspect, dialog, buttons, name, prompt, icons)
        dialog.run()
        dialog.destroy()

    def settings(self, done):
        box = self.page("Connection")
        provider = add(box, Gtk.ComboBoxText())
        for name in core.PRESETS:
            provider.append_text(name)
        fields = add(box, Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=8))
        label(fields, "Chat completions URL")
        endpoint = add(fields, Gtk.Entry())
        label(fields, "Vision model ID")
        model = add(fields, Gtk.Entry())
        key_label = label(fields, "API key  /  optional for local models")
        key = add(fields, Gtk.Entry(visibility=False))
        remember = add(fields, Gtk.CheckButton(label="Remember key in desktop keyring"))
        plan = add(box, Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=8))
        label(plan, "Uses your ChatGPT plan’s Codex allowance. No API key is used.")

        def login():
            box.set_sensitive(False)
            note.set_text("Complete sign-in in your browser. Waiting up to 3 minutes.")

            def finish(message):
                note.set_text(message)
                box.set_sensitive(True)

            def worker():
                try:
                    message = core.plan_request()
                except (ValueError, OSError) as exc:
                    message = str(exc)
                GLib.idle_add(finish, message)
            threading.Thread(target=worker, daemon=False).start()

        button(plan, "Sign in with ChatGPT", login, True)
        add(plan, Gtk.LinkButton.new_with_label("https://developers.openai.com/codex/cli/", "Get Codex CLI"))
        note = label(box, "The shortcut starts a new session each time.")

        def check_model():
            if provider.get_active_text() != "Google Gemini":
                return
            values = model.get_text().strip(), key.get_text().strip()
            box.set_sensitive(False)
            note.set_text("Checking model…")

            def finish(result):
                if not core.closing.is_set():
                    box.set_sensitive(True)
                    note.set_text(result)

            def worker():
                try:
                    result = core.check_gemini(*values)
                except Exception:
                    result = "Could not reach the Gemini API. Check your network and try again."
                GLib.idle_add(finish, result)
            threading.Thread(target=worker, daemon=True).start()

        check = button(fields, "Check model", check_model)
        check.set_no_show_all(True)

        def change(*_):
            name = provider.get_active_text()
            check.set_visible(name == "Google Gemini")
            for section, visible in ((fields, name != core.PLAN), (plan, name == core.PLAN)):
                section.set_no_show_all(not visible)
                if visible:
                    section.show_all()
                else:
                    section.hide()
            note.set_text("Requires the Codex CLI." if name == core.PLAN else "Check the destination before sending.")
            url, model_id = core.PRESETS[name]
            saved = self.connection and self.connection[0] == name
            if saved:
                _, url, model_id = self.connection
            key_label.set_text({"Google Gemini": "Gemini API key · Google AI Studio",
                                "Anthropic Claude": "Claude API key · Anthropic Console"}.get(
                                    name, "API key  /  optional for local models"))
            endpoint.set_editable(name == "Custom")
            endpoint.set_text(url)
            model.set_text(model_id)
            key.set_text(self.key if saved else "")

        def save():
            values = [provider.get_active_text(), endpoint.get_text().strip(), model.get_text().strip()]
            token = key.get_text().strip()
            try:
                core.validate(*values)
                if values[0] in core.HOSTED and not token:
                    raise ValueError("Enter an API key for this provider.")
                if remember.get_active() and token:
                    core.secret(values[1], token)
                if startup.get_active() != core.startup():
                    core.startup(startup.get_active())
                core.save(*values)
                core.CONFIG.with_name('auto-close.txt').write_text(str(delay))
            except (ValueError, OSError) as exc:
                note.set_text(str(exc))
                return
            self.connection, self.key = values, token
            done()

        endpoint.connect("changed", lambda *_: key.set_text(""))
        provider.connect("changed", change)
        provider.set_active(list(core.PRESETS).index(self.connection[0]) if self.connection else 0)
        def rebind():
            desktop = os.environ.get("XDG_CURRENT_DESKTOP", "").lower()
            commands = [("gnome", ["gnome-control-center", "keyboard"]),
                        ("kde", ["kcmshell6", "kcm_keys"]),
                        ("kde", ["kcmshell5", "kcm_keys"]),
                        ("xfce", ["xfce4-keyboard-settings"]),
                        ("cinnamon", ["cinnamon-settings", "keyboard"]),
                        ("mate", ["mate-keybinding-properties"])]
            note.set_text("Set a desktop shortcut for the command glance. For portable use, enter /usr/bin/python3 " +
                          GLib.shell_quote(os.path.abspath(__file__)))
            for name, cmd in commands:
                if name in desktop and shutil.which(cmd[0]):
                    try:
                        subprocess.Popen(cmd)
                        self.window.iconify()
                        return
                    except OSError:
                        pass

        options = add(box, row())
        startup = add(options, Gtk.CheckButton(label="Launch at sign-in", active=core.startup()))
        button(options, "Quick actions", self.edit_actions)
        button(options, "History", self.history_dialog)
        tools = add(box, row())
        button(tools, "Action shortcuts", lambda: self.action_shortcuts(rebind))
        button(tools, "Updates", lambda: updates.settings(self.window))
        delay = core.close_delay()

        def delay_label():
            return "Auto-close  " + (f"{delay}s" if delay else "Off")

        def cycle_delay():
            nonlocal delay
            options = core.CLOSE_DELAYS
            delay = options[(options.index(delay)+1) % len(options)]
            close_delay.set_label(delay_label())

        def open_math_log():
            equations.log_event("log-opened")
            try:
                Gio.AppInfo.launch_default_for_uri(equations.log_path().resolve().as_uri(), None)
            except (GLib.Error, OSError):
                note.set_text(f"Math log location: {equations.log_path()}")

        button(tools, "Math log", open_math_log)
        close_delay = button(tools, delay_label(), cycle_delay)
        footer = add(box, row())
        button(footer, "Capture shortcut", rebind)
        button(footer, "Themes", self.edit_themes)
        button(footer, "Save" if done == self.window.destroy else "Save and continue", save, True)
        self.window.show_all()

    def listen_for_capture(self):
        def receive(bus, sender, path, interface, method, params, invocation):
            slot, = params.unpack()
            accepted = self.interrupt(slot)
            invocation.return_value(GLib.Variant("(b)", (accepted,)))

        try:
            bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
            registration = bus.register_object(REPLY_PATH, REPLY_METHOD.interfaces[0], receive, None, None)
            owner = Gio.bus_own_name_on_connection(bus, REPLY_BUS, Gio.BusNameOwnerFlags.NONE, None, None)
            self.reply_bus = bus, registration, owner
        except GLib.Error:
            pass  # Local shortcuts still work without a desktop session bus.

    def stop_generation(self):
        if self.generation is not None:
            self.generation.cancel()
            self.generation = None
        self.pending = False
        if self.reply_bus:
            bus, registration, owner = self.reply_bus
            self.reply_bus = None
            Gio.bus_unown_name(owner)
            bus.unregister_object(registration)

    def interrupt(self, slot):
        if self.generation is None or not -1 <= slot < 4:
            return False
        self.stop_generation()
        self.dispatch = None
        self.preset = core.actions()[slot] if slot >= 0 else None
        self.capture()
        return True

    def capture(self):
        self.window.hide()
        self.image = None
        GLib.timeout_add(250, self.begin_capture)

    def begin_capture(self):
        try:
            display = Gdk.Display.get_default()
            if "X11" in type(display).__name__ and not os.getenv("WAYLAND_DISPLAY"):
                root = Gdk.get_default_root_window()
                image = Gdk.pixbuf_get_from_window(root, 0, 0, root.get_width(), root.get_height())
                if image:
                    self.select(image)
                    return
            self.bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
            token = "glance" + uuid.uuid4().hex
            sender = self.bus.get_unique_name()[1:].replace(".", "_")
            self.path = "/org/freedesktop/portal/desktop/request/" + sender + "/" + token
            self.subscription = self.bus.signal_subscribe(
                PORTAL, REQUEST, "Response", None, None, Gio.DBusSignalFlags.NONE, self.response)
            options = {"handle_token": GLib.Variant("s", token), "interactive": GLib.Variant("b", True)}
            result = self.bus.call_sync(PORTAL, "/org/freedesktop/portal/desktop",
                "org.freedesktop.portal.Screenshot", "Screenshot",
                GLib.Variant("(sa{sv})", ("", options)), GLib.VariantType.new("(o)"),
                Gio.DBusCallFlags.NONE, 15000, None)
            self.path = result.unpack()[0]
        except (GLib.Error, RuntimeError):
            self.failed()

    def response(self, bus, sender, path, interface, signal, params, *args):
        if path != self.path:
            return
        bus.signal_unsubscribe(self.subscription)
        self.subscription = None
        status, result = params.unpack()
        if status == 1:
            self.window.destroy()
            return
        try:
            if status:
                raise ValueError
            filename = Gio.File.new_for_uri(result["uri"]).get_path()
            if not filename:
                raise ValueError
            self.select(GdkPixbuf.Pixbuf.new_from_file(filename))
        except (GLib.Error, KeyError, ValueError):
            self.failed()

    def failed(self):
        if self.subscription:
            self.bus.signal_unsubscribe(self.subscription)
            self.subscription = None
        box = self.page("Capture unavailable")
        label(box, "Check screenshot permission and your desktop’s xdg-desktop-portal backend.")
        button(box, "Retry", self.capture, True)
        self.window.show_all()

    def select(self, image):
        screen = Gdk.Display.get_default()
        monitor = screen.get_primary_monitor() or screen.get_monitor(0)
        area = monitor.get_workarea()
        shown = opaque_image(resize(image, min(1500, area.width - 100), max(120, area.height - 220)))
        w, h = shown.get_width(), shown.get_height()
        title = self.preset[0] + "  ·  Drag to send  ·  Esc to cancel" if self.preset else "Drag to select  ·  Esc to cancel"
        box = self.page(title, max(w + 36, 380))
        canvas = add(box, Gtk.DrawingArea())
        canvas.set_size_request(w, h)
        canvas.set_halign(Gtk.Align.CENTER)
        canvas.set_valign(Gtk.Align.CENTER)
        canvas.add_events(Gdk.EventMask.BUTTON_PRESS_MASK | Gdk.EventMask.BUTTON_RELEASE_MASK |
                          Gdk.EventMask.POINTER_MOTION_MASK)
        start = end = None

        def draw(_, cr):
            draw_selection(cr, shown, start, end, self.theme)

        def press(_, event):
            nonlocal start, end
            if event.button == 1:
                start = end = (event.x, event.y)

        def move(_, event):
            nonlocal end
            if start:
                end = (event.x, event.y)
                canvas.queue_draw()

        def release(_, event):
            nonlocal start, end
            if start and event.button == 1:
                bounds = core.crop_bounds(start, (event.x, event.y),
                                          image.get_width(), image.get_height(), w, h)
                start = end = None
                if bounds:
                    self.review(image.new_subpixbuf(*bounds).copy(), preset=self.preset)
                else:
                    canvas.queue_draw()

        canvas.connect("draw", draw)
        canvas.connect("button-press-event", press)
        canvas.connect("motion-notify-event", move)
        canvas.connect("button-release-event", release)
        actions = add(box, row())
        retake = button(actions, "Retake", self.capture)
        if not self.preset:
            button(actions, "Use entire preview", lambda: self.review(image), True)
        self.window.show_all()
        canvas.get_window().set_cursor(Gdk.Cursor.new_from_name(screen, "crosshair"))

    def history_dialog(self, standalone=False, inspect=None):
        dialog = Gtk.Dialog(title="Chat history", transient_for=self.window, modal=True)
        dialog.get_style_context().add_class("glass")
        dialog.set_keep_above(True)
        box = dialog.get_content_area()
        box.set_spacing(8)
        box.set_margin_start(16)
        box.set_margin_end(16)
        box.set_margin_bottom(14)
        label(box, "Chat history", True)
        prefs = archive.options()
        toolbar = add(box, row())
        mode = add(toolbar, Gtk.ComboBoxText())
        for item in ("History off", "Save text", "Save text + crop"):
            mode.append_text(item)
        mode.set_active(prefs["mode"])
        days = add(toolbar, Gtk.ComboBoxText())
        for value in (7, 30, 90):
            days.append_text(f"{value} days")
        days.set_active((7, 30, 90).index(prefs["days"]))
        private = add(toolbar, Gtk.CheckButton(label="Incognito", active=prefs["incognito"]))
        note = label(box, "Encrypted locally. Expiry runs from the last saved reply.")
        search = add(box, Gtk.SearchEntry(placeholder_text="Search questions and replies"))
        results = add(box, Gtk.ComboBoxText())
        preview = add(box, Gtk.Image())
        scroll = add(box, Gtk.ScrolledWindow(), True)
        scroll.set_size_request(450, 190)
        body = Gtk.TextView(editable=False, wrap_mode=Gtk.WrapMode.WORD_CHAR)
        scroll.add(body)
        records, matches = [], []
        selected = None

        def confirm(message):
            popup = Gtk.MessageDialog(transient_for=dialog, modal=True, text=message,
                                      buttons=Gtk.ButtonsType.YES_NO)
            accepted = popup.run() == Gtk.ResponseType.YES
            popup.destroy()
            return accepted

        def apply():
            period = (7, 30, 90)[days.get_active()]
            if period < archive.options()["days"] and not confirm(f"Delete chats older than {period} days now?"):
                return
            try:
                archive.configure(mode.get_active(), period, private.get_active())
                note.set_text("Settings saved. Incognito pauses saving." if private.get_active() else "Settings saved.")
                load()
            except (OSError, ValueError) as exc:
                note.set_text(str(exc))

        def change(*_):
            index = results.get_active()
            item = matches[index] if index >= 0 else None
            body.get_buffer().set_text(archive.transcript(item) if item else
                                       ("No matching chats" if records else "No saved chats"))
            remove.set_sensitive(bool(item))
            resume.set_sensitive(bool(item))
            preview.clear()
            if item and item["image"]:
                try:
                    preview.set_from_pixbuf(resize(self.saved_crop(archive.read(item["path"])), 410, 95))
                except (ValueError, GLib.Error):
                    note.set_text("Crop unavailable.")

        def filter_chats(*_):
            results.remove_all()
            term = search.get_text().strip().casefold()
            matches[:] = [item for item in records if term in archive.transcript(item).casefold()]
            for item in matches:
                date = datetime.datetime.fromtimestamp(item["updated"]).strftime("%b %d  %H:%M")
                title = " ".join(item["turns"][0][0].split())[:22]
                results.append_text(f'{date}   {item["connection"][0]}   {title}')
            results.set_active(0 if matches else -1)
            if not matches:
                change()

        def load():
            try:
                items, missed = archive.entries()
                records[:] = items
                if missed:
                    note.set_text(f"{missed} chats could not be decrypted.")
                filter_chats()
            except (ValueError, OSError) as exc:
                note.set_text(str(exc))

        def delete(all_chats=False):
            if not confirm("Delete all saved chats and crops?" if all_chats else "Delete this chat?"):
                return
            try:
                if all_chats:
                    archive.clear()
                else:
                    matches[results.get_active()]["path"].unlink(missing_ok=True)
                load()
            except OSError:
                note.set_text("Could not delete saved history.")

        def reopen():
            nonlocal selected
            saved = archive.options()
            if (saved["mode"] != mode.get_active() or saved["incognito"] != private.get_active()
                    or saved["days"] != (7, 30, 90)[days.get_active()]):
                note.set_text("Apply your history settings before continuing.")
                return
            item = matches[results.get_active()]
            if not self.connection or self.connection[:2] != item["connection"][:2]:
                note.set_text("Save the original provider and endpoint in Connection before continuing.")
                return
            try:
                archive.prune()
                record = archive.read(item["path"])
                selected = (self.saved_crop(record), record)
                dialog.response(Gtk.ResponseType.OK)
            except (ValueError, OSError, GLib.Error):
                note.set_text("Chat expired or unavailable.")

        button(toolbar, "Apply", apply, True)
        footer = add(box, row())
        remove = button(footer, "Delete", delete)
        button(footer, "Clear all", lambda: delete(True))
        button(footer, "Close", lambda: dialog.response(Gtk.ResponseType.CANCEL))
        resume = button(footer, "Continue", reopen, True)
        remove.set_sensitive(False)
        resume.set_sensitive(False)
        results.connect("changed", change)
        search.connect("changed", filter_chats)
        load()
        dialog.show_all()
        if inspect:
            GLib.idle_add(inspect, dialog, search, results, resume)
        dialog.run()
        dialog.destroy()
        if selected:
            self.review(*selected)
        elif standalone:
            self.window.destroy()
        return False

    @staticmethod
    def saved_crop(record):
        if not record["image"]:
            return None
        loader = GdkPixbuf.PixbufLoader.new_with_type("png")
        loader.write(base64.b64decode(record["image"]))
        loader.close()
        return loader.get_pixbuf()

    def review(self, image, reopened=None, preset=None):
        box = self.page()
        self.image = image
        label(box, core.validate(*self.connection) + "   /   " + self.connection[2])
        record = reopened or {"turns": []}
        history = record["turns"][-6:]
        prefs = archive.options()
        preview = add(box, Gtk.Image.new_from_pixbuf(opaque_image(resize(image, 440, 190))) if image else Gtk.Image())
        hint = label(box, "Quick actions  ·  Sends immediately" if self.theme.get("Liquid") else "QUICK ACTIONS  /  Sends immediately")
        hint.get_style_context().add_class("hint")
        choices = add(box, row())
        choices.set_homogeneous(True)
        scroll = add(box, Gtk.ScrolledWindow(), True)
        # Don't let the text view's changing preferred width resize the window.
        scroll.set_policy(Gtk.PolicyType.EXTERNAL, Gtk.PolicyType.AUTOMATIC)
        scroll.set_size_request(300, 76)
        view = Gtk.TextView(editable=False, wrap_mode=Gtk.WrapMode.WORD_CHAR,
                            left_margin=8, right_margin=8, top_margin=8, bottom_margin=8, pixels_below_lines=3)
        scroll.add(view)
        buf = view.get_buffer()

        question_style = buf.create_tag("question", foreground=themes.visible(
            self.theme["Colors"][3], self.theme["Colors"][1]), weight=600)
        accent = themes.visible(self.theme["Colors"][3], self.theme["Colors"][1])
        tags = {"code": buf.create_tag("code", family="Monospace"),
                "heading": buf.create_tag("heading", scale=1.22, weight=700, foreground=accent),
                "quote": buf.create_tag("quote", foreground=accent),
                "bold": buf.create_tag("bold", weight=700),
                "italic": buf.create_tag("italic", style=Pango.Style.ITALIC),
                "strike": buf.create_tag("strike", strikethrough=True)}

        grid_font = Pango.FontDescription.from_string("Monospace 14px")
        measure = view.create_pango_layout("0")
        measure.set_font_description(grid_font)
        unit = max(1, measure.get_pixel_size()[0])
        for name in ("grid", "grid-plain", "grid-header", "grid-bold", "grid-italic", "grid-strike", "grid-code"):
            tags[name] = buf.create_tag(name, font_desc=grid_font,
                                        weight=700 if name in ("grid-header", "grid-bold") else 400,
                                        style=Pango.Style.ITALIC if name == "grid-italic" else Pango.Style.NORMAL,
                                        strikethrough=name == "grid-strike",
                                        foreground=accent if name in ("grid", "grid-header", "grid-code")
                                        else themes.text_on(self.theme["Colors"][1]))

        def columns():
            return max(10, (dock[0] - 100) // unit)

        def insert(segment, style):
            cell = style.startswith("cell:")
            if cell or style in ("display", "math"):
                try:
                    ink = themes.text_on(self.theme["Colors"][1])
                    width = int(style.split(":")[1])*unit if cell else dock[0]-64
                    formula = equations.render(segment, segment.startswith(("$$", r"\[")), ink, width)
                    if cell:
                        alignment = style.split(":")[2]
                        gap = width - formula.get_width()
                        x = gap if alignment == "right" else gap // 2 if alignment == "center" else 0
                        padded = GdkPixbuf.Pixbuf.new(GdkPixbuf.Colorspace.RGB, True, 8, width, formula.get_height())
                        padded.fill(0)
                        formula.copy_area(0, 0, formula.get_width(), formula.get_height(), padded, x, 0)
                        formula = padded
                    buf.insert_pixbuf(buf.get_end_iter(), formula)
                    return buf.get_char_count()
                except Exception as exc:
                    equations.log_event(f"source-text type={type(exc).__name__}")
                    # Keep unsupported or incomplete TeX readable and copyable.
                    style = "code"
            if style in tags:
                buf.insert_with_tags(buf.get_end_iter(), segment, tags[style])
            else:
                buf.insert(buf.get_end_iter(), segment)
            return buf.get_char_count()

        def truncate(offset):
            buf.delete(buf.get_iter_at_offset(offset), buf.get_end_iter())

        def render(value):
            for segment, style in features.markdown(value, columns=columns()):
                insert(segment, style)
            GLib.timeout_add(25, grow)

        view.get_style_context().add_class("reply")
        dock = None
        growing = False

        def open_panel():
            nonlocal dock
            if dock:
                return
            screen = self.window.get_display()
            monitor = screen.get_monitor_at_window(self.window.get_window())
            area = monitor.get_workarea()
            width = min(area.width - 32, 384)
            top = area.y + 16
            left = area.x + area.width - width - 16
            height = min(area.height - 32, width)
            dock = [width, height, area.height - 32, height]
            self.window.set_position(Gtk.WindowPosition.NONE)
            self.window.resize(width, height)
            self.window.move(left, top)

        def grow():
            nonlocal growing
            if not dock or core.closing.is_set() or box != self.window.get_child():
                growing = False
                return False
            width, height, limit, opening = dock
            end = buf.get_end_iter()
            rect = view.get_iter_location(end)
            chrome = self.window.get_allocated_height() - scroll.get_allocated_height()
            content = rect.y + rect.height
            desired = min(limit, max(chrome + content + 32, opening + content // 3))
            if desired > height:
                dock[1] = desired
                self.window.resize(width, dock[1])
            if dock[1] >= limit:
                view.scroll_to_iter(end, 0, False, 0, 0)
            growing = dock[1] < desired
            return growing

        def append(chunk, question=False, live=None):
            nonlocal growing
            if core.closing.is_set() or not dock:
                return
            if question:
                buf.insert_with_tags(buf.get_end_iter(), chunk, question_style)
                view.scroll_to_iter(buf.get_end_iter(), 0, False, 0, 0)
                return
            else:
                if self.pending and status.get_text() != "Writing…":
                    status.set_text("Writing…")
                live.update(chunk, truncate, insert)
            if not growing:
                growing = True
                GLib.timeout_add(25, grow)

        compose = add(box, row())
        prompt = add(compose, Gtk.Entry(placeholder_text="Ask a custom question"), True)
        for index, (name, text, icon) in enumerate(core.actions()):
            quick = button(choices, name, lambda value=text: send(value))
            quick.get_style_context().add_class("quick")
            quick.set_image(action_image(icon, themes.visible(self.theme["Colors"][index+2], self.theme["Colors"][1])))
            quick.set_always_show_image(True)
            quick.set_image_position(Gtk.PositionType.TOP)
        private = add(box, Gtk.CheckButton(label="Incognito · skip local history", active=prefs["incognito"]))
        private.set_sensitive(not prefs["incognito"])
        status = label(box, "Esc to dismiss")
        actions = add(box, row())
        retake = button(actions, "Retake", self.capture)
        connection = button(actions, "Connection", lambda: self.settings(lambda: self.review(image)))

        def copy():
            clipboard = Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD)
            clipboard.set_text(history[-1][1], -1)
            clipboard.store()
            copy_button.set_label("Copied")

        copy_button = button(actions, "Copy", copy)
        done = button(actions, "Done", self.window.destroy, True)

        close_source = None
        deadline = 0

        def cancel_close(*_):
            nonlocal close_source
            if close_source is not None:
                GLib.source_remove(close_source)
                close_source = None

        def arm_close():
            nonlocal close_source, deadline
            cancel_close()
            delay = core.close_delay()
            if not delay:
                return
            deadline = GLib.get_monotonic_time() + delay * 1000000

            def check():
                nonlocal close_source, deadline
                if self.pending or not self.window.get_visible() or self.window.get_child() != box:
                    close_source = None
                    return False
                now = GLib.get_monotonic_time()
                pointer = self.window.get_display().get_default_seat().get_pointer()
                hovered = False
                if pointer:
                    _, x, y, _ = self.window.get_window().get_device_position(pointer)
                    w, h = self.window.get_size()
                    hovered = 0 <= x < w and 0 <= y < h
                if hovered or prompt.get_text() or buf.get_has_selection():
                    deadline = now + delay * 1000000
                if now < deadline:
                    return True
                close_source = None
                self.window.destroy()
                return False

            close_source = GLib.timeout_add(100, check)

        box.connect("destroy", cancel_close)
        retake.connect("clicked", cancel_close)

        def send(value=None):
            question = value or prompt.get_text().strip()
            if self.pending or not question:
                return
            cancel_close()
            if not self.key and self.connection[0] in core.HOSTED:
                if not reopened:
                    status.set_text("Enter your API key in Connection.")
                    return
                login = Gtk.Dialog(title="API key", transient_for=self.window, modal=True)
                panel = login.get_content_area()
                label(panel, "Enter your " + self.connection[0] + " API key for this session.")
                entry = add(panel, Gtk.Entry(visibility=False))
                login.add_button("Cancel", Gtk.ResponseType.CANCEL)
                login.add_button("Continue", Gtk.ResponseType.OK)
                login.show_all()
                if login.run() == Gtk.ResponseType.OK:
                    self.key = entry.get_text().strip()
                login.destroy()
                if not self.key:
                    return
            self.pending = True
            for widget in (actions, choices, compose):
                widget.set_sensitive(False)
            status.set_text("Thinking…")
            ok, png = image.save_to_bufferv("png", [], []) if image else (True, None)
            if not ok:
                self.pending = False
                for widget in (actions, choices, compose):
                    widget.set_sensitive(True)
                status.set_text("Cannot encode this image.")
                return
            for widget in (preview, hint, choices, connection, private):
                widget.hide()
            scroll.show()
            open_panel()
            before = buf.get_char_count()
            append(("\n\n" if history else "") + question + "\n\n", True)
            response_start = buf.get_char_count()
            batches = []
            lock = threading.Lock()
            streamed = False
            generation = self.generation = core.Generation()
            self.listen_for_capture()
            live = features.LiveMarkdown(response_start, columns())

            def delta(chunk):
                if generation.is_set():
                    return
                with lock:
                    batches.append(chunk)

            def flush():
                nonlocal streamed
                if generation.is_set() or core.closing.is_set():
                    return False
                with lock:
                    batch = "".join(batches)
                    batches.clear()
                if batch:
                    streamed = True
                    append(batch, live=live)
                return True

            # Drain on the GTK thread, independent of provider chunk frequency.
            ticker = GLib.timeout_add(45, flush)

            def finish(answer, failure):
                nonlocal dock
                if generation.is_set() or self.generation is not generation or core.closing.is_set():
                    return
                GLib.source_remove(ticker)
                if not failure:
                    flush()
                self.stop_generation()
                for widget in (actions, choices, compose):
                    widget.set_sensitive(True)
                if failure:
                    buf.delete(buf.get_iter_at_offset(before), buf.get_end_iter())
                    if not history:
                        dock = None
                        scroll.hide()
                        self.window.set_position(Gtk.WindowPosition.CENTER)
                        self.window.resize(480, 1)
                        for widget in (preview, hint, choices, connection):
                            widget.show()
                        private.set_visible(bool(prefs["mode"]))
                    status.set_text(failure)
                    return
                live.update(answer, truncate, insert, final=True)
                GLib.timeout_add(25, grow)
                history.append((question, answer))
                del history[:-6]
                prompt.set_text("")
                prompt.set_placeholder_text("Ask a follow-up")
                prompt.grab_focus()
                record["turns"].append([question, answer])
                status.set_text("Incognito" if private.get_active() else "Complete")
                if prefs["mode"] and not private.get_active():
                    try:
                        archive.save(record, self.connection, png)
                    except (ValueError, OSError):
                        status.set_text("Not saved · check keyring")
                    else:
                        arm_close()
                else:
                    arm_close()
                copy_button.set_label("Copy")
                copy_button.show()
                done.show()

            def worker():
                try:
                    def on_retry(attempt):
                        def display():
                            if not generation.is_set() and self.pending and not streamed:
                                status.set_text(f"Retry {attempt}/2")
                            return False
                        GLib.idle_add(display)
                    args = (self.connection, self.key, question, png, tuple(history), delta)
                    answer = core.ask(*args, retry=on_retry, cancel=generation)
                    GLib.idle_add(finish, answer, None)
                except ValueError as exc:
                    GLib.idle_add(finish, None, str(exc))
                except Exception:
                    GLib.idle_add(finish, None, "Request failed. Check your connection.")
            threading.Thread(target=worker, daemon=self.connection[0] != core.PLAN).start()

        keys = bindings()
        def dispatch(key):
            if key not in keys:
                return False
            index = keys.index(key)
            if self.pending:
                return index < 4 and self.interrupt(index)
            if index < 4 and not choices.get_visible():
                return False
            target = (choices.get_children() + [retake, copy_button])[index]
            if target.get_visible() and target.is_sensitive():
                target.clicked()
                return True
            return False
        self.dispatch = dispatch
        button(compose, "Send", send, True)
        prompt.connect("activate", lambda *_: send())
        self.window.show_all()
        for widget in (scroll, copy_button, done):
            widget.hide()
        private.set_visible(bool(prefs["mode"]))
        if reopened:
            for widget in (preview, hint, choices, connection, private):
                widget.hide()
            scroll.show()
            open_panel()
            for i, (question, answer) in enumerate(record["turns"]):
                append(("\n\n" if i else "") + question + "\n\n", True)
                render(answer)
            status.set_text("With crop" if image else "Text only")
            copy_button.show()
            done.show()
            prompt.set_placeholder_text("Ask a follow-up")
        if preset and image and not reopened:
            send(preset[1])
        else:
            prompt.grab_focus()


def tray():
    expire_history()
    GLib.timeout_add_seconds(3600, expire_history)
    icon = Gtk.StatusIcon.new_from_file(os.path.join(os.path.dirname(__file__), "glance.svg"))
    icon.set_tooltip_text("Glance")
    menu = Gtk.Menu()

    def launch(*args):
        subprocess.Popen([sys.executable, "-E", "-s", os.path.abspath(__file__), *args])

    for title, callback in (("Capture", launch), ("Settings", lambda: launch("--settings")),
                            ("History", lambda: launch("--history")), ("Quit Glance", Gtk.main_quit)):
        item = Gtk.MenuItem(label=title)
        item.connect("activate", lambda _, fn=callback: fn())
        menu.append(item)
    menu.show_all()
    icon.connect("activate", lambda *_: launch("--settings"))
    icon.connect("popup-menu", lambda _, key, timestamp:
                 menu.popup(None, None, Gtk.StatusIcon.position_menu, icon, key, timestamp))
    icon.set_visible(True)
    return icon


if __name__ == "__main__":
    GLib.set_prgname("glance")
    import argparse
    parser = argparse.ArgumentParser()
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--action", type=int, choices=range(1, 5), help="Select a crop and send it to quick action 1–4")
    for option in ("--settings", "--history", "--startup"):
        mode.add_argument(option, action="store_true")
    args = parser.parse_args()
    slot = -1 if args.action is None else args.action - 1
    if not (args.startup or args.history or args.settings) and forward_capture(slot):
        sys.exit(0)
    app = tray() if args.startup else Glance(None if slot < 0 else slot)
    updates.daily()
    GLib.timeout_add_seconds(3600, updates.daily)
    Gtk.main()
