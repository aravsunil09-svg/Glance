// One local typesetter for QuickJS on Windows and Node on Linux.
// Only JSON data crosses stdin. No HTML, dynamic packages or file access in TeX.
const {mathjax} = require("mathjax-full/js/mathjax.js");
const {TeX} = require("mathjax-full/js/input/tex.js");
const {SVG} = require("mathjax-full/js/output/svg.js");
const {liteAdaptor} = require("mathjax-full/js/adaptors/liteAdaptor.js");
const {RegisterHTMLHandler} = require("mathjax-full/js/handlers/html.js");
const {AllPackages} = require("mathjax-full/js/input/tex/AllPackages.js");

const adaptor = liteAdaptor();
RegisterHTMLHandler(adaptor);
const packages = AllPackages.filter(p => ![
    "html", "action", "noerrors", "noundefined", "tagformat", "configmacros"
].includes(p)).concat("physics");

// Creating a TeX configuration for every expression retains enough state to
// exhaust QuickJS in long sessions. Share one document, resetting local state.
const input = new TeX({packages, maxBuffer: 8192, maxMacros: 1000,
    formatError: (_, err) => { throw err; }});
const output = new SVG({fontCache: "none"});
const doc = mathjax.document("", {InputJax: input, OutputJax: output});
// MathJax 3.2.2 reset() clears tags but leaves user-defined symbols behind.
const definitions = ["new-Command", "new-Environment", "new-Delimiter",
    "ams-declare-ops", "mathtools-paired-delims"].map(
    name => input.parseOptions.handlers.retrieve(name).map);
definitions.push(input.parseOptions.packageData.get("color").model.userColors);

function render([source, display, em, width, ink]) {
    if (source.length > 4096 || !/^#[a-f0-9]{6}$/i.test(ink) || width < 32 ||
        /\\(?:href|url|includegraphics|require|input|include|style|class|cssId|unicode)\b/.test(source))
        return "!input-rejected";
    doc.clear();
    input.reset();
    for (const map of definitions) map.clear();
    const node = doc.convert(source, {display, em, ex: em * .45, containerWidth: width});
    const root = adaptor.firstChild(node);
    const [x,y,w,h] = adaptor.getAttribute(root, "viewBox").split(/\s+/).map(Number);
    if (!(w > 0 && h > 0)) return "!empty-layout";
    const scale = Math.min(em / 1000, (width-6) / w);
    if (scale < em / 3000) return "!too-wide";
    const W = Math.ceil(w*scale)+6, H = Math.ceil(h*scale)+(display?12:4);
    if (W > 4096 || H > 2048 || W*H > 2000000) return "!image-limit";
    adaptor.setAttribute(root, "width", String(W));
    adaptor.setAttribute(root, "height", String(H));
    adaptor.setAttribute(root, "viewBox", [x-(W/scale-w)/2,y-(H/scale-h)/2,W/scale,H/scale].join(" "));
    const svg = adaptor.outerHTML(root).replace(/currentColor/g,ink);
    if (svg.length > 1500000 || /<(?:image|use|a|script|foreignObject)\b|href\s*=|url\s*\(|merror/i.test(svg))
        return "!svg-rejected";
    return svg;
}

function reply(line) {
    // .NET Framework can prepend a UTF-8 BOM on redirected stdin.
    try { return JSON.stringify(render(JSON.parse(line.replace(/^\uFEFF/, "")))); }
    catch (error) {
        // A depleted JS runtime can throw null and still accept more requests.
        // Signal a broken worker separately from an unsupported expression.
        if (error == null) return "RESTART";
        if (/out of memory/i.test(String(error))) return "OOM";
        // Never send exception messages back to the logger. They may include TeX.
        const reason = error.id === "UndefinedControlSequence" ? "unknown-command"
            : error.id === "UnknownEnv" ? "unknown-environment"
            : error.id ? "tex-error" : "engine-error";
        return JSON.stringify("!" + reason);
    }
}
if (typeof std !== "undefined") {
    let line;
    while ((line = std.in.getline()) !== null) {
        std.out.puts(reply(line) + "\n");
        std.out.flush();
    }
} else {
    require("node:readline").createInterface({input: process.stdin})
        .on("line", line => process.stdout.write(reply(line) + "\n"));
}
