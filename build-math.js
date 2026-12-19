const fs = require("node:fs");
fs.mkdirSync("obj/math", {recursive:true});
require("esbuild").buildSync({
    entryPoints:["math-engine.js"], bundle:true, platform:"browser",
    external:["node:readline"], target:"es2020", minify:true,
    outfile:"obj/math/engine.js"
});
fs.writeFileSync("obj/math/NOTICE.txt", [
    "MathJax 3.2.2", fs.readFileSync("node_modules/mathjax-full/LICENSE","utf8"),
    "mhchemparser", fs.readFileSync("node_modules/mhchemparser/LICENSE.txt","utf8")
].join("\n"));
