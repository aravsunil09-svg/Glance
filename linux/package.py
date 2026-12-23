"""Build Linux packages with the Python standard library from any OS."""
from io import BytesIO
from pathlib import Path
import gzip
import sys
import tarfile

HERE = Path(__file__).resolve().parent
OUT = Path(sys.argv[1] if len(sys.argv) > 1 else ".")
OUT.mkdir(parents=True, exist_ok=True)
VERSION = "1.4.1"


def read(name):
    return (HERE / name).read_bytes().replace(b"\r\n", b"\n")


def archive(files):
    buf = BytesIO()
    with tarfile.open(fileobj=buf, mode="w", format=tarfile.GNU_FORMAT) as tar:
        directories = set()
        for name, data in files.items():
            parts = name.split("/")
            for depth in range(1, len(parts)):
                folder = "/".join(parts[:depth])
                if folder in directories or folder == ".":
                    continue
                directories.add(folder)
                entry = tarfile.TarInfo(folder + "/")
                entry.type = tarfile.DIRTYPE
                entry.mode = 0o755
                tar.addfile(entry)
            info = tarfile.TarInfo(name)
            info.mode = 0o755 if name.endswith(("glance", "glance.py")) else 0o644
            info.size = len(data)
            tar.addfile(info, BytesIO(data))
    return gzip.compress(buf.getvalue(), mtime=0)


def member(name, data):
    header = f"{name + '/':<16}{0:<12}{0:<6}{0:<6}{'100644':<8}{len(data):<10}`\n"
    assert len(header) == 60
    return header.encode() + data + b"\n" * (len(data) % 2)


control = f"""Package: glance-overlay
Version: {VERSION.replace('-beta.', '~beta')}
Architecture: all
Maintainer: Glance developers <glance@users.noreply.github.com>
Section: utils
Priority: optional
Depends: nodejs (>= 16), python3 (>= 3.9), python3-gi, python3-matplotlib, python3-gi-cairo, gir1.2-gtk-3.0, librsvg2-common, xdg-desktop-portal
Recommends: libsecret-tools, python3-cryptography
Description: Ask a vision model about a selected screen region
 GTK desktop screenshot assistant for X11 and Wayland.
"""
files = {
    "./usr/bin/glance": b'#!/bin/sh\nexec /usr/bin/python3 -E -s /usr/lib/glance-overlay/glance.py "$@"\n',
    "./usr/lib/glance-overlay/equations.py": read("equations.py"),
    "./usr/lib/glance-overlay/features.py": read("features.py"),
    "./usr/lib/glance-overlay/updates.py": read("updates.py"),
    "./usr/lib/glance-overlay/archive.py": read("archive.py"),
    "./usr/lib/glance-overlay/glance.py": read("glance.py"),
    "./usr/lib/glance-overlay/glance.svg": read("glance.svg"),
    "./usr/lib/glance-overlay/icons.json": read("icons.json"),
    "./usr/lib/glance-overlay/themes.py": read("themes.py"),
    "./usr/lib/glance-overlay/core.py": read("core.py"),
    "./usr/share/applications/glance.desktop": read("glance.desktop"),
    "./usr/share/icons/hicolor/scalable/apps/glance.svg": read("glance.svg"),
    "./usr/share/doc/glance-overlay/README.md": read("../README.md"),
}
engine = HERE.parent / "obj/math"
if not (engine / "engine.js").is_file():
    raise SystemExit("Build math first with npm ci --ignore-scripts and node build-math.js")
for name in ("engine.js", "NOTICE.txt"):
    files["./usr/lib/glance-overlay/" + name] = (engine / name).read_bytes()
deb = b"!<arch>\n" + member("debian-binary", b"2.0\n")
deb += member("control.tar.gz", archive({"./control": control.encode()}))
deb += member("data.tar.gz", archive(files))
(OUT / f"glance-overlay_{VERSION}_all.deb").write_bytes(deb)
portable = {"glance/" + k: read(k) for k in ("glance.py", "equations.py", "features.py", "updates.py", "archive.py", "core.py", "themes.py", "icons.json", "glance.svg", "test_core.py")}
for name in ("engine.js", "NOTICE.txt"):
    portable["glance/" + name] = (engine / name).read_bytes()
portable["glance/README.md"] = read("../README.md")
(OUT / f"Glance-{VERSION}-linux.tar.gz").write_bytes(archive(portable))
