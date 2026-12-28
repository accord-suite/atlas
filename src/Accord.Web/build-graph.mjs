import { build } from "esbuild";
import { readFile, writeFile } from "node:fs/promises";

await build({
    entryPoints: ["GraphInteropSource.js"],
    bundle: true,
    format: "esm",
    minify: true,
    supported: { "template-literal": false },
    legalComments: "external",
    outfile: "wwwroot/graphInterop.js"
});

const legalPath = "wwwroot/graphInterop.js.LEGAL.txt";
const legal = await readFile(legalPath, "utf8");
await writeFile(legalPath, legal.replace(/[ \t]+$/gm, ""));
const packages = ["cytoscape", "cytoscape-dagre", "dagre", "graphlib", "lodash"];
const licenses = await Promise.all(packages.map(async name =>
    `${name}\n${await readFile(`node_modules/${name}/LICENSE`, "utf8")}`));
await writeFile("wwwroot/graph-licenses.txt", licenses.join("\n\n"));
