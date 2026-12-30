import cytoscape from "cytoscape";
import dagre from "cytoscape-dagre";

cytoscape.use(dagre);

export function create(container, callback) {
    const graph = cytoscape({
        container,
        elements: [],
        minZoom: 0.2,
        maxZoom: 3,
        style: [
            { selector: "node", style: {
                label: "data(label)", "text-wrap": "wrap", "text-max-width": "150px",
                "text-valign": "center", "text-halign": "center", "font-size": 11,
                width: 170, height: 55, shape: "round-rectangle",
                "background-color": "#25333e", "border-color": "#82c8e8", "border-width": 2,
                color: "#f0f7fc"
            } },
            { selector: "node:selected", style: { "border-color": "#ffd77d", "border-width": 4 } },
            { selector: "node[kind = 'TechComponent']", style: { shape: "rectangle" } },
            { selector: "node[kind = 'UserApplication']", style: { shape: "round-rectangle" } },
            { selector: "node[kind = 'AutomatedProcess']", style: { shape: "hexagon" } },
            { selector: "node[kind = 'ManualProcess']", style: { shape: "diamond" } },
            { selector: "node[kind = 'BusinessService']", style: { shape: "ellipse" } },
            { selector: "node[kind = 'BusinessCapability']", style: { shape: "octagon" } },
            { selector: ":parent", style: {
                shape: "round-rectangle", "background-opacity": 0.25, "border-style": "double",
                "text-valign": "top", "text-margin-y": -8, padding: "30px"
            } },
            { selector: "edge.boundary", style: { display: "none" } },
            { selector: "edge", style: {
                label: "data(label)", "font-size": 9, color: "#edf5fa",
                "text-background-color": "#15191e", "text-background-opacity": 1,
                "text-background-padding": 2, "curve-style": "bezier",
                "line-color": "#a1d9f3", "target-arrow-color": "#a1d9f3",
                "target-arrow-shape": "data(targetArrow)", "source-arrow-shape": "data(sourceArrow)",
                "source-arrow-color": "#a1d9f3", "line-style": "data(lineStyle)", width: 2
            } }
        ]
    });
    const observer = new ResizeObserver(() => graph.resize());
    observer.observe(container);
    const refreshFonts = () => {
        graph.style().update();
        graph.resize();
    };
    document.fonts?.addEventListener("loadingdone", refreshFonts);
    graph.on("tap", "node", event => {
        callback.invokeMethodAsync("SelectNodeFromGraph", event.target.id())
            .catch(error => console.error("Could not select graph node.", error));
    });
    return {
        update(nodes, edges) {
            graph.elements().remove();
            const nodeIds = new Set(nodes.map(node => node.id));
            const parents = new Map();
            const boundaryEdges = new Set();
            const hosting = edges.filter(edge => edge.hostingBoundary && nodeIds.has(edge.host) && nodeIds.has(edge.hosted));
            const children = new Map(nodes.map(node => [node.id, []]));
            const remaining = new Map(nodes.map(node => [node.id, 0]));
            const hostDepth = new Map(nodes.map(node => [node.id, 0]));
            for (const edge of hosting) {
                children.get(edge.host).push(edge.hosted);
                remaining.set(edge.hosted, remaining.get(edge.hosted) + 1);
            }
            const ready = nodes.filter(node => remaining.get(node.id) === 0).map(node => node.id);
            for (let i = 0; i < ready.length; i++) {
                const host = ready[i];
                for (const hosted of children.get(host)) {
                    hostDepth.set(hosted, Math.max(hostDepth.get(hosted), hostDepth.get(host) + 1));
                    remaining.set(hosted, remaining.get(hosted) - 1);
                    if (remaining.get(hosted) === 0) ready.push(hosted);
                }
            }
            for (const edge of hosting.sort((a, b) =>
                hostDepth.get(b.host) - hostDepth.get(a.host) || a.host.localeCompare(b.host) || a.id.localeCompare(b.id))) {
                if (!parents.has(edge.hosted)) {
                    parents.set(edge.hosted, edge.host);
                    boundaryEdges.add(edge.id);
                }
            }
            const depth = id => {
                let result = 0;
                const seen = new Set([id]);
                while (parents.has(id) && !seen.has(parents.get(id))) {
                    id = parents.get(id);
                    seen.add(id);
                    result++;
                }
                return result;
            };
            graph.add([...nodes].sort((a, b) => depth(a.id) - depth(b.id))
                .map(node => ({ group: "nodes", data: { ...node, parent: parents.get(node.id) } })));
            graph.add(edges.map(edge => ({ group: "edges", data: edge, classes: boundaryEdges.has(edge.id) ? "boundary" : "" })));
            graph.layout({
                name: nodes.length > 150 || edges.length > 400 ? "breadthfirst" : "dagre",
                directed: true, rankDir: "TB", animate: false, fit: true, padding: 30
            }).run();
        },
        select(id) {
            graph.nodes().unselect();
            if (id) graph.getElementById(id).select();
        },
        fit() { graph.fit(undefined, 30); },
        zoom(factor) {
            graph.zoom({ level: graph.zoom() * factor, renderedPosition: {
                x: container.clientWidth / 2, y: container.clientHeight / 2
            } });
        },
        dispose() {
            observer.disconnect();
            document.fonts?.removeEventListener("loadingdone", refreshFonts);
            graph.destroy();
        }
    };
}
