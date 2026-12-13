# Glance

A Windows tray app for asking a vision model about a selected part of the desktop.

## First run

1. Open Glance.exe on Windows 10 (modern builds) or 11 with .NET Framework 4.8. To build from source, run build.cmd first.
2. Choose a provider, check the model ID, and enter an API key for hosted services. Save to dismiss the connection window. Closing without saving leaves Glance in the tray.
3. Press **Ctrl + Shift + Space** or left-click the mint tray icon. Drag in any direction. Escape or right-click cancels selection.
4. Review the crop and destination, edit the question, and click **Send** or press Enter. Use Retake for another crop. Copy puts the answer on the clipboard. Done or Escape returns to the tray.
5. Right-click the tray icon to edit the connection or quit. Glance does not install itself at startup.

## Providers

Use an image-capable model available to your account. Preset IDs are editable. Hosted API calls can incur charges. For Ollama, run the local server and enter the exact installed vision model name. Custom servers must implement OpenAI-style chat completions with image_url data URLs and text in choices[0].message.content. Supply the full endpoint including /chat/completions. HTTP is limited to loopback. Redirects are disabled.

## Privacy

The selector freezes the virtual desktop in memory on demand. Only the crop and question go to the configured endpoint when you send. Glance saves no capture history. Each request is independent. Dismissing a pending request cannot recall data already transmitted. Check the provider's retention policy before sharing sensitive material.

Connection settings are encrypted for the current Windows user with DPAPI in %LOCALAPPDATA%\Glance\connection.dat. Quit Glance and remove this file to forget the connection.

## Development

Run build.cmd test from a command prompt. The tests use synthetic data and a temporary loopback server. No provider key or desktop capture is needed.

Manual checks before a release include mixed-DPI displays, hotkey conflicts, tray menu capture, cancellation, and a live request with a non-sensitive selection. Protected video and exclusive fullscreen apps may appear blank.
