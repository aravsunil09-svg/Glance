# Glance

Select part of your screen, review the crop, and ask a vision model about it. Choose Explain, Read text, Translate or Debug, or type your own question. Nothing is sent until you choose Send.

## Windows

1. Open Glance.exe on Windows 10 (modern builds) or 11 with .NET Framework 4.8. To build from source, run build.cmd first.
2. Choose a provider, check the model ID, and enter an API key for hosted services. Save to dismiss the connection window. Closing without saving leaves Glance in the tray.
3. Press **Ctrl + Shift + Space** or left-click the mint tray icon. Drag in any direction. Escape or right-click cancels selection.
4. Review the crop and destination, edit the question, and click **Send** or press Enter. Use Retake for another crop. Copy puts the answer on the clipboard. Done or Escape returns to the tray.
5. Right-click the tray icon to edit the connection or quit. Glance does not install itself at startup.

## Linux

Glance uses GTK 3 and Python 3.9+. It runs on demand and exits when dismissed. No background service or startup entry is required.

### Debian and Ubuntu

From the directory containing the package, run:

    sudo apt install ./glance-overlay_0.2.0_all.deb

Launch **Glance** from the application menu. To use the same shortcut as Windows, open your desktop keyboard settings, add a custom shortcut with command **glance**, and assign Ctrl + Shift + Space. If your desktop already uses the combination, choose another. Run **glance --settings** to edit the connection before capture. To uninstall, run **sudo apt remove glance-overlay**.

### Portable or source

Install Python 3, PyGObject, GTK 3 introspection bindings, Pycairo, the GI Cairo bridge and a desktop portal backend. For Debian/Ubuntu:

    sudo apt install python3 python3-gi python3-gi-cairo gir1.2-gtk-3.0 xdg-desktop-portal libsecret-tools

Extract the archive and run **/usr/bin/python3 glance/glance.py**. From a Git checkout run **/usr/bin/python3 linux/glance.py**. For the desktop shortcut use the absolute script path with /usr/bin/python3.

### Capture and settings

- On X11, Glance shows a frozen preview of the desktop. On Wayland, approve the desktop screenshot portal and select an area if offered. An appropriate portal backend for the desktop must be installed and running.
- Drag on the preview to crop further, or choose **Use entire preview**. Check the selection, destination and prompt before sending. Escape dismisses Glance. The portal may create its own screenshot file. Glance does not remove files supplied by the desktop.
- Provider, endpoint and model live in ~/.config/glance/connection.json (or under XDG_CONFIG_HOME). Keys stay in memory unless you select **Remember key in desktop keyring**. That option needs secret-tool and an unlocked Secret Service keyring. A saved key is retrieved for the same endpoint on startup. To remove one, use your keyring manager or run **secret-tool clear application glance endpoint 'FULL_ENDPOINT_URL'** with the actual URL. Unchecking Remember does not erase a previous key.
- A custom server can use a key or operate without authentication. Enter a URL without embedded credentials, query string or fragment.

## Providers

Use an image-capable model available to your account. Preset IDs are editable. Hosted API calls can incur charges. For Ollama, run the local server and enter the exact installed vision model name. Custom servers must implement OpenAI-style chat completions with image_url data URLs and text in choices[0].message.content. Supply the full endpoint including /chat/completions. HTTP is limited to loopback. Redirects are disabled.

## Privacy

Windows freezes the virtual desktop in memory on demand. Linux capture is described above. Only the crop and question go to the configured endpoint when you send. Glance saves no capture history. Each request is independent. Dismissing a pending request cannot recall data already transmitted. Check the provider's retention policy before sharing sensitive material.

Connection settings are encrypted for the current Windows user with DPAPI in %LOCALAPPDATA%\Glance\connection.dat. Quit Glance and remove this file to forget the connection.

## Development

On Windows run build.cmd test from a command prompt. For Linux run python3 -m unittest discover -s linux -v and python3 linux/package.py from the repo root. Run xvfb-run -a /usr/bin/python3 linux/smoke.py with GTK installed for a synthetic UI test. The tests use synthetic data and a temporary loopback server. No provider key or desktop capture is needed.

Manual checks before a release include mixed-DPI displays, hotkey conflicts, tray menu capture, cancellation, and a live request with a non-sensitive selection. Protected video and exclusive fullscreen apps may appear blank.
