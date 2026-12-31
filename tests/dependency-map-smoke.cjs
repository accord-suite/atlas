const assert = require("node:assert/strict");
const { chromium } = require("playwright-core");
const AxeBuilder = require("@axe-core/playwright").default;

const launchOptions = process.env.ACCORD_BROWSER_PATH
    ? { executablePath: process.env.ACCORD_BROWSER_PATH }
    : { channel: process.env.ACCORD_BROWSER_CHANNEL || "msedge" };

async function main() {
    const browser = await chromium.launch({ ...launchOptions, headless: true });
    const context = await browser.newContext();
    const page = await context.newPage();
    const pageErrors = [];
    page.on("pageerror", error => pageErrors.push(error.message));
    try {
        await page.goto("http://127.0.0.1:5187");
        await page.locator("#persona").selectOption("admin");
        await page.getByRole("button", { name: "Sign in as persona" }).click();
        await page.getByRole("button", { name: "Sign out" }).waitFor();
        const revokeStatus = await page.evaluate(async () =>
            (await fetch("/api/v1/groups/30000000-0000-0000-0000-000000000002/members/20000000-0000-0000-0000-000000000004/remove",
                { method: "POST" })).status);
        assert.equal(revokeStatus, 204);
        const partnerContext = await browser.newContext();
        try {
            const partner = await partnerContext.newPage();
            await partner.goto("http://127.0.0.1:5187");
            await partner.locator("#persona").selectOption("partner");
            await partner.getByRole("button", { name: "Sign in as persona" }).click();
            await partner.getByRole("button", { name: "Sign out" }).waitFor();
            const referenceFields = await partner.evaluate(async () => {
                const response = await fetch("/api/v1/nodes/dependency-map");
                if (!response.ok) throw new Error(`Map request failed: ${response.status}`);
                const map = await response.json();
                return Object.keys(map.nodes.find(node => node.id === "40000000-0000-0000-0000-000000000001")).sort();
            });
            assert.deepEqual(referenceFields, ["effectiveStatus", "id", "name", "nodeKind"]);
            const pageResult = await partner.evaluate(async () => {
                const response = await fetch("/api/v1/nodes/dependency-map/page?kind=nodes");
                if (!response.ok) throw new Error(`Map page request failed: ${response.status}`);
                const result = await response.json();
                return {
                    fields: Object.keys(result.nodes.find(node => node.id === "40000000-0000-0000-0000-000000000001")).sort(),
                    edges: result.edges.length,
                    relationshipStatus: (await fetch("/api/v1/nodes/dependency-map/page?kind=relationships")).status,
                    invalidStatus: (await fetch("/api/v1/nodes/dependency-map/page?kind=invalid")).status
                };
            });
            assert.deepEqual(pageResult.fields, ["effectiveStatus", "id", "name", "nodeKind"]);
            assert.equal(pageResult.edges, 0);
            assert.equal(pageResult.relationshipStatus, 200);
            assert.equal(pageResult.invalidStatus, 400);
        } finally {
            await partnerContext.close();
        }

        const nodes = [
            { id: "10000000-0000-0000-0000-000000000001", name: "Readable provider", nodeKind: "TechComponent", effectiveStatus: "Degraded" },
            { id: "10000000-0000-0000-0000-000000000002", name: "Readable consumer", nodeKind: "UserApplication", effectiveStatus: "Healthy" },
            { id: "10000000-0000-0000-0000-000000000003", name: "Reference node", nodeKind: "BusinessService", effectiveStatus: "Healthy" }
        ];
        const edges = [{
            id: "20000000-0000-0000-0000-000000000001",
            providerNodeId: nodes[0].id, providerName: nodes[0].name, providerKind: nodes[0].nodeKind,
            consumerNodeId: nodes[1].id, consumerName: nodes[1].name, consumerKind: nodes[1].nodeKind,
            severity: 2, approvalStatus: 1, relationshipType: 1, requestDirection: 2,
            notes: null, networkProtocol: "HTTPS", networkPort: 443, encryptionRequirement: "Transport encryption", rowVersion: 1
        }, {
            id: "20000000-0000-0000-0000-000000000002",
            providerNodeId: nodes[2].id, providerName: nodes[2].name, providerKind: nodes[2].nodeKind,
            consumerNodeId: nodes[1].id, consumerName: nodes[1].name, consumerKind: nodes[1].nodeKind,
            severity: 1, approvalStatus: 0, relationshipType: 1, requestDirection: null,
            notes: null, networkProtocol: null, networkPort: null, rowVersion: 1
        }, {
            id: "20000000-0000-0000-0000-000000000003",
            providerNodeId: nodes[0].id, providerName: nodes[0].name, providerKind: nodes[0].nodeKind,
            consumerNodeId: nodes[2].id, consumerName: nodes[2].name, consumerKind: nodes[2].nodeKind,
            severity: 1, approvalStatus: 1, relationshipType: null, requestDirection: null,
            notes: null, networkProtocol: null, networkPort: null, rowVersion: 1
        }];
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify({ nodes, edges, isPartial: true })
        }));
        await page.goto("http://127.0.0.1:5187/dependencies");
        await page.getByRole("heading", { name: "Dependency map", exact: true }).waitFor();
        await page.getByText("This is not a complete view of your authorized inventory.", { exact: false }).waitFor();
        const focus = page.locator(".environment-focus h2");
        assert.equal(await focus.innerText(), "Readable provider");
        assert.equal(await page.locator(".dependency-map-canvas").count(), 0);
        await page.getByRole("group", { name: "Downstream consumers" }).getByRole("button", { name: /Readable consumer/ }).click();
        assert.equal(await focus.innerText(), "Readable consumer");
        assert.equal(await focus.evaluate(el => el === document.activeElement), true);
        assert.equal(await page.locator(".upstream .neighbor").count(), 1, "unapproved edge must not enter the neighborhood");
        await page.getByRole("button", { name: "Back one component" }).click();
        assert.equal(await focus.innerText(), "Readable provider");
        await page.getByRole("button", { name: "Degraded 1" }).click();
        assert.equal(await page.locator(".component-picker button").count(), 1);
        assert.equal(await page.locator(".downstream .neighbor").count(), 2);
        assert.match(await page.locator(".downstream .neighbor").filter({ hasText: "Readable consumer" }).innerText(), /Soft dependency/);
        const restricted = await page.locator(".downstream .neighbor").filter({ hasText: "Reference node" }).innerText();
        assert.match(restricted, /Relationship type unavailable/);
        assert.doesNotMatch(restricted, /Hard|Soft/);
        await page.getByLabel("Affected neighbors only").check();
        await page.getByText("No affected neighbors").waitFor();
        await page.getByRole("link", { name: "Trace all downstream" }).waitFor();
        await page.getByRole("button", { name: "Clear filters" }).click();
        assert.equal(await page.locator(".downstream .neighbor").count(), 2);
        await page.setViewportSize({ width: 320, height: 800 });
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
        const explorerAxe = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(explorerAxe.violations.map(v => v.id), []);
        await page.setViewportSize({ width: 1280, height: 720 });
        await page.getByLabel("Map scope").selectOption("overview");
        await page.getByRole("status").filter({ hasText: "3 visible nodes and 2 visible relationships" }).waitFor();
        await page.locator(".dependency-map-canvas canvas").first().waitFor();
        await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 3);
        await page.evaluate(() => { window.testMapGraph = document.querySelector(".dependency-map-canvas")._cyreg.cy; });
        await page.waitForFunction(ids =>
            window.testMapGraph.getElementById(ids[0]).data("lineStyle") === "dashed" &&
            window.testMapGraph.getElementById(ids[1]).empty() &&
            window.testMapGraph.getElementById(ids[2]).data("lineStyle") === "dotted" &&
            window.testMapGraph.getElementById(ids[0]).data("label") === "", edges.map(edge => edge.id));
        await page.getByRole("button", { name: "Fit map" }).click();
        await page.getByRole("button", { name: "Zoom in" }).click();
        await page.getByRole("button", { name: "Zoom out" }).click();
        const nodeTable = page.getByRole("region", { name: "Dependency map nodes" });
        const edgeTable = page.getByRole("region", { name: "Dependency map relationships" });
        await page.evaluate(id => window.testMapGraph.getElementById(id).emit("tap"), nodes[0].id);
        await page.getByRole("heading", { name: "Selected node: Readable provider" }).waitFor({ timeout: 5000 });
        await nodeTable.getByRole("button", { name: "Select Readable consumer" }).focus();
        await page.keyboard.press("Enter");
        await page.getByRole("heading", { name: "Selected node: Readable consumer" }).waitFor();
        await page.waitForFunction(() => document.activeElement?.textContent === "Selected node: Readable consumer", null, { timeout: 5000 });
        await edgeTable.getByText("Readable provider → Readable consumer", { exact: true }).waitFor();
        await edgeTable.getByText("Depends on; Soft", { exact: true }).waitFor();
        assert.equal(await edgeTable.getByText("Proposed", { exact: true }).count(), 0);
        assert.equal(await edgeTable.getByRole("columnheader", { name: "Approval" }).count(), 0);
        await page.evaluate(() => {
            Object.defineProperty(document, "hidden", { configurable: true, value: true });
            document.dispatchEvent(new Event("visibilitychange"));
        });
        const visibilityRefresh = page.waitForRequest(request =>
            new URL(request.url()).pathname === "/api/v1/nodes/dependency-map");
        await page.evaluate(() => {
            Object.defineProperty(document, "hidden", { configurable: true, value: false });
            document.dispatchEvent(new Event("visibilitychange"));
        });
        await visibilityRefresh;
        await page.getByRole("heading", { name: "Selected node: Readable consumer" }).waitFor();

        await page.getByLabel("Graph lens").selectOption("network");
        await page.waitForFunction(({ edgeId, source, target }) => {
            const edge = window.testMapGraph.getElementById(edgeId);
            return edge.data("source") === source && edge.data("target") === target;
        }, { edgeId: edges[0].id, source: nodes[1].id, target: nodes[0].id });
        assert.equal(await page.evaluate(id => window.testMapGraph.getElementById(id).data("lineStyle"), edges[0].id),
            "solid", "network traffic should not use the soft dependency propagation style");
        await edgeTable.getByText("Readable consumer → Readable provider", { exact: true }).waitFor();
        await edgeTable.getByText("HTTPS", { exact: true }).waitFor();
        await edgeTable.getByText("443", { exact: true }).waitFor();
        await edgeTable.getByText("Transport encryption", { exact: true }).waitFor();
        assert.match(await page.evaluate(id => window.testMapGraph.getElementById(id).data("label"), edges[0].id), /Transport encryption/);
        assert.ok(await edgeTable.getByText("Not available at your access level", { exact: true }).count() > 0);
        edges[0].encryptionRequirement = null;
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await edgeTable.getByText("Not recorded", { exact: true }).waitFor();
        assert.equal(await edgeTable.getByText("Transport encryption").count(), 0);
        const accessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(accessibility.violations.map(item => item.id), []);

        await page.getByLabel("Search visible node names").fill("consumer");
        assert.equal(await nodeTable.getByRole("row").count(), 2);
        await page.waitForFunction(() => window.testMapGraph.nodes().length === 1 && window.testMapGraph.edges().length === 0);
        await page.getByText("No visible relationships match the current filters.").waitFor();
        const contextToggle = page.getByLabel("Include immediate neighbors");
        await contextToggle.check();
        await page.waitForFunction(() => window.testMapGraph.nodes().length === 2 && window.testMapGraph.edges().length === 1);
        assert.equal(await nodeTable.getByText("Reference node").count(), 0, "proposed links cannot add context");
        await contextToggle.uncheck();
        await page.getByLabel("Search visible node names").fill("provider");
        assert.equal(await page.getByRole("heading", { name: "Selected node: Readable consumer" }).count(), 0);
        await page.getByRole("button", { name: "Reset filters" }).click();
        assert.equal(await nodeTable.getByRole("row").count(), 4);
        await page.getByLabel("Filter by effective status").selectOption("Degraded");
        assert.equal(await nodeTable.getByRole("row").count(), 2);
        await page.getByRole("button", { name: "Reset filters" }).click();
        await page.unroute("**/api/v1/nodes/dependency-map");
        const hostingEdges = [
            { ...edges[0], relationshipType: 2, severity: 1, requestDirection: 0 },
            { ...edges[1], relationshipType: 2, approvalStatus: 1, requestDirection: 0 },
            { ...edges[2], relationshipType: 2, requestDirection: null }
        ];
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify({ nodes, edges: hostingEdges, isPartial: false })
        }));
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.waitForFunction(({ host, hosted, primary, extra, reference }) => {
            const graph = document.querySelector(".dependency-map-canvas")?._cyreg?.cy;
            return graph?.getElementById(hosted).parent().id() === host &&
                graph.getElementById(primary).hasClass("boundary") &&
                !graph.getElementById(extra).hasClass("boundary") &&
                !graph.getElementById(reference).hasClass("boundary");
        }, { host: nodes[0].id, hosted: nodes[1].id, primary: edges[0].id, extra: edges[1].id, reference: edges[2].id });
        const bounds = await page.evaluate(({ host, hosted }) => {
            const graph = document.querySelector(".dependency-map-canvas")._cyreg.cy;
            const parent = graph.getElementById(host);
            return {
                host: parent.boundingBox({ includeLabels: false }),
                hosted: graph.getElementById(hosted).boundingBox({ includeLabels: false }),
                border: parent.style("border-width")
            };
        }, { host: nodes[0].id, hosted: nodes[1].id });
        assert.ok(bounds.host.x1 < bounds.hosted.x1 && bounds.host.x2 > bounds.hosted.x2 &&
            bounds.host.y1 < bounds.hosted.y1 && bounds.host.y2 > bounds.hosted.y2,
            `Hosting boundary must visually surround its child: ${JSON.stringify(bounds)}`);
        assert.ok(parseFloat(bounds.border) > 0, "Hosting boundary must have a visible border");
        if (process.env.ACCORD_HOSTING_SCREENSHOT)
            await page.locator(".dependency-map-canvas").screenshot({ path: process.env.ACCORD_HOSTING_SCREENSHOT });
        assert.equal(await page.evaluate(id => window.testMapGraph.getElementById(id).style("shape"), nodes[2].id), "ellipse");
        await page.evaluate(id => window.testMapGraph.getElementById(id).emit("tap"), nodes[1].id);
        await page.getByRole("heading", { name: "Selected node: Readable consumer" }).waitFor();
        await page.unroute("**/api/v1/nodes/dependency-map");
        const nestedNodes = ["Cloud", "Network", "Server", "IIS", "Web application"].map((name, index) => ({
            id: `90000000-0000-0000-0000-${String(index).padStart(12, "0")}`,
            name, nodeKind: "TechComponent", effectiveStatus: "Healthy"
        }));
        const nestedEdges = [[1, 2], [2, 3], [3, 4], [0, 4]].map(([host, hosted], index) => ({
            id: `91000000-0000-0000-0000-${String(index).padStart(12, "0")}`,
            providerNodeId: nestedNodes[host].id, providerName: nestedNodes[host].name, providerKind: "TechComponent",
            consumerNodeId: nestedNodes[hosted].id, consumerName: nestedNodes[hosted].name, consumerKind: "TechComponent",
            severity: 1, approvalStatus: 1, relationshipType: 2, requestDirection: 0
        }));
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({
            status: 200, json: { nodes: nestedNodes, edges: nestedEdges, isPartial: false }
        }));
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.waitForFunction(ids => {
            const graph = document.querySelector(".dependency-map-canvas")?._cyreg?.cy;
            return graph?.getElementById(ids[2]).parent().id() === ids[1] &&
                graph.getElementById(ids[3]).parent().id() === ids[2] &&
                graph.getElementById(ids[4]).parent().id() === ids[3];
        }, nestedNodes.map(node => node.id));
        assert.equal(await page.evaluate(id => window.testMapGraph.getElementById(id).hasClass("boundary"), nestedEdges[3].id), false);
        if (process.env.ACCORD_HOSTING_ONLY === "1") return;
        await page.unroute("**/api/v1/nodes/dependency-map");
        const largeNodes = Array.from({ length: 151 }, (_, index) => ({
            id: `30000000-0000-0000-0000-${String(index).padStart(12, "0")}`,
            name: index === 150 ? "Excluded service" : `Large service ${index}`,
            nodeKind: "UserApplication", effectiveStatus: "Healthy"
        }));
        const largeHosting = [{
            id: "30000000-0000-0000-1000-000000000001",
            providerNodeId: largeNodes[0].id, providerName: largeNodes[0].name, providerKind: largeNodes[0].nodeKind,
            consumerNodeId: largeNodes[1].id, consumerName: largeNodes[1].name, consumerKind: largeNodes[1].nodeKind,
            severity: 1, approvalStatus: 1, relationshipType: 2, requestDirection: 0
        }];
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify({ nodes: largeNodes, edges: largeHosting, isPartial: false })
        }));
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 151);
        assert.equal(await page.evaluate(id => window.testMapGraph.getElementById(id).parent().id(), largeNodes[1].id), largeNodes[0].id);
        assert.equal(await nodeTable.getByRole("row").count(), 152);
        await page.getByLabel("Search visible node names").fill("Large service");
        await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 150);
        await page.getByLabel("Search visible node names").fill("");
        await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 151);
        await page.getByLabel("Map scope").selectOption("explore");
        await page.getByRole("heading", { name: "Components (151)" }).waitFor();
        assert.equal(await page.locator(".component-picker button").count(), 12);
        await page.getByLabel("Find a component").fill("Excluded service");
        assert.equal(await focus.innerText(), "Excluded service");
        await page.getByLabel("Map scope").selectOption("overview");
        await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 151);
        await page.unroute("**/api/v1/nodes/dependency-map");
        const boundaryNodes = Array.from({ length: 41 }, (_, index) => ({
            id: `40000000-0000-0000-0000-${String(index).padStart(12, "0")}`,
            name: index === 40 ? "Excluded service" : `Boundary service ${index}`,
            nodeKind: "UserApplication", effectiveStatus: "Healthy"
        }));
        const boundaryEdges = [];
        for (let source = 0; source < 20; source++) {
            for (let target = 20; target < 40; target++) {
                boundaryEdges.push({
                    id: `50000000-0000-0000-0000-${String(boundaryEdges.length).padStart(12, "0")}`,
                    providerNodeId: boundaryNodes[source].id, providerName: boundaryNodes[source].name,
                    consumerNodeId: boundaryNodes[target].id, consumerName: boundaryNodes[target].name,
                    severity: 1, approvalStatus: 1, relationshipType: 1, requestDirection: 0
                });
            }
        }
        boundaryEdges.push({
            id: "50000000-0000-0000-0000-000000000400",
            providerNodeId: boundaryNodes[0].id, providerName: boundaryNodes[0].name,
            consumerNodeId: boundaryNodes[40].id, consumerName: boundaryNodes[40].name,
            severity: 1, approvalStatus: 1, relationshipType: 1, requestDirection: 0
        });
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({
            status: 200, contentType: "application/json",
            body: JSON.stringify({ nodes: boundaryNodes, edges: boundaryEdges, isPartial: false })
        }));
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.waitForFunction(() => {
            const graph = document.querySelector(".dependency-map-canvas")?._cyreg?.cy;
            return graph?.nodes().length === 41 && graph.edges().length === 401;
        }, null, { timeout: 20000 });
        await page.getByLabel("Search visible node names").fill("Boundary service");
        await page.waitForFunction(() => {
            const graph = document.querySelector(".dependency-map-canvas")?._cyreg?.cy;
            return graph?.nodes().length === 40 && graph.edges().length === 400;
        }, null, { timeout: 10000 });
        await page.getByLabel("Search visible node names").fill("");
        await page.unroute("**/api/v1/nodes/dependency-map");
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify({ nodes, edges, isPartial: true })
        }));
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 3);
        await page.setViewportSize({ width: 320, height: 800 });
        await page.waitForFunction(() => document.documentElement.scrollWidth <= innerWidth, null, { timeout: 5000 });

        await page.route("**/graphInterop*.js", route => route.fulfill({ status: 503 }));
        await page.reload();
        await page.getByRole("heading", { name: "Dependency map", exact: true }).waitFor();
        await page.getByLabel("Map scope").selectOption("overview");
        await page.getByText("The diagram could not be displayed.", { exact: false }).waitFor({ timeout: 8000 });
        await page.getByRole("region", { name: "Dependency map nodes" })
            .getByRole("cell", { name: "Readable provider", exact: true }).waitFor();
        await page.unroute("**/graphInterop*.js");
        await page.reload();
        await page.getByLabel("Map scope").selectOption("overview");
        await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 3);
        await page.evaluate(() => { window.testMapGraph = document.querySelector(".dependency-map-canvas")._cyreg.cy; });
        await page.unroute("**/api/v1/nodes/dependency-map");
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({ status: 503 }));
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.getByRole("alert").waitFor();
        assert.ok(await nodeTable.getByText("Readable provider").count() > 0);
        await page.unroute("**/api/v1/nodes/dependency-map");
        await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({ status: 403 }));
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.getByRole("alert").waitFor();
        assert.equal(await page.getByText("Readable provider").count(), 0);
        await page.waitForFunction(() => window.testMapGraph.destroyed());
        let pageFailure = 0;
        await page.route(/\/api\/v1\/nodes\/dependency-map\/page\?/, route => {
            if (pageFailure) return route.fulfill({ status: pageFailure });
            const query = new URL(route.request().url()).searchParams;
            const second = query.has("after");
            const isNodes = query.get("kind") === "nodes";
            const result = isNodes
                ? { nodes: [second ? nodes[1] : nodes[0]], edges: [], nextCursor: second ? null : nodes[0].id }
                : second
                    ? { nodes: [nodes[0], nodes[2]], edges: [edges[2]], nextCursor: null }
                    : { nodes: [nodes[0], nodes[1]], edges: [edges[0]], nextCursor: edges[0].id };
            return route.fulfill({ status: 200, json: result });
        });
        await page.getByLabel("Map scope").selectOption("relationships");
        await page.getByText("Relationship pages include both visible endpoints", { exact: false }).waitFor();
        await nodeTable.getByRole("cell", { name: "Readable consumer", exact: true }).waitFor();
        const nextPage = page.getByRole("button", { name: "Next page" });
        const previousPage = page.getByRole("button", { name: "Previous page" });
        assert.equal(await previousPage.isDisabled(), true);
        await nextPage.click();
        await nodeTable.getByRole("cell", { name: "Reference node", exact: true }).waitFor();
        assert.equal(await nextPage.isDisabled(), true);
        await previousPage.click();
        await nodeTable.getByRole("cell", { name: "Readable consumer", exact: true }).waitFor();
        await page.getByLabel("Map scope").selectOption("nodes");
        await page.getByText("Node pages include all visible nodes", { exact: false }).waitFor();
        await nodeTable.getByRole("cell", { name: "Readable provider", exact: true }).waitFor();
        await nextPage.click();
        await nodeTable.getByRole("cell", { name: "Readable consumer", exact: true }).waitFor();
        assert.equal(await nextPage.isDisabled(), true);
        const pagedAccessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(pagedAccessibility.violations.map(item => item.id), []);
        await previousPage.click();
        await nodeTable.getByRole("cell", { name: "Readable provider", exact: true }).waitFor();
        pageFailure = 503;
        await nextPage.click();
        await page.getByRole("alert").waitFor();
        assert.equal(await nodeTable.count(), 0, "a failed page change must not display the previous page as current");
        pageFailure = 0;
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await nodeTable.getByRole("cell", { name: "Readable consumer", exact: true }).waitFor();
        pageFailure = 403;
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.getByRole("alert").waitFor();
        assert.equal(await nodeTable.count(), 0, "expired access must clear the current page");
        await page.goto("http://127.0.0.1:5187/inventory");
        await page.getByRole("heading", { name: "Inventory items" }).waitFor();
        assert.deepEqual(pageErrors, []);
        console.log("Dependency map browser smoke checks passed.");
    } finally {
        await context.close();
        await browser.close();
    }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
