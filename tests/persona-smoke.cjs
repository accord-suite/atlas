const assert = require("node:assert/strict");
const { chromium } = require("playwright-core");

const origin = "http://127.0.0.1:5187";
const provider = "40000000-0000-0000-0000-000000000002";
const consumer = "40000000-0000-0000-0000-000000000003";
const incidentTitle = "Registration interruption";
const latest = "Checking recovery";
const inventoryOnly = process.env.ACCORD_INVENTORY_MAP_ONLY === "1";
const campus = number => `41000000-0000-0000-0000-${String(number).padStart(12, "0")}`;

async function seed(api) {
    async function post(path, data, status = 201) {
        const response = await api.post(`${origin}/api/v1/${path}`, { headers: { Origin: origin }, data });
        assert.equal(response.status(), status, await response.text());
        if (status !== 204) return response.json();
    }
    async function connect(from, to) {
        const edge = await post(`nodes/${to}/dependencies`, { providerNodeId: from });
        await post(`nodes/${to}/dependencies/${edge.id}/approval`, { approvalStatus: 1 }, 204);
    }
    await connect(provider, consumer);
    if (inventoryOnly) {
        await connect(campus(1), campus(2));
        await connect(campus(2), consumer);
        await connect(campus(3), consumer);
        await connect(campus(1), campus(4));
    }
    const incident = await post("outages", {
        title: incidentTitle, type: 2, severity: 3, frequency: 3,
        startsAt: new Date(Date.now() - 60000).toISOString(), affectedNodeIds: [provider]
    });
    for (const message of ["Investigating interruption", latest])
        await post(`outages/${incident.id}/updates`, { message }, 200);
    if (inventoryOnly) return;
    await post("governance/campaigns", {
        title: "Campus review", dueDate: new Date(Date.now() + 86400000).toISOString().slice(0, 10)
    });
}

async function inventoryJourney(page, role) {
    const grid = page.getByRole("region", { name: "Inventory results" });
    await page.locator('#app-navigation a[href="/inventory"]').click();
    await grid.waitFor();
    const search = page.locator("#inventory-search");
    const rows = grid.locator("tbody tr");
    await search.fill(" public   FACULTY ");
    assert.match(await rows.innerText(), /Demo public application/);
    await search.fill("internal partner");
    await page.getByText("No visible items match the current filters.").waitFor();
    await search.fill("partner public");
    await page.getByRole("button", { name: "Outage 2" }).click();
    assert.equal(await page.locator("#inventory-status").inputValue(), "Outage");
    assert.equal(await rows.count(), 1);
    await search.clear();
    assert.equal(await rows.count(), 2);
    const queue = page.getByLabel("Work queue");
    await queue.selectOption("unassigned");
    assert.match(await rows.innerText(), /Demo internal application/);
    await queue.selectOption("review");
    assert.match(await rows.innerText(), /Demo public application.*Pending review/s);
    await page.getByRole("button", { name: "Clear filters" }).click();
    assert.equal(await queue.inputValue(), "");
    const pages = page.getByRole("navigation", { name: "Inventory pages" });
    await search.fill("faculty");
    await pages.getByRole("button", { name: "Next" }).click();
    await grid.getByRole("link", { name: "Demo public application", exact: true }).click();
    await page.locator("#details-heading").waitFor();
    const diagram = page.getByRole("region", { name: "Direct dependency graph" });
    const zoom = () => diagram.locator(".dependency-map-canvas").evaluate(el => el._cyreg.cy.zoom());
    await diagram.getByRole("button", { name: "Fit map" }).click();
    const original = await zoom();
    await diagram.getByRole("button", { name: "Zoom out" }).press("Enter");
    assert.ok(await zoom() < original);
    const reduced = await zoom();
    await page.locator("#inventory-dependencies > summary").click();
    const dependencies = page.locator("#inventory-dependencies");
    const connected = dependencies.getByRole("searchbox");
    assert.equal(await dependencies.locator("li a").count(), 3);
    await connected.fill("SERVICE 02");
    assert.equal(await dependencies.locator("li a").innerText(), "Campus service 02");
    await connected.fill("public");
    await dependencies.getByText("No matching upstream providers.").waitFor();
    await connected.clear();
    assert.equal(await dependencies.locator("li a").count(), 3);
    assert.equal(await zoom(), reduced);
    await diagram.getByRole("button", { name: "Fit map" }).click();
    assert.equal(await zoom(), original);
    await page.getByRole("link", { name: "Back to inventory" }).click();
    assert.equal(await search.inputValue(), "faculty");
    assert.match(await pages.innerText(), /Page 2 of 2/);
    await search.fill("public");
    assert.match(await pages.innerText(), /Page 1 of 1/);
    await grid.getByRole("link", { name: "Map for Demo public application" }).press("Enter");
    await page.waitForURL(`**/dependencies?focus=${consumer}`);
    const focus = page.locator(".environment-focus h2");
    assert.equal(await focus.innerText(), "Demo public application");
    const neighbors = page.getByLabel("Filter neighbors");
    const upstream = page.locator(".upstream .neighbor");
    assert.equal(await upstream.count(), 3);
    await neighbors.fill("service 02");
    assert.match(await upstream.innerText(), /Campus service 02/);
    const affected = page.getByLabel("Affected neighbors only");
    await affected.check();
    await page.getByText("No matching neighbors").waitFor();
    assert.equal(await focus.innerText(), "Demo public application");
    await affected.uncheck();
    await upstream.click();
    assert.equal(await neighbors.inputValue(), "");
    assert.equal(await focus.innerText(), "Campus service 02");
    const picker = page.locator(".component-picker button");
    assert.match(await picker.first().innerText(), /Demo internal application/);
    const order = page.getByLabel("Order components");
    await order.selectOption("consumers");
    assert.match(await picker.first().innerText(), /Campus service 01.*2 direct downstream/s);
    assert.equal(await focus.innerText(), "Campus service 02");
    await order.selectOption("name");
    assert.match(await picker.nth(1).innerText(), /Campus service 02/);
    const scope = page.getByLabel("Map scope");
    await scope.selectOption("overview");
    await page.getByRole("heading", { name: "Selected node: Campus service 02" }).waitFor();
    await page.waitForFunction(id => document.querySelector(".dependency-map-canvas")?._cyreg?.cy
        ?.getElementById(id).selected(), campus(2));
    await page.getByRole("button", { name: "Select Demo internal application" }).press("Enter");
    await page.getByRole("heading", { name: "Selected node: Demo internal application" }).waitFor();
    await scope.selectOption("explore");
    assert.equal(await focus.innerText(), "Demo internal application");
    await page.locator(".downstream .neighbor").click();
    await page.getByRole("link", { name: "Trace all upstream" }).click();
    const trace = page.getByRole("region", { name: "Dependency map nodes" });
    const traceRows = trace.locator("tbody tr");
    await trace.waitFor();
    assert.equal(await traceRows.count(), 5);
    assert.match(await traceRows.first().innerText(), /Demo public application.*Starting point/s);
    assert.match(await traceRows.last().innerText(), /Campus service 01.*2 hops/s);
    await page.getByLabel("Direct connections only").check();
    assert.equal(await traceRows.count(), 4);
    assert.equal(await trace.getByText("Direct", { exact: true }).count(), 3);
    await page.getByRole("link", { name: "Trace downstream instead" }).click();
    await page.waitForURL(`**/inventory/${consumer}/dependency-map/downstream`);
    await trace.waitFor();
    assert.equal(await traceRows.count(), 1);
    await page.getByRole("link", { name: "Trace upstream instead" }).click();
    await trace.waitFor();
    assert.equal(await traceRows.count(), 5);
    const mapSearch = page.locator("#map-search");
    await mapSearch.fill("service 01");
    assert.equal(await traceRows.count(), 1);
    await page.getByLabel("Include immediate neighbors").check();
    assert.equal(await traceRows.count(), 2);
    assert.match(await traceRows.filter({ hasText: "Neighbor" }).innerText(), /Campus service 02/);
    await page.waitForFunction(() => {
        const graph = document.querySelector(".dependency-map-canvas")?._cyreg?.cy;
        return graph?.nodes().length === 2 && graph.edges().length === 1;
    });
    await page.getByLabel("Direct connections only").check();
    await page.getByText("No visible nodes match the current filters.").waitFor();
    await page.getByRole("button", { name: "Reset filters" }).click();
    assert.equal(await traceRows.count(), 5);
    assert.equal(await page.getByLabel("Include immediate neighbors").isChecked(), false);
    await page.setViewportSize({ width: 320, height: 800 });
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
}

async function exercise(browser, role) {
    const context = await browser.newContext();
    const page = await context.newPage();
    const errors = [];
    page.on("pageerror", error => errors.push(error.message));
    const go = path => page.locator(`#app-navigation a[href="${path}"]`).click();
    const manager = role === "admin" || role === "analyst";
    const responder = role === "admin" || role === "incident";
    try {
        await page.goto(origin);
        await page.locator("#persona").selectOption(role);
        await page.getByRole("button", { name: "Sign in as persona" }).click();
        await page.getByRole("button", { name: "Sign out" }).waitFor();
        if (role === "admin") await seed(context.request);
        if (inventoryOnly) {
            await inventoryJourney(page, role);
            assert.deepEqual(errors, []);
            console.log(`${role}: inventory and maps passed`);
            return;
        }
        assert.equal(await page.locator('#app-navigation a[href="/governance"]').count(), manager ? 1 : 0);
        await go("/operations");
        await page.getByRole("link", { name: "Owned services", exact: true }).click();
        await page.waitForURL("**/operations#dashboard");
        const handoff = page.locator(".handoff");
        await handoff.getByText(latest, { exact: false }).waitFor();
        assert.doesNotMatch(await handoff.innerText(), /Investigating/);
        await handoff.getByRole("link", { name: incidentTitle }).click();
        await page.locator("#outage-details").waitFor();
        assert.equal(await page.getByRole("button", { name: "Add timeline update" }).count(), responder ? 1 : 0);
        await go("/triage");
        const rows = page.locator("#triage tbody tr");
        await rows.filter({ hasText: "Demo public application" }).first().waitFor();
        await page.getByLabel("Missing owner email").check();
        assert.equal(await rows.filter({ hasText: "Demo public application" }).count(), 0);
        await page.locator("#operations-search").fill("internal");
        assert.equal(await rows.count(), 1);
        await rows.getByRole("button").click();
        await page.locator("#service-details-heading").waitFor();
        await page.locator(".impact-details > summary").click();
        await page.locator(".impact-details").getByRole("link", { name: incidentTitle }).click();
        assert.equal(await page.locator("#outage-details").innerText(), incidentTitle);
        assert.equal(await page.locator("#outage-update").count(), responder ? 1 : 0);
        await page.locator(`main a[href="/inventory/${consumer}"]`).first().click();
        const sections = page.getByRole("navigation", { name: "Inventory record sections" });
        await sections.getByRole("link", { name: "Outages" }).click();
        await page.waitForURL(`**/inventory/${consumer}#inventory-outages`);
        await page.locator("#inventory-outages").getByRole("link", { name: incidentTitle }).waitFor();
        await sections.getByRole("link", { name: "Dependencies" }).click();
        await page.locator("#inventory-dependencies[open]").waitFor();
        if (manager) {
            const edit = page.getByRole("link", { name: "Edit item" });
            await edit.click();
            await page.locator("#inventory-edit[open] > summary").click();
            await edit.click();
            await page.locator("#inventory-edit[open]").waitFor();
        }
        await go("/outages");
        const search = page.locator("#outage-search");
        await search.fill("demo internal");
        const view = page.getByRole("button", { name: `View details for ${incidentTitle}` });
        await view.waitFor();
        await search.fill("Demo public application");
        await page.locator("#outage-status").selectOption("Active");
        await page.locator("#outage-type-filter").selectOption("Planned");
        await page.getByText("No visible outages match the current filters.").waitFor();
        await page.locator("#outage-type-filter").selectOption("Unplanned");
        await view.click();
        await page.locator("#outage-details").waitFor();
        const impact = page.getByRole("list", { name: "Matching impacts" });
        const scope = page.getByLabel("Impact path");
        await scope.selectOption({ label: "Direct (1)" });
        assert.equal(await impact.getByRole("link").innerText(), "Demo internal application");
        await page.locator("#impact-search").fill("public");
        await page.getByText("No matching visible impacts.").waitFor();
        await scope.selectOption({ label: "Propagated (1)" });
        assert.equal(await impact.getByRole("link").innerText(), "Demo public application");
        await page.getByRole("button", { name: "Back to outages" }).click();
        assert.equal(await search.inputValue(), "Demo public application");
        await page.getByRole("button", { name: "Clear filters" }).click();
        assert.equal(await page.locator("#outage-type-filter").inputValue(), "");
        await go("/inventory");
        await page.locator("#inventory-sort").selectOption("status");
        const inventory = page.getByRole("region", { name: "Inventory results" });
        assert.equal(await inventory.locator("tbody tr").first().locator("td").first().innerText(), "Demo internal application");
        await page.locator("#inventory-status").selectOption("affected");
        assert.equal(await inventory.locator("tbody tr").count(), 2);
        await inventory.getByRole("link", { name: "Outage status for Demo public application" }).click();
        await page.locator("#component-history-heading").waitFor();
        await go(manager ? "/governance" : "/attestations");
        await page.locator("#reviews-heading").waitFor();
        if (manager || role === "partner") {
            const campaign = page.getByRole("link", { name: "Campus review", exact: true });
            const progress = role === "partner" ? "0 / 2" : role === "analyst" ? "1 / 3" : "0 / 3";
            assert.ok((await campaign.locator("..").innerText()).includes(`${progress} reviewed`));
            const queue = page.locator("#review-queue");
            const reviews = page.getByRole("list", { name: "Matching reviews" });
            const recommendations = page.getByRole("link", { name: "Recommendations for Campus review: 1" });
            if (role === "analyst") {
                await recommendations.click();
                assert.equal(await queue.inputValue(), "recommendations");
                assert.equal(await reviews.getByRole("link").innerText(), "Demo public application");
                await reviews.getByText("Needs update", { exact: true }).waitFor();
            } else {
                assert.equal(await recommendations.count(), 0);
                await campaign.click();
            }
            await queue.selectOption("mine");
            if (manager) {
                await page.getByText("No matching reviews.").waitFor();
                await queue.selectOption("pending");
                await page.locator("#review-search").fill("internal");
                assert.equal(await reviews.getByRole("link").innerText(), "Demo internal application");
                assert.equal(await reviews.getByRole("button").count(), 0);
            } else {
                assert.equal(await reviews.getByRole("button").count(), 2);
                await reviews.getByRole("button", { name: "Review Demo public application" }).click();
                await page.locator("#decision").selectOption("NeedsUpdate");
                assert.ok(await queue.isDisabled());
                await page.getByRole("button", { name: "Submit review" }).click();
                await page.getByText("Review submitted.").waitFor();
                assert.equal(await reviews.getByRole("button").count(), 1);
                await queue.selectOption("reviewed");
                await reviews.getByText("Needs update", { exact: true }).waitFor();
                await page.getByRole("link", { name: "All campaigns" }).click();
                await recommendations.click();
                assert.equal(await reviews.getByRole("link").innerText(), "Demo public application");
            }
        } else {
            await page.getByText("No reviews assigned to you.").waitFor();
            assert.equal(await page.getByRole("link", { name: "Campus review" }).count(), 0);
        }
        await go("/dependencies");
        await page.getByLabel("Affected neighbors only").check();
        const downstream = page.locator(".downstream .neighbor");
        assert.match(await downstream.innerText(), /Hard dependency.*Outage/);
        await downstream.click();
        assert.equal(await page.locator(".environment-focus h2").innerText(), "Demo public application");
        await page.getByRole("link", { name: "Open inventory record" }).click();
        await page.locator("#details-heading").waitFor();
        await page.getByRole("link", { name: "Explore neighborhood" }).click();
        await page.waitForURL(`**/dependencies?focus=${consumer}`);
        const focused = page.locator(".environment-focus h2");
        assert.equal(await focused.innerText(), "Demo public application");
        await page.locator(".upstream .neighbor").click();
        await page.getByRole("button", { name: "Refresh dependency map" }).click();
        await page.locator("#map-scope:enabled").waitFor();
        assert.equal(await focused.innerText(), "Demo internal application");
        if (role === "desk") {
            await page.goto(`${origin}/dependencies?focus=00000000-0000-0000-0000-000000000000`);
            await page.getByRole("link", { name: "Explore visible components" }).waitFor();
            assert.equal(await focused.count(), 0);
        }
        await go("/operations");
        await page.getByRole("link", { name: "Layered flow" }).click();
        await page.locator("#flow-search").fill("public");
        await page.locator("#flow-health").selectOption("Healthy");
        assert.equal(await page.locator("#graph-service option").count(), 1);
        await page.locator("#flow-health").selectOption("Outage");
        assert.equal(await page.locator("#graph-service option").count(), 2);
        await page.locator("#graph-service").selectOption(consumer);
        const diagram = page.getByRole("region", { name: "Dependency flow diagram" });
        const card = diagram.getByRole("link", { name: "Explore Demo internal application: Outage" });
        await card.waitFor();
        const width = () => diagram.locator("svg").evaluate(el => el.getBoundingClientRect().width);
        const original = await width();
        await page.getByRole("button", { name: "Zoom in" }).click();
        assert.equal(await width(), original * 1.25);
        await page.getByRole("button", { name: "Reset zoom" }).click();
        assert.equal(await width(), original);
        await page.setViewportSize({ width: 360, height: 800 });
        await page.getByRole("button", { name: "Fit width" }).click();
        assert.ok(await diagram.evaluate(el => el.scrollWidth <= el.clientWidth));
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
        await page.getByRole("button", { name: "Reset zoom" }).click();
        await page.setViewportSize({ width: 1280, height: 720 });
        if (role === "desk") await card.click();
        else await card.press("Enter");
        await page.waitForURL(`**/dependencies?focus=${provider}`);
        assert.equal(await focused.innerText(), "Demo internal application");
        assert.deepEqual(errors, []);
        console.log(`${role}: passed`);
    } catch (error) {
        console.error(role, page.url(), await page.locator("main").innerText().then(text => text.slice(0, 500)));
        throw error;
    } finally { await context.close(); }
}

async function main() {
    const browser = await chromium.launch(process.env.ACCORD_BROWSER_PATH
        ? { executablePath: process.env.ACCORD_BROWSER_PATH }
        : { channel: process.env.ACCORD_BROWSER_CHANNEL || "msedge" });
    try {
        for (const role of ["admin", "partner", "analyst", "incident", "desk"]) await exercise(browser, role);
        console.log("All five persona workflows passed.");
    } finally { await browser.close(); }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
