# Glance

Select part of your screen, review the crop, and ask a vision model about it. **Explain, Read text, Translate and Debug send the crop immediately when clicked.** Selecting an area alone sends nothing. For a custom question, type it and press Enter or Send.

The default Twilight overlay is slightly translucent on Windows and on Linux with a compositor. The selection and screenshot preview stay fully opaque at every theme opacity. Drag the title to move it. Press Esc to close it.

## Glance 1.4.5

[Download for Windows and Linux](https://github.com/aravsunil09-svg/Glance/releases/tag/v1.4.5). Quit any earlier tray instance before upgrading. New users get a setup guide. Existing connections, capture shortcut and themes carry over. Assign global action keys explicitly after upgrading.

- **Capture and send.** In Windows Settings → Action shortcuts, click Not bound beside Explain, press Ctrl+Alt+Space and save. Close Settings. From another app, press those keys and drag over the region. Releasing the mouse sends that crop with the current prompt for the bound slot and opens the reply sidebar. Escape cancels before sending. The regular capture key still opens the four choices. Backspace while recording clears a global binding. Retake and Copy answer remain in-window shortcuts. The four action keys start unassigned, including for upgrades from 1.3.0.
- **Interrupt a reply.** While Glance is thinking or writing, press Capture to dismiss the reply and select a new area with the usual four choices. Press an action shortcut to send the new selection with that action automatically. The new crop starts a fresh conversation. Glance discards the unfinished turn and ignores late results. A provider may still process a request it already received. On Linux, desktop shortcut forwarding requires a session D-Bus.
- **Mouse shortcuts.** In Windows Settings, open **Capture shortcut** or **Action shortcuts**, click a binding, press MB4 (Back) or MB5 (Forward), then Save. You can hold Ctrl, Alt or Shift while pressing a side button. The exact bound combination replaces Back or Forward globally for capture and the four actions. Retake and Copy answer work only while the overlay is focused. Use a modifier to keep ordinary navigation or Backspace to clear an action. Mouse software must send standard side-button events.
- **Linux action shortcuts.** In Settings → Action shortcuts, copy a command and bind it with your desktop keyboard settings. For example, bind Ctrl+Alt+Space to **glance --action 1**. Slots 1–4 follow your custom actions in order. Use your desktop or mouse utility to map a global side button to `glance` or `glance --action 1`. For local bindings, choose **In-window shortcuts** and press MB4 or MB5 over the dialog. Standard GDK buttons 8 and 9 are supported, including Ctrl, Alt and Shift combinations. The app displays an absolute command for portable installs. Use the desktop keyring for hosted provider keys to avoid entering them each time. On Wayland the system screenshot portal may require approval before the crop selector appears.
- **Equations.** Equations appear while the model writes, as soon as the closing delimiter arrives. Glance recognizes inline math enclosed by `\(...\)` or `$...$` and display math enclosed by `\[...\]` or `$$...$$`. This includes integrals, fractions, powers, Greek letters, radicals, boxed results and piecewise functions written with the LaTeX `cases` or `dcases` environment. Code stays literal. Copy answer keeps the original LaTeX. Windows and Linux use the same offline MathJax engine for AMS environments, matrices, aligned steps, arrays, accents, text, chemistry and physics notation. Common standalone environments such as `\begin{align*}…\end{align*}` also work. Glance reuses a single MathJax document across expressions and resets macros and labels between them. Glance does not compile documents, load external resources or install arbitrary TeX packages. It limits input to 4,096 characters per expression and 128 expressions per answer. Glance restarts a stopped math worker automatically. If MathJax cannot render an expression, Glance tries WPF-Math on Windows or Matplotlib Mathtext on Linux, then shows the original source.
- **Math diagnostics.** Open **Settings → Math log** after a failure. Look near the incident time (UTC) for worker exits, timeouts, memory errors, rejected expressions, fallback results and recovery. Glance keeps `mathjax.log` and one previous file (`mathjax.log.1`), rotating at 256 KiB, under `%LOCALAPPDATA%\Glance` on Windows or `$XDG_CONFIG_HOME/glance` (normally `~/.config/glance`) on Linux. Logs stay local and exclude prompts, equations, screenshots, keys and raw error messages. An abrupt exit may only have an exit code. Share the relevant lines manually if you need help.
- **Markdown.** Glance formats headings, bullets, block quotes, bold, italics, strikethrough, inline code and fenced code blocks as the model writes. Equations appear when their closing delimiter arrives. Pipe tables appear once the separator row identifies the columns. Cells wrap within the sidebar and respect left, center and right alignment. Very wide tables use a labelled list for each row. Unmatched formatting markers return to literal text when the reply finishes. Copy answer and stored history retain the original Markdown. HTML and embedded images stay inert.
- **Theme sharing.** In Settings → Themes, export the current preview as a JSON file. It contains six colors, opacity, skyline and glass style only. Select a slot and import a file from Windows or Linux. Preview it before choosing Save & apply. Cancel leaves saved slots unchanged.
- **Updates.** Open Settings → Updates to check manually or enable automatic updates (off by default). Glance checks the latest stable GitHub release once a day while running. Only update requests go to GitHub, with no chat or provider data. Downloads are checked against the release asset SHA-256 digest. Windows replaces the executable in a writable folder and automatically restarts Glance in the tray. Active captures, replies and unsaved settings delay the restart until you finish. When upgrading from 1.3.1 or earlier, quit and relaunch once to activate the new updater. Linux downloads the matching package under the Glance configuration directory in updates/ and offers to open the system installer or archive. Confirm installation or extract the portable archive, then restart. Downloads are unsigned and depend on trust in the GitHub repository.
- **Customize the four buttons.** Open Settings → Quick actions, choose one of the four buttons, type a short label and a prompt, then pick one of 12 icons. The button preview updates as you edit. Prompts can span multiple lines. Choose **Save actions** to apply all four buttons. For example, try “Checklist” with “Turn the visible instructions into a checklist.” Reset all restores the defaults when saved. Labels, prompts and icon choices live in actions.json alongside your settings in plain text. Keep secrets out of prompts.
- **Read replies as they arrive.** After you send, the reply panel opens as a small square along the right edge of the current display. It holds that size while waiting for the first answer, then grows downward with the text and scrolls when it reaches the work area. Some Wayland compositors choose the initial position themselves. Codex and streaming chat-completions endpoints display incremental text. Providers that respond with ordinary JSON display the full answer at once.
- **Auto-close.** The overlay closes three seconds after a successful answer. Hover over the sidebar, select answer text or type a follow-up to keep it open. The delay restarts when you stop. In Settings, click **Auto-close** to cycle through 2, 3, 5, 10, 15 or 30 seconds and Off, then choose **Save**. Errors and reopened history stay open.
- **Ask a follow-up.** Type below the reply and press Enter. Each turn resends the selected crop and up to six previous question/answer pairs to the same connection. Copy takes the latest answer. Retake or close ends the active session. Saved chats remain in History.
- **Launch at sign-in.** Turn this on in Settings and save. The default is off. Windows registers the current executable for your user. Linux creates an XDG autostart entry for the tray icon, which needs a desktop with legacy tray support. The desktop shortcut works independently. Neither platform captures at sign-in. Disable the option before moving or removing the app.

## Custom themes

Open **Settings → Themes** on Windows, or right-click the tray icon and choose **Themes**. On Linux open **glance --settings** and choose **Themes**.

1. Pick one of the three saved slots. The editor previews the selected slot immediately.
2. Choose Twilight, Aurora, Bloom, Paper or Liquid Glass as a starting point, or edit the slot directly.
3. Click a color to change the background, button surface, primary action or action icons. Send and Explain share a color. Glance automatically adjusts text contrast and substitutes a contrasting icon if needed.
4. Set opacity between 70% and 100% and toggle the skyline. Linux panel transparency requires a compositor.
5. Choose **Save & apply** to replace that slot and make it active. Cancel, Escape or closing the editor restores your saved theme. Switching slots discards unsaved changes. Selecting Twilight and saving restores the default look.

**Liquid Glass** starts at 90% opacity with the skyline off. It uses a soft blue-gray tint, subtle highlights, rounded controls and a mint primary action. The glass effect uses gradients and transparency without taking any extra screenshots or blurring the desktop. You can change the colors, opacity and skyline while keeping the glass finish.

Theme settings are separate from provider credentials. To transfer all three slots, quit Glance and copy only **themes.json** between **%LOCALAPPDATA%/Glance/** and **~/.config/glance/** (or **$XDG_CONFIG_HOME/glance/**). Back up the destination file before replacing it. If the file is unreadable, Glance starts in Twilight.

## Use your ChatGPT plan

1. On Windows, Glance can use the CLI bundled with the installed Codex desktop app. No npm installation is required. Glance checks PATH, the Windows app package, then the standard npm directory. On Linux or without the desktop app, install a recent [OpenAI Codex CLI](https://developers.openai.com/codex/cli/) and make sure your desktop session can find it on PATH. Restart Glance after installation.
2. Choose **ChatGPT via Codex** in Settings (Connection on Linux). For an upgrade, left-click the Windows tray icon or use **glance --settings** on Linux. Existing connections are preserved until you save.
3. Click **Sign in with ChatGPT**, complete the browser sign-in with your eligible account and click **Save**. Glance uses its own Codex session. Your regular CLI sign-in is separate.
4. Capture, review and send. The answer appears in the overlay. The CLI selects the model. Each question starts a new ephemeral session without this chat's history or memory.

This choice uses [Codex subscription access](https://developers.openai.com/codex/auth/) and its limits. It does not require a platform API key or retry through an API provider. Check your plan's credit settings if you have enabled paid usage beyond included limits. **OpenAI** remains the separately billed API option.

The official CLI handles browser sign-in and credential storage. Glance sets CODEX_HOME to %LOCALAPPDATA%\Glance\codex on Windows or the codex folder next to connection.json on Linux. To disconnect, quit Glance and run the following in PowerShell or a Linux shell, respectively:

    & { $old = $env:CODEX_HOME; try { $env:CODEX_HOME = "$env:LOCALAPPDATA\Glance\codex"; codex logout } finally { $env:CODEX_HOME = $old } }
    CODEX_HOME="${XDG_CONFIG_HOME:-$HOME/.config}/glance/codex" codex logout

Glance passes image data over a local pipe to the [Codex app server](https://developers.openai.com/codex/app-server/) using an ephemeral thread. Use a current CLI with app-server support. The CLI runs read-only with shell, apps and web search disabled. Glance checks the CLI login type before passing it the image and never reads the CLI credential file.

## Windows

1. Open Glance.exe on Windows 10 (modern builds) or 11 with .NET Framework 4.8. To build from source, run build.cmd first.
2. Choose a provider, check the model ID, and enter an API key for hosted services. Save to dismiss the connection window. Closing without saving leaves Glance in the tray.
3. Press **Ctrl + Shift + Space** or your custom shortcut to capture. You can also right-click the tray icon and choose **Capture**. Drag in any direction. Escape or right-click cancels selection.
4. Review the crop and destination. Click any quick action to send immediately, or type a custom question and use **Send** or Enter. Use Retake for another crop. Copy puts the answer on the clipboard. Close or Escape returns to the tray.
5. Left-click the tray icon to open **Settings**. Right-click the tray icon for **Capture shortcut**, **Settings** or Quit. In Capture shortcut, click the current binding, press a new combination and click Save. Use Ctrl, Shift or Alt with a letter, number or Space, F1–F11, or MB4 and MB5 with optional modifiers. Reset default restores Ctrl + Shift + Space when saved. A conflict leaves your existing binding active. Launch at sign-in is optional.

## Linux

Glance uses GTK 3 and Python 3.9+. The capture window runs on demand and exits when dismissed. No background service or startup entry is required.

### Debian and Ubuntu

From the directory containing the package, run:

    sudo apt install ./glance-overlay_1.4.5_all.deb

Launch **Glance** from the application menu. To use the same shortcut as Windows, choose **Capture shortcut** in Glance connection settings to open your desktop's keyboard panel on GNOME, KDE, Xfce, Cinnamon or MATE. On other desktops, open the keyboard panel manually. Then add a custom shortcut with command **glance**, and assign Ctrl + Shift + Space. If your desktop already uses the combination, choose another. Run **glance --settings** to edit the connection before capture. To uninstall, run **sudo apt remove glance-overlay**.

### Portable or source

For the portable archive, install Node.js 16 or later at `/usr/bin/node` for MathJax. The Debian package includes this dependency. Install Python 3, PyGObject, GTK 3 introspection bindings, Pycairo, the GI Cairo bridge and a desktop portal backend. For Debian/Ubuntu:

    sudo apt install nodejs python3 python3-gi python3-matplotlib python3-gi-cairo gir1.2-gtk-3.0 librsvg2-common xdg-desktop-portal libsecret-tools

Extract the archive and run **/usr/bin/python3 glance/glance.py**. From a Git checkout run **/usr/bin/python3 linux/glance.py**. For the desktop shortcut use the absolute script path with /usr/bin/python3.

### Capture and settings

- On X11, Glance shows a frozen preview of the desktop. On Wayland, approve the desktop screenshot portal and select an area if offered. An appropriate portal backend for the desktop must be installed and running.
- Drag on the preview to crop further, or choose **Use entire preview**. Check the selection, destination and prompt before sending. Escape dismisses Glance. The portal may create its own screenshot file. Glance does not remove files supplied by the desktop.
- Provider, endpoint and model live in ~/.config/glance/connection.json (or under XDG_CONFIG_HOME). Keys stay in memory unless you select **Remember key in desktop keyring**. That option needs secret-tool and an unlocked Secret Service keyring. A saved key is retrieved for the same endpoint on startup. To remove one, use your keyring manager or run **secret-tool clear application glance endpoint 'FULL_ENDPOINT_URL'** with the actual URL. Unchecking Remember does not erase a previous key.
- A custom server can use a key or operate without authentication. Enter a URL without embedded credentials, query string or fragment.

## Chat history

Open **Settings → Chat history** or the Windows tray menu. On Linux use **glance --history** or **Connection → History**. Start with **History off**, **Save text**, or **Save text + crop**. On Windows the buttons cycle through the available settings. Choose 7, 30 or 90 days and apply your changes. The default is off, with 30 days selected. Only completed questions and replies are saved. Earlier unsaved chats cannot be recovered.

- Search questions and replies, select a chat and choose **Continue**. Opening a chat sends nothing. A follow-up sends the last six exchanges and the crop if it was saved. Text-only chats continue without the image. Use the original provider and endpoint. Glance uses the currently configured account and model for that endpoint.
- Use **Incognito** to pause saving, or select incognito on the capture preview for one conversation. This affects Glance's local history only. It does not change your provider's processing, OS screenshot files, clipboard or saved button templates.
- **Delete** removes one saved chat and **Clear all** removes all local chats. Turning saving off leaves existing records until expiry. Changing to text-only applies to future saves. Delete older chats to immediately remove their saved crops.
- Each chat expires after the selected interval from its last save. Cleanup runs on launch, hourly while Glance is running and when opening or saving history. When the app is closed, overdue records are removed on the next launch.
- Windows uses current-user DPAPI in %LOCALAPPDATA%\Glance\history. Linux stores encrypted records in the history folder beside connection.json using Fernet with a separate key in the desktop Secret Service. Install **python3-cryptography** and **libsecret-tools** and unlock the keyring on Linux. If encryption fails, Glance skips the save. Losing the key prevents recovery. Preferences, file sizes and dates are visible to your OS. This protection does not prevent access by software running as your signed-in user.

## Providers

Choose a provider in Settings. [Google Gemini](https://ai.google.dev/gemini-api/docs/openai) uses the Google AI Studio API key and defaults to **gemini-4-hydrogen**. [Anthropic Claude](https://platform.claude.com/docs/en/api/openai-sdk) uses the Anthropic Console API key and defaults to **claude-sonnet-5-5**. Both use the provider's own OpenAI-compatible endpoint for image inputs and streamed replies. These options use API access and billing separate from chat subscriptions.

### Testing Gemini

Choose **Google Gemini**. The preset fills in `https://generativelanguage.googleapis.com/v1beta/openai/chat/completions`. Paste a [Google AI Studio API key](https://aistudio.google.com/apikey) in the key field without quotes or a Bearer prefix. Click **Check model** to request [model metadata](https://ai.google.dev/api/models) from Google without sending a prompt or screenshot. This does not check generation quota. Save the connection and try a small, non-sensitive crop.

With the Google Gemini preset, Glance retries HTTP 503 up to twice before streaming starts. It waits about two and four seconds, or longer if Google requests it. A requested delay over a minute ends the attempt. Esc cancels pending retries. Retries send the same crop and prompt to the same model. Glance allows five minutes for Gemini to respond and renews the wait as data arrives. It never automatically replays timed-out requests, partial replies or quota errors. See [Google’s troubleshooting guide](https://ai.google.dev/gemini-api/docs/troubleshooting).

For access errors, check the [key's restrictions](https://ai.google.dev/gemini-api/docs/api-key). For HTTP 429, check the project's [rate limits](https://ai.google.dev/gemini-api/docs/rate-limits). Another [free-tier model](https://ai.google.dev/gemini-api/docs/pricing) to try is `gemini-3.5-flash-lite`. Availability depends on the project and region.

### Other endpoints

Use an image-capable model available to your account. Preset IDs are editable. Hosted API calls can incur charges. For Ollama, run the local server and enter the exact installed vision model name. Custom servers must implement OpenAI-style chat completions with image_url data URLs and text in choices[0].message.content. Supply the full endpoint including /chat/completions. HTTP is limited to loopback. Redirects are disabled.

## Privacy

Windows freezes the virtual desktop in memory on demand. Linux capture is described above. Glance sends the selected crop, your question and recent context from this crop to the configured provider. Local history is off by default. Dismissing a pending request cannot recall data already transmitted. Check the provider's retention policy before sharing sensitive material.

Windows API connection settings are encrypted for the current Windows user with DPAPI in %LOCALAPPDATA%\Glance\connection.dat. Quit Glance and remove this file to forget the connection.

## Development

Build the shared engine with Node.js 20+ and npm using `npm ci --ignore-scripts` followed by `node build-math.js`. This produces the MathJax bundle and notices in `obj/math` for both packagers. On Windows run build.cmd test from a command prompt. The Windows build embeds the engine with verified x64 QuickJS-ng and resvg binaries and their licenses. End users do not need Node.js on Windows. The first build downloads and checks SHA-256 hashes for WpfMath and XamlMath.Shared 2.1.0 from NuGet. Both libraries and their notices are embedded in Glance.exe. See [the MIT license](MathLicense.md) and [font notices](https://github.com/ForNeVeR/xaml-math/blob/d6f576345998777dcf7ad112da1add9bd7ad9674/FONT-LICENSES.md). For Linux run python3 -m unittest discover -s linux -v and python3 linux/package.py from the repo root. Run xvfb-run -a /usr/bin/python3 linux/smoke.py with GTK installed for a synthetic UI test. The tests use synthetic data and a temporary loopback server. No provider key or desktop capture is needed.

Manual checks before a release include mixed-DPI displays, hotkey conflicts, tray menu capture, cancellation, and a live request with a non-sensitive selection. Protected video and exclusive fullscreen apps may appear blank.
