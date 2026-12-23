// Exercise a single long-lived worker at the same heap limit as the app.
const assert = require("node:assert/strict");
const {spawn} = require("node:child_process");
const {createInterface} = require("node:readline");

async function main() {
    const windows = process.platform === "win32";
    const engine = "obj/math/engine.js";
    const worker = windows
        ? spawn("obj/qjs.exe", ["--memory-limit","98304","--stack-size","2048","--std",engine])
        : spawn(process.execPath, ["--max-old-space-size=96", engine]);
    worker.stderr.pipe(process.stderr);
    const lines = createInterface({input:worker.stdout})[Symbol.asyncIterator]();
    async function render(tex) {
        worker.stdin.write(JSON.stringify([tex,true,19.7,280,"#ffffff"])+"\n");
        const line = await lines.next();
        assert(!line.done, "worker exited");
        return JSON.parse(line.value);
    }
    try {
        const plain = await render("x");
        assert.match(plain, /^<svg/);
        for (const definition of [
            "\\newcommand{\\glancetest}{x}\\glancetest",
            "\\DeclareMathOperator{\\glancetest}{Test}\\glancetest"
        ]) {
            assert.match(await render(definition), /^<svg/);
            assert.equal(await render("\\glancetest"), "!unknown-command");
        }
        assert.equal(await render("\\newcommand{\\glancetest}{x}\\unknown"), "!unknown-command");
        assert.equal(await render("\\glancetest"), "!unknown-command");
        assert.equal(await render("\\includegraphics{private}"), "!input-rejected");
        assert.equal(await render("x".repeat(200)), "!too-wide");
        const numbered = "\\begin{equation}x=1\\label{eq:a}\\end{equation}";
        const first = await render(numbered);
        assert.match(first, /^<svg/);
        assert.equal(await render(numbered), first);
        const samples = ["\\begin{aligned}x&=a+b\\\\y&=c\\end{aligned}", "x^2",
            "\\int_0^\\pi\\sin x\\,dx", "\\frac{a}{b}=\\sqrt{c}",
            "\\begin{pmatrix}a&b\\\\c&d\\end{pmatrix}"];
        for (let i=0; i<1200; i++)
            assert.match(await render(samples[i%samples.length]+"+"+i), /^<svg/, "formula "+i);
        assert.equal(await render("x"), plain);
        console.log("PASS 1200 formulas in one worker, isolated macros and labels");
    } finally {
        worker.stdin.end();
        worker.kill();
    }
}
main().catch(err => { console.error(err); process.exitCode=1; });
