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
            graph.add(nodes.map(node => ({ group: "nodes", data: node })));
            graph.add(edges.map(edge => ({ group: "edges", data: edge })));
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
