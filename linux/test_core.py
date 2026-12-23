import json
import io
from urllib.error import HTTPError
import os
import tempfile
import threading
import unittest
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from unittest.mock import patch
import core
import archive
import time
import themes
import features
import equations
import updates


class ReleaseFeatures(unittest.TestCase):
    def test_math_log(self):
        with tempfile.TemporaryDirectory() as directory, \
                patch.object(core, "CONFIG", Path(directory)/"connection.json"), \
                patch.object(equations, "_retry_after", 0), \
                patch.object(equations, "_stage", "response"), \
                patch.object(equations, "_worker", None):
            path = equations.log_path()
            path.write_bytes(b"x"*262144)
            with patch.object(equations, "_render_once", side_effect=TimeoutError("private123")):
                self.assertIsNone(equations._mathjax("private123", True, "#ffffff", 280))
            log = path.read_text()
            self.assertIn("failure stage=response attempt=2", log)
            self.assertIn("TimeoutError", log)
            self.assertIn("cooldown", log)
            self.assertNotIn("private123", log)
            self.assertTrue(path.with_suffix(".log.1").exists())
            with patch("os.open", side_effect=PermissionError()):
                equations.log_event("started")

    def test_markdown(self):
        spans = list(features.markdown("# Title\n- **text** and `code`\n```py\n**raw**\n```"))
        self.assertIn(("Title", "heading"), spans)
        self.assertIn(("text", "bold"), spans)
        self.assertIn(("**raw**", "code"), spans)
        self.assertEqual("".join(t for t, _ in spans), "Title\n•  text and code\n**raw**")

    def test_math_environments(self):
        bare = r"\begin{align*}x&=1\\y&=2\end{align*}"
        self.assertEqual(list(features.markdown(bare[:-1], live=True)), [])
        self.assertEqual(list(features.markdown(bare, live=True)), [(r"\[" + bare + r"\]", "display")])
        self.assertEqual(list(features.markdown("`" + bare + "`")), [(bare, "code")])

    def test_math(self):
        text = "Let " + r"\(u=\pi\ln x\)" + "\n\\[\n" + r"\frac{x_1}{x_2}" + "\n\\]\n"
        spans = list(features.markdown(text + r"**$x_1$** $$a^2$$ `$x$` $5 and $10"))
        self.assertEqual([v for v, k in spans if k == "math"], [r"\(u=\pi\ln x\)", "$x_1$"])
        self.assertEqual([v for v, k in spans if k == "display"], ["\\[\n\\frac{x_1}{x_2}\n\\]", "$$a^2$$"])
        self.assertIn(("$x$", "code"), spans)
        self.assertIn("$5 and $10", "".join(v for v, _ in spans))
        self.assertEqual(list(features.markdown("```tex\n$x$\n```")), [("$x$", "code")])

    def test_live_markdown(self):
        source = ("# Title\n- **bold** and *italic*, __strong__ and ~~gone~~\n"
                  "> `**code**`\n```tex\n\\(x\\) **literal**\n```\n"
                  "First \\[\n\\frac{1}{2}\n\\] then " + r"\(a_1\) $x^2$ $$\sqrt{2}$$ $2+3$"
                  "\n`$literal$`\n$5 and $10")
        for step in (1, 2, 5, 21, 100):
            output = [("Q", "question")]
            images = []

            def insert(value, kind):
                if kind in ("math", "display"):
                    images.append(value)
                    output.append((value, kind))
                else:
                    output.extend((c, kind) for c in value)
                return len(output)

            def truncate(offset):
                del output[offset:]

            live = features.LiveMarkdown(len(output))
            for i in range(0, len(source), step):
                live.update(source[i:i+step], truncate, insert)
            expected = [("Q", "question")]
            for text, kind in features.markdown(source):
                if kind in ("math", "display"):
                    expected.append((text, kind))
                else:
                    expected.extend((c, kind) for c in text)
            self.assertEqual(output, expected)
            live.update(source, truncate, insert, final=True)
            self.assertEqual(output, expected)
            self.assertEqual(len(images), 5)

    def test_streamed_table(self):
        source = ("Item | Price | Qty\n:--- | :---: | ---:\n**Blue** | 4 | 2\n"
                  r"a\|b | `x|y` | $x^2$" + "\nlong text here | 5 | 6\n\nAfter")
        output = []

        def insert(text, style):
            output.extend(text)
            return len(output)

        def truncate(offset):
            del output[offset:]

        live = features.LiveMarkdown(0)
        for char in source:
            live.update(char, truncate, insert)
        rows = "".join(output).splitlines()
        self.assertEqual(rows[2], "Blue     │    4     │        2")
        self.assertIn("a|b", rows[3])
        self.assertIn("x|y", rows[3])
        self.assertEqual(rows[4].index("│"), rows[5].index("│"))
        self.assertEqual(rows[-1], "After")
        self.assertIn(("$x^2$", "cell:8:right"), live.previous)
        self.assertIn(("Blue", "grid-bold"), live.previous)
        live.update(source, truncate, insert, final=True)
        self.assertEqual("".join(output).splitlines(), rows)
        self.assertEqual(live.previous, list(features.markdown(source)))
        narrow = "".join(t for t, k in features.markdown(source, columns=14))
        self.assertIn("Item: Blue\nPrice: 4\nQty: 2", narrow)

    def test_table_boundaries(self):
        for text in ("A | B\n--- | text", "A | B\n--- | --- | ---", "cmd | grep"):
            self.assertEqual("".join(t for t, k in features.markdown(text)), text)
        raw = "| A | B |\n|---|---|\n| a | b |"
        self.assertEqual("".join(t for t, k in features.markdown("```\n"+raw+"\n```")), raw)

    def test_partial_markup(self):
        for raw, text, style in [("**hel", "hel", "bold"), ("_em", "em", "italic"),
                                 ("~~old", "old", "strike"), ("`abc", "abc", "code"),
                                 ("# Hi", "Hi", "heading"), ("> Hi", "│  Hi", "quote"),
                                 ("- abc", "•  abc", "plain"), ("```py\n*a", "*a", "code")]:
            self.assertEqual(list(features.markdown(raw, live=True)), [(text, style)])
        self.assertEqual(list(features.markdown("First \\[\n\\frac{1}{2}\n\\", live=True)), [("First ", "plain")])
        self.assertEqual(list(features.markdown("**unfinished")), [("**unfinished", "plain")])

    def test_shared_theme(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "theme.json"
            theme = themes.preset("Liquid Glass")
            path.write_text(json.dumps(themes.shared(dict(theme, Secret="excluded"))))
            self.assertEqual(themes.read_shared(path), theme)
            for invalid in [dict(theme, Opacity=60), dict(theme, Secret=True), dict(theme, Colors=[])]:
                path.write_text(json.dumps(invalid))
                with self.assertRaises(ValueError):
                    themes.read_shared(path)

    def test_stable_download(self):
        digest = "sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
        names = ["Glance-9.0.0-linux.tar.gz", "glance-overlay_9.0.0_all.deb"]
        release = dict(tag_name="v9.0.0", draft=False, prerelease=False,
                       assets=[dict(name=name, digest=digest) for name in names])
        for override in [dict(draft=True), dict(prerelease=True), dict(tag_name="v9.0.0-beta.1"),
                         dict(tag_name="v1.3.0"), dict(tag_name="v0.1.0")]:
            self.assertIsNone(updates.asset(dict(release, **override), False))
        for debian in [False, True]:
            with tempfile.TemporaryDirectory() as folder, patch.object(core, "CONFIG", Path(folder)/"connection.json"), \
                    patch.object(updates, "DEBIAN", debian), patch.object(updates, "fetch",
                    side_effect=[json.dumps(release), b"invalid", json.dumps(release), b"abc"]):
                with self.assertRaises(ValueError):
                    updates.check()
                path = updates.check()
                self.assertEqual(path.name, names[int(debian)])
                self.assertEqual(path.read_bytes(), b"abc")


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        self.server.calls.append((self.headers.get("Authorization"),
                                 json.loads(self.rfile.read(int(self.headers["Content-Length"])))))
        self.send_response(self.server.code)
        self.send_header("Location", "/redirected")
        if self.server.body.startswith(b"data:"):
            self.send_header("Content-Type", "text/event-stream")
        self.end_headers()
        self.wfile.write(self.server.body)


class Tests(unittest.TestCase):
    def setUp(self):
        server = HTTPServer(("127.0.0.1", 0), Handler)
        self.server = server
        server.calls = []
        server.code = 200
        server.body = b'{"choices":[{"message":{"content":"sample"}}]}'
        threading.Thread(target=server.serve_forever, args=(.01,), daemon=True).start()
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        self.config = ["Custom", "http://127.0.0.1:%s/v1/chat/completions" % server.server_port, "test"]

    def ask(self):
        return core.ask(self.config, "dummy-key", "What?", b"test")

    def test_plan_rejects_key(self):
        with self.assertRaisesRegex(ValueError, "sign-in"):
            core.ask([core.PLAN, "", "Automatic"], "key", "prompt", b"image")

    @unittest.skipIf(os.name == "nt", "uses a POSIX test executable")
    def test_plan_login_and_send(self):
        with tempfile.TemporaryDirectory() as d, patch.object(core, "CONFIG", Path(d) / "glance/settings"):
            exe = Path(d) / "codex"
            exe.write_text("""#!/usr/bin/python3
from pathlib import Path
import os, sys
home = Path(os.environ["CODEX_HOME"])
assert "OPENAI_API_KEY" not in os.environ and "CODEX_API_KEY" not in os.environ
if sys.argv[1:] == ["login", "status"]:
    print("Logged in using ChatGPT" if (home / "ok").exists() else "Logged in using API key", file=sys.stderr)
elif sys.argv[1:] == ["login"]:
    (home / "ok").touch()
else:
    assert (home / "ok").exists()
    assert "forced_login_method=chatgpt" in sys.argv
    import json
    assert sys.argv[1] == "app-server"
    assert json.loads(input())["method"] == "initialize"
    print(json.dumps({"id":1, "result":{}}), flush=True)
    input()
    params = json.loads(input())["params"]
    assert params["ephemeral"] and params["sandbox"] == "read-only"
    print(json.dumps({"id":2, "result":{"thread":{"id":"test"}}}), flush=True)
    content = json.loads(input())["params"]["input"]
    assert content[0]["text"] == "question"
    assert content[1]["url"] == "data:image/png;base64,aW1hZ2U="
    (home / "workdir").write_text(os.getcwd())
    for chunk in ("mock ", "reply"):
        print(json.dumps({"method":"item/agentMessage/delta", "params":{"delta":chunk}}))
    print(json.dumps({"method":"turn/completed", "params":{"turn":{"status":"completed"}}}), flush=True)
""")
            exe.chmod(0o700)
            with patch.dict(os.environ, PATH=d, OPENAI_API_KEY="fake", CODEX_API_KEY="fake"):
                args = ([core.PLAN, "", "Automatic"], "", "question", b"image")
                with self.assertRaisesRegex(ValueError, "Sign in"):
                    core.ask(*args)
                self.assertIn("Connected", core.plan_request())
                self.assertEqual(core.ask(*args), "mock reply")
                tmp = (core.CONFIG.parent / "codex/workdir").read_text()
                self.assertFalse(Path(tmp).exists())

    def test_liquid_glass(self):
        with tempfile.TemporaryDirectory() as d, patch.object(core, "CONFIG", Path(d) / "settings"):
            book = themes.load()
            for slot in book["Slots"]:
                slot.pop("Liquid", None)
            self.assertTrue(themes.check(book))
            style = themes.preset("Liquid Glass")
            self.assertFalse(style["Skyline"])
            self.assertIn(b"radial-gradient", themes.css(style))
            themes.save(book, 2, style)
            self.assertEqual(themes.load()["Slots"][2], style)
            self.assertEqual(themes.load()["Slots"][0], book["Slots"][0])

    def test_theme_storage(self):
        with tempfile.TemporaryDirectory() as d, patch.object(core, "CONFIG", Path(d) / "settings"):
            book = themes.load()
            self.assertEqual(book["Slots"][0], themes.preset("Twilight"))
            draft = themes.preset("Paper")
            draft["Colors"][2] = "#ff3366"
            draft["Opacity"] = 82
            saved = themes.save(book, 2, draft)
            self.assertEqual(themes.load(), saved)
            self.assertNotEqual(saved, book)
            self.assertEqual(themes.text_on(draft["Colors"][0]), "#0A0D18")
            draft["Colors"][0] = "invalid"
            with self.assertRaises(ValueError):
                themes.save(book, 2, draft)
            self.assertEqual(themes.load(), saved)
            (Path(d) / "themes.json").write_text("invalid")
            self.assertEqual(themes.load(), book)

    def test_geometry(self):
        self.assertEqual(core.crop_bounds((60, 42), (-1, 2), 200, 80, 100, 40), (0, 4, 120, 76))
        self.assertIsNone(core.crop_bounds((3, 4), (3, 4), 20, 20, 20, 20))

    def test_settings(self):
        with tempfile.TemporaryDirectory() as d, patch.object(core, "CONFIG", Path(d) / "glance/settings"):
            core.save(*self.config)
            self.assertEqual(json.loads(core.CONFIG.read_text()), self.config)

    def test_destinations(self):
        for url in ["http://example.com", "http://localhost.evil", "https://a:b@host", "file:///tmp/a"]:
            with self.assertRaises(ValueError):
                core.validate("Custom", url, "model")
        with self.assertRaises(ValueError):
            core.validate("OpenAI", "https://example.org", "model")

    def test_image(self):
        self.assertEqual(self.ask(), "sample")
        auth, data = self.server.calls[0]
        self.assertEqual(auth, "Bearer dummy-key")
        self.assertNotIn("dummy-key", str(data))
        text, image = data["messages"][0]["content"]
        self.assertEqual(text["text"], "What?")
        self.assertEqual(image["image_url"]["url"], "data:image/png;base64,dGVzdA==")

    def test_stream(self):
        self.server.body = (b'data: {"choices":[{"delta":{"content":"a"}}]}\n\n'
                            b'data: {"choices":[{"delta":{"content":"b"}}]}\n\ndata: [DONE]\n\n')
        chunks = []
        result = core.ask(self.config, "dummy-key", "Again", b"image", [("Q", "A")], chunks.append)
        self.assertEqual((result, chunks), ("ab", ["a", "b"]))
        body = self.server.calls[0][1]
        self.assertTrue(body["stream"])
        self.assertEqual(body["messages"][1], {"role": "assistant", "content": "A"})

    def test_history(self):
        from cryptography.fernet import Fernet
        with tempfile.TemporaryDirectory() as d, patch.object(core, "CONFIG", Path(d) / "glance/settings"), \
                patch.object(archive, "get_key", return_value=Fernet.generate_key()):
            item = {"turns": [["sensitive", "reply"]]}
            self.assertFalse(archive.save(item, self.config, b"test"))
            self.assertFalse(archive.folder().exists())
            archive.configure(1, 7, False)
            self.assertFalse(archive.save(item, self.config, b"test", True))
            archive.save(item, self.config, b"test")
            path = item["path"]
            self.assertNotIn(b"sensitive", path.read_bytes())
            self.assertIsNone(archive.read(path)["image"])
            archive.configure(2, 30, False)
            archive.save(item, self.config, b"test")
            self.assertEqual(archive.read(path)["image"], "dGVzdA==")
            self.assertEqual(len(archive.entries()[0]), 1)
            archive.configure(2, 90, True)
            self.assertFalse(archive.save(item, self.config, b"test"))
            os.utime(path, (time.time()-91*86400,)*2)
            archive.prune()
            self.assertFalse(path.exists())
            with patch.object(archive, "get_key", side_effect=OSError()):
                with self.assertRaises(ValueError):
                    archive.configure(1, 7, False)

    def test_gemini_check(self):
        with patch("core.request.build_opener") as opener:
            self.assertIn("model ID", core.check_gemini("../invalid", "dummy"))
            self.assertIn("without", core.check_gemini("model", "Bearer key"))
            opener.assert_not_called()
            response = opener.return_value.open.return_value.__enter__.return_value
            response.read.return_value = b'{"name":"models/demo"}'
            self.assertIn("accepted", core.check_gemini("demo", "dummy-key"))
            req = opener.return_value.open.call_args.args[0]
            self.assertEqual(req.full_url, "https://generativelanguage.googleapis.com/v1beta/models/demo")
            self.assertIsNone(req.data)
            self.assertEqual(req.get_header("X-goog-api-key"), "dummy-key")
        self.assertIn("quota", core.gemini_error(429, ""))
        self.assertNotIn("dummy-key", core.gemini_error(400, "API_KEY_INVALID dummy-key"))

    def test_busy_gemini(self):
        def failure(code, seconds="0"):
            return HTTPError("https://example.invalid", code, "failed", {"Retry-After": seconds}, io.BytesIO(b"secret"))

        args = (["Google Gemini", *core.PRESETS["Google Gemini"]], "dummy", "explain", b"image")
        with patch("core.request.build_opener") as opener, patch.object(core.closing, "wait", return_value=False) as wait:
            send = opener.return_value.open
            response = send.return_value
            response.__enter__.return_value.read.return_value = self.server.body
            send.side_effect = [failure(503), failure(503, "8"), response]
            retries = []
            self.assertEqual(core.ask(*args, retry=retries.append), "sample")
            self.assertEqual(retries, [1, 2])
            self.assertEqual(send.call_count, 3)
            self.assertEqual(send.call_args.kwargs["timeout"], 300)
            self.assertGreaterEqual(wait.call_args_list[0].args[0], 2)
            self.assertEqual(wait.call_args.args[0], 8)
            for code, count in [(503, 3), (429, 1), (401, 1)]:
                send.reset_mock()
                send.side_effect = [failure(code) for _ in range(count)]
                with self.assertRaisesRegex(ValueError, str(code)):
                    core.ask(*args)
                self.assertEqual(send.call_count, count)
            send.side_effect = [failure(503, "90")]
            with self.assertRaisesRegex(ValueError, "503"):
                core.ask(*args)
            def incomplete():
                yield b'data: {"choices":[{"delta":{"content":"partial"}}]}\n'
                raise TimeoutError()

            send.reset_mock()
            stream = response.__enter__.return_value
            stream.headers.get_content_type.return_value = "text/event-stream"
            stream.__iter__.side_effect = incomplete
            send.side_effect = [response]
            chunks = []
            with self.assertRaisesRegex(ValueError, "timed out"):
                core.ask(*args, update=chunks.append)
            self.assertEqual(chunks, ["partial"])
            self.assertEqual(send.call_count, 1)
            send.side_effect = [TimeoutError()]
            with self.assertRaisesRegex(ValueError, "timed out"):
                core.ask(*args)
            send.side_effect = [failure(503)]
            wait.return_value = True
            with self.assertRaises(ValueError):
                core.ask(*args)

    def test_hosted_vision(self):
        for name in ("Google Gemini", "Anthropic Claude"):
            provider = [name, *core.PRESETS[name]]
            with self.assertRaises(ValueError):
                core.ask(provider, "", "test", b"image")
            with patch("core.request.build_opener") as opener:
                response = opener.return_value.open.return_value.__enter__.return_value
                response.read.return_value = self.server.body
                core.ask(provider, "dummy", "test", b"image")
                req = opener.return_value.open.call_args.args[0]
                self.assertEqual(req.full_url, provider[1])
                self.assertIn(b"image_url", req.data)
                self.assertEqual(req.get_header("Authorization"), "Bearer dummy")
                core.ask(provider, "dummy", "again", None, [["test", "sample"]])
                req = opener.return_value.open.call_args.args[0]
                self.assertNotIn(b"image_url", req.data)
                self.assertIn(b"sample", req.data)

    def test_legacy_actions(self):
        with tempfile.TemporaryDirectory() as d, patch.object(core, "CONFIG", Path(d) / "settings"):
            old = [["Custom", "Keep this"]] * 4
            (Path(d) / "actions.json").write_text(json.dumps(old))
            self.assertEqual(core.actions()[0], ["Custom", "Keep this", "Sparkle"])
            for icon in core.ICONS:
                draft = core.actions()
                draft[2][2] = icon
                core.actions(draft)
                self.assertEqual(core.actions()[2], ["Custom", "Keep this", icon])
            self.assertEqual(len(core.ICONS), 12)

    def test_preferences(self):
        with tempfile.TemporaryDirectory() as d, patch.object(core, "CONFIG", Path(d) / "glance/settings"):
            draft = core.actions()
            draft[0] = ["Outline", "Outline this", "Checklist"]
            core.actions(draft)
            self.assertEqual(core.actions()[0], draft[0])
            core.startup(True)
            self.assertIn("--startup", (Path(d) / "autostart/glance-overlay.desktop").read_text())
            core.startup(False)
            self.assertFalse(core.startup())

    def test_redirect(self):
        self.server.code = 302
        with self.assertRaisesRegex(ValueError, "302"):
            self.ask()
        self.assertEqual(len(self.server.calls), 1)

    def test_bad_reply(self):
        self.server.body = b"{}"
        with self.assertRaisesRegex(ValueError, "text reply"):
            self.ask()

    def test_keyring(self):
        with patch("core.subprocess.run") as run:
            run.return_value.returncode = 0
            run.return_value.stdout = "dummy-key"
            core.secret(self.config[1], "dummy-key")
            self.assertNotIn("dummy-key", run.call_args.args[0])
            self.assertEqual(run.call_args.kwargs["input"], "dummy-key")
            self.assertEqual(core.secret(self.config[1]), "dummy-key")


if __name__ == "__main__":
    unittest.main()
