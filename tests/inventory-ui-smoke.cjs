const assert = require("node:assert/strict");
const { chromium } = require("playwright-core");
const AxeBuilder = require("@axe-core/playwright").default;

const launchOptions = process.env.ACCORD_BROWSER_PATH
    ? { executablePath: process.env.ACCORD_BROWSER_PATH }
    : { channel: process.env.ACCORD_BROWSER_CHANNEL || "msedge" };

async function verifyOperationalIncidentTimeline(page) {
    const selected = "40000000-0000-0000-0000-000000000001";
    const selectedImpact = { id: selected, name: "Demo restricted application", nodeKind: "UserApplication",
        impactStatus: "Degraded", isDirectlyAffected: false };
    const event = (id, title, affectedNodes, updates) => ({
        id, title, description: null, type: "Unplanned", severity: "Minor", frequency: "Rare",
        status: "Active", startsAt: "2025-01-01T10:00:00Z", endsAt: null,
        createdAt: "2025-01-01T10:00:00Z", resolvedAt: null, rowVersion: 1, affectedNodes, updates
    });
    const events = [
        event("70000000-0000-0000-0000-000000000001", "Fictional network incident",
            [selectedImpact, { id: "70000000-0000-0000-0000-000000000003", name: "Visible direct service",
                nodeKind: "BusinessService", impactStatus: "Outage", isDirectlyAffected: true }],
            [{ id: "70000000-0000-0000-0000-000000000004", message: "Later update", createdAt: "2025-01-01T12:00:00Z", createdBy: "Responder" },
                { id: "70000000-0000-0000-0000-000000000005", message: "Earlier update", createdAt: "2025-01-01T11:00:00Z", createdBy: "Responder" }]),
        event("70000000-0000-0000-0000-000000000002", "Fictional incident without updates", [selectedImpact], [])
    ];
    const requestPath = `/api/v1/outages/${events[0].id}/health-check-requests`;
    for (const [persona, expected] of [["desk", 404], ["partner", 403]]) {
        const roleContext = await page.context().browser().newContext();
        try {
            const signIn = await roleContext.request.post("http://127.0.0.1:5187/api/demo/session", {
                headers: { Origin: "http://127.0.0.1:5187" }, data: { personaId: persona }
            });
            assert.equal(signIn.status(), 200);
            assert.equal((await roleContext.request.get(`http://127.0.0.1:5187${requestPath}`)).status(), expected);
        } finally {
            await roleContext.close();
        }
    }
    let responseFailure = 0;
    await page.route(`**${requestPath}`, route => responseFailure
        ? route.fulfill({ status: responseFailure })
        : route.fulfill({ status: 200, json: [
            { id: "80000000-0000-0000-0000-000000000001", outageId: events[0].id, outageTitle: events[0].title,
                nodeId: selected, nodeName: "Demo restricted application", requestedAt: "2025-01-01T10:00:00Z",
                result: 2, comments: "Recovery still failing", rowVersion: 1, respondedBy: "Owner",
                respondedAt: "2025-01-01T11:00:00Z" },
            { id: "80000000-0000-0000-0000-000000000002", outageId: events[0].id, outageTitle: events[0].title,
                nodeId: selected, nodeName: "Demo restricted application", requestedAt: "2025-01-01T10:00:00Z",
                result: null, comments: null, rowVersion: null }
        ] }));
    await page.route("**/api/v1/outages", route => route.fulfill({ status: 200, json: events }));
    await page.goto("http://127.0.0.1:5187/triage");
    await page.locator("#operations-search").fill("operational");
    await page.getByRole("status").filter({ hasText: /[1-9]\d* visible services match/ }).waitFor();
    await page.getByRole("button", { name: "Clear search" }).click();
    await page.locator("#triage").getByRole("button", { name: "Demo restricted application", exact: true }).click();
    const details = page.locator("#service-details");
    assert.equal(await details.locator("#service-details-heading").evaluate(element => document.activeElement === element), true,
        "selecting a service should move focus to its details");
    await details.locator("summary").filter({ hasText: "Impact and contact details" }).click();
    await details.getByText("Incident impact snapshot: Degraded", { exact: false }).first().waitFor();
    assert.ok(await details.getByText("Current service status may differ.", { exact: false }).count() > 0);
    await details.getByText("Directly affected visible records are not necessarily confirmed root causes.").first().waitFor();
    await details.getByText("Visible direct service", { exact: true }).waitFor();
    await details.getByText("No directly affected records are visible.").waitFor();
    const updates = details.getByText("Incident updates for Fictional network incident", { exact: true }).locator("..");
    await updates.locator("summary").click();
    const updateText = await updates.locator("li").allTextContents();
    assert.match(updateText[0], /Earlier update/);
    assert.match(updateText[1], /Later update/);
    const empty = details.getByText("Incident updates for Fictional incident without updates", { exact: true }).locator("..");
    await empty.locator("summary").click();
    await empty.getByText("No incident updates are available.").waitFor();
    const health = details.getByText("Health-check responses for Fictional network incident", { exact: true }).locator("..");
    await health.locator("summary").click();
    await health.getByRole("button", { name: "Load health-check responses" }).click();
    await health.getByText("Recovery still failing", { exact: false }).waitFor();
    await health.getByText("Pending", { exact: false }).waitFor();
    responseFailure = 503;
    await health.getByRole("button", { name: "Refresh health-check responses" }).click();
    await health.getByText("Previously loaded responses may be stale.").waitFor();
    responseFailure = 403;
    await health.getByRole("button", { name: "Refresh health-check responses" }).click();
    await health.getByRole("alert").waitFor();
    assert.equal(await health.getByText("Recovery still failing", { exact: false }).count(), 0);
    responseFailure = 0;
    await health.getByRole("button", { name: "Load health-check responses" }).click();
    await health.getByText("Recovery still failing", { exact: false }).waitFor();
    responseFailure = 403;
    const refresh = page.waitForResponse(response => new URL(response.url()).pathname === requestPath && response.status() === 403);
    await page.evaluate(() => document.dispatchEvent(new Event("visibilitychange")));
    await refresh;
    await health.getByRole("alert").waitFor();
    assert.equal(await health.getByText("Recovery still failing", { exact: false }).count(), 0,
        "visibility refresh must clear health checks when access is revoked");
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    await page.unroute("**/api/v1/outages");
    await page.unroute(`**${requestPath}`);
}

async function selectRequiredComponentValues(page) {
    await page.locator("#new-component-type").selectOption({ label: "Web Application" });
    await page.locator("#new-management").selectOption({ label: "Managed" });
    await page.locator("#new-lifecycle").selectOption({ label: "Mature" });
}

async function verifyInventoryFieldVisibility(page) {
    const origin = "http://127.0.0.1:5187";
    const name = `Field visibility ${Date.now()}`;
    await page.goto(`${origin}/inventory/new?kind=4`);
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    assert.deepEqual(await page.locator("form.inventory-form h3").allTextContents(),
        ["Mandatory fields", "Technical environment", "Business"]);
    await page.getByRole("button", { name: "Register item" }).click();
    assert.equal(await page.locator("#new-name").evaluate(element => element.validity.valueMissing), true);
    assert.equal(await page.locator("#new-contact").count(), 0);
    assert.equal(await page.locator("#new-fit").count(), 0);
    for (const kind of ["1", "2", "3", "4", "5", "6"]) {
        await page.locator("#new-kind").selectOption(kind);
        assert.equal(await page.locator("#new-contact").count(), ["1", "2", "3"].includes(kind) ? 1 : 0);
        assert.equal(await page.locator("#new-fit").count(), ["2", "5", "6"].includes(kind) ? 1 : 0);
    }
    await page.getByRole("button", { name: "Show hidden fields" }).click();
    await page.locator("#new-contact").fill("team@example.test");
    await page.locator("#new-code-repo").fill("https://example.test/repository");
    await page.getByRole("button", { name: "Hide additional fields" }).click();
    assert.equal(await page.locator("#new-contact").count(), 0);
    await page.getByRole("button", { name: "Show hidden fields" }).click();
    assert.equal(await page.locator("#new-contact").inputValue(), "team@example.test");
    assert.equal(await page.locator("#new-code-repo").inputValue(), "https://example.test/repository");
    await page.getByRole("button", { name: "Hide additional fields" }).click();
    await page.locator("#new-name").fill(name);
    await page.locator("#new-org").selectOption("10000000-0000-0000-0000-000000000001");
    await selectRequiredComponentValues(page);
    await page.getByRole("button", { name: "Register item" }).click();
    await page.getByRole("heading", { name, exact: true }).waitFor();
    const overview = page.locator("#details-heading").locator("..");
    await overview.getByText("team@example.test", { exact: true }).waitFor();
    assert.equal(await overview.locator("dt").filter({ hasText: /^Environment name$/ }).count(), 0);
    assert.equal(await overview.locator("dt").filter({ hasText: /^Documentation$/ }).count(), 0);
    await page.locator("#inventory-edit > summary").click();
    assert.deepEqual(await page.locator("#inventory-edit form > h4").allTextContents(),
        ["Mandatory fields", "Technical environment", "Business"]);
    assert.equal(await page.locator("#edit-contact").count(), 0);
    await page.getByRole("button", { name: "Show hidden fields" }).click();
    assert.equal(await page.locator("#edit-contact").inputValue(), "team@example.test");
    await page.locator("#edit-contact").fill("updated@example.test");
    await page.getByRole("button", { name: "Hide additional fields" }).click();
    await page.getByRole("button", { name: "Save changes" }).click();
    await page.getByRole("status").filter({ hasText: "Node saved." }).waitFor();
    await overview.getByText("updated@example.test", { exact: true }).waitFor();

    for (const [key, label, type] of [["visible_false", "Visible false", 1], ["visible_zero", "Visible zero", 5],
        ["empty_value", "Empty value", 2]]) {
        const response = await page.context().request.post(`${origin}/api/v1/customization/fields`, {
            headers: { Origin: origin }, data: { targetNodeKind: 6, key, label, dataType: type,
                options: null, sectionGroup: null, isRequired: false, isActive: true }
        });
        assert.equal(response.status(), 200, await response.text());
    }
    await page.reload();
    await page.getByRole("heading", { name, exact: true }).waitFor();
    await page.locator("#inventory-governance > summary").click();
    await page.locator("#custom-visible_false").selectOption("false");
    await page.locator("#custom-visible_zero").fill("0");
    await page.getByRole("button", { name: "Save custom fields" }).click();
    await page.getByRole("status").filter({ hasText: "Custom fields saved." }).waitFor();
    const governance = page.locator("#inventory-governance");
    const values = governance.locator("dl");
    assert.equal(await values.locator("dt").filter({ hasText: /^Visible false$/ }).count(), 1);
    assert.equal(await values.locator("dt").filter({ hasText: /^Visible zero$/ }).count(), 1);
    assert.equal(await values.locator("dt").filter({ hasText: /^Empty value$/ }).count(), 0);
    assert.match(await values.innerText(), /False/i);
    assert.match(await values.innerText(), /0/);
}

async function verifyTechnologyProfile(page) {
    const name = `Technology UI ${Date.now()}`;
    await page.goto("http://127.0.0.1:5187/inventory/new?kind=1");
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    await page.locator("#new-name").fill(name);
    await page.locator("#new-kind").selectOption("1");
    await page.locator("#new-org").selectOption("10000000-0000-0000-0000-000000000001");
    await selectRequiredComponentValues(page);
    await page.getByRole("button", { name: "Register item" }).click();
    await page.getByRole("heading", { name, exact: true }).waitFor();
    await page.locator("#inventory-profile > summary").click();
    const sublayer = page.getByLabel("Technology sublayer");
    assert.equal(await sublayer.inputValue(), "");
    for (const value of ["1", "2", ""]) {
        await sublayer.selectOption(value);
        await page.getByRole("button", { name: "Save profile" }).click();
        await page.getByRole("status").filter({ hasText: "Profile saved." }).waitFor();
        await page.reload();
        await page.getByRole("heading", { name, exact: true }).waitFor();
        await page.locator("#inventory-profile > summary").click();
        assert.equal(await sublayer.inputValue(), value, "technology sublayer must persist after reload");
    }
    await page.locator("#profile-host").fill("example-host.test");
    await page.getByRole("button", { name: "Save profile" }).click();
    await page.getByRole("status").filter({ hasText: "Profile saved." }).waitFor();
    await page.locator("#inventory-group-access > summary").click();
    await page.locator("#access-group").selectOption("30000000-0000-0000-0000-000000000002");
    await page.locator("#access-level").selectOption("2");
    await page.getByRole("button", { name: "Save group access" }).click();
    await page.getByRole("status").filter({ hasText: "Group access updated." }).waitFor();
    const reader = await page.context().browser().newContext();
    try {
        await reader.request.post("http://127.0.0.1:5187/api/demo/session", {
            headers: { Origin: "http://127.0.0.1:5187" }, data: { personaId: "partner" }
        });
        const readerPage = await reader.newPage();
        await readerPage.goto(page.url());
        await readerPage.getByRole("heading", { name, exact: true }).waitFor();
        await readerPage.locator("#inventory-profile > summary").click();
        const profile = readerPage.locator("#inventory-profile");
        await profile.getByText("example-host.test").waitFor();
        assert.equal(await profile.locator("dt").filter({ hasText: /^IP or subnet$/ }).count(), 0);
        assert.equal(await profile.locator("input, select, textarea").count(), 0);
    } finally {
        await reader.close();
    }
}

async function verifyMissedSystemRegistration(page) {
    const providerId = "40000000-0000-0000-0000-000000000001";
    await page.route("**/api/v1/outages/health-check-requests/mine", route => route.fulfill({
        status: 200, json: [{
            id: "80000000-0000-0000-0000-000000000001",
            outageId: "70000000-0000-0000-0000-000000000001",
            outageTitle: "Fictional outage", nodeId: providerId,
            nodeName: "Demo restricted application", requestedAt: "2025-01-01T10:00:00Z", rowVersion: 1
        }]
    }));
    await page.goto("http://127.0.0.1:5187/outages/health-checks");
    await page.getByRole("link", { name: "Add missed affected system" }).click();
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    assert.equal(await page.locator("#new-upstream").inputValue(), providerId);
    await page.getByRole("link", { name: "Return to owner health checks" }).waitFor();
    await page.locator("#new-kind").selectOption("1");
    assert.equal(await page.locator("#new-upstream").inputValue(), "");
    await page.getByText("The upstream provider is unavailable for this node kind.", { exact: false }).waitFor();
    await page.locator("#new-kind").selectOption("2");
    await page.locator("#new-upstream").selectOption(providerId);
    const name = `Missed system ${Date.now()}`;
    await page.locator("#new-name").fill(name);
    await page.locator("#new-org").selectOption("10000000-0000-0000-0000-000000000001");
    await selectRequiredComponentValues(page);
    await page.getByRole("button", { name: "Register item" }).click();
    await page.getByRole("heading", { name, exact: true }).waitFor();
    await page.getByRole("link", { name: "Return to owner health checks" }).waitFor();
    await page.locator("#inventory-dependencies > summary").click();
    assert.match(await page.locator("main").innerText(), /Proposed/);
    await page.getByRole("link", { name: "Return to owner health checks" }).click();
    await page.getByRole("heading", { name: "Owner health checks" }).waitFor();

    await page.goto("http://127.0.0.1:5187/inventory?upstreamNodeId=not-a-node&returnTo=https://example.invalid");
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    await page.getByText("The upstream provider is unavailable for this node kind.", { exact: false }).waitFor();
    assert.equal(await page.locator("#new-upstream").inputValue(), "");
    assert.equal(await page.getByRole("link", { name: "Return to owner health checks" }).count(), 0);
    const missingProvider = "90000000-0000-0000-0000-000000000001";
    await page.goto(`http://127.0.0.1:5187/inventory?upstreamNodeId=${missingProvider}`);
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    await page.getByText("The upstream provider is unavailable for this node kind.", { exact: false }).waitFor();
    assert.equal(await page.locator("#new-upstream").inputValue(), "");
    const rejectedName = `Rejected missed system ${Date.now()}`;
    const result = await page.evaluate(async ({ rejectedName, missingProvider }) => {
        const response = await fetch("/api/v1/nodes", {
            method: "POST", headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ name: rejectedName, nodeKind: 2,
                orgUnitId: "10000000-0000-0000-0000-000000000001", environment: 1,
                lifecycleStage: 1, criticalityTier: 1, upstreamProviderId: missingProvider })
        });
        const records = await (await fetch("/api/v1/nodes")).json();
        return { status: response.status, created: records.some(record => record.name === rejectedName) };
    }, { rejectedName, missingProvider });
    assert.equal(result.status, 404);
    assert.equal(result.created, false, "an invalid provider must not leave a partial node");
    await page.unroute("**/api/v1/outages/health-check-requests/mine");
}

async function verifyHealthCheckDeepLinks(page) {
    const outageId = "70000000-0000-0000-0000-000000000001";
    const requestId = "80000000-0000-0000-0000-000000000001";
    const path = `/outages/${outageId}/health-check/${requestId}`;
    const unsigned = await page.context().browser().newContext();
    try {
        const visitor = await unsigned.newPage();
        await visitor.goto(`http://127.0.0.1:5187${path}`);
        await visitor.getByRole("link", { name: "Sign in as a demo persona" }).waitFor();
        await visitor.getByRole("link", { name: "Sign in as a demo persona" }).click();
        await visitor.locator("#persona").selectOption("admin");
        await visitor.getByRole("button", { name: "Sign in as persona" }).click();
        await visitor.getByRole("button", { name: "Sign out" }).waitFor();
        await visitor.goBack();
        await visitor.getByText("This health-check request is not available to your account, or has already been answered.").waitFor();
    } finally {
        await unsigned.close();
    }

    let answered = false, submissions = 0;
    let denySubmission = true;
    await page.route("**/api/v1/outages/health-check-requests/mine", route => route.fulfill({
        status: 200, json: answered ? [] : [
            { id: requestId, outageId, outageTitle: "Fictional outage",
                nodeId: "40000000-0000-0000-0000-000000000001", nodeName: "Visible owner record",
                requestedAt: "2025-01-01T10:00:00Z", rowVersion: null },
            { id: "80000000-0000-0000-0000-000000000002", outageId,
                outageTitle: "Other outage", nodeId: "40000000-0000-0000-0000-000000000002",
                nodeName: "Other owner record", requestedAt: "2025-01-01T10:00:00Z", rowVersion: null }
        ]
    }));
    await page.route(`**/api/v1/outages/health-check-requests/${requestId}/response`, route => {
        submissions++;
        if (denySubmission) return route.fulfill({ status: 403 });
        assert.equal(route.request().postDataJSON().result, 2);
        assert.equal(route.request().postDataJSON().comments, "Still failing");
        answered = true;
        return route.fulfill({ status: 204 });
    });
    await page.goto(`http://127.0.0.1:5187/outages/70000000-0000-0000-0000-000000000002/health-check/${requestId}`);
    await page.getByText("This health-check request is not available to your account, or has already been answered.").waitFor();
    assert.equal(await page.getByText("Visible owner record", { exact: false }).count(), 0);
    await page.goto(`http://127.0.0.1:5187${path}`);
    await page.getByRole("heading", { name: "Fictional outage — Visible owner record" }).waitFor();
    assert.equal(await page.getByText("Other owner record", { exact: false }).count(), 0);
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    assert.equal(await page.getByLabel("Pass", { exact: true }).isChecked(), false);
    assert.equal(await page.getByLabel("Fail", { exact: true }).isChecked(), false);
    await page.getByRole("button", { name: "Submit response" }).click();
    await page.getByRole("alert").filter({ hasText: "Select Pass or Fail" }).waitFor();
    assert.equal(submissions, 0);
    await page.getByLabel("Fail", { exact: true }).check();
    await page.getByLabel("Comments").fill("Still failing");
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("navigation", { name: "Outage workflows" }).getByRole("link", { name: "Operations dashboard" }).click();
    assert.equal(await page.getByLabel("Comments").inputValue(), "Still failing");
    await page.getByRole("button", { name: "Submit response" }).click();
    await page.getByRole("alert").waitFor();
    assert.equal(await page.getByText("Visible owner record", { exact: false }).count(), 0,
        "denied submission must clear previously visible request details");
    denySubmission = false;
    await page.reload();
    await page.getByRole("heading", { name: "Fictional outage — Visible owner record" }).waitFor();
    await page.getByLabel("Fail", { exact: true }).check();
    await page.getByLabel("Comments").fill("Still failing");
    await page.getByRole("button", { name: "Submit response" }).click();
    await page.getByRole("status").filter({ hasText: "Your health-check response was saved." }).waitFor();
    await page.getByText("This health-check request is not available to your account, or has already been answered.").waitFor();
    await page.unroute("**/api/v1/outages/health-check-requests/mine");
    await page.unroute(`**/api/v1/outages/health-check-requests/${requestId}/response`);
    const secondId = "80000000-0000-0000-0000-000000000002";
    let firstSaved = false;
    await page.route("**/api/v1/outages/health-check-requests/mine", route => route.fulfill({
        status: 200, json: [requestId, secondId].filter(id => !firstSaved || id !== requestId).map((id, index) => ({
            id, outageId, outageTitle: "Fictional outage", nodeId: `40000000-0000-0000-0000-00000000000${index + 1}`,
            nodeName: id === requestId ? "First owner record" : "Second owner record",
            requestedAt: "2025-01-01T10:00:00Z", rowVersion: null
        }))
    }));
    await page.route(`**/api/v1/outages/health-check-requests/${requestId}/response`, route => {
        firstSaved = true;
        return route.fulfill({ status: 204 });
    });
    await page.goto("http://127.0.0.1:5187/outages/health-checks");
    const first = page.getByRole("region", { name: "Fictional outage — First owner record" });
    const second = page.getByRole("region", { name: "Fictional outage — Second owner record" });
    await second.getByLabel("Fail", { exact: true }).check();
    await second.getByLabel("Comments").fill("Unsaved second response");
    await first.getByLabel("Pass", { exact: true }).check();
    await first.getByRole("button", { name: "Submit response" }).click();
    await page.getByRole("status").filter({ hasText: "Your health-check response was saved." }).waitFor();
    assert.equal(await second.getByLabel("Comments").inputValue(), "Unsaved second response");
    assert.equal(await second.getByLabel("Fail", { exact: true }).isChecked(), true);
    page.once("dialog", dialog => dialog.accept());
    await page.goto("http://127.0.0.1:5187/inventory");
    await page.unroute("**/api/v1/outages/health-check-requests/mine");
    await page.unroute(`**/api/v1/outages/health-check-requests/${requestId}/response`);
}

async function verifyInventoryDependencySections(page) {
    const origin = "http://127.0.0.1:5187";
    const stamp = Date.now();
    const post = (path, data) => page.context().request.post(`${origin}${path}`, {
        headers: { Origin: origin }, data
    });
    const createNode = async name => {
        const result = await post("/api/v1/nodes", {
            name, nodeKind: 2, orgUnitId: "10000000-0000-0000-0000-000000000001",
            environment: 1, lifecycleStage: 1, criticalityTier: 2, ownerGroupId: null
        });
        assert.equal(result.status(), 201, await result.text());
        return (await result.json()).id;
    };
    const providerName = `Graph provider ${stamp}`, consumerName = `Graph consumer ${stamp}`,
        otherName = `Graph downstream ${stamp}`;
    const provider = await createNode(providerName), consumer = await createNode(consumerName), other = await createNode(otherName);
    await page.goto(`${origin}/inventory/${consumer}`);
    await page.getByRole("heading", { name: consumerName, exact: true }).waitFor();
    await page.locator("#inventory-dependencies > summary").click();
    assert.equal(await page.locator("#upstream-provider, #downstream-consumer").count(), 0);
    await page.getByRole("button", { name: "Add upstream dependency" }).click();
    await page.locator("#upstream-provider").selectOption(provider);
    await page.locator("#dependency-severity").selectOption("2");
    await page.locator("#upstream-encryption").fill("Transport encryption");
    await page.getByRole("button", { name: "Add dependency", exact: true }).click();
    await page.getByRole("status").filter({ hasText: "Dependency proposed for approval." }).waitFor();
    const upstream = page.getByRole("region", { name: "Upstream providers" });
    if (!await page.locator("#inventory-dependencies").evaluate(element => element.open))
        await page.locator("#inventory-dependencies > summary").click();
    assert.equal(await upstream.getByRole("link", { name: providerName }).count(), 0);
    const pendingUpstream = page.getByRole("region", { name: "Pending upstream dependencies" });
    assert.equal(await pendingUpstream.getByRole("link", { name: providerName }).getAttribute("href"), `/inventory/${provider}`);
    let edges = await (await page.context().request.get(`${origin}/api/v1/nodes/${consumer}/dependencies`)).json();
    assert.equal(edges[0].approvalStatus, 0);
    assert.equal(edges[0].severity, 2);
    assert.equal(edges[0].encryptionRequirement, "Transport encryption");
    const pendingId = edges[0].id;
    const mapBefore = await (await page.context().request.get(`${origin}/api/v1/nodes/dependency-map`)).json();
    assert.equal(mapBefore.edges.some(edge => edge.id === pendingId), false);
    assert.ok(mapBefore.nodes.some(node => node.id === provider));
    const pageBefore = await (await page.context().request.get(`${origin}/api/v1/nodes/dependency-map/page?kind=relationships`)).json();
    assert.equal(pageBefore.edges.some(edge => edge.id === pendingId), false);
    await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 1);
    await pendingUpstream.getByRole("button", { name: "Approve dependency" }).click();
    await page.getByRole("status").filter({ hasText: "Dependency approved." }).waitFor();
    await upstream.getByRole("link", { name: providerName }).waitFor();
    await upstream.getByRole("button", { name: "Edit dependency" }).click();
    assert.equal(await page.locator("#edit-encryption").inputValue(), "Transport encryption");
    await page.locator("#edit-encryption").fill("");
    await page.getByRole("button", { name: "Save dependency" }).click();
    await pendingUpstream.getByRole("button", { name: "Approve dependency" }).waitFor();
    const cleared = await (await page.context().request.get(`${origin}/api/v1/nodes/${consumer}/dependencies`)).json();
    assert.equal(cleared[0].encryptionRequirement, null);
    assert.equal(cleared[0].approvalStatus, 0);
    await pendingUpstream.getByRole("button", { name: "Approve dependency" }).click();
    await upstream.getByRole("link", { name: providerName }).waitFor();
    await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 2);
    assert.deepEqual(await page.evaluate(id => {
        const edge = document.querySelector(".dependency-map-canvas")._cyreg.cy.getElementById(id);
        return [edge.data("label"), edge.data("lineStyle")];
    }, pendingId), ["", "dashed"]);
    await page.evaluate(id => document.querySelector(".dependency-map-canvas")._cyreg.cy.getElementById(id).emit("tap"), provider);
    await page.getByRole("heading", { name: providerName, exact: true }).waitFor();
    await page.locator("#inventory-dependencies > summary").click();
    const downstream = page.getByRole("region", { name: "Downstream consumers" });
    assert.equal(await downstream.getByRole("link", { name: consumerName }).getAttribute("href"), `/inventory/${consumer}`);
    await page.getByRole("button", { name: "Add downstream dependency" }).click();
    await page.locator("#downstream-consumer").selectOption(other);
    await page.locator("#downstream-severity").selectOption("1");
    await page.getByRole("button", { name: "Add dependency", exact: true }).click();
    await page.getByRole("status").filter({ hasText: "Dependency proposed for approval." }).waitFor();
    edges = await (await page.context().request.get(`${origin}/api/v1/nodes/${other}/dependencies`)).json();
    assert.equal(edges[0].providerNodeId, provider);
    assert.equal(edges[0].consumerNodeId, other);
    assert.equal(edges[0].approvalStatus, 0);
    await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 2);
    await page.getByRole("region", { name: "Pending downstream dependencies" }).getByRole("link", { name: otherName }).click();
    await page.getByRole("heading", { name: otherName, exact: true }).waitFor();
    await page.locator("#inventory-dependencies > summary").click();
    await page.getByRole("region", { name: "Pending upstream dependencies" }).getByRole("button", { name: "Approve dependency" }).click();
    await page.getByRole("status").filter({ hasText: "Dependency approved." }).waitFor();
    await page.goto(`${origin}/inventory/${provider}`);
    await page.getByRole("heading", { name: providerName, exact: true }).waitFor();
    await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 3);
    assert.deepEqual(await page.evaluate(id => {
        const edge = document.querySelector(".dependency-map-canvas")._cyreg.cy.getElementById(id);
        return [edge.data("label"), edge.data("lineStyle")];
    }, edges[0].id), ["", "solid"]);
    await page.evaluate(id => document.querySelector(".dependency-map-canvas")._cyreg.cy.getElementById(id).emit("tap"), other);
    await page.getByRole("heading", { name: otherName, exact: true }).waitFor();
    await page.locator("#inventory-dependencies > summary").click();
    await page.getByRole("region", { name: "Upstream providers" }).getByRole("link", { name: providerName }).waitFor();

    const group = "30000000-0000-0000-0000-000000000002";
    for (const [id, accessLevel] of [[provider, 2], [other, 1]]) {
        const grant = await post(`/api/v1/nodes/${id}/groups/${group}/checked`, { accessLevel, expectedAccessLevel: null });
        assert.equal(grant.status(), 204, await grant.text());
    }
    const reader = await page.context().browser().newContext();
    try {
        await reader.request.post(`${origin}/api/demo/session`, {
            headers: { Origin: origin }, data: { personaId: "partner" }
        });
        const readerPage = await reader.newPage();
        await readerPage.goto(`${origin}/inventory/${provider}`);
        await readerPage.getByRole("heading", { name: providerName, exact: true }).waitFor();
        await readerPage.locator("#inventory-dependencies > summary").click();
        assert.equal(await readerPage.getByRole("button", { name: "Add upstream dependency" }).count(), 0);
        await readerPage.getByRole("button", { name: "Add downstream dependency" }).click();
        await readerPage.locator("#downstream-consumer").selectOption(other);
        await readerPage.getByRole("button", { name: "Add dependency", exact: true }).click();
        await readerPage.getByRole("alert").filter({ hasText: "Write access" }).waitFor();
    } finally { await reader.close(); }
}

async function verifyComponentStatus(page) {
    const origin = "http://127.0.0.1:5187";
    const post = (path, data) => page.context().request.post(`${origin}${path}`, { headers: { Origin: origin }, data });
    const createNode = async name => {
        const response = await post("/api/v1/nodes", {
            name, nodeKind: 2, orgUnitId: "10000000-0000-0000-0000-000000000001",
            environment: 1, lifecycleStage: 1, criticalityTier: 2, ownerGroupId: null
        });
        assert.equal(response.status(), 201, await response.text());
        return (await response.json()).id;
    };
    const stamp = Date.now();
    const rootName = `Status application ${stamp}`, middleName = `Status server ${stamp}`,
        sourceName = `Status network ${stamp}`, proposedName = `Proposed provider ${stamp}`;
    const root = await createNode(rootName), middle = await createNode(middleName);
    const source = await createNode(sourceName), proposed = await createNode(proposedName);
    const softConsumer = await createNode(`Soft status consumer ${stamp}`);
    for (const [consumer, provider, approved] of [[root, middle, true], [middle, source, true], [root, proposed, false]]) {
        const edge = await post(`/api/v1/nodes/${consumer}/dependencies`, { providerNodeId: provider });
        assert.equal(edge.status(), 201, await edge.text());
        if (approved) {
            const approval = await post(`/api/v1/nodes/${consumer}/dependencies/${(await edge.json()).id}/approval`, { approvalStatus: 1 });
            assert.equal(approval.status(), 204, await approval.text());
        }
    }
    const soft = await post(`/api/v1/nodes/${softConsumer}/dependencies`, { providerNodeId: source, severity: 2 });
    assert.equal(soft.status(), 201, await soft.text());
    const softApproval = await post(`/api/v1/nodes/${softConsumer}/dependencies/${(await soft.json()).id}/approval`, { approvalStatus: 1 });
    assert.equal(softApproval.status(), 204, await softApproval.text());
    const status = async () => {
        const response = await page.context().request.get(`${origin}/api/v1/nodes/${root}/status-page`);
        assert.equal(response.status(), 200, await response.text());
        return response.json();
    };
    const initial = await status();
    assert.equal(initial.component.effectiveStatus, "Healthy");
    assert.deepEqual(initial.upstream.map(node => node.name).sort(), [middleName, sourceName].sort());
    await page.goto(`${origin}/inventory/${root}`);
    await page.getByText("100.00% recorded uptime over 90 days", { exact: false }).waitFor();
    const outageSection = page.getByRole("region", { name: "Outages", exact: true });
    await outageSection.getByText("No visible outages or maintenance affect this component.").waitFor();
    const changedAt = new Date(Date.now() - 60 * 60 * 60 * 1000);
    changedAt.setSeconds(0, 0);
    const localInput = new Date(changedAt.getTime() - changedAt.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
    const endedAt = new Date(changedAt.getTime() + 12 * 60 * 60 * 1000);
    const localEnd = new Date(endedAt.getTime() - endedAt.getTimezoneOffset() * 60000).toISOString().slice(0, 16);
    assert.equal((await post(`/api/v1/nodes/${root}/status`, { status: 2 })).status(), 409);
    await outageSection.getByRole("button", { name: "Add outage" }).click();
    await page.locator("#outage-title").fill(`Past outage ${stamp}`);
    await page.locator("#outage-severity").selectOption("3");
    await page.locator("#outage-frequency").selectOption("3");
    await page.locator("#outage-start").fill(localInput);
    await page.locator("#outage-end").fill(localEnd);
    assert.equal(await page.getByRole("checkbox", { name: `${rootName} (UserApplication)` }).isChecked(), true);
    await page.getByRole("button", { name: "Record outage", exact: true }).click();
    await page.getByRole("heading", { name: `Past outage ${stamp}` }).waitFor();
    const past = (await (await page.context().request.get(`${origin}/api/v1/outages`)).json())
        .find(item => item.title === `Past outage ${stamp}`);
    assert.equal(past.status, "Resolved");
    assert.equal(new Date(past.startsAt).toISOString(), changedAt.toISOString());
    assert.equal(new Date(past.resolvedAt).toISOString(), endedAt.toISOString());
    await page.goto(`${origin}/inventory/${root}`);
    await page.getByText("99.44% recorded uptime over 90 days", { exact: false }).waitFor();
    await page.getByText("99.86% over 365 days", { exact: false }).waitFor();
    const pastLink = outageSection.getByRole("link", { name: `Past outage ${stamp}` });
    await pastLink.waitFor();
    assert.match(await pastLink.getAttribute("href"), new RegExp(`outageId=${past.id}`));
    await page.getByRole("button", { name: "Show all upstream components" }).click();
    await page.getByRole("heading", { name: "Upstream dependency map" }).waitFor();
    let mapNodes = page.getByRole("region", { name: "Dependency map nodes" });
    await mapNodes.getByRole("button", { name: `Open ${sourceName}` }).waitFor();
    assert.equal(await mapNodes.getByRole("row").count(), 4);
    assert.equal(await mapNodes.getByText(proposedName).count(), 0);
    assert.equal(await page.getByLabel("Map scope").count(), 0);
    await page.waitForFunction(() => document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.nodes().length === 3);
    await page.evaluate(id => document.querySelector(".dependency-map-canvas")._cyreg.cy.getElementById(id).emit("tap"), middle);
    await page.getByRole("heading", { name: middleName }).waitFor();
    await page.getByRole("button", { name: "Show all downstream components" }).click();
    await page.getByRole("heading", { name: "Downstream dependency map" }).waitFor();
    mapNodes = page.getByRole("region", { name: "Dependency map nodes" });
    await mapNodes.getByRole("button", { name: `Open ${rootName}` }).click();
    await page.getByRole("heading", { name: rootName }).waitFor();
    await page.goto(`${origin}/inventory/${source}/dependency-map/downstream`);
    await page.getByRole("heading", { name: "Downstream dependency map" }).waitFor();
    mapNodes = page.getByRole("region", { name: "Dependency map nodes" });
    await mapNodes.getByRole("button", { name: `Open ${rootName}` }).waitFor();
    assert.equal(await mapNodes.getByRole("row").count(), 5);
    assert.equal(await mapNodes.getByText(proposedName).count(), 0);
    await page.goto(`${origin}/inventory/${root}/dependency-map/sideways`);
    await page.getByRole("alert").getByText("Choose an upstream or downstream dependency map.").waitFor();
    await page.getByRole("button", { name: "Refresh dependency map" }).click();
    assert.equal(await page.getByRole("region", { name: "Dependency map nodes" }).count(), 0);
    await page.goto(`${origin}/inventory/ffffffff-ffff-ffff-ffff-ffffffffffff/dependency-map/upstream`);
    await page.getByRole("alert").getByText("This component is unavailable or you do not have permission to view its dependency map.").waitFor();
    await page.goto(`${origin}/inventory/${root}`);
    await page.getByRole("link", { name: "View component status" }).click();
    await page.locator(".component-status-banner.operational").getByText("Operational").waitFor();
    const partner = await page.context().browser().newContext();
    try {
        await partner.request.post(`${origin}/api/demo/session`, { headers: { Origin: origin }, data: { personaId: "partner" } });
        assert.equal((await partner.request.get(`${origin}/api/v1/nodes/${root}/status-page`)).status(), 404);
        const partnerPage = await partner.newPage();
        await partnerPage.goto(`${origin}/inventory/${root}/dependency-map/upstream`);
        await partnerPage.getByRole("alert").getByText("This component is unavailable or you do not have permission to view its dependency map.").waitFor();
        await partnerPage.goto(`${origin}/outages?nodeId=${root}`);
        await partnerPage.getByText("This component is not available to your account.").waitFor();
        assert.equal(await partnerPage.getByRole("checkbox", { name: `${rootName} (UserApplication)` }).count(), 0);
    } finally { await partner.close(); }
    const outage = await post("/api/v1/outages", {
        title: `Network maintenance ${stamp}`, type: 1, severity: 3, frequency: 3,
        startsAt: new Date(Date.now() - 60000).toISOString(), endsAt: null, affectedNodeIds: [source, proposed]
    });
    assert.equal(outage.status(), 201, await outage.text());
    const outageId = (await outage.json()).id;
    const impact = await (await page.context().request.get(`${origin}/api/v1/outages/${outageId}`)).json();
    assert.deepEqual(impact.affectedNodes.find(node => node.id === root).rootNodeIds, [source]);
    assert.ok(impact.activatedAt);
    const scheduled = await post("/api/v1/outages", {
        title: `Upcoming maintenance ${stamp}`, type: 1, severity: 3, frequency: 3,
        startsAt: new Date(Date.now() + 86400000).toISOString(), endsAt: null, affectedNodeIds: [middle]
    });
    assert.equal(scheduled.status(), 201, await scheduled.text());
    const unrelated = await post("/api/v1/outages", {
        title: `Unrelated outage ${stamp}`, type: 2, severity: 1, frequency: 1,
        startsAt: new Date().toISOString(), endsAt: null, affectedNodeIds: [proposed]
    });
    assert.equal(unrelated.status(), 201, await unrelated.text());
    const planned = await status();
    assert.equal(planned.component.effectiveStatus, "Planned");
    assert.ok(planned.upstream.every(node => node.effectiveStatus === "Planned"));
    const plannedDirectory = await (await page.context().request.get(`${origin}/api/v1/nodes/directory`)).json();
    assert.equal(plannedDirectory.find(node => node.id === root).effectiveStatus, "Planned");
    assert.equal((await status()).manualIntervals.length, 0);
    const group = "30000000-0000-0000-0000-000000000002";
    for (const [id, accessLevel] of [[root, 2], [middle, 1]]) {
        const grant = await post(`/api/v1/nodes/${id}/groups/${group}/checked`, { accessLevel, expectedAccessLevel: null });
        assert.equal(grant.status(), 204, await grant.text());
    }
    const restricted = await page.context().browser().newContext();
    try {
        await restricted.request.post(`${origin}/api/demo/session`, { headers: { Origin: origin }, data: { personaId: "partner" } });
        const response = await restricted.request.get(`${origin}/api/v1/nodes/${root}/status-page`);
        assert.equal(response.status(), 200, await response.text());
        const visible = await response.json();
        assert.deepEqual(visible.upstream.map(node => node.id), [middle]);
        assert.equal(visible.manualIntervals.length, 0);
        assert.equal(visible.upstream[0].effectiveStatus, "Outage");
        assert.equal(visible.component.effectiveStatus, "Outage");
        assert.equal((await restricted.request.get(`${origin}/api/v1/nodes/${middle}/status-page`)).status(), 404);
        const readerPage = await restricted.newPage();
        await readerPage.goto(`${origin}/inventory/${root}`);
        const readerOutages = readerPage.getByRole("region", { name: "Outages", exact: true });
        await readerOutages.getByRole("link", { name: `Past outage ${stamp}` }).waitFor();
        assert.equal(await readerOutages.getByRole("link", { name: `Network maintenance ${stamp}` }).count(), 0);
        for (const id of [source, proposed]) {
            const grant = await post(`/api/v1/nodes/${id}/groups/${group}/checked`, { accessLevel: 2, expectedAccessLevel: null });
            assert.equal(grant.status(), 204, await grant.text());
        }
        const accessibleStatus = await (await restricted.request.get(`${origin}/api/v1/nodes/${root}/status-page`)).json();
        assert.equal(accessibleStatus.manualIntervals.length, 0);
        const restrictedOutage = await restricted.request.get(`${origin}/api/v1/outages/${outageId}`);
        assert.equal(restrictedOutage.status(), 200, await restrictedOutage.text());
        const redacted = await restrictedOutage.json();
        assert.equal(redacted.affectedNodes.find(node => node.id === middle).rootNodeIds, null);
        await readerPage.goto(`${origin}/inventory/${root}/status`);
        await readerPage.getByRole("heading", { name: rootName }).waitFor();
        await readerPage.getByText("Outage history requires Read access.").waitFor();
        assert.equal(await readerPage.getByRole("group", { name: `Recorded outage history for ${middleName}` }).count(), 0);
    } finally { await restricted.close(); }
    await page.goto(`${origin}/inventory/${root}`);
    await outageSection.getByRole("link", { name: `Network maintenance ${stamp}` }).waitFor();
    await outageSection.getByRole("link", { name: `Upcoming maintenance ${stamp}` }).waitFor();
    assert.equal(await outageSection.getByRole("link", { name: `Past outage ${stamp}` }).count(), 1);
    assert.equal(await outageSection.getByRole("link", { name: `Unrelated outage ${stamp}` }).count(), 0);
    await outageSection.getByRole("link", { name: `Network maintenance ${stamp}` }).click();
    await page.getByRole("heading", { name: `Network maintenance ${stamp}` }).waitFor();
    await page.goto(`${origin}/inventory/${root}`);
    const inventoryTimeline = page.getByRole("group", { name: `Recorded outage history for ${rootName}` });
    await inventoryTimeline.locator("button.component-timeline-bar.planned").hover();
    assert.equal(await inventoryTimeline.locator(".component-timeline-bar").count(), 90);
    const inventoryPopover = inventoryTimeline.locator(".component-timeline-popover:visible");
    await inventoryPopover.getByText(`Network maintenance ${stamp}`).waitFor();
    await page.getByText("99.44% recorded uptime over 90 days", { exact: false }).waitFor();
    assert.match(await inventoryPopover.getByRole("link", { name: `Root outage — ${sourceName}` }).getAttribute("href"),
        new RegExp(`outageId=${outageId}&rootNodeId=${source}`));
    await page.route("**/api/v1/outages", route => route.fulfill({ status: 403 }));
    await page.getByRole("button", { name: "Refresh timeline" }).click();
    await page.getByRole("alert").getByText("You no longer have permission to view outage history.").waitFor();
    await outageSection.getByText("Outages could not be loaded. See the error above.").waitFor();
    assert.equal(await outageSection.getByRole("link", { name: `Network maintenance ${stamp}` }).count(), 0);
    assert.equal(await page.getByRole("group", { name: `Recorded outage history for ${rootName}` }).count(), 0);
    await page.unroute("**/api/v1/outages");
    await page.getByRole("button", { name: "Refresh timeline" }).click();
    await page.getByRole("group", { name: `Recorded outage history for ${rootName}` }).waitFor();
    await page.getByRole("link", { name: "View component status" }).click();
    await page.getByRole("heading", { name: rootName }).waitFor();
    await page.getByRole("heading", { name: "Affected upstream components" }).waitFor();
    await page.getByText(`Upcoming maintenance ${stamp}`).waitFor();
    assert.equal(await page.locator(".component-status-banner").innerText(), "Planned maintenance\nCurrent effective health");
    assert.equal(await page.locator(".component-status-banner").evaluate(element => element.classList.contains("planned")), true);
    const timeline = page.getByRole("group", { name: `Recorded outage history for ${rootName}` });
    assert.equal(await timeline.locator(".component-timeline-bar").count(), 90);
    const maintenanceBar = timeline.locator("button.component-timeline-bar.planned");
    assert.equal(await maintenanceBar.evaluate(element => getComputedStyle(element).backgroundColor), "rgb(154, 165, 177)");
    await maintenanceBar.hover();
    const popover = timeline.locator(".component-timeline-popover:visible");
    await popover.getByText(`Network maintenance ${stamp}`).waitFor();
    await popover.getByText("Ongoing").waitFor();
    const rootLink = popover.getByRole("link", { name: `Root outage — ${sourceName}` });
    assert.match(await rootLink.getAttribute("href"), new RegExp(`outageId=${outageId}&rootNodeId=${source}`));
    assert.equal(await popover.getByText(`Root outage — ${proposedName}`).count(), 0);
    await rootLink.click();
    await page.getByRole("heading", { name: `Network maintenance ${stamp}` }).waitFor();
    await page.getByText("Root component:", { exact: false }).getByRole("link", { name: sourceName }).waitFor();
    await page.goto(`${origin}/inventory/${root}/status`);
    await page.getByRole("heading", { name: rootName }).waitFor();
    await page.getByText(`Upcoming maintenance ${stamp}`).waitFor();
    const keyboardBar = page.getByRole("group", { name: `Recorded outage history for ${rootName}` })
        .locator("button.component-timeline-bar.planned");
    await keyboardBar.focus();
    await page.getByRole("link", { name: `Root outage — ${sourceName}` }).first().waitFor();
    await keyboardBar.press("Enter");
    assert.equal(await keyboardBar.getAttribute("aria-expanded"), "true");
    const accessibility = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    await keyboardBar.press("Escape");
    assert.equal(await keyboardBar.getAttribute("aria-expanded"), "false");
    assert.equal(await page.getByRole("group", { name: `Recorded outage history for ${rootName}` })
        .locator(".component-timeline-popover:visible").count(), 0);
    const affected = page.locator('section[aria-labelledby="affected-upstream-heading"]');
    assert.equal(await affected.locator("li").count(), 2);
    assert.equal(await affected.getByText(proposedName).count(), 0);
    const minor = await post("/api/v1/outages", {
        title: `Network degradation ${stamp}`, type: 2, severity: 1, frequency: 1,
        startsAt: new Date(Date.now() - 86400000).toISOString(), endsAt: null, affectedNodeIds: [source]
    });
    assert.equal(minor.status(), 201, await minor.text());
    const minorId = (await minor.json()).id;
    await page.getByRole("button", { name: "Refresh" }).click();
    const degradedBars = page.getByRole("group", { name: `Recorded outage history for ${rootName}` })
        .locator("button.component-timeline-bar.degraded");
    await degradedBars.last().waitFor();
    assert.equal(await degradedBars.count(), 2);
    const unplanned = await post("/api/v1/outages", {
        title: `Network outage ${stamp}`, type: 2, severity: 3, frequency: 3,
        startsAt: new Date(Date.now() - 30000).toISOString(), endsAt: null, affectedNodeIds: [source]
    });
    assert.equal(unplanned.status(), 201, await unplanned.text());
    const unplannedId = (await unplanned.json()).id;
    await page.getByRole("button", { name: "Refresh" }).click();
    await page.getByText("98.33% recorded uptime over 90 days", { exact: false }).waitFor();
    await page.getByText("99.59% over 365 days", { exact: false }).waitFor();
    const rootTimeline = page.getByRole("group", { name: `Recorded outage history for ${rootName}` });
    const outageBar = rootTimeline.locator("button.component-timeline-bar.outage").last();
    await outageBar.hover();
    const combined = rootTimeline.locator(".component-timeline-popover:visible");
    await combined.getByText(`Network outage ${stamp}`).waitFor();
    await combined.getByText(`Network maintenance ${stamp}`).waitFor();
    const unplannedDetails = await (await page.context().request.get(`${origin}/api/v1/outages/${unplannedId}`)).json();
    const resolved = await post(`/api/v1/outages/${unplannedId}/resolve`, { rowVersion: unplannedDetails.rowVersion });
    assert.equal(resolved.status(), 204, await resolved.text());
    const minorDetails = await (await page.context().request.get(`${origin}/api/v1/outages/${minorId}`)).json();
    const minorResolved = await post(`/api/v1/outages/${minorId}/resolve`, { rowVersion: minorDetails.rowVersion });
    assert.equal(minorResolved.status(), 204, await minorResolved.text());
    const replacement = await post("/api/v1/outages", {
        title: `Active network outage ${stamp}`, type: 2, severity: 3, frequency: 3,
        startsAt: new Date().toISOString(), endsAt: null, affectedNodeIds: [source]
    });
    assert.equal(replacement.status(), 201, await replacement.text());
    const replacementId = (await replacement.json()).id;
    assert.equal((await status()).component.effectiveStatus, "Outage");
    const softStatus = await (await page.context().request.get(`${origin}/api/v1/nodes/${softConsumer}/status-page`)).json();
    assert.equal(softStatus.component.effectiveStatus, "Degraded");
    await page.getByRole("button", { name: "Refresh" }).click();
    await page.locator(".component-status-banner.outage").getByText("Outage").waitFor();
    const replacementDetails = await (await page.context().request.get(`${origin}/api/v1/outages/${replacementId}`)).json();
    assert.equal((await post(`/api/v1/outages/${replacementId}/resolve`, { rowVersion: replacementDetails.rowVersion })).status(), 204);
    const degraded = await post("/api/v1/outages", {
        title: `Active network degradation ${stamp}`, type: 2, severity: 1, frequency: 1,
        startsAt: new Date().toISOString(), endsAt: null, affectedNodeIds: [source]
    });
    assert.equal(degraded.status(), 201, await degraded.text());
    assert.equal((await status()).component.effectiveStatus, "Degraded");
    await page.getByRole("button", { name: "Refresh" }).click();
    await page.locator(".component-status-banner.degraded").getByText("Degraded performance").waitFor();
    await page.route("**/api/v1/outages", route => route.fulfill({ status: 503 }));
    await page.getByRole("button", { name: "Refresh" }).click();
    await page.getByRole("alert").getByText("Outage history and scheduled maintenance could not be loaded (HTTP 503).").waitFor();
    await page.unroute("**/api/v1/outages");
    await page.route(`**/api/v1/nodes/${root}/status-page`, route => route.fulfill({ status: 404 }));
    await page.getByRole("button", { name: "Refresh" }).click();
    await page.getByRole("alert").getByText("This component is unavailable or you do not have permission to view its status.").waitFor();
    assert.equal(await page.locator(".component-status-banner").count(), 0);
    await page.unroute(`**/api/v1/nodes/${root}/status-page`);
}

async function verifyHostingWorkflow(page) {
    const origin = "http://127.0.0.1:5187";
    const taxonomy = await (await page.context().request.get(`${origin}/api/v1/taxonomy`)).json();
    const option = (group, name) => taxonomy.componentOptions.find(item => item.group === group && item.name === name).id;
    const hostType = option("component_type", "Server");
    const hostedType = option("component_type", "Database");
    const management = option("management", "Managed");
    const lifecycle = option("lifecycle", "Mature");
    const createNode = async (name, type) => {
        const response = await page.context().request.post(`${origin}/api/v1/nodes`, {
            headers: { Origin: origin }, data: {
                name, nodeKind: 2, orgUnitId: "10000000-0000-0000-0000-000000000001",
                environment: 1, lifecycleStage: 1, criticalityTier: 2, ownerGroupId: null,
                componentMetadata: { componentTypeId: type, managementId: management, lifecycleOptionId: lifecycle }
            }
        });
        assert.equal(response.status(), 201, await response.text());
        return (await response.json()).id;
    };
    const hostName = `Hosting server ${Date.now()}`, hostedName = `Hosted database ${Date.now()}`;
    const host = await createNode(hostName, hostType), hosted = await createNode(hostedName, hostedType);
    await page.goto(`${origin}/inventory/${hosted}`);
    await page.getByRole("heading", { name: hostedName, exact: true }).waitFor();
    await page.locator("#inventory-dependencies > summary").click();
    await page.getByRole("button", { name: "Add upstream dependency" }).click();
    await page.locator("#upstream-provider").selectOption(host);
    await page.waitForFunction(() => document.querySelector("#dependency-relationship")?.value === "2");
    await page.locator("#dependency-relationship").selectOption("1");
    assert.equal(await page.locator("#dependency-relationship").inputValue(), "1");
    await page.locator("#dependency-relationship").selectOption("2");
    await page.getByRole("button", { name: "Add dependency", exact: true }).click();
    await page.getByRole("status").filter({ hasText: "Dependency proposed for approval." }).waitFor();
    if (!await page.locator("#inventory-dependencies").evaluate(element => element.open))
        await page.locator("#inventory-dependencies > summary").click();
    await page.getByText("Hosting, Proposed", { exact: false }).waitFor();
    await page.getByRole("button", { name: "Approve dependency" }).click();
    await page.getByRole("status").filter({ hasText: "Dependency approved." }).waitFor();
    await page.waitForFunction(({ host, hosted }) => {
        const graph = document.querySelector(".dependency-map-canvas")?._cyreg?.cy;
        return graph?.getElementById(hosted).parent().id() === host;
    }, { host, hosted });
    await page.evaluate(id => document.querySelector(".dependency-map-canvas")._cyreg.cy.getElementById(id).emit("tap"), host);
    await page.getByRole("heading", { name: hostName, exact: true }).waitFor();

    const existingName = `Existing database ${Date.now()}`;
    const existing = await createNode(existingName, hostedType);
    const post = (path, data) => page.context().request.post(`${origin}${path}`, { headers: { Origin: origin }, data });
    const ordinary = await post(`/api/v1/nodes/${existing}/dependencies`, { providerNodeId: host });
    assert.equal(ordinary.status(), 201, await ordinary.text());
    const ordinaryId = (await ordinary.json()).id;
    const approved = await post(`/api/v1/nodes/${existing}/dependencies/${ordinaryId}/approval`, { approvalStatus: 1 });
    assert.equal(approved.status(), 204, await approved.text());
    await page.goto(`${origin}/administration/inventory`);
    await page.getByRole("heading", { name: "Default hosting types" }).waitFor();
    await page.getByRole("button", { name: "Review matching dependencies" }).click();
    await page.getByLabel(`${hostName} hosts ${existingName}`).check();
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Apply to selected dependencies" }).click();
    await page.getByRole("status").filter({ hasText: "Converted 1 dependencies to hosting." }).waitFor();
    const converted = await (await page.context().request.get(`${origin}/api/v1/nodes/${existing}/dependencies`)).json();
    assert.equal(converted[0].relationshipType, 2);
    assert.equal(converted[0].approvalStatus, 1);
    await page.locator("#hosting-host-type").selectOption(option("component_type", "Network"));
    await page.locator("#hosting-hosted-type").selectOption(hostedType);
    await page.getByRole("button", { name: "Add hosting rule" }).click();
    await page.getByRole("status").filter({ hasText: "Hosting rule added." }).waitFor();
    const rule = page.locator("li").filter({ hasText: "Network hosts Database" });
    await rule.getByRole("button", { name: "Remove" }).click();
    await page.getByRole("status").filter({ hasText: "Hosting rule removed." }).waitFor();
}

async function verifyDependencyTerminology(page) {
    const providerId = "40000000-0000-0000-0000-000000000001";
    const consumerId = "40000000-0000-0000-0000-000000000002";
    const providerName = "Demo restricted application";
    const consumerName = "Demo internal application";
    const edge = {
        id: "80000000-0000-0000-0000-000000000001",
        providerNodeId: providerId, providerName, providerKind: "UserApplication",
        consumerNodeId: consumerId, consumerName, consumerKind: "UserApplication",
        severity: 1, approvalStatus: 1, relationshipType: 1, requestDirection: 0,
        notes: null, networkProtocol: null, networkPort: null, rowVersion: 1
    };
    const edges = [edge, { ...edge, id: "80000000-0000-0000-0000-000000000002", relationshipType: 2, severity: 2 }];
    await page.route(`**/api/v1/nodes/${consumerId}/dependencies`, route => route.fulfill({ status: 200, json: edges }));
    await page.route("**/api/v1/nodes/dependency-map", route => route.fulfill({ status: 200, json: {
        nodes: [
            { id: providerId, name: providerName, nodeKind: "UserApplication", effectiveStatus: "Healthy" },
            { id: consumerId, name: consumerName, nodeKind: "UserApplication", effectiveStatus: "Healthy" }
        ], edges, isTruncated: false
    } }));

    await page.goto(`http://127.0.0.1:5187/inventory/${consumerId}`);
    await page.getByRole("heading", { name: consumerName, exact: true }).waitFor();
    await page.waitForFunction(edgeId => {
        const edge = document.querySelector(".dependency-map-canvas")?._cyreg?.cy?.getElementById(edgeId);
        return edge?.data("label") === "Hosting" && edge.data("lineStyle") === "dashed";
    }, edges[1].id);
    await page.locator("#inventory-dependencies > summary").click();
    assert.equal(await page.locator("#upstream-provider").count(), 0);
    await page.getByRole("button", { name: "Add upstream dependency" }).click();
    assert.equal(await page.locator('label[for="upstream-provider"]').innerText(), "Upstream provider");
    assert.equal(await page.locator('label[for="dependency-severity"]').innerText(), "Dependency strength");
    assert.equal(await page.locator("#dependency-relationship").inputValue(), "1");
    assert.equal(await page.getByRole("region", { name: "Upstream providers" }).getByRole("link", { name: providerName }).count(), 2);
    await page.getByRole("button", { name: "Edit dependency" }).first().click();
    assert.equal(await page.locator('label[for="edit-dependency-provider"]').innerText(), "Upstream provider");
    assert.equal(await page.locator('label[for="edit-dependency-severity"]').innerText(), "Dependency strength");
    assert.equal(await page.locator("#edit-dependency-relationship").inputValue(), "1");
    await page.goto("http://127.0.0.1:5187/inventory/new");
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    await page.getByText("Optional dependency", { exact: true }).click();
    assert.equal(await page.locator('label[for="new-upstream"]').innerText(), "Upstream provider (optional)");
    await page.locator("#new-upstream").selectOption(providerId);
    assert.equal(await page.locator('label[for="new-upstream-severity"]').innerText(), "Dependency strength");
    assert.equal(await page.locator("#new-upstream-relationship").inputValue(), "1");
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);

    page.once("dialog", dialog => dialog.accept());
    await page.goto("http://127.0.0.1:5187/dependencies");
    await page.getByLabel("Map scope").selectOption("overview");
    await page.getByText("Map legend").click();
    await page.getByRole("columnheader", { name: "Upstream provider" }).waitFor();
    await page.getByRole("columnheader", { name: "Downstream consumer" }).waitFor();
    await page.getByText("A downstream consumer relies on an upstream provider.").waitFor();
    await page.getByText("Arrows show potential status propagation from upstream provider to downstream consumer.", { exact: false }).waitFor();
    await page.goto("http://127.0.0.1:5187/operations/flow");
    await page.locator("#graph-service").selectOption(consumerId);
    await page.getByText("A downstream consumer relies on an upstream provider.", { exact: false }).waitFor();
    assert.equal(await page.locator("#graph").getByText(`${consumerName} depends on ${providerName}`, { exact: false }).count(), 1);
    assert.equal(await page.locator("#graph").getByText(`${consumerName} is hosted on ${providerName}`, { exact: false }).count(), 1);
    await page.unroute(`**/api/v1/nodes/${consumerId}/dependencies`);
    await page.unroute("**/api/v1/nodes/dependency-map");
}

async function verifyNotFound(page) {
    await page.goto("http://127.0.0.1:5187/not-found");
    await page.getByRole("heading", { name: "Not found" }).waitFor();
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    await page.getByRole("link", { name: "Go to the Accord dashboard" }).click();
    await page.getByRole("heading", { name: "Accord", exact: true }).waitFor();
}

async function verifyLanding(page) {
    await page.goto("http://127.0.0.1:5187/");
    await page.getByText("Signed in as Demo System Administrator (SystemAdmin).").waitFor();
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    await page.getByRole("link", { name: "Open operational dashboard" }).click();
    await page.getByRole("heading", { name: "My dashboard" }).waitFor();
}

async function verifyCalendarRedesign(page) {
    const id = "70000000-0000-0000-0000-000000000001";
    await page.route("**/api/v1/outages", route => route.fulfill({ status: 200, json: [{
        id, title: "Example calendar outage", description: null, type: "Unplanned", severity: "Minor",
        frequency: "Rare", status: "Active", startsAt: new Date().toISOString(), endsAt: null,
        createdAt: new Date().toISOString(), resolvedAt: null, rowVersion: 1, affectedNodes: [], updates: []
    }] }));
    await page.goto("http://127.0.0.1:5187/outages/calendar");
    const month = await page.locator("#calendar-month").innerText();
    await page.getByRole("button", { name: "Next month" }).click();
    assert.notEqual(await page.locator("#calendar-month").innerText(), month);
    await page.getByRole("button", { name: "Current month" }).click();
    assert.equal(await page.locator("#calendar-month").innerText(), month);
    await page.getByRole("link", { name: "Open outage details for Example calendar outage" }).click();
    await page.getByRole("heading", { name: "Example calendar outage", exact: true }).waitFor();
    await page.waitForFunction(() => document.activeElement === document.querySelector("#outage-details"), null, { timeout: 5000 });
    await page.goto("http://127.0.0.1:5187/outages?outageId=invalid");
    await page.getByText("This outage is not available to your account.").waitFor();
    await page.unroute("**/api/v1/outages");
}

async function verifyPublicPreviewRedesign(page) {
    let status = 200;
    await page.route("**/api/public-status/preview", route => status === 200
        ? route.fulfill({ status: 200, json: { generatedAt: "2025-01-01T10:00:00Z",
            services: [{ name: "Example public service", status: "Healthy" }, { name: "Example disruption", status: "Degraded" }] } })
        : route.fulfill({ status }));
    await page.goto("http://127.0.0.1:5187/public-status-preview");
    await page.getByText("Example public service").waitFor();
    await page.locator(".component-status-banner.degraded").getByText("Affected: 1 of 2").waitFor();
    assert.match(await page.locator(".component-status-list li").first().innerText(), /Example disruption/);
    status = 503;
    await page.getByRole("button", { name: "Refresh status preview" }).click();
    await page.getByRole("status").filter({ hasText: "data may be stale" }).waitFor();
    await page.getByText("Example public service").waitFor();
    status = 403;
    await page.getByRole("button", { name: "Refresh status preview" }).click();
    await page.getByRole("alert").waitFor();
    assert.equal(await page.getByText("Example public service").count(), 0);
    status = 200;
    await page.getByRole("button", { name: "Refresh status preview" }).click();
    await page.getByText("Example public service").waitFor();
    await page.setViewportSize({ width: 320, height: 800 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    await page.unroute("**/api/public-status/preview");
}

async function verifyOutageRedesign(page) {
    const nodeId = "40000000-0000-0000-0000-000000000001";
    const events = Array.from({ length: 26 }, (_, index) => ({
        id: `70000000-0000-0000-0000-${String(index).padStart(12, "0")}`,
        title: `Example outage ${String(index).padStart(2, "0")}`, description: null, type: "Unplanned",
        severity: "Minor", frequency: "Rare", status: index === 1 ? "Resolved" : "Active",
        startsAt: "2025-01-01T10:00:00Z", endsAt: null, createdAt: "2025-01-01T10:00:00Z",
        resolvedAt: null, rowVersion: 1, updates: [], affectedNodes: [{
            id: nodeId, name: "Example service", nodeKind: "UserApplication", impactStatus: "Degraded", isDirectlyAffected: true
        }]
    }));
    let outagesDenied = false;
    await page.route("**/api/v1/outages", route => outagesDenied
        ? route.fulfill({ status: 403 })
        : route.fulfill({ status: 200, json: events }));
    await page.route(`**/api/v1/outages/${events[0].id}/health-check-requests`, route => route.fulfill({
        status: 200, json: [{ id: "80000000-0000-0000-0000-000000000001", nodeName: "Example service",
            requestedAt: "2025-01-01T10:00:00Z", result: 2, respondedBy: "Owner", comments: "First outage response" }]
    }));
    let resolveRequests = 0, impactRequests = 0;
    await page.route(`**/api/v1/outages/${events[0].id}/resolve`, route => {
        resolveRequests++;
        return route.fulfill({ status: 204 });
    });
    await page.route(`**/api/v1/outages/${events[0].id}/not-actually-affected/*`, route => {
        impactRequests++;
        return route.fulfill({ status: 204 });
    });
    await page.goto("http://127.0.0.1:5187/outages");
    await page.getByText("Showing 1–20 of 26 visible outages.").waitFor();
    await page.getByRole("navigation", { name: "Outage pages" }).getByRole("button", { name: "Next" }).click();
    await page.getByText("Showing 21–26 of 26 visible outages.").waitFor();
    await page.getByLabel("Search by title").fill("Example outage 00");
    await page.getByText("Showing 1–1 of 1 visible outages.").waitFor();
    await page.getByRole("button", { name: "View details for Example outage 00" }).click();
    await page.waitForFunction(() => document.activeElement === document.querySelector("#outage-details"), null, { timeout: 5000 });
    await page.getByRole("button", { name: "View health-check responses" }).click();
    await page.getByText("First outage response").waitFor();
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Resolve outage" }).click();
    assert.equal(resolveRequests, 0);
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Not Actually Affected" }).click();
    assert.equal(impactRequests, 0);
    const resolveResponse = page.waitForResponse(response => response.url().endsWith(`/${events[0].id}/resolve`));
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Resolve outage" }).click();
    await resolveResponse;
    assert.equal(resolveRequests, 1);
    const impactResponse = page.waitForResponse(response => response.url().includes(`/${events[0].id}/not-actually-affected/`));
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Not Actually Affected" }).click();
    await impactResponse;
    assert.equal(impactRequests, 1);
    await page.locator("#outage-update").fill("Unsaved update");
    assert.equal(await page.locator("#incident-list").count(), 0);
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Back to outages" }).click();
    assert.equal(await page.locator("#outage-update").inputValue(), "Unsaved update");
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Back to outages" }).click();
    await page.getByLabel("Search by title").fill("Example outage 01");
    await page.getByRole("button", { name: "View details for Example outage 01" }).click();
    await page.getByRole("heading", { name: "Example outage 01", exact: true }).waitFor();
    assert.equal(await page.getByText("First outage response").count(), 0);
    await page.getByRole("button", { name: "Back to outages" }).click();
    outagesDenied = true;
    await page.getByLabel("Search by title").fill("Example outage 00");
    await page.getByRole("button", { name: "View details for Example outage 00" }).click();
    await page.getByRole("button", { name: "Retry loading outages" }).waitFor();
    assert.equal(await page.getByRole("heading", { name: "Example outage 01", exact: true }).count(), 0);
    outagesDenied = false;
    await page.getByRole("button", { name: "Retry loading outages" }).click();
    await page.getByRole("heading", { name: "Outages", exact: true }).waitFor();
    await page.getByText("Record outage or maintenance", { exact: true }).click();
    await page.locator("#outage-title").fill("Unsaved outage");
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("navigation", { name: "Outage workflows" }).getByRole("link", { name: "Outage calendar" }).click();
    assert.equal(await page.locator("#outage-title").inputValue(), "Unsaved outage");
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    page.once("dialog", dialog => dialog.accept());
    await page.goto("http://127.0.0.1:5187/inventory");
    await page.unroute("**/api/v1/outages");
    await page.unroute(`**/api/v1/outages/${events[0].id}/health-check-requests`);
    await page.unroute(`**/api/v1/outages/${events[0].id}/resolve`);
    await page.unroute(`**/api/v1/outages/${events[0].id}/not-actually-affected/*`);
}

async function verifyImportWizard(page) {
    const origin = "http://127.0.0.1:5187";
    const orgId = "10000000-0000-0000-0000-000000000001";
    const org = "Demo faculty";
    const header = "Name,Kind,Component Type,Org unit,Owning group,Environment,Environment Name,Criticality,Ownership and Visibility,Solution Type,Lifecycle Stage,Description,Link,Dependencies,Documentation,Tech Contact,Fit,Code Repo\r\n";
    const stamp = Date.now();
    const first = `Import app ${stamp}`, second = `Import business ${stamp}`;
    const row = (name, kind = "User application", environment = "Production", dependencies = "") =>
        `"${name.replaceAll('"', '""')}",${kind},Web Application,${org},,${environment},Prod,Tier 2,Managed,Vendor Software,Mature,Description,https://example.test/,"${dependencies}",https://example.test/docs,team@example.test,Good Fit,https://example.test/repo`;
    const upload = csv => page.locator("#import-file").setInputFiles({
        name: "components.csv", mimeType: "text/csv", buffer: Buffer.from(csv)
    });
    const post = (path, data) => page.context().request.post(`${origin}${path}`, {
        headers: { Origin: origin }, data
    });
    for (const [csv, message] of [
        ["Name,Kind\nwrong,header", "does not match the template."],
        [header, "The file must contain at least one component row."],
        [header + '"Unterminated', "Malformed CSV row '\"Unterminated'."]
    ]) {
        const response = await post("/api/v1/nodes/import/validate", { csv });
        assert.equal(response.status(), 200);
        const result = await response.json();
        assert.equal(result.canImport, false);
        assert.ok(result.rows.some(item => item.errors.some(error => error.includes(message))));
    }
    const malformed = await post("/api/v1/nodes/import/validate", {
        csv: header + [`"Unterminated`, row(`After malformed ${stamp}`), `"Another unterminated`].join("\r\n")
    });
    const malformedRows = (await malformed.json()).rows;
    assert.deepEqual(malformedRows.map(item => item.line), [2, 3, 4]);
    assert.equal(malformedRows[1].errors.length, 0, "valid rows after malformed rows must still be checked");
    const bareQuote = await post("/api/v1/nodes/import/validate", {
        csv: header + `Bad"quote,User application,${org},,Production,Tier 1`
    });
    assert.equal((await bareQuote.json()).canImport, false, "unescaped quotes must be rejected");
    const bom = await post("/api/v1/nodes/import/validate", {
        csv: `\ufeff"Name",${header.slice(5)}${row(`BOM ${stamp}`)}`
    });
    assert.equal((await bom.json()).canImport, true, "UTF-8 BOM and quoted headers must be accepted");
    const invalidOwnership = await post("/api/v1/nodes/import/validate", {
        csv: header + [
            row(`ID org unit ${stamp}`).replace(org, orgId),
            row(`Empty org unit ${stamp}`).replace(`${org},,`, ",,"),
            row(`Wrong org unit group ${stamp}`).replace(`${org},,`, `${org},Other creators,`),
            row(`Unknown group ${stamp}`).replace(`${org},,`, `${org},Unknown group,`),
            row(`ID group ${stamp}`).replace(`${org},,`, `${org},30000000-0000-0000-0000-000000000001,`)
        ].join("\r\n")
    });
    const ownershipRows = (await invalidOwnership.json()).rows;
    assert.equal(ownershipRows.length, 5);
    assert.ok(ownershipRows[0].errors.some(error => error.includes(`Org unit '${orgId}'`)));
    assert.ok(ownershipRows[1].errors.some(error => error.includes("Org unit ''")));
    assert.ok(ownershipRows[2].errors.some(error => error.includes(`Owning group 'Other creators' was not found in org unit '${org}'`)));
    assert.ok(ownershipRows[3].errors.some(error => error.includes(`Owning group 'Unknown group' was not found in org unit '${org}'`)));
    assert.ok(ownershipRows[4].errors.some(error => error.includes("Owning group '30000000-0000-0000-0000-000000000001'")));
    const invalidFields = row(`Invalid fields ${stamp}`).split(",");
    invalidFields[7] = "Tier 9";
    invalidFields[12] = "http://example.test";
    invalidFields[15] = "not-an-email";
    const invalidValues = await post("/api/v1/nodes/import/validate", {
        csv: header + invalidFields.join(",")
    });
    const fieldErrors = (await invalidValues.json()).rows[0].errors;
    assert.ok(fieldErrors.some(error => error.includes("Criticality 'Tier 9'")));
    assert.ok(fieldErrors.some(error => error.includes("Link 'http://example.test'")));
    assert.ok(fieldErrors.some(error => error.includes("Tech Contact 'not-an-email'")));
    const tooMany = await post("/api/v1/nodes/import/validate", {
        csv: header + Array(1001).fill("wrong,columns").join("\n")
    });
    const lastRow = (await tooMany.json()).rows.at(-1);
    assert.equal(lastRow.line, 1002);
    assert.match(lastRow.errors[0], /at most 1000 rows/);

    await page.getByRole("link", { name: "Import", exact: true }).click();
    await page.getByRole("heading", { name: "Step 1: Download template" }).waitFor();
    const [download] = await Promise.all([
        page.waitForEvent("download"),
        page.getByRole("link", { name: "Download template" }).click()
    ]);
    assert.equal(download.suggestedFilename(), "accord-components-template.csv");
    const contents = await require("node:fs/promises").readFile(await download.path(), "utf8");
    assert.equal(contents, header);
    await page.getByText("Template values and org units").click();
    await page.getByRole("region", { name: "Available org units" }).getByText(org, { exact: true }).waitFor();
    await page.setViewportSize({ width: 320, height: 800 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true,
        "the template instructions must reflow on a narrow screen");
    await page.getByRole("button", { name: "Continue to upload" }).click();
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true,
        "the file picker must reflow on a narrow screen");
    await page.setViewportSize({ width: 1280, height: 720 });
    await page.locator("#import-file").setInputFiles({
        name: "invalid.csv", mimeType: "text/csv", buffer: Buffer.from([0xff, 0xfe, 0xff])
    });
    await page.getByRole("alert").getByText("The file must be encoded as UTF-8.").waitFor();
    const invalid = header + [
        row(`Valid ${stamp}`), row(" demo restricted application ", "Technology component"),
        row(`Duplicate ${stamp}`), row(` duplicate ${stamp} `, "Business service"),
        row(`Invalid ${stamp}`, "Wrong kind", "Mars"), "Wrong,columns"
    ].join("\r\n");
    await upload(invalid);
    await page.getByRole("button", { name: "Validate file" }).click();
    await page.getByRole("heading", { name: "Step 3: Validation" }).waitFor();
    const validation = page.getByRole("region", { name: "Validation results" });
    await validation.getByRole("row").filter({ hasText: "demo restricted application" })
        .getByText("Name 'demo restricted application' already exists.").waitFor();
    assert.equal(await validation.getByText(/Name '.*' is duplicated in this file\./).count(), 2);
    await validation.getByText("Kind 'Wrong kind' must be an active value from the template instructions.").waitFor();
    await validation.getByText("Environment 'Mars' must be an active value from the template instructions.").waitFor();
    await validation.getByText("Expected 18 columns in the template order; found 2 in row 'Wrong,columns'.").waitFor();
    assert.equal(await page.getByRole("button", { name: "Import components" }).isDisabled(), true);
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("link", { name: "Back to inventory" }).click();
    await page.getByRole("heading", { name: "Step 3: Validation" }).waitFor();
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
    await page.getByRole("button", { name: "Choose another file" }).click();

    const good = header + [row(first, "Technology component"), row(second, "Business service")].join("\r\n");
    await upload(good);
    await page.getByRole("button", { name: "Validate file" }).click();
    await page.getByText("All rows are valid and ready to import.").waitFor();
    assert.equal(await page.getByRole("button", { name: "Import components" }).isEnabled(), true);

    const create = await post("/api/v1/nodes", {
        name: first, nodeKind: 2, orgUnitId: orgId, environment: 1, lifecycleStage: 1,
        criticalityTier: 2, ownerGroupId: null
    });
    assert.equal(create.status(), 201);
    const createdId = (await create.json()).id;
    await page.getByRole("button", { name: "Import components" }).click();
    await page.getByText("The file is no longer valid.", { exact: false }).waitFor();
    assert.equal(await page.getByRole("button", { name: "Import components" }).isDisabled(), true);
    let listing = await (await page.context().request.get(`${origin}/api/v1/nodes`)).json();
    assert.equal(listing.filter(item => item.name === second).length, 0, "a stale import must create no rows");
    const duplicateCreate = await post("/api/v1/nodes", {
        name: ` ${first.toUpperCase()} `, nodeKind: 5, orgUnitId: orgId, environment: 1,
        lifecycleStage: 1, criticalityTier: 2, ownerGroupId: null
    });
    assert.equal(duplicateCreate.status(), 409);
    const rename = await post(`/api/v1/nodes/${createdId}/name`, { name: "Demo restricted application" });
    assert.equal(rename.status(), 409);
    const node = await (await page.context().request.get(`${origin}/api/v1/nodes/${createdId}`)).json();
    const edit = await post(`/api/v1/nodes/${createdId}/edit`, {
        rowVersion: node.rowVersion, name: " DEMO RESTRICTED APPLICATION ", environment: 1,
        lifecycleStage: 1, criticalityTier: 2, owners: []
    });
    assert.equal(edit.status(), 409);

    await page.getByRole("button", { name: "Choose another file" }).click();
    const importedFirst = `Import technology, "quoted" ${stamp}`;
    await upload(header + [row(importedFirst, "Technology component"), row(second, "Business service")].join("\r\n"));
    await page.getByRole("button", { name: "Validate file" }).click();
    await page.getByText("All rows are valid and ready to import.").waitFor();
    const importResponse = page.waitForResponse(response => new URL(response.url()).pathname === "/api/v1/nodes/import" &&
        response.request().method() === "POST");
    await page.getByRole("button", { name: "Import components" }).click();
    const importResult = await importResponse;
    assert.equal(importResult.status(), 200, await importResult.text());
    const importBody = await importResult.json();
    assert.equal(importBody.imported, true, JSON.stringify(importBody));
    await page.getByRole("heading", { name: "Step 4: Results" }).waitFor();
    await page.getByText("Imported 2 component(s).").waitFor();
    assert.equal(await page.getByRole("link", { name: "Imported: view component" }).count(), 2);
    listing = await (await page.context().request.get(`${origin}/api/v1/nodes`)).json();
    assert.equal(listing.find(item => item.name === importedFirst).nodeKind, "TechComponent");
    assert.equal(listing.find(item => item.name === second).nodeKind, "BusinessService");
    const imported = await (await page.context().request.get(
        `${origin}/api/v1/nodes/${listing.find(item => item.name === importedFirst).id}`)).json();
    assert.equal(imported.orgUnitId, orgId);
    assert.equal(imported.environment, "Prod");
    assert.equal(imported.lifecycleStage, "Active");
    assert.equal(imported.criticalityTier, "Tier2High");
    assert.equal(imported.visibilityTier, "Restricted");
    assert.equal(imported.description, "Description");
    assert.equal(imported.componentMetadata.technicalContact, "team@example.test");
    assert.equal(imported.componentMetadata.environmentName, "Prod");
    assert.equal(imported.serviceUrl, "https://example.test/");

    const newOrgA = `New faculty A ${stamp}`, newOrgB = `New faculty B ${stamp}`;
    const newOrgCsv = header + [
        row(`New org first ${stamp}`).replace(org, newOrgA),
        row(`New org second ${stamp}`).replace(org, ` ${newOrgA.toUpperCase()} `),
        row(`New org third ${stamp}`).replace(org, newOrgB)
    ].join("\r\n");
    const proposed = await (await post("/api/v1/nodes/import/validate", { csv: newOrgCsv })).json();
    assert.equal(proposed.canImport, true, JSON.stringify(proposed));
    assert.deepEqual(proposed.newOrgUnits, [newOrgA, newOrgB]);
    for (const confirmedOrgUnits of [[], [newOrgA]]) {
        const denied = await (await post("/api/v1/nodes/import", { csv: newOrgCsv, confirmedOrgUnits })).json();
        assert.equal(denied.imported, false);
        assert.ok(denied.rows.some(item => item.errors.some(error => error.includes("not all confirmed"))));
    }
    let adminData = await (await page.context().request.get(`${origin}/api/v1/org-unit-administration`)).json();
    assert.equal(adminData.orgUnits.some(item => item.name === newOrgA || item.name === newOrgB), false);
    await page.getByRole("button", { name: "Import another file" }).click();
    await page.getByRole("button", { name: "Continue to upload" }).click();
    await upload(newOrgCsv);
    await page.getByRole("button", { name: "Validate file" }).click();
    await page.getByText("All rows are valid. Confirm every new org unit before importing.").waitFor();
    const importButton = page.getByRole("button", { name: "Import components" });
    const firstConfirm = page.getByRole("checkbox", { name: `Create org unit: ${newOrgA}` });
    const secondConfirm = page.getByRole("checkbox", { name: `Create org unit: ${newOrgB}` });
    assert.equal(await importButton.isDisabled(), true);
    await firstConfirm.check();
    assert.equal(await importButton.isDisabled(), true);
    await secondConfirm.check();
    assert.equal(await importButton.isEnabled(), true);
    await firstConfirm.uncheck();
    assert.equal(await importButton.isDisabled(), true);
    await firstConfirm.check();
    await importButton.click();
    await page.getByText("Imported 3 component(s).").waitFor();
    adminData = await (await page.context().request.get(`${origin}/api/v1/org-unit-administration`)).json();
    const createdOrgA = adminData.orgUnits.find(item => item.name === newOrgA);
    assert.ok(createdOrgA);
    assert.ok(adminData.orgUnits.some(item => item.name === newOrgB));
    listing = await (await page.context().request.get(`${origin}/api/v1/nodes`)).json();
    const firstNewOrgNode = listing.find(item => item.name === `New org first ${stamp}`);
    const secondNewOrgNode = listing.find(item => item.name === `New org second ${stamp}`);
    const firstDetails = await (await page.context().request.get(`${origin}/api/v1/nodes/${firstNewOrgNode.id}`)).json();
    const secondDetails = await (await page.context().request.get(`${origin}/api/v1/nodes/${secondNewOrgNode.id}`)).json();
    assert.equal(firstDetails.orgUnitId, createdOrgA.id);
    assert.equal(secondDetails.orgUnitId, createdOrgA.id);

    const groupCsv = header + row(`Named group ${stamp}`).replace(`${org},,`, " demo FACULTY , DEMO CREATORS ,");
    const groupImport = await (await post("/api/v1/nodes/import", { csv: groupCsv })).json();
    assert.equal(groupImport.imported, true, JSON.stringify(groupImport));
    const grants = await (await page.context().request.get(`${origin}/api/v1/nodes/${groupImport.rows[0].id}/groups`)).json();
    assert.equal(grants.find(item => item.name === "Demo creators").accessLevel, 4);

    const staleOrg = `Concurrent faculty ${stamp}`;
    const staleOrgCsv = header + row(`Stale org import ${stamp}`).replace(org, staleOrg);
    assert.deepEqual((await (await post("/api/v1/nodes/import/validate", { csv: staleOrgCsv })).json()).newOrgUnits, [staleOrg]);
    assert.equal((await post("/api/v1/org-unit-administration/org-units", { name: staleOrg })).status(), 200);
    const staleOrgResult = await (await post("/api/v1/nodes/import", { csv: staleOrgCsv, confirmedOrgUnits: [staleOrg] })).json();
    assert.equal(staleOrgResult.imported, false);
    assert.ok(staleOrgResult.rows[0].errors.some(error => error.includes("changed")));

    const provider = `Import provider ${stamp}`, consumer = `Import consumer ${stamp}`;
    const graphCsv = header + [row(provider, "Technology component"), row(consumer, "User application", "Production", provider)].join("\r\n");
    const graphResult = await (await post("/api/v1/nodes/import", { csv: graphCsv })).json();
    assert.equal(graphResult.imported, true);
    const consumerId = graphResult.rows.find(item => item.name === consumer).id;
    const edges = await (await page.context().request.get(`${origin}/api/v1/nodes/${consumerId}/dependencies`)).json();
    assert.equal(edges.length, 1);
    assert.equal(edges[0].providerName, provider);
    assert.equal(edges[0].relationshipType, 1);
    assert.equal(edges[0].approvalStatus, 1);
    const cycleCsv = header + [row(`Cycle A ${stamp}`, "User application", "Production", `Cycle B ${stamp}`),
        row(`Cycle B ${stamp}`, "User application", "Production", `Cycle A ${stamp}`)].join("\r\n");
    const cycle = await (await post("/api/v1/nodes/import", { csv: cycleCsv })).json();
    assert.equal(cycle.imported, false);
    assert.ok(cycle.rows.every(item => item.errors.some(error => error.includes("cycle"))));
    const invalidDetails = header + row(`Invalid fields ${stamp}`, "User application", "Production", "Missing provider")
        .replace("Vendor Software", "Unsupported solution")
        .replace("https://example.test/", "http://example.test/")
        .replace("team@example.test", "invalid email");
    const invalidResult = await (await post("/api/v1/nodes/import/validate", { csv: invalidDetails })).json();
    assert.equal(invalidResult.canImport, false);
    for (const fragment of ["Solution Type", "Link", "Tech Contact", "does not match"])
        assert.ok(invalidResult.rows[0].errors.some(error => error.includes(fragment)), fragment);
    const reversed = header + [row(`Business provider ${stamp}`, "Business service"),
        row(`Technology consumer ${stamp}`, "Technology component", "Production", `Business provider ${stamp}`)].join("\r\n");
    const reversedResult = await (await post("/api/v1/nodes/import/validate", { csv: reversed })).json();
    assert.ok(reversedResult.rows[1].errors.some(error => error.includes("higher architecture layer")));
    const existingProviderId = "40000000-0000-0000-0000-000000000001";
    const activeProviderOutage = await post("/api/v1/outages", {
        title: `Import provider outage ${stamp}`, type: 2, severity: 3, frequency: 3,
        startsAt: new Date().toISOString(), endsAt: null, affectedNodeIds: [existingProviderId]
    });
    assert.equal(activeProviderOutage.status(), 201, await activeProviderOutage.text());
    const activeProviderOutageId = (await activeProviderOutage.json()).id;
    const existingDependency = header + row(`Existing provider consumer ${stamp}`, "User application", "Production", " DEMO RESTRICTED APPLICATION ");
    const existingResult = await (await post("/api/v1/nodes/import", { csv: existingDependency })).json();
    assert.equal(existingResult.imported, true, JSON.stringify(existingResult));
    const impacted = await (await page.context().request.get(`${origin}/api/v1/nodes/${existingResult.rows[0].id}`)).json();
    assert.equal(impacted.effectiveStatus, "Outage", "approved imported dependencies must propagate existing status");
    const providerOutage = await (await page.context().request.get(`${origin}/api/v1/outages/${activeProviderOutageId}`)).json();
    assert.equal((await post(`/api/v1/outages/${activeProviderOutageId}/resolve`, { rowVersion: providerOutage.rowVersion })).status(), 204);

    const retiredExistingName = `Existing retired provider ${stamp}`;
    const retiredExisting = await post("/api/v1/nodes", {
        name: retiredExistingName, nodeKind: 1, orgUnitId: orgId, environment: 1, lifecycleStage: 3,
        criticalityTier: 2, ownerGroupId: null
    });
    assert.equal(retiredExisting.status(), 201, await retiredExisting.text());
    const retiredExistingId = (await retiredExisting.json()).id;
    const retiredProvider = `Imported retired provider ${stamp}`, activeProvider = `Imported active provider ${stamp}`;
    const activeConsumer = `Consumer of retired ${stamp}`, retiredConsumer = `Retired consumer ${stamp}`;
    const existingConsumer = `Consumer of existing retired ${stamp}`;
    const retiredCsv = header + [
        row(retiredProvider, "Technology component").replace(",Mature,", ",End of Life,"),
        row(activeProvider, "Technology component"),
        row(activeConsumer, "User application", "Production", retiredProvider),
        row(retiredConsumer, "User application", "Production", activeProvider).replace(",Mature,", ",End of Life,"),
        row(existingConsumer, "User application", "Production", retiredExistingName)
    ].join("\r\n");
    const retiredValidation = await (await post("/api/v1/nodes/import/validate", { csv: retiredCsv })).json();
    assert.equal(retiredValidation.canImport, true, JSON.stringify(retiredValidation));
    const retiredResult = await (await post("/api/v1/nodes/import", { csv: retiredCsv })).json();
    assert.equal(retiredResult.imported, true, JSON.stringify(retiredResult));
    const idFor = name => retiredResult.rows.find(item => item.name === name).id;
    const consumerEdges = await (await page.context().request.get(`${origin}/api/v1/nodes/${idFor(activeConsumer)}/dependencies`)).json();
    assert.equal(consumerEdges[0].providerRetired, true);
    assert.equal(consumerEdges[0].consumerRetired, false);
    const retiredConsumerEdges = await (await page.context().request.get(`${origin}/api/v1/nodes/${idFor(activeProvider)}/dependencies`)).json();
    assert.equal(retiredConsumerEdges[0].consumerRetired, true);
    const existingEdges = await (await page.context().request.get(`${origin}/api/v1/nodes/${idFor(existingConsumer)}/dependencies`)).json();
    assert.equal(existingEdges[0].providerRetired, true);
    const activeDetails = await (await page.context().request.get(`${origin}/api/v1/nodes/${idFor(activeConsumer)}`)).json();
    const retirement = await post(`/api/v1/nodes/${idFor(activeConsumer)}/retire`, { rowVersion: activeDetails.rowVersion });
    assert.equal(retirement.status(), 409, "active dependencies must still block retirement");
    const retiredCycle = header + [
        row(`Retired cycle A ${stamp}`, "User application", "Production", `Retired cycle B ${stamp}`).replace(",Mature,", ",End of Life,"),
        row(`Retired cycle B ${stamp}`, "User application", "Production", `Retired cycle A ${stamp}`).replace(",Mature,", ",End of Life,")
    ].join("\r\n");
    const retiredCycleResult = await (await post("/api/v1/nodes/import", { csv: retiredCycle })).json();
    assert.equal(retiredCycleResult.imported, false);
    assert.ok(retiredCycleResult.rows.every(item => item.errors.some(error => error.includes("cycle"))));

    await page.goto(`${origin}/inventory/${idFor(activeConsumer)}`);
    await page.getByText("Retired components require attention.", { exact: false }).waitFor();
    await page.getByRole("link", { name: retiredProvider }).waitFor();
    await page.goto(`${origin}/inventory/${idFor(activeProvider)}`);
    await page.getByText("Retired components require attention.", { exact: false }).waitFor();
    await page.getByRole("link", { name: retiredConsumer }).waitFor();
    await page.goto(`${origin}/inventory/${idFor(retiredProvider)}`);
    await page.getByText("This component is retired.", { exact: false }).waitFor();

    const manualConsumer = idFor(activeProvider);
    const addRetired = await post(`/api/v1/nodes/${manualConsumer}/dependencies`, { providerNodeId: retiredExistingId });
    assert.equal(addRetired.status(), 201, await addRetired.text());
    const manualEdgeId = (await addRetired.json()).id;
    const manualEdges = await (await page.context().request.get(`${origin}/api/v1/nodes/${manualConsumer}/dependencies`)).json();
    const manualEdge = manualEdges.find(edge => edge.id === manualEdgeId);
    const editRetired = await post(`/api/v1/nodes/${manualConsumer}/dependencies/${manualEdgeId}/edit`, {
        rowVersion: manualEdge.rowVersion, providerNodeId: retiredExistingId, severity: 2,
        relationshipType: manualEdge.relationshipType, requestDirection: 0, notes: null,
        networkProtocol: null, networkPort: null
    });
    assert.equal(editRetired.status(), 204, await editRetired.text());

    const readers = "30000000-0000-0000-0000-000000000002";
    for (const [nodeId, accessLevel] of [[idFor(activeConsumer), 2], [idFor(retiredProvider), 1],
        [idFor(activeProvider), 2], [idFor(retiredConsumer), 1]]) {
        const grant = await post(`/api/v1/nodes/${nodeId}/groups/${readers}/checked`, { accessLevel, expectedAccessLevel: null });
        assert.equal(grant.status(), 204, await grant.text());
    }
    const readContext = await page.context().browser().newContext();
    try {
        await readContext.request.post(`${origin}/api/demo/session`, {
            headers: { Origin: origin }, data: { personaId: "partner" }
        });
        let visibleEdges = await (await readContext.request.get(`${origin}/api/v1/nodes/${idFor(activeConsumer)}/dependencies`)).json();
        assert.equal(visibleEdges[0].providerRetired, null, "Reference access must not disclose lifecycle");
        assert.equal(visibleEdges[0].consumerRetired, false);
        const providerEdges = await (await readContext.request.get(`${origin}/api/v1/nodes/${idFor(activeProvider)}/dependencies`)).json();
        assert.equal(providerEdges.find(edge => edge.consumerNodeId === idFor(retiredConsumer)).consumerRetired, null);
        const readerPage = await readContext.newPage();
        await readerPage.goto(`${origin}/inventory/${idFor(activeConsumer)}`);
        await readerPage.getByRole("heading", { name: activeConsumer, exact: true }).waitFor();
        assert.equal(await readerPage.getByText("Retired components require attention.", { exact: false }).count(), 0);
        const grant = await post(`/api/v1/nodes/${idFor(retiredProvider)}/groups/${readers}/checked`,
            { accessLevel: 2, expectedAccessLevel: 1 });
        assert.equal(grant.status(), 204, await grant.text());
        visibleEdges = await (await readContext.request.get(`${origin}/api/v1/nodes/${idFor(activeConsumer)}/dependencies`)).json();
        assert.equal(visibleEdges[0].providerRetired, true);
        await readerPage.reload();
        await readerPage.getByText("Retired components require attention.", { exact: false }).waitFor();
    } finally { await readContext.close(); }
    const removed = await post(`/api/v1/nodes/${idFor(activeConsumer)}/dependencies/${consumerEdges[0].id}/remove`);
    assert.equal(removed.status(), 204, await removed.text());
    await page.goto(`${origin}/inventory/${idFor(activeConsumer)}`);
    await page.getByRole("heading", { name: activeConsumer, exact: true }).waitFor();
    assert.equal(await page.getByText("Retired components require attention.", { exact: false }).count(), 0);

    if (process.env.ACCORD_SAMPLE_IMPORT) {
        const csv = await require("node:fs/promises").readFile(process.env.ACCORD_SAMPLE_IMPORT, "utf8");
        const sampleValidation = await (await post("/api/v1/nodes/import/validate", { csv })).json();
        assert.equal(sampleValidation.canImport, true, JSON.stringify(sampleValidation.rows.filter(item => item.errors.length)));
        const sampleImport = await (await post("/api/v1/nodes/import", { csv })).json();
        assert.equal(sampleImport.imported, true, JSON.stringify(sampleImport.rows.filter(item => item.errors.length)));
        assert.equal(sampleImport.rows.length, 23);
        const sampleIds = new Set(sampleImport.rows.map(item => item.id));
        const map = await (await page.context().request.get(`${origin}/api/v1/nodes/dependency-map`)).json();
        assert.equal(map.edges.filter(edge => sampleIds.has(edge.providerNodeId) && sampleIds.has(edge.consumerNodeId)).length, 27);
        const coreId = sampleImport.rows.find(item => item.name === "Core Network").id;
        const core = await (await page.context().request.get(`${origin}/api/v1/nodes/${coreId}`)).json();
        assert.equal(core.componentMetadata.technicalContact, "network-ops@campus.edu");
        assert.equal(core.documentationUrl, "https://wiki.campus.edu/net/core");
    }

    const network = `Import network ${stamp}`, server = `Import server ${stamp}`,
        iis = `Import IIS ${stamp}`, database = `Import database ${stamp}`,
        app = `Import hosted application ${stamp}`;
    const typedRow = (name, type, dependencies = "") =>
        row(name, "Technology component", "Production", dependencies)
            .replace("Technology component,Web Application", `Technology component,${type}`);
    const hostingCsv = header + [
        typedRow(network, "Network"),
        typedRow(server, "Server", network),
        typedRow(iis, "Web Server (IIS)", server),
        typedRow(database, "Database"),
        row(app, "User application", "Production", `${iis},${database}`)
    ].join("\r\n");
    const hostingValidation = await (await post("/api/v1/nodes/import/validate", { csv: hostingCsv })).json();
    assert.equal(hostingValidation.canImport, true, JSON.stringify(hostingValidation.rows));
    const hostingImport = await (await post("/api/v1/nodes/import", { csv: hostingCsv })).json();
    assert.equal(hostingImport.imported, true, JSON.stringify(hostingImport.rows));
    const hostingId = name => hostingImport.rows.find(item => item.name === name).id;
    for (const [consumer, provider] of [[server, network], [iis, server], [app, iis]]) {
        const relationships = await (await page.context().request.get(`${origin}/api/v1/nodes/${hostingId(consumer)}/dependencies`)).json();
        const edge = relationships.find(item => item.providerNodeId === hostingId(provider));
        assert.equal(edge.relationshipType, 2, `${provider} should host ${consumer}`);
        assert.equal(edge.approvalStatus, 1);
    }
    const applicationEdges = await (await page.context().request.get(`${origin}/api/v1/nodes/${hostingId(app)}/dependencies`)).json();
    assert.equal(applicationEdges.find(item => item.providerNodeId === hostingId(database)).relationshipType, 1);

    if (process.env.ACCORD_HOSTING_IMPORT) {
        const csv = await require("node:fs/promises").readFile(process.env.ACCORD_HOSTING_IMPORT, "utf8");
        const validation = await (await post("/api/v1/nodes/import/validate", { csv })).json();
        assert.equal(validation.canImport, true, JSON.stringify(validation.rows.filter(item => item.errors.length)));
        const result = await (await post("/api/v1/nodes/import", { csv, confirmedOrgUnits: validation.newOrgUnits })).json();
        assert.equal(result.imported, true, JSON.stringify(result.rows.filter(item => item.errors.length)));
        const ids = new Set(result.rows.map(item => item.id));
        const map = await (await page.context().request.get(`${origin}/api/v1/nodes/dependency-map`)).json();
        const hosting = map.edges.filter(edge => ids.has(edge.providerNodeId) && ids.has(edge.consumerNodeId) &&
            edge.relationshipType === 2 && edge.approvalStatus === 1);
        const children = new Map();
        for (const edge of hosting) {
            if (!children.has(edge.providerNodeId)) children.set(edge.providerNodeId, []);
            children.get(edge.providerNodeId).push(edge.consumerNodeId);
        }
        const hasChain = (id, depth, seen = new Set()) =>
            depth === 0 || !seen.has(id) && (children.get(id) ?? []).some(next => hasChain(next, depth - 1, new Set([...seen, id])));
        assert.ok([...children.keys()].some(id => hasChain(id, 3)), "import should create a four-level hosting chain");
        await page.goto(`${origin}/dependencies`);
        await page.getByLabel("Map scope").selectOption("overview");
        await page.waitForFunction(() => {
            const graph = document.querySelector(".dependency-map-canvas")?._cyreg?.cy;
            return graph && graph.nodes().some(node => node.parents().length >= 3);
        }, null, { timeout: 60000 });
    }

    const concurrentName = `Concurrent import ${stamp}`;
    const concurrentCsv = header + row(concurrentName);
    const concurrent = await Promise.all([
        post("/api/v1/nodes/import", { csv: concurrentCsv }),
        post("/api/v1/nodes/import", { csv: concurrentCsv })
    ]);
    assert.deepEqual(concurrent.map(response => response.status()), [200, 200]);
    const outcomes = await Promise.all(concurrent.map(response => response.json()));
    assert.equal(outcomes.filter(result => result.imported).length, 1);
    assert.equal(outcomes.filter(result => !result.canImport && !result.imported).length, 1);
    listing = await (await page.context().request.get(`${origin}/api/v1/nodes`)).json();
    assert.equal(listing.filter(item => item.name === concurrentName).length, 1);

    const partner = await page.context().browser().newContext();
    try {
        const signIn = await partner.request.post(`${origin}/api/demo/session`, {
            headers: { Origin: origin }, data: { personaId: "partner" }
        });
        assert.equal(signIn.status(), 200);
        for (const path of ["/api/v1/nodes/import/validate", "/api/v1/nodes/import"]) {
            const response = await partner.request.post(`${origin}${path}`, {
                headers: { Origin: origin }, data: { csv: good }
            });
            assert.equal(response.status(), 403, `${path} must require system administrator`);
        }
        const deniedOption = await partner.request.post(`${origin}/api/v1/taxonomy/component-options`, {
            headers: { Origin: origin },
            data: { group: "component_type", name: `Unauthorized ${stamp}`, behavior: null, sortOrder: 1, isActive: true }
        });
        assert.equal(deniedOption.status(), 403);
        const partnerPage = await partner.newPage();
        await partnerPage.goto(`${origin}/inventory`);
        await partnerPage.getByRole("heading", { name: "Inventory items" }).waitFor();
        assert.equal(await partnerPage.getByRole("link", { name: "Import", exact: true }).count(), 0);
        await partnerPage.goto(`${origin}/inventory/import`);
        await partnerPage.getByText("Component import is available to system administrators.").waitFor();
    } finally { await partner.close(); }
}

async function verifyComponentValueEditor(page) {
    const origin = "http://127.0.0.1:5187";
    const name = `Custom component type ${Date.now()}`;
    await page.goto(`${origin}/administration/inventory`);
    await page.getByRole("heading", { name: "Component values" }).waitFor();
    await page.locator("#component-option-name").fill(name);
    page.once("dialog", dialog => dialog.dismiss());
    await page.locator("#component-option-group").selectOption("fit");
    assert.equal(await page.locator("#component-option-group").inputValue(), "component_type");
    assert.equal(await page.locator("#component-option-name").inputValue(), name);
    await page.locator("#component-option-sort").fill("100");
    await page.getByRole("button", { name: "Save value" }).click();
    await page.getByRole("status").filter({ hasText: "Component value saved." }).waitFor();
    const taxonomy = await (await page.context().request.get(`${origin}/api/v1/taxonomy`)).json();
    const option = taxonomy.componentOptions.find(item => item.name === name);
    assert.ok(option?.isActive);
    await page.locator("#component-option-name").fill(`${name} updated`);
    await page.locator("#component-option-sort").fill("101");
    await page.getByLabel("Active", { exact: true }).uncheck();
    await page.getByRole("button", { name: "Save value" }).click();
    await page.getByRole("status").filter({ hasText: "Component value saved." }).waitFor();
    const updated = (await (await page.context().request.get(`${origin}/api/v1/taxonomy`)).json())
        .componentOptions.find(item => item.id === option.id);
    assert.equal(updated.name, `${name} updated`);
    assert.equal(updated.isActive, false);
    await page.goto(`${origin}/inventory/new`);
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    assert.equal(await page.locator("#new-component-type option").filter({ hasText: updated.name }).count(), 0);
}

async function verifyDirectoryRedesign(page) {
    const records = ["UserApplication", "AutomatedProcess"].flatMap((nodeKind, kind) =>
        Array.from({ length: 26 }, (_, index) => ({
            id: `90000000-0000-0000-000${kind}-0000000000${String(index).padStart(2, "0")}`,
            name: `Example ${String(index).padStart(2, "0")}`, nodeKind,
            effectiveStatus: ["Degraded", "Outage", null, "Planned"][index] ?? (index === 2 ? null : "Healthy")
        })));
    await page.route("**/api/v1/nodes/directory", route => route.fulfill({ status: 200, json: records }));
    for (const [path, title, kind] of [["catalogue", "Application catalogue", 0], ["integrations", "Integrations", 1]]) {
        await page.goto(`http://127.0.0.1:5187/${path}`);
        await page.getByText("Showing 1–20 of 26 visible records.").waitFor();
        if (path === "catalogue") {
            for (const [index, color] of [[0, "rgb(71, 55, 25)"], [1, "rgb(74, 37, 41)"], [2, "rgb(48, 56, 66)"], [3, "rgb(57, 65, 74)"]]) {
                const row = page.getByRole("row").filter({ hasText: `Example 0${index}` });
                assert.equal(await row.evaluate(element => getComputedStyle(element).backgroundColor), color);
            }
        }
        await page.getByRole("navigation", { name: `${title} pages` }).getByRole("button", { name: "Next" }).click();
        await page.getByText("Showing 21–26 of 26 visible records.").waitFor();
        await page.getByLabel("Search by name, status, or authorized alias").fill("Example 01");
        await page.getByText("Showing 1–1 of 1 visible records.").waitFor();
        await page.getByRole("link", { name: "View details for Example 01" }).click();
        await page.waitForURL(`**/inventory/90000000-0000-0000-000${kind}-000000000001`);
        await page.setViewportSize({ width: 320, height: 800 });
        await page.goto(`http://127.0.0.1:5187/${path}`);
        await page.getByText("Showing 1–20 of 26 visible records.").waitFor();
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
        const accessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(accessibility.violations.map(item => item.id), []);
        await page.setViewportSize({ width: 1280, height: 720 });
    }
    await page.getByLabel("Filter by interface type").fill("REST");
    const navigation = page.getByRole("navigation", { name: "Primary navigation" });
    await navigation.getByRole("link", { name: "Application catalogue" }).click();
    await page.getByRole("heading", { name: "Application catalogue", exact: true }).waitFor();
    await page.getByText("Showing 1–20 of 26 visible records.").waitFor();
    await page.getByRole("columnheader", { name: "Target state" }).waitFor();
    await page.getByLabel("Filter by target state").fill("Invest");
    await navigation.getByRole("link", { name: "Integrations", exact: true }).click();
    await page.getByRole("heading", { name: "Integrations", exact: true }).waitFor();
    await page.getByText("Showing 1–20 of 26 visible records.").waitFor();
    await page.getByRole("columnheader", { name: "Interface type" }).waitFor();
    assert.equal(await page.getByLabel("Filter by interface type").inputValue(), "");
    await page.goBack();
    await page.getByRole("heading", { name: "Application catalogue", exact: true }).waitFor();
    await page.getByText("Showing 1–20 of 26 visible records.").waitFor();
    assert.equal(await page.getByLabel("Filter by target state").inputValue(), "");
    await page.goForward();
    await page.getByRole("heading", { name: "Integrations", exact: true }).waitFor();
    await page.unroute("**/api/v1/nodes/directory");
    const nodeId = "40000000-0000-0000-0000-000000000001";
    await page.goto("http://127.0.0.1:5187/catalogue");
    await page.getByLabel("Search by name, status, or authorized alias").fill("Demo restricted application");
    await page.getByRole("link", { name: "Operational status for Demo restricted application" }).click();
    await page.waitForURL(`**/inventory/${nodeId}/status`);
    await page.getByRole("heading", { name: "Demo restricted application", exact: true }).waitFor();
    await page.goto("http://127.0.0.1:5187/catalogue");
    await page.getByLabel("Search by name, status, or authorized alias").fill("Demo restricted application");
    await page.getByRole("link", { name: "View details for Demo restricted application" }).click();
    await page.waitForURL(`**/inventory/${nodeId}`);
    await page.getByRole("heading", { name: "Demo restricted application", exact: true }).waitFor();
    await page.locator("#inventory-profile > summary").click();
    await page.locator("#profile-queue").fill("Directory navigation queue");
    await page.getByRole("button", { name: "Save profile" }).click();
    await page.getByRole("status").filter({ hasText: "Profile saved." }).waitFor();
    await page.goto("http://127.0.0.1:5187/catalogue");
    await page.getByLabel("Search by name, status, or authorized alias").fill("Demo restricted application");
    await page.getByRole("link", { name: "View details for Demo restricted application" }).click();
    await page.waitForURL(`**/inventory/${nodeId}`);
    await page.locator("#inventory-profile > summary").click();
    await page.locator("#inventory-profile").getByText("Directory navigation queue", { exact: true }).waitFor();

    const origin = "http://127.0.0.1:5187";
    const revoke = await page.context().request.post(`${origin}/api/v1/groups/30000000-0000-0000-0000-000000000002/members/20000000-0000-0000-0000-000000000004/remove`,
        { headers: { Origin: origin } });
    assert.equal(revoke.status(), 204);
    const partner = await page.context().browser().newContext();
    try {
        await partner.request.post(`${origin}/api/demo/session`, { headers: { Origin: origin }, data: { personaId: "partner" } });
        const partnerPage = await partner.newPage();
        await partnerPage.goto(`${origin}/catalogue`);
        await partnerPage.getByLabel("Search by name, status, or authorized alias").fill("Demo restricted application");
        await partnerPage.getByRole("link", { name: "View details for Demo restricted application" }).click();
        await partnerPage.waitForURL(`**/inventory/${nodeId}`);
        await partnerPage.getByText("Reference access:", { exact: false }).waitFor();
        assert.equal(await partnerPage.getByText("Private demo details").count(), 0);
    } finally { await partner.close(); }
}

async function verifyInventoryRedesign(page) {
    const records = Array.from({ length: 26 }, (_, index) => ({
        id: `90000000-0000-0000-0000-${String(index).padStart(12, "0")}`,
        name: `Example ${String(index).padStart(2, "0")}`, nodeKind: "UserApplication",
        effectiveStatus: index === 0 ? "Degraded" : "Healthy",
        ...(index === 0 ? {} : { orgUnitName: "Example faculty", environment: "Prod",
            lifecycleStage: "Active", owners: ["Example owner"] })
    }));
    await page.route("**/api/v1/nodes/inventory", route => route.fulfill({ status: 200, json: records }));
    await page.goto("http://127.0.0.1:5187/inventory");
    await page.getByRole("heading", { name: "Inventory items" }).waitFor();
    assert.equal(await page.getByRole("heading", { name: "Quick register" }).count(), 0);
    assert.equal(await page.getByRole("heading", { name: "Add vendor" }).count(), 0);
    await page.getByText("Showing 1–20 of 26 visible items.").waitFor();
    const grid = page.getByRole("region", { name: "Inventory results" });
    await grid.getByText("Not available").first().waitFor();
    await grid.getByRole("columnheader", { name: "Org unit" }).waitFor();
    await grid.getByText("Example faculty").first().waitFor();
    await page.locator("#inventory-attention").selectOption("unassigned");
    await page.getByText("No visible items match the current filters.").waitFor();
    await page.locator("#inventory-attention").selectOption("");
    await page.locator("#inventory-search").fill("Example faculty");
    await page.getByText("Showing 1–20 of 25 visible items.").waitFor();
    await page.getByRole("button", { name: "Clear filters" }).click();
    await page.getByRole("button", { name: "Next", exact: true }).click();
    await page.getByText("Showing 21–26 of 26 visible items.").waitFor();
    await page.locator("#inventory-status").selectOption("Degraded");
    await page.getByText("Showing 1–1 of 1 visible items.").waitFor();
    await page.locator("#inventory-search").fill("Example owner");
    await page.getByText("No visible items match the current filters.").waitFor();
    await page.getByRole("button", { name: "Clear filters" }).click();
    await page.locator("#inventory-sort").selectOption("name-desc");
    assert.match(await grid.locator("tbody tr").first().innerText(), /Example 25/);
    await page.setViewportSize({ width: 320, height: 800 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
    assert.equal(await grid.evaluate(element => element.scrollWidth > element.clientWidth), true);
    const listAccessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(listAccessibility.violations.map(item => item.id), []);
    await page.setViewportSize({ width: 1280, height: 720 });
    await page.getByText("Add a specific kind").click();
    await page.locator('a[href="/inventory/new?kind=1"]').click();
    await page.getByRole("heading", { name: "Quick register" }).waitFor();
    assert.equal(await page.locator("#new-kind").inputValue(), "1");
    await page.locator("#new-name").fill("Unsaved item");
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("link", { name: "Back to inventory" }).click();
    assert.equal(await page.locator("#new-name").inputValue(), "Unsaved item");
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("link", { name: "Back to inventory" }).click();
    await page.getByRole("heading", { name: "Inventory items" }).waitFor();
    await page.unroute("**/api/v1/nodes/inventory");
    await page.route("**/api/v1/nodes/inventory", route => route.fulfill({ status: 503 }));
    await page.goto("http://127.0.0.1:5187/inventory");
    await page.getByRole("button", { name: "Retry loading inventory" }).waitFor();
    assert.equal(await page.getByRole("region", { name: "Inventory results" }).count(), 0);
    await page.unroute("**/api/v1/nodes/inventory");
    await page.getByRole("button", { name: "Retry loading inventory" }).click();
    await page.getByRole("heading", { name: "Inventory items" }).waitFor();
    await page.goto("http://127.0.0.1:5187/inventory/new?kind=invalid");
    await page.getByRole("heading", { name: "Quick register" }).waitFor();

    const nodeId = "40000000-0000-0000-0000-000000000001";
    await page.route(`**/api/v1/nodes/${nodeId}/dependencies`, route => route.fulfill({ status: 200, json: [{
        id: "80000000-0000-0000-0000-000000000001", providerNodeId: "40000000-0000-0000-0000-000000000002",
        providerName: "Demo internal application", providerKind: "UserApplication", consumerNodeId: nodeId,
        consumerName: "Demo restricted application", consumerKind: "UserApplication", severity: 1,
        approvalStatus: 1, relationshipType: 1, requestDirection: 0, rowVersion: 1
    }] }));
    await page.goto(`http://127.0.0.1:5187/inventory/${nodeId}`);
    await page.getByRole("heading", { name: "Demo restricted application", exact: true }).waitFor();
    assert.equal(await page.getByRole("heading", { name: "Add vendor" }).count(), 0);
    await page.locator("#inventory-dependencies > summary").click();
    let removeRequests = 0;
    await page.route(`**/api/v1/nodes/${nodeId}/dependencies/*`, route => {
        removeRequests++;
        return route.fulfill({ status: 204 });
    });
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Remove dependency" }).click();
    assert.equal(removeRequests, 0, "cancelling removal must not send a mutation");
    await page.locator("#inventory-visibility > summary").click();
    let visibilityRequests = 0;
    await page.route(`**/api/v1/nodes/${nodeId}/visibility`, route => {
        visibilityRequests++;
        return route.fulfill({ status: 204 });
    });
    await page.locator("#edit-visibility").selectOption("1");
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Change visibility" }).click();
    assert.equal(visibilityRequests, 0, "cancelling visibility must not send a mutation");
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Change visibility" }).click();
    await page.getByRole("status").filter({ hasText: "Visibility updated." }).waitFor();
    assert.equal(visibilityRequests, 1);
    let retireRequests = 0;
    await page.route(`**/api/v1/nodes/${nodeId}/retire`, route => {
        retireRequests++;
        return route.fulfill({ status: 204 });
    });
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Retire node" }).click();
    assert.equal(retireRequests, 0, "cancelling retirement must not send a mutation");
    await page.locator("#inventory-edit > summary").click();
    await page.locator("#edit-description").fill("Draft description");
    await page.getByRole("link", { name: "Governance", exact: true }).click();
    assert.equal(await page.locator("#edit-description").inputValue(), "Draft description");
    await page.route(`**/api/v1/nodes/${nodeId}/edit`, route => route.fulfill({
        status: 409, contentType: "application/problem+json", body: JSON.stringify({ detail: "Record changed." })
    }));
    await page.getByRole("button", { name: "Save changes" }).click();
    await page.getByRole("alert").filter({ hasText: "Your edits remain here" }).waitFor();
    assert.equal(await page.locator("#edit-description").inputValue(), "Draft description");
    await page.locator("#inventory-profile > summary").click();
    await page.locator("#profile-queue").fill("Unsaved queue");
    let profileRequests = 0;
    await page.route(`**/api/v1/nodes/${nodeId}/profile`, route => {
        profileRequests++;
        return route.fulfill({ status: 204 });
    });
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Save profile" }).click();
    assert.equal(profileRequests, 0, "declining to discard another section must preserve both drafts");
    assert.equal(await page.locator("#edit-description").inputValue(), "Draft description");
    assert.equal(await page.locator("#profile-queue").inputValue(), "Unsaved queue");
    const detailAccessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(detailAccessibility.violations.map(item => item.id), []);
    page.once("dialog", dialog => dialog.accept());
    await page.goto("http://127.0.0.1:5187/administration/inventory");
    await page.getByRole("heading", { name: "Add vendor" }).waitFor();
    assert.equal(await page.getByRole("heading", { name: "Inventory items" }).count(), 0);
    await page.unroute(`**/api/v1/nodes/${nodeId}/retire`);
    await page.unroute(`**/api/v1/nodes/${nodeId}/edit`);
    await page.unroute(`**/api/v1/nodes/${nodeId}/profile`);
    await page.unroute(`**/api/v1/nodes/${nodeId}/visibility`);
    await page.unroute(`**/api/v1/nodes/${nodeId}/dependencies`);
    await page.unroute(`**/api/v1/nodes/${nodeId}/dependencies/*`);
    const partnerContext = await page.context().browser().newContext();
    try {
        const partner = await partnerContext.newPage();
        await partner.goto("http://127.0.0.1:5187");
        await partner.locator("#persona").selectOption("partner");
        await partner.getByRole("button", { name: "Sign in as persona" }).click();
        await partner.getByRole("button", { name: "Sign out" }).waitFor();
        await partner.goto("http://127.0.0.1:5187/administration/inventory");
        await partner.getByText("Inventory administration is available to system administrators.").waitFor();
        assert.equal(await partner.getByRole("heading", { name: "Add vendor" }).count(), 0);
    } finally {
        await partnerContext.close();
    }
}

async function verifyOrgUnitAdministration(page) {
    const origin = "http://127.0.0.1:5187";
    const stamp = Date.now();
    const orgName = `Faculty ${stamp}`;
    const groupName = `Owners ${stamp}`;
    await page.getByRole("link", { name: "Groups and users" }).click();
    await page.getByRole("heading", { name: "Org units and groups" }).waitFor();
    await page.locator("#org-name").fill(orgName);
    await page.getByRole("button", { name: "Add org unit", exact: true }).click();
    await page.getByRole("status").getByText("Org unit saved.").waitFor();
    const orgId = await page.locator("#org-select").inputValue();
    assert.ok(orgId);
    await page.locator("#org-name").fill(`${orgName} renamed`);
    await page.getByRole("button", { name: "Save org unit" }).click();
    await page.getByRole("status").getByText("Org unit saved.").waitFor();
    await page.locator("#group-org").selectOption(orgId);
    await page.locator("#group-name").fill(groupName);
    await page.locator("#group-create").check();
    await page.getByRole("button", { name: "Add group", exact: true }).click();
    await page.getByRole("status").getByText("Group saved.").waitFor();
    const groupId = await page.locator("#group-select").inputValue();
    assert.ok(groupId);
    await page.getByRole("button", { name: /Add Demo partner .* to group/ }).click();
    await page.getByRole("button", { name: /Remove Demo partner .* from group/ }).waitFor();

    const partnerContext = await page.context().browser().newContext();
    try {
        const partner = await partnerContext.newPage();
        await partner.goto(origin);
        await partner.locator("#persona").selectOption("partner");
        await partner.getByRole("button", { name: "Sign in as persona" }).click();
        await partner.getByRole("button", { name: "Sign out" }).waitFor();
        const forbidden = await partnerContext.request.get(`${origin}/api/v1/org-unit-administration`);
        assert.equal(forbidden.status(), 403);
        const denied = await partnerContext.request.post(`${origin}/api/v1/org-unit-administration/org-units`, {
            headers: { Origin: origin }, data: { name: `Unauthorized ${stamp}` }
        });
        assert.equal(denied.status(), 403);
        const deniedGroup = await partnerContext.request.post(`${origin}/api/v1/org-unit-administration/groups/${groupId}`, {
            headers: { Origin: origin },
            data: { orgUnitId: orgId, name: groupName, canCreateNodes: false, expectedName: groupName, expectedCanCreateNodes: true }
        });
        assert.equal(deniedGroup.status(), 403);
        let options = await (await partnerContext.request.get(`${origin}/api/v1/nodes/options`)).json();
        assert.ok(options.groups.some(group => group.id === groupId));
        const taxonomy = await (await partnerContext.request.get(`${origin}/api/v1/taxonomy`)).json();
        const option = (group, behavior) => taxonomy.componentOptions.find(item =>
            item.group === group && item.isActive && (behavior === undefined || item.behavior === behavior)).id;
        const created = await partnerContext.request.post(`${origin}/api/v1/nodes`, {
            headers: { Origin: origin }, data: {
                name: `Owned ${stamp}`, nodeKind: 2, orgUnitId: orgId, environment: 1,
                lifecycleStage: 1, criticalityTier: 2, ownerGroupId: groupId,
                componentMetadata: {
                    componentTypeId: option("component_type"), managementId: option("management"),
                    lifecycleOptionId: option("lifecycle", 1)
                }
            }
        });
        assert.equal(created.status(), 201, await created.text());
        const nodeId = (await created.json()).id;
        assert.equal((await (await partnerContext.request.get(`${origin}/api/v1/nodes/${nodeId}`)).json()).accessLevel, "Owner");
        await partner.goto(`${origin}/administration/org-units`);
        await partner.getByRole("alert").getByText("System administrator access is required.").waitFor();
        await page.getByRole("button", { name: /Remove Demo partner .* from group/ }).click();
        await page.getByRole("button", { name: /Add Demo partner .* to group/ }).waitFor();
        options = await (await partnerContext.request.get(`${origin}/api/v1/nodes/options`)).json();
        assert.ok(!options.groups.some(group => group.id === groupId));
        assert.equal((await partnerContext.request.get(`${origin}/api/v1/nodes/${nodeId}`)).status(), 404);
    } finally {
        await partnerContext.close();
    }

    const post = (path, data) => page.context().request.post(`${origin}${path}`, {
        headers: { Origin: origin }, data
    });
    const duplicate = await post("/api/v1/org-unit-administration/groups", {
        orgUnitId: orgId, name: groupName.toLowerCase(), canCreateNodes: true
    });
    assert.equal(duplicate.status(), 409);
    assert.match((await duplicate.json()).detail, /already in use/);
    const stale = await post(`/api/v1/org-unit-administration/org-units/${orgId}`, {
        name: "New name", expectedName: orgName
    });
    assert.equal(stale.status(), 409);
    const staleGroup = await post(`/api/v1/org-unit-administration/groups/${groupId}`, {
        orgUnitId: orgId, name: groupName, canCreateNodes: false, expectedName: groupName,
        expectedCanCreateNodes: false, expectedOrgUnitId: orgId
    });
    assert.equal(staleGroup.status(), 409);
    const moved = await post(`/api/v1/org-unit-administration/groups/${groupId}`, {
        orgUnitId: "10000000-0000-0000-0000-000000000001",
        name: groupName, canCreateNodes: true, expectedName: groupName, expectedCanCreateNodes: true,
        expectedOrgUnitId: orgId
    });
    assert.equal(moved.status(), 400);
    const unknownOrg = await post("/api/v1/org-unit-administration/groups", {
        orgUnitId: "ffffffff-ffff-ffff-ffff-ffffffffffff", name: groupName, canCreateNodes: true
    });
    assert.equal(unknownOrg.status(), 400);
    assert.match((await unknownOrg.json()).detail, /ffffffff-ffff-ffff-ffff-ffffffffffff/);
    await page.locator("#group-name").fill(`${groupName} renamed`);
    await page.locator("#group-create").uncheck();
    await page.getByRole("button", { name: "Save group" }).click();
    await page.getByRole("status").getByText("Group saved.").waitFor();
    assert.equal(await page.locator("#group-name").inputValue(), `${groupName} renamed`);
    assert.equal(await page.locator("#group-create").isChecked(), false);
    await page.getByRole("button", { name: "Reload data" }).click();
    assert.equal(await page.locator("#group-name").inputValue(), `${groupName} renamed`);
    assert.equal(await page.locator("#group-create").isChecked(), false);
    await page.locator("#group-name").fill("Unsaved group name");
    page.once("dialog", dialog => dialog.dismiss());
    await page.getByRole("button", { name: "Reload data" }).click();
    assert.equal(await page.locator("#group-name").inputValue(), "Unsaved group name");
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Reload data" }).click();
    await page.waitForFunction(expected => document.querySelector("#group-name")?.value === expected, `${groupName} renamed`);
    assert.equal(await page.locator("#group-name").inputValue(), `${groupName} renamed`);
    await page.setViewportSize({ width: 320, height: 800 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
    const accessibility = await new AxeBuilder({ page })
        .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    assert.deepEqual(accessibility.violations.map(item => item.id), []);
}

async function verifyCustomizationEditors(page) {
    const origin = "http://127.0.0.1:5187";
    const nodeId = "40000000-0000-0000-0000-000000000001";
    const stamp = Date.now();
    const post = (path, data) => page.context().request.post(`${origin}${path}`, {
        headers: { Origin: origin }, data
    });
    await page.goto(`${origin}/administration/customization`);
    await page.getByRole("heading", { name: "Custom fields" }).waitFor();
    await page.locator("#field-key").fill("service_region");
    await page.locator("#field-label").fill("Service region");
    await page.locator("#field-type").selectOption("3");
    await page.locator("#field-options").fill("East\nWest");
    await page.locator("#field-required").check();
    await page.getByRole("button", { name: "Add field" }).click();
    await page.getByRole("status").getByText("Custom field saved.").waitFor();
    const fieldId = await page.locator("#field-select").inputValue();
    assert.ok(fieldId);
    await page.locator("#field-label").fill("Service region label");
    await page.getByRole("button", { name: "Save field" }).click();
    await page.getByRole("status").getByText("Custom field saved.").waitFor();
    const duplicateOption = await post("/api/v1/customization/fields", {
        targetNodeKind: 2, key: "duplicate_option", label: "Duplicate option", dataType: 3,
        options: ["East", "East"], sectionGroup: null, isRequired: false, isActive: true
    });
    assert.equal(duplicateOption.status(), 400);
    assert.match((await duplicateOption.json()).detail, /East/);
    for (const [key, label, type] of [
        ["ready_flag", "Ready", 1], ["review_date", "Review date", 4], ["capacity", "Capacity", 5]
    ]) {
        const response = await post("/api/v1/customization/fields", {
            targetNodeKind: 2, key, label, dataType: type, options: null,
            sectionGroup: null, isRequired: false, isActive: true
        });
        assert.equal(response.status(), 200, await response.text());
    }
    const presetId = "50000000-0000-0000-0000-000000000002";
    const optionId = "80000000-0000-0000-0000-000000000001";
    await page.getByRole("button", { name: "Reload data" }).click();
    await page.locator("#edit-preset-select").selectOption(presetId);
    await page.locator("#edit-preset-name").fill(`Governance ${stamp}`);
    await page.locator("#edit-preset-version").fill("2");
    await page.getByRole("button", { name: "Save preset" }).click();
    await page.getByRole("status").getByText("Preset saved.").waitFor();
    await page.locator("#edit-option-select").selectOption(optionId);
    await page.locator("#edit-option-name").fill(`Updated tag ${stamp}`);
    await page.locator("#edit-option-active").uncheck();
    await page.getByRole("button", { name: "Save option" }).click();
    await page.getByRole("status").getByText("Taxonomy option saved.").waitFor();

    await page.goto(`${origin}/inventory/${nodeId}`);
    await page.getByRole("heading", { name: "Demo restricted application" }).waitFor();
    await page.locator("#inventory-governance > summary").click();
    await page.locator("#custom-service_region").selectOption("East");
    await page.locator("#custom-ready_flag").selectOption("true");
    await page.locator("#custom-review_date").fill("2026-12-29");
    await page.locator("#custom-capacity").fill("12.5");
    const [saveValues] = await Promise.all([
        page.waitForResponse(response => response.url().endsWith(`/api/v1/customization/nodes/${nodeId}/values`), { timeout: 10000 }),
        page.getByRole("button", { name: "Save custom fields" }).click()
    ]);
    assert.equal(saveValues.status(), 200, await saveValues.text());
    await page.getByRole("status").getByText("Custom fields saved.").waitFor();
    const node = await (await page.context().request.get(`${origin}/api/v1/nodes/${nodeId}`)).json();
    assert.deepEqual(node.customAttributes, {
        fictional_field: "Fictional value", service_region: "East",
        ready_flag: true, review_date: "2026-12-29", capacity: 12.5
    });
    const values = { ...node.customAttributes };
    const invalid = await post(`/api/v1/customization/nodes/${nodeId}/values`, {
        rowVersion: node.rowVersion, values: { ...values, capacity: "many" }
    });
    assert.equal(invalid.status(), 400);
    assert.match((await invalid.json()).detail, /capacity/);
    const stale = await post(`/api/v1/customization/nodes/${nodeId}/values`, {
        rowVersion: node.rowVersion - 1, values
    });
    assert.equal(stale.status(), 409);
    const config = await (await page.context().request.get(`${origin}/api/v1/customization`)).json();
    assert.equal(config.presets.find(item => item.id === presetId).name, `Governance ${stamp}`);
    assert.equal(config.options.find(item => item.id === optionId).name, `Updated tag ${stamp}`);
    assert.equal(config.options.find(item => item.id === optionId).isActive, false);
    const field = config.fields.find(item => item.id === fieldId);
    const removeInUse = await post(`/api/v1/customization/fields/${fieldId}`, {
        targetNodeKind: field.targetNodeKind, key: field.key, label: field.label, dataType: field.dataType,
        options: ["West"], sectionGroup: field.sectionGroup, isRequired: field.isRequired,
        isActive: field.isActive, expected: field
    });
    assert.equal(removeInUse.status(), 409);
    const required = await post(`/api/v1/customization/nodes/${nodeId}/values`, {
        rowVersion: node.rowVersion, values: { ...values, service_region: null }
    });
    assert.equal(required.status(), 400);
    assert.match((await required.json()).detail, /Service region/);
    const deactivate = await post(`/api/v1/customization/fields/${fieldId}`, {
        targetNodeKind: field.targetNodeKind, key: field.key, label: field.label, dataType: field.dataType,
        options: ["East", "West"], sectionGroup: field.sectionGroup, isRequired: field.isRequired,
        isActive: false, expected: field
    });
    assert.equal(deactivate.status(), 200, await deactivate.text());
    const preserved = await (await page.context().request.get(`${origin}/api/v1/nodes/${nodeId}`)).json();
    assert.equal(preserved.customAttributes.service_region, "East");
    const deskContext = await page.context().browser().newContext();
    try {
        await deskContext.request.post(`${origin}/api/demo/session`, {
            headers: { Origin: origin }, data: { personaId: "desk" }
        });
        assert.equal((await deskContext.request.get(`${origin}/api/v1/customization`)).status(), 403);
        const denied = await deskContext.request.post(`${origin}/api/v1/customization/nodes/${nodeId}/values`, {
            headers: { Origin: origin }, data: { rowVersion: node.rowVersion, values }
        });
        assert.equal(denied.status(), 403);
    } finally { await deskContext.close(); }
}

async function verifyOrgLifecycleAndUsers(page) {
    const origin = "http://127.0.0.1:5187";
    const stamp = Date.now();
    const post = (path, data = {}) => page.context().request.post(`${origin}${path}`, {
        headers: { Origin: origin }, data
    });
    await page.goto(`${origin}/administration/org-units`);
    await page.getByRole("heading", { name: "Users and identity mappings" }).waitFor();
    await page.locator("#user-name").fill(`Editor user ${stamp}`);
    await page.locator("#user-email").fill(`editor${stamp}@example.test`);
    await page.locator("#user-subject").fill(`subject-${stamp}`);
    await page.getByRole("button", { name: "Add user", exact: true }).click();
    await page.getByRole("status").getByText("User saved.").waitFor();
    const userId = await page.locator("#user-select").inputValue();
    assert.ok(userId);
    const duplicate = await post("/api/v1/org-unit-administration/users", {
        displayName: "Duplicate subject", externalSubjectId: `subject-${stamp}`
    });
    assert.equal(duplicate.status(), 409);
    const self = await post("/api/v1/org-unit-administration/users/20000000-0000-0000-0000-000000000001", {
        displayName: "Demo administrator", externalSubjectId: "changed-admin",
        expected: { id: "20000000-0000-0000-0000-000000000001", displayName: "Demo administrator",
            email: null, externalSubjectId: "admin" }
    });
    assert.equal(self.status(), 400);
    await page.locator("#user-name").fill(`Updated user ${stamp}`);
    await page.getByRole("button", { name: "Save user" }).click();
    await page.getByRole("status").getByText("User saved.").waitFor();

    await page.locator("#org-name").fill(`Parent ${stamp}`);
    await page.getByRole("button", { name: "Add org unit" }).click();
    await page.getByRole("status").getByText("Org unit saved.").waitFor();
    const parentId = await page.locator("#org-select").inputValue();
    await page.locator("#org-select").selectOption("");
    await page.locator("#org-name").fill(`Child ${stamp}`);
    await page.locator("#org-parent").selectOption(parentId);
    await page.getByRole("button", { name: "Add org unit" }).click();
    await page.getByRole("status").getByText("Org unit saved.").waitFor();
    const childId = await page.locator("#org-select").inputValue();
    const cycle = await post(`/api/v1/org-unit-administration/org-units/${parentId}`, {
        name: `Parent ${stamp}`, expectedName: `Parent ${stamp}`, parentOrgUnitId: childId
    });
    assert.equal(cycle.status(), 400);
    assert.match((await cycle.json()).detail, /cycle/);
    const blockedParent = await post(`/api/v1/org-unit-administration/org-units/${parentId}/delete`);
    assert.equal(blockedParent.status(), 409);
    const emptyGroup = await post("/api/v1/org-unit-administration/groups", {
        orgUnitId: childId, name: `Empty ${stamp}`, canCreateNodes: false
    });
    assert.equal(emptyGroup.status(), 200);
    const emptyGroupId = (await emptyGroup.json()).id;
    assert.equal((await post(`/api/v1/org-unit-administration/groups/${emptyGroupId}/delete`)).status(), 200);

    const groupId = "30000000-0000-0000-0000-000000000002";
    await page.locator("#group-select").selectOption(groupId);
    await page.getByRole("button", { name: /Remove Demo partner .* from group/ }).waitFor();
    await page.locator("#group-org").selectOption(parentId);
    await page.locator("#group-source").fill(`external-${stamp}`);
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Save group" }).click();
    await page.getByRole("status").getByText("Group saved.").waitFor();
    const data = await (await page.context().request.get(`${origin}/api/v1/org-unit-administration`)).json();
    assert.equal(data.groups.find(item => item.id === groupId).orgUnitId, parentId);
    assert.equal(data.groups.find(item => item.id === groupId).externalSourceKey, `external-${stamp}`);
    const duplicateGroupKey = await post("/api/v1/org-unit-administration/groups", {
        orgUnitId: parentId, name: "Other group", canCreateNodes: false, externalSourceKey: `external-${stamp}`
    });
    assert.equal(duplicateGroupKey.status(), 409);
    assert.ok((await (await page.context().request.get(`${origin}/api/v1/groups/${groupId}/members`)).json())
        .includes("20000000-0000-0000-0000-000000000004"));
    const nodeGroups = await (await page.context().request.get(`${origin}/api/v1/nodes/40000000-0000-0000-0000-000000000001/groups`)).json();
    assert.equal(nodeGroups.find(item => item.id === groupId).accessLevel, 3);
    const blockedGroup = await post(`/api/v1/org-unit-administration/groups/${groupId}/delete`);
    assert.equal(blockedGroup.status(), 409);
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Delete org unit" }).click();
    await page.getByRole("status").getByText("Org unit deleted.").waitFor();
    assert.equal(await page.locator("#org-select option").filter({ hasText: `Child ${stamp}` }).count(), 0);
}

async function verifyGroupAccessEditor(page) {
    const origin = "http://127.0.0.1:5187";
    const nodeId = "40000000-0000-0000-0000-000000000001";
    const groupId = "30000000-0000-0000-0000-000000000002";
    await page.goto(`${origin}/inventory/${nodeId}`);
    await page.getByRole("heading", { name: "Demo restricted application" }).waitFor();
    if (!await page.locator("#inventory-group-access").evaluate(element => element.open))
        await page.locator("#inventory-group-access > summary").click();
    await page.getByText("Demo readers (Demo faculty): Write").waitFor();
    const partnerContext = await page.context().browser().newContext();
    try {
        await partnerContext.request.post(`${origin}/api/demo/session`, {
            headers: { Origin: origin }, data: { personaId: "partner" }
        });
        assert.equal((await partnerContext.request.get(`${origin}/api/v1/nodes/${nodeId}/groups`)).status(), 403);
        const stale = await page.context().request.post(`${origin}/api/v1/nodes/${nodeId}/groups/${groupId}/checked`, {
            headers: { Origin: origin }, data: { accessLevel: 2, expectedAccessLevel: 1 }
        });
        assert.equal(stale.status(), 409);
        await page.locator("#access-group").selectOption(groupId);
        await page.locator("#access-level").selectOption("2");
        await page.getByRole("button", { name: "Save group access" }).click();
        await page.getByRole("status").getByText("Group access updated.").waitFor();
        assert.equal((await (await partnerContext.request.get(`${origin}/api/v1/nodes/${nodeId}`)).json()).accessLevel, "Read");
        if (!await page.locator("#inventory-group-access").evaluate(element => element.open))
            await page.locator("#inventory-group-access > summary").click();
        page.once("dialog", dialog => dialog.accept());
        await page.getByRole("button", { name: "Remove access for Demo readers" }).click();
        await page.getByRole("status").getByText("Group access removed.").waitFor();
        const reference = await (await partnerContext.request.get(`${origin}/api/v1/nodes/${nodeId}`)).json();
        assert.equal(reference.orgUnitId, undefined);
    } finally { await partnerContext.close(); }
}

async function verifyGovernance(page) {
    const origin = "http://127.0.0.1:5187";
    const request = page.context().request;
    const post = (path, data) => request.post(`${origin}/api/${path}`, { headers: { Origin: origin }, data });
    const signIn = async personaId => assert.equal((await post("demo/session", { personaId })).status(), 200);
    const root = "v1/governance/campaigns";
    const list = () => request.get(`${origin}/api/${root}`);
    const orgUnitId = "10000000-0000-0000-0000-000000000001";
    const title = `Service review ${Date.now()}`;
    const launch = { title, orgUnitId, dueDate: new Date(Date.now() + 86400000).toISOString().slice(0, 10) };
    const name = `Partner app ${Date.now()}`;
    await signIn("partner");
    const created = await post("v1/nodes", { name, nodeKind: 2, environment: 1, lifecycleStage: 1, criticalityTier: 2,
        orgUnitId, ownerGroupId: "30000000-0000-0000-0000-000000000001" });
    assert.equal(created.status(), 201, await created.text());
    const nodeId = (await created.json()).id;
    assert.equal((await post(`v1/nodes/${nodeId}/name`, { name: `${name} edited` })).status(), 204);
    assert.equal((await post(root, launch)).status(), 403);
    assert.equal((await request.get(`${origin}/api/v1/governance/partners`)).status(), 403);
    await signIn("analyst");
    await page.goto(`${origin}/governance`);
    const activity = page.getByRole("region", { name: "Partner activity" });
    await activity.getByText("Added", { exact: true }).waitFor();
    await activity.getByText("Renamed", { exact: true }).waitFor();
    await page.locator("#campaign-name").fill(title);
    await page.locator("#campaign-unit").selectOption(orgUnitId);
    await page.getByRole("button", { name: "Launch campaign" }).click();
    await page.getByText("Campaign launched.", { exact: true }).waitFor();
    await page.getByRole("link", { name: title }).waitFor();
    const [campaign] = await (await list()).json();
    assert.equal(campaign.total, 4);
    const url = `${origin}/api/${root}/${campaign.id}`;
    await signIn("desk");
    assert.equal((await request.get(url)).status(), 404);
    assert.equal((await post(root, launch)).status(), 403);
    await signIn("partner");
    const reviews = await (await request.get(url)).json();
    assert.equal(reviews.items.length, 2);
    const node = reviews.items.find(item => item.nodeId === nodeId);
    assert.ok(node.canRespond);
    const path = `${root}/${campaign.id}/nodes/${nodeId}`;
    const data = { decision: "ConfirmedAccurate", rowVersion: node.rowVersion };
    assert.equal((await post(path, { ...data, rowVersion: 0 })).status(), 409);
    await page.goto(`${origin}/attestations`);
    await page.getByRole("link", { name: title }).click();
    await page.getByRole("button", { name: `Review ${name} edited` }).click();
    await page.locator("#decision").selectOption("ConfirmedAccurate");
    await page.locator("#review-comment").fill("Checked routing");
    await page.getByRole("button", { name: "Submit review" }).click();
    await page.getByText("Review submitted.").waitFor();
    await page.getByText("Checked routing").waitFor();
    assert.equal((await post(path, data)).status(), 409);
    await signIn("admin");
    const results = await (await request.get(url)).json();
    assert.equal(results.campaign.answered, 1);
    assert.equal(results.campaign.recommendations, 0);
    const reviewed = results.items.find(item => item.nodeId === nodeId);
    assert.equal(reviewed.reviewer, "Demo partner");
    assert.equal(reviewed.lastVerifiedAt, reviewed.reviewedAt);
    assert.equal((await post(root, { ...launch, dueDate: "2000-01-01" })).status(), 400);
    assert.equal((await post(root, { ...launch, title: `Next ${title}` })).status(), 201);
    assert.equal((await post(`v1/nodes/${nodeId}/delete`, { rowVersion: reviewed.rowVersion })).status(), 409);
    const other = reviews.items.find(item => item.nodeId !== nodeId);
    await signIn("incident");
    assert.equal((await request.get(`${origin}/api/v1/governance/partners`)).status(), 403);
    assert.equal((await post(root, launch)).status(), 403);
    await signIn("admin");
    assert.equal((await post("v1/groups/30000000-0000-0000-0000-000000000002/members/20000000-0000-0000-0000-000000000004/remove")).status(), 204);
    await signIn("partner");
    assert.equal((await request.get(url).then(r => r.json())).items.length, 1);
    assert.equal((await post(`${root}/${campaign.id}/nodes/${other.nodeId}`, { ...data, rowVersion: other.rowVersion })).status(), 404);
    const [next] = await (await list()).json();
    assert.equal((await post(`${root}/${next.id}/nodes/${nodeId}`,
        { decision: "RecommendRetire", rowVersion: reviewed.rowVersion })).status(), 204);
    const nextReview = await (await request.get(`${origin}/api/${root}/${next.id}`)).json();
    assert.equal(nextReview.campaign.recommendations, 1);
    const recommendation = nextReview.items[0];
    assert.equal(recommendation.lastVerifiedAt, reviewed.lastVerifiedAt);
    assert.equal(recommendation.decision, "RecommendRetire");
}

async function verifyAnalyst(page) {
    const origin = "http://127.0.0.1:5187";
    const post = (path, data) => page.context().request.post(`${origin}/api/${path}`, { headers: { Origin: origin }, data });
    const signIn = async personaId => assert.equal((await post("demo/session", { personaId })).status(), 200);
    const name = `Partner component ${Date.now()}`;
    const request = { name, nodeKind: 2, environment: 1, lifecycleStage: 1, criticalityTier: 2,
        orgUnitId: "10000000-0000-0000-0000-000000000001", ownerGroupId: "30000000-0000-0000-0000-000000000001" };
    await signIn("partner");
    const created = await post("v1/nodes", request);
    assert.equal(created.status(), 201, await created.text());
    const id = (await created.json()).id;
    const read = () => page.context().request.get(`${origin}/api/v1/nodes/${id}`);
    const first = await (await read()).json();
    assert.equal(first.needsApproval, true);
    for (const action of ["approve", "delete"])
        assert.equal((await post(`v1/nodes/${id}/${action}`, { rowVersion: first.rowVersion })).status(), 403);
    assert.equal((await post(`v1/nodes/${id}/name`, { name: `${name} updated` })).status(), 204);
    await signIn("analyst");
    assert.equal((await post(`v1/nodes/${id}/approve`, { rowVersion: first.rowVersion })).status(), 409);
    assert.equal((await post("v1/nodes/import/validate", { csv: "" })).status(), 403);
    assert.equal((await post("v1/nodes", { ...request, name: `Business ${name}`, nodeKind: 5, ownerGroupId: null })).status(), 201);
    await page.goto(`${origin}/inventory/${id}`);
    await page.getByRole("button", { name: "Approve node", exact: true }).click();
    await page.getByText("Node approved.", { exact: true }).waitFor();
    assert.equal((await (await read()).json()).needsApproval, false);
    await page.locator("#inventory-edit > summary").click();
    await page.locator("#edit-name").fill(`${name} reviewed`);
    await page.getByRole("button", { name: "Save changes", exact: true }).click();
    await page.getByRole("heading", { name: `${name} reviewed`, exact: true }).waitFor();
    await signIn("partner");
    assert.equal((await post(`v1/nodes/${id}/name`, { name })).status(), 204);
    assert.equal((await (await read()).json()).needsApproval, true);
    await signIn("analyst");
    assert.equal((await post(`v1/nodes/${id}/delete`, { rowVersion: first.rowVersion })).status(), 409);
    const edge = await post(`v1/nodes/${id}/dependencies`, { providerNodeId: "40000000-0000-0000-0000-000000000001" });
    assert.equal(edge.status(), 201, await edge.text());
    const edgePath = `v1/nodes/${id}/dependencies/${(await edge.json()).id}`;
    assert.equal((await post(`${edgePath}/approval`, { approvalStatus: 1 })).status(), 204);
    assert.equal((await post(`v1/nodes/${id}/delete`, { rowVersion: (await (await read()).json()).rowVersion })).status(), 409);
    assert.equal((await post(`${edgePath}/remove`, {})).status(), 204);
    await page.reload();
    await page.locator("#inventory-edit > summary").click();
    page.once("dialog", dialog => dialog.accept());
    await page.getByRole("button", { name: "Delete node" }).click();
    await page.waitForURL(`${origin}/inventory`);
    assert.equal((await read()).status(), 404);
}

async function main() {
    const browser = await chromium.launch({ ...launchOptions, headless: true });
    const context = await browser.newContext({ acceptDownloads: true });
    const page = await context.newPage();
    try {
        await page.goto("http://127.0.0.1:5187");
        await page.locator("#persona").selectOption("admin");
        await page.getByRole("button", { name: "Sign in as persona" }).click();
        await page.getByRole("button", { name: "Sign out" }).waitFor();
        await page.getByRole("link", { name: "Inventory", exact: true }).click();
        await page.getByRole("heading", { name: "Inventory items" }).waitFor();
        if (process.env.ACCORD_GOVERNANCE_ONLY === "1") {
            await verifyGovernance(page);
            console.log("Governance campaign browser checks passed.");
            return;
        }
        if (process.env.ACCORD_ANALYST_ONLY === "1") {
            await verifyAnalyst(page);
            console.log("IT analyst browser checks passed.");
            return;
        }
        if (process.env.ACCORD_CUSTOMIZATION_ONLY === "1") {
            await verifyCustomizationEditors(page);
            console.log("Customization editor browser checks passed.");
            return;
        }
        if (process.env.ACCORD_ORG_LIFECYCLE_ONLY === "1") {
            await verifyOrgLifecycleAndUsers(page);
            console.log("Org hierarchy and user editor browser checks passed.");
            return;
        }
        if (process.env.ACCORD_GROUP_ACCESS_ONLY === "1") {
            await verifyGroupAccessEditor(page);
            console.log("Group access browser checks passed.");
            return;
        }
        if (process.env.ACCORD_ORG_ADMIN_ONLY === "1") {
            await verifyOrgUnitAdministration(page);
            console.log("Org unit administration browser checks passed.");
            return;
        }
        if (process.env.ACCORD_IMPORT_ONLY === "1") {
            await verifyImportWizard(page);
            await verifyComponentValueEditor(page);
            console.log("Component import browser checks passed.");
            return;
        }
        if (process.env.ACCORD_INVENTORY_FIELDS_ONLY === "1") {
            await verifyInventoryFieldVisibility(page);
            await verifyTechnologyProfile(page);
            console.log("Inventory field visibility browser checks passed.");
            return;
        }
        if (process.env.ACCORD_NOT_FOUND_ONLY === "1") {
            await verifyNotFound(page);
            console.log("Not-found navigation browser checks passed.");
            return;
        }
        if (process.env.ACCORD_LANDING_ONLY === "1") {
            await verifyLanding(page);
            console.log("Landing browser checks passed.");
            return;
        }
        if (process.env.ACCORD_CALENDAR_REDESIGN_ONLY === "1") {
            await verifyCalendarRedesign(page);
            console.log("Calendar redesign browser checks passed.");
            return;
        }
        if (process.env.ACCORD_PUBLIC_PREVIEW_ONLY === "1") {
            await verifyPublicPreviewRedesign(page);
            console.log("Public status preview browser checks passed.");
            return;
        }
        if (process.env.ACCORD_OUTAGE_REDESIGN_ONLY === "1") {
            await verifyOutageRedesign(page);
            console.log("Outage redesign browser checks passed.");
            return;
        }
        if (process.env.ACCORD_DIRECTORY_REDESIGN_ONLY === "1") {
            await verifyDirectoryRedesign(page);
            console.log("Directory redesign browser checks passed.");
            return;
        }
        if (process.env.ACCORD_INVENTORY_REDESIGN_ONLY === "1") {
            await verifyInventoryRedesign(page);
            console.log("Inventory redesign browser checks passed.");
            return;
        }
        if (process.env.ACCORD_MISSED_SYSTEM_ONLY === "1") {
            await verifyMissedSystemRegistration(page);
            console.log("Missed-system registration browser checks passed.");
            return;
        }
        if (process.env.ACCORD_HEALTH_CHECK_LINK_ONLY === "1") {
            await verifyHealthCheckDeepLinks(page);
            console.log("Owner health-check deep-link browser checks passed.");
            return;
        }
        if (process.env.ACCORD_DEPENDENCY_TERMS_ONLY === "1") {
            await verifyDependencyTerminology(page);
            console.log("Dependency terminology browser checks passed.");
            return;
        }
        if (process.env.ACCORD_HOSTING_UI_ONLY === "1") {
            await verifyHostingWorkflow(page);
            console.log("Hosting workflow browser checks passed.");
            return;
        }
        if (process.env.ACCORD_COMPONENT_STATUS_ONLY === "1") {
            await verifyComponentStatus(page);
            console.log("Component status browser checks passed.");
            return;
        }
        if (process.env.ACCORD_INVENTORY_DEPENDENCIES_ONLY === "1") {
            await verifyInventoryDependencySections(page);
            console.log("Inventory dependency browser checks passed.");
            return;
        }
        if (process.env.ACCORD_INCIDENT_TIMELINE_ONLY === "1") {
            await verifyOperationalIncidentTimeline(page);
            console.log("Operational incident timeline browser checks passed.");
            return;
        }
        await verifyTechnologyProfile(page);
        if (process.env.ACCORD_TECHNOLOGY_PROFILE_ONLY === "1") {
            console.log("Technology profile browser checks passed.");
            return;
        }
        await verifyOperationalIncidentTimeline(page);
        await page.goto("http://127.0.0.1:5187/operations");
        await page.getByRole("heading", { name: "My dashboard" }).waitFor();
        assert.equal(await page.locator("#triage, #graph, #calendar, #catalogue, #integrations").count(), 0);
        const views = page.getByRole("navigation", { name: "Operational views" });
        await views.getByRole("link", { name: "Triage" }).click();
        await page.getByRole("heading", { name: "Service-desk triage", exact: true }).waitFor();
        await views.getByRole("link", { name: "Notifications & exports" }).click();
        await page.getByRole("heading", { name: "Outage calendar and maintenance" }).waitFor();
        const [servicesDownload] = await Promise.all([
            page.waitForEvent("download"),
            page.getByRole("button", { name: "Export visible services (CSV)" }).click()
        ]);
        assert.equal(servicesDownload.suggestedFilename(), "accord-visible-services.csv");
        await views.getByRole("link", { name: "My services" }).click();
        await page.getByRole("heading", { name: "My dashboard" }).waitFor();
        const operationsAccessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(operationsAccessibility.violations.map(item => ({ id: item.id, description: item.description })), [],
            "operations views must not have automatically detectable WCAG A/AA violations");
        await page.route("**/api/v1/nodes/operational", route => route.fulfill({
            status: 503,
            contentType: "application/problem+json",
            body: JSON.stringify({ detail: "Fictional operational service failure" })
        }));
        await page.reload();
        await page.getByRole("alert").filter({ hasText: "Fictional operational service failure" }).waitFor();
        await page.unroute("**/api/v1/nodes/operational");
        await page.getByRole("button", { name: "Refresh operational data" }).click();
        await page.waitForFunction(() => !document.querySelector('[role="alert"]'));
        const lastSuccessfulUpdate = await page.getByRole("status").filter({ hasText: "Last successful update:" }).innerText();
        await page.route("**/api/v1/nodes/operational", route => route.fulfill({
            status: 503,
            contentType: "application/problem+json",
            body: JSON.stringify({ detail: "Fictional operational service failure" })
        }));
        await page.getByRole("button", { name: "Refresh operational data" }).click();
        await page.getByRole("alert").filter({ hasText: "Fictional operational service failure" }).waitFor();
        assert.equal(await page.locator(".dashboard-metrics").count(), 0, "stale data must not be presented as a current overview");
        assert.equal(await page.getByRole("status").filter({ hasText: "Last successful update:" }).innerText(),
            `${lastSuccessfulUpdate} (some data may be stale)`);
        await page.unroute("**/api/v1/nodes/operational");
        await page.getByRole("button", { name: "Refresh operational data" }).click();
        await page.waitForFunction(() => !document.querySelector('[role="alert"]'));
        const visibleRefresh = page.waitForRequest(request =>
            new URL(request.url()).pathname === "/api/v1/nodes/operational");
        await page.evaluate(() => document.dispatchEvent(new Event("visibilitychange")));
        await visibleRefresh;
        await page.waitForRequest(request =>
            new URL(request.url()).pathname === "/api/v1/nodes/operational", { timeout: 35000 });
        await page.goto("http://127.0.0.1:5187/catalogue");
        await page.getByRole("heading", { name: "Application catalogue", exact: true }).waitFor();
        await page.getByLabel("Search by name, status, or authorized alias").fill("Demo restricted application");
        const catalogueRow = page.getByRole("row").filter({ hasText: "Demo restricted application" });
        await catalogueRow.getByRole("link", { name: "View details for Demo restricted application" }).click();
        await page.waitForURL("**/inventory/40000000-0000-0000-0000-000000000001");
        await page.getByRole("heading", { name: "Demo restricted application", exact: true }).waitFor();
        await page.goto("http://127.0.0.1:5187/catalogue");
        await page.getByRole("heading", { name: "Application catalogue", exact: true }).waitFor();
        const catalogueAccessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(catalogueAccessibility.violations.map(item => item.id), [],
            "catalogue must not have automatically detectable WCAG A/AA violations");
        await page.route("**/api/v1/nodes/directory", route => route.fulfill({ status: 401 }));
        await page.getByRole("button", { name: "Refresh Application catalogue" }).click();
        await page.getByRole("alert").waitFor();
        assert.equal(await page.getByRole("region", { name: "Application catalogue results" }).count(), 0,
            "directory must discard records when authorization expires");
        await page.unroute("**/api/v1/nodes/directory");
        await page.route("**/api/v1/nodes/directory", route => route.fulfill({
            status: 200,
            contentType: "application/json",
            body: JSON.stringify(["Healthy", "Degraded", "Outage", null].map((status, index) => ({
                id: `00000000-0000-0000-0000-00000000000${index + 1}`,
                name: `Status example ${index + 1}`,
                nodeKind: "UserApplication",
                effectiveStatus: status,
                ...(index < 3 ? {
                    canRead: true,
                    application: index < 2 ? {
                        targetState: "Invest", vendor: "Example vendor", hasSupportContract: true,
                        wafEnabled: index === 0, internetFacing: index === 0, dataResidency: null
                    } : null
                } : {})
            })))
        }));
        await page.getByRole("button", { name: "Refresh Application catalogue" }).click();
        await page.getByLabel("Search by name, status, or authorized alias").fill("Status example");
        for (const [index, label] of ["Operational", "Degraded", "Outage", "Unknown"].entries()) {
            const row = page.getByRole("row").filter({ hasText: `Status example ${index + 1}` });
            await row.waitFor();
            assert.match(await row.innerText(), new RegExp(`\\b${label}\\b`));
        }
        await page.getByLabel("Search by name, status, or authorized alias").fill("operational");
        assert.equal(await page.getByRole("row").filter({ hasText: "Status example" }).count(), 1,
            "search should match the displayed Operational label");
        await page.getByLabel("Filter by effective status").selectOption("Outage");
        await page.getByText("No visible records match the current filters.").waitFor();
        await page.getByLabel("Filter by effective status").selectOption("");
        await page.getByLabel("Search by name, status, or authorized alias").fill("");
        await page.getByLabel("Filter by WAF status").selectOption("yes");
        await page.getByRole("row").filter({ hasText: "Status example 2" }).waitFor({ state: "detached" });
        assert.equal(await page.getByRole("row").filter({ hasText: "Status example" }).count(), 1);
        await page.getByRole("row").filter({ hasText: "Status example 1" }).getByText("Example vendor").waitFor();
        await page.getByLabel("Filter by WAF status").selectOption("unrecorded");
        await page.getByRole("row").filter({ hasText: "Status example 3" }).waitFor();
        assert.equal(await page.getByRole("row").filter({ hasText: "Status example" }).count(), 1,
            "WAF filters must exclude Reference-only records");
        await page.getByLabel("Filter by WAF status").selectOption("");
        await page.getByLabel("Filter by target state").fill("inv");
        await page.getByLabel("Filter by vendor").fill("example");
        await page.getByLabel("Filter by internet-facing status").selectOption("yes");
        assert.equal(await page.getByRole("row").filter({ hasText: "Status example" }).count(), 1);
        await page.getByRole("row").filter({ hasText: "Status example 1" }).waitFor();
        await page.getByLabel("Filter by internet-facing status").selectOption("unrecorded");
        await page.getByText("No visible records match the current filters.").waitFor();
        await page.getByRole("button", { name: "Reset filters" }).click();
        await page.getByLabel("Filter by internet-facing status").selectOption("unrecorded");
        await page.getByRole("row").filter({ hasText: "Status example 3" }).waitFor();
        assert.equal(await page.getByRole("row").filter({ hasText: "Status example" }).count(), 1,
            "internet-facing filters must exclude Reference-only records");
        await page.getByRole("button", { name: "Reset filters" }).click();
        assert.equal(await page.getByRole("row").filter({ hasText: "Status example 1" })
            .getByRole("link", { name: "View details for Status example 1" }).getAttribute("href"),
            "/inventory/00000000-0000-0000-0000-000000000001");
        await page.getByLabel("Filter by effective status").selectOption("Unknown");
        assert.equal(await page.getByRole("row").filter({ hasText: "Status example" }).count(), 1);
        await page.getByRole("row").filter({ hasText: "Status example 4" }).waitFor();
        await page.getByLabel("Filter by effective status").selectOption("");
        await page.getByLabel("Sort by").selectOption("status");
        await page.getByLabel("Sort order").selectOption("descending");
        await page.waitForFunction(() =>
            document.querySelector('[aria-label="Application catalogue results"] tbody tr')?.textContent.includes("Status example 4"),
            null, { timeout: 5000 });
        await page.unroute("**/api/v1/nodes/directory");
        await page.route("**/api/v1/nodes/directory", route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify([{
                id: "00000000-0000-0000-0000-000000000010", name: "Example integration",
                nodeKind: "AutomatedProcess", effectiveStatus: "Healthy", canRead: true,
                integration: { interfaceType: "REST", direction: "Outbound", frequency: "Daily",
                    volume: "100 records", dataFormat: "JSON", slaWindow: "Business hours" }
            }, {
                id: "00000000-0000-0000-0000-000000000011", name: "Reference integration",
                nodeKind: "AutomatedProcess", effectiveStatus: "Healthy"
            }])
        }));
        await page.goto("http://127.0.0.1:5187/integrations");
        await page.getByRole("heading", { name: "Integrations", exact: true }).waitFor();
        await page.getByRole("button", { name: "Refresh Integrations" }).click();
        const integrationRow = page.getByRole("row").filter({ hasText: "Example integration" });
        await integrationRow.getByText("Business hours").waitFor();
        assert.match(await integrationRow.innerText(), /REST.*Outbound.*Daily.*100 records.*JSON/s);
        await page.getByLabel("Filter by interface type").fill("rest");
        await page.getByLabel("Filter by direction").fill("out");
        assert.equal(await page.getByRole("row").filter({ hasText: "Reference integration" }).count(), 0);
        await integrationRow.waitFor();
        await page.getByLabel("Filter by direction").fill("inbound");
        await page.getByText("No visible records match the current filters.").waitFor();
        await page.getByRole("button", { name: "Reset filters" }).click();
        await page.getByRole("row").filter({ hasText: "Reference integration" }).waitFor();
        assert.equal(await integrationRow.getByRole("link", { name: "View details for Example integration" }).getAttribute("href"),
            "/inventory/00000000-0000-0000-0000-000000000010");
        await page.unroute("**/api/v1/nodes/directory");
        await page.getByRole("button", { name: "Refresh Integrations" }).click();
        await page.getByText("No visible integrations records were found.").waitFor();
        const now = new Date();
        const event = (id, title, startsAt, endsAt, type, status) => ({
            id, title, description: null, type, severity: "Minor", frequency: "Rare",
            status, startsAt: startsAt.toISOString(), endsAt: endsAt?.toISOString() ?? null,
            createdAt: startsAt.toISOString(), resolvedAt: null, rowVersion: 1,
            affectedNodes: [], updates: []
        });
        const year = now.getFullYear(), month = now.getMonth();
        const calendarEvents = [
            event("00000000-0000-0000-0000-000000000011", "Cross-month maintenance",
                new Date(year, month, 0, 12), new Date(year, month, 2, 12), "Planned", "Scheduled"),
            event("00000000-0000-0000-0000-000000000012", "Open-ended incident",
                new Date(year, month, 15, 12), null, "Unplanned", "Active")
        ];
        await page.route("**/api/v1/outages", route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify(calendarEvents)
        }));
        await page.goto("http://127.0.0.1:5187/outages/calendar");
        await page.getByRole("heading", { name: "Outage calendar", exact: true }).waitFor();
        await page.getByText("Academic conflicts excluded.", { exact: false }).waitFor();
        const calendar = page.getByRole("region", { name: /Outage calendar for/ });
        await calendar.getByRole("link", { name: /Cross-month maintenance/ }).first().waitFor();
        assert.equal(await calendar.getByRole("link", { name: /Cross-month maintenance/ }).count(), 2);
        assert.equal(await calendar.getByRole("link", { name: /Open-ended incident/ }).count(), 1);
        await page.getByText("End: Not recorded.").waitFor();
        const calendarAccessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(calendarAccessibility.violations.map(item => item.id), [],
            "outage calendar must not have automatically detectable WCAG A/AA violations");
        await page.getByRole("button", { name: "Next month" }).click();
        assert.equal(await calendar.getByRole("link", { name: /Open-ended incident/ }).count(), 0);
        await page.getByRole("button", { name: "Previous month" }).click();
        await page.unroute("**/api/v1/outages");
        await page.setViewportSize({ width: 320, height: 800 });
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true,
            "outage calendar must reflow without page-level horizontal scrolling");
        assert.equal(await calendar.evaluate(element => element.scrollWidth > element.clientWidth), true,
            "narrow calendar must remain scrollable within its labeled region");
        await page.setViewportSize({ width: 1280, height: 720 });
        await page.route("**/api/v1/outages", route => route.fulfill({ status: 503 }));
        await page.getByRole("button", { name: "Refresh calendar" }).click();
        await page.getByRole("alert").waitFor();
        await page.getByRole("status").filter({ hasText: "data may be stale" }).waitFor();
        assert.ok(await page.getByText("Cross-month maintenance").count() > 0,
            "transient failures should retain visibly stale calendar data");
        await page.unroute("**/api/v1/outages");
        await page.route("**/api/v1/outages", route => route.fulfill({ status: 403 }));
        await page.getByRole("button", { name: "Refresh calendar" }).click();
        await page.getByRole("alert").waitFor();
        assert.equal(await page.getByText("Cross-month maintenance").count(), 0,
            "calendar must discard retained outages when authorization expires");
        await page.unroute("**/api/v1/outages");
        const selectedGraphNode = "40000000-0000-0000-0000-000000000001";
        const hostedId = "30000000-0000-0000-0000-000000000001";
        const hostId = "30000000-0000-0000-0000-000000000002";
        const referenceId = "30000000-0000-0000-0000-000000000003";
        const capabilityId = "30000000-0000-0000-0000-000000000004";
        await page.route("**/api/v1/nodes/operational", async route => {
            const response = await route.fetch();
            const services = await response.json();
            const fixture = (id, name, nodeKind, extra = {}) => ({
                id, name, nodeKind, directStatus: "Operational", effectiveStatus: "Operational",
                owners: [], ...extra
            });
            services.push(...Array.from({ length: 7 }, (_, index) =>
                fixture(`20000000-0000-0000-0000-00000000000${index}`,
                    `Visible service ${index + 1}`, "BusinessService",
                    { criticalityTier: index === 6 ? 1 : 2 })));
            services.push(fixture(hostedId, "Hosted component", "TechComponent", { technologySublayer: 1 }),
                fixture(hostId, "Compute component", "TechComponent", { technologySublayer: 2 }),
                { id: referenceId, name: "Reference component", nodeKind: "TechComponent", effectiveStatus: "Operational" },
                fixture(capabilityId, "Business capability", "BusinessCapability"));
            await route.fulfill({ response, json: services });
        });
        await page.goto("http://127.0.0.1:5187/operations/flow");
        await page.getByRole("heading", { name: "Layered flow and graph" }).waitFor();
        const graphEdges = Array.from({ length: 7 }, (_, index) => ({
            id: `10000000-0000-0000-0000-00000000000${index}`,
            providerNodeId: `20000000-0000-0000-0000-00000000000${index}`,
            providerName: `Visible service ${index + 1}`,
            providerKind: "BusinessService",
            consumerNodeId: selectedGraphNode,
            consumerName: "Demo restricted application",
            consumerKind: "UserApplication",
            severity: index === 2 ? 2 : 1,
            approvalStatus: index === 0 ? 2 : index === 3 ? 0 : 1,
            relationshipType: 1,
            requestDirection: index === 3 ? null : index < 3 ? index + 1 : 0,
            notes: null,
            networkProtocol: index === 0 ? "HTTPS" : index === 3 ? "Hidden protocol" : null,
            networkPort: index === 0 ? 443 : index === 3 ? 1234 : null,
            encryptionRequirement: index === 0 ? "Transport encryption" : index === 3 ? "Hidden requirement" : null,
            rowVersion: 1
        }));
        for (const [id, name] of [[hostedId, "Hosted component"], [hostId, "Compute component"],
            [referenceId, "Reference component"]]) {
            graphEdges.push({ ...graphEdges[0], id, providerNodeId: id, providerName: name,
                providerKind: "TechComponent", approvalStatus: 1,
                requestDirection: 0, networkProtocol: null, networkPort: null, encryptionRequirement: null });
        }
        await page.route(`**/api/v1/nodes/${selectedGraphNode}/dependencies`, route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify(graphEdges)
        }));
        await page.locator("#graph-service").selectOption(selectedGraphNode);
        const serviceLane = page.locator(".graph-lane").filter({
            has: page.getByRole("heading", { name: "Business services", exact: true })
        });
        await serviceLane.getByRole("button", { name: "Show 1 more Business services" }).waitFor();
        assert.equal(await serviceLane.locator("li").count(), 6);
        assert.match(await serviceLane.locator("li").first().innerText(), /Visible service 7/,
            "Tier 1 nodes should take precedence over other operational nodes");
        await serviceLane.getByRole("button", { name: "Show 1 more Business services" }).click();
        assert.equal(await serviceLane.locator("li").count(), 7);
        await page.locator("#graph li").filter({ hasText: "flagged for review, not propagating" }).waitFor();
        const hostedFlow = page.locator("#graph li").filter({ hasText: "depends on Visible service 2" });
        assert.match(await hostedFlow.innerText(), /Depends on; configured Hard; approved; full propagation/);
        const softFlow = page.locator("#graph li").filter({ hasText: "depends on Visible service 3" });
        assert.match(await softFlow.innerText(), /Depends on; configured Soft; approved; outage capped at Degraded/);
        assert.equal(await page.locator("path.dependency-line.flagged").count(), 1);
        assert.equal(await page.locator("path.dependency-line.proposed").count(), 1);
        assert.equal(await page.locator("path.dependency-line.soft").count(), 1);
        const hostedLabel = page.locator("text.dependency-label").filter({ hasText: "Depends on; Hard; approved" });
        assert.ok(await hostedLabel.count() >= 1);
        assert.equal(await hostedLabel.first().evaluate(element => element.previousElementSibling.getAttribute("class")),
            "dependency-line", "approved Hard dependencies must use a full-propagation line");
        const hoveredNode = page.locator("text.graph-node-name").filter({ hasText: "Visible service 1" }).locator("..");
        const unrelatedNode = page.locator("text.graph-node-name").filter({ hasText: "Visible service 2" }).locator("..");
        await hoveredNode.hover();
        await page.waitForFunction(() => document.querySelectorAll("g.graph-dimmed").length > 0);
        assert.equal(await unrelatedNode.getAttribute("class"), "graph-dimmed",
            "hover should dim unrelated nodes");
        assert.notEqual(await hoveredNode.getAttribute("class"), "graph-dimmed");
        await page.locator(".graph-lane-label").first().hover();
        await page.waitForFunction(() => document.querySelectorAll("g.graph-dimmed").length === 0);
        assert.deepEqual(await page.locator(".graph-lane > h3").allTextContents(), [
            "Business capabilities", "Business services", "Applications", "Processes and integrations",
            "Hosted services", "Compute / OS hosts", "Unclassified technology"
        ]);
        assert.match(await page.locator("#layer-hosted-services + ul").innerText(), /Hosted component/);
        assert.match(await page.locator("#layer-compute-hosts + ul").innerText(), /Compute component/);
        assert.match(await page.locator("#layer-unclassified-technology + ul").innerText(), /Reference component/);
        assert.equal(await page.locator(".graph-lane-background").count(), 7);
        const graphAccessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(graphAccessibility.violations.map(item => item.id), [],
            "layered graph must not have automatically detectable WCAG A/AA violations");
        await page.getByLabel("Graph lens").selectOption("network");
        const network = page.getByRole("region", { name: "Network and request flows" });
        await network.getByText("Visible service 1 → Demo restricted application", { exact: true }).waitFor();
        await network.getByText("Demo restricted application → Visible service 2", { exact: true }).waitFor();
        await network.getByText("Visible service 3 ↔ Demo restricted application", { exact: true }).waitFor();
        await network.getByText("HTTPS", { exact: true }).waitFor();
        await network.getByText("443", { exact: true }).waitFor();
        await network.getByText("Transport encryption", { exact: true }).waitFor();
        assert.equal(await network.getByText("Hidden requirement").count(), 0);
        assert.ok(await network.getByText("Not recorded", { exact: true }).count() > 0);
        assert.ok(await network.getByText("Not available at your access level", { exact: true }).count() > 0);
        assert.equal(await network.getByText("Hidden protocol", { exact: true }).count(), 0);
        const networkAccessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(networkAccessibility.violations.map(item => item.id), [],
            "network/request table must not have automatically detectable WCAG A/AA violations");
        await page.getByLabel("Graph lens").selectOption("dependency");
        await page.route(`**/api/v1/nodes/${hostId}/dependencies`, route => route.fulfill({
            status: 200, contentType: "application/json", body: JSON.stringify([{
                ...graphEdges[0], providerNodeId: hostId, providerName: "Compute component",
                providerKind: "TechComponent", consumerNodeId: capabilityId,
                consumerName: "Business capability", consumerKind: "BusinessCapability", approvalStatus: 1
            }])
        }));
        await page.locator("#graph-service").selectOption(hostId);
        await page.getByText("Business capability depends on Compute component", { exact: false }).waitFor();
        assert.equal(await page.locator("path.dependency-line").count(), 1,
            "a direct technology-to-capability edge must be drawn without intermediate nodes");
        await page.locator("#graph-service").selectOption(selectedGraphNode);
        await serviceLane.getByRole("button", { name: "Show 1 more Business services" }).waitFor();
        await page.unroute(`**/api/v1/nodes/${hostId}/dependencies`);
        await page.unroute(`**/api/v1/nodes/${selectedGraphNode}/dependencies`);
        await page.unroute("**/api/v1/nodes/operational");
        await page.route("**/api/v1/nodes/operational", async route => {
            const response = await route.fetch();
            const services = await response.json();
            const sanitized = services.map(service => service.id === selectedGraphNode
                ? { id: service.id, name: service.name, nodeKind: service.nodeKind, effectiveStatus: service.effectiveStatus }
                : service);
            await route.fulfill({ response, json: sanitized });
        });
        await page.getByRole("button", { name: "Refresh operational data" }).click();
        await page.getByText("Dependency details are not available at your current access level.").waitFor();
        assert.equal(await page.getByText("Visible service 1").count(), 0,
            "demotion to Reference must clear retained dependency details");
        await page.unroute("**/api/v1/nodes/operational");
        await page.route("**/api/v1/nodes/operational", route => route.fulfill({ status: 401 }));
        await page.getByRole("button", { name: "Refresh operational data" }).click();
        await page.getByRole("alert").waitFor();
        assert.equal(await page.locator("#service-details").count(), 0,
            "authorization expiry must clear selected operational details");
        await page.unroute("**/api/v1/nodes/operational");
        await page.getByRole("button", { name: "Refresh operational data" }).click();
        await page.waitForFunction(() => !document.querySelector('[role="alert"]'));
        await page.setViewportSize({ width: 320, height: 800 });
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true,
            "operations views must reflow without page-level horizontal scrolling");
        const menu = page.getByRole("button", { name: "Menu", exact: true });
        const navigation = page.getByRole("navigation", { name: "Primary navigation" });
        await menu.click();
        assert.equal(await navigation.evaluate(element => document.activeElement === element), true,
            "opening navigation should move focus into it");
        await page.keyboard.press("Escape");
        assert.equal(await menu.evaluate(element => document.activeElement === element), true,
            "closing navigation with Escape should return focus to its trigger");
        assert.equal(await menu.getAttribute("aria-expanded"), "false");
        await page.setViewportSize({ width: 1280, height: 720 });
        await page.goto("http://127.0.0.1:5187/triage");
        await page.getByRole("heading", { name: "Service-desk triage" }).waitFor();
        await page.goto("http://127.0.0.1:5187/inventory");
        await page.getByRole("heading", { name: "Inventory items" }).waitFor();
        const accessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(accessibility.violations.map(item => ({ id: item.id, description: item.description })), [],
            "inventory must not have automatically detectable WCAG A/AA violations");
        await page.setViewportSize({ width: 320, height: 800 });
        const gridRegion = page.getByRole("region", { name: "Inventory results" });
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true,
            "inventory must reflow without page-level horizontal scrolling");
        assert.equal(await gridRegion.evaluate(element => element.scrollWidth > element.clientWidth), true,
            "narrow inventory results must remain scrollable");
        await gridRegion.focus();
        assert.equal(await gridRegion.evaluate(element => document.activeElement === element), true,
            "inventory results must be reachable by keyboard");
        assert.notEqual(await gridRegion.evaluate(element => getComputedStyle(element).outlineStyle), "none",
            "keyboard focus must be visible on inventory results");
        await page.keyboard.press("ArrowRight");
        await page.waitForFunction(() => document.querySelector('[aria-label="Inventory results"]').scrollLeft > 0);
        await page.setViewportSize({ width: 1280, height: 720 });
        await page.getByRole("link", { name: "Demo restricted application", exact: true }).click();
        await page.getByRole("heading", { name: "Demo restricted application", exact: true }).waitFor();
        await page.locator("#inventory-governance > summary").click();
        assert.match(await page.locator("main").innerText(), /Fictional application/);
        assert.match(await page.locator("main").innerText(), /Fictional field/);
        assert.match(await page.locator("main").innerText(), /Fictional value/);
        await page.goto("http://127.0.0.1:5187/administration/inventory");
        await page.getByRole("heading", { name: "Add vendor" }).waitFor();
        await page.locator("#preset-select").selectOption({ label: "Fictional governance example" });
        await page.getByRole("button", { name: "Activate preset" }).click();
        await page.getByRole("status").filter({ hasText: "Taxonomy preset activated." }).waitFor();
        await page.goto("http://127.0.0.1:5187/inventory/40000000-0000-0000-0000-000000000001");
        await page.locator("#inventory-governance > summary").click();
        await page.getByLabel("EXAMPLE-G1: Fictional governance tag").waitFor();
        assert.equal(await page.getByLabel("EXAMPLE-C1: Fictional campus tag").count(), 0);
        await page.goto("http://127.0.0.1:5187/administration/inventory");
        await page.locator("#preset-select").selectOption({ label: "Fictional campus example" });
        await page.getByRole("button", { name: "Activate preset" }).click();
        await page.getByRole("status").filter({ hasText: "Taxonomy preset activated." }).waitFor();
        await page.goto("http://127.0.0.1:5187/inventory/40000000-0000-0000-0000-000000000001");
        await page.locator("#inventory-governance > summary").click();
        await page.getByLabel("EXAMPLE-C1: Fictional campus tag").waitFor();
        assert.equal(await page.getByLabel("EXAMPLE-G1: Fictional governance tag").count(), 0);
        await page.goto("http://127.0.0.1:5187/administration/inventory");
        const vendor = `Inventory vendor ${Date.now()}`;
        await page.locator("#vendor-name").fill(vendor);
        await page.locator("#vendor-contact").fill("Private contact");
        await page.getByRole("button", { name: "Add vendor" }).click();
        await page.getByRole("status").filter({ hasText: "Vendor created." }).waitFor();
        await page.locator("#vendor-select").selectOption({ label: vendor });
        await page.locator("#edit-vendor-contact").fill("Updated private contact");
        await page.getByRole("button", { name: "Save vendor" }).click();
        await page.getByRole("status").filter({ hasText: "Vendor saved." }).waitFor();
        await page.locator("#preset-code").fill(`TEST-${Date.now()}`);
        await page.locator("#preset-name").fill("Fictional browser taxonomy");
        await page.locator("#preset-version").fill("1");
        await page.getByRole("button", { name: "Create preset" }).click();
        await page.getByRole("status").filter({ hasText: "Taxonomy preset created." }).waitFor();
        await page.getByRole("button", { name: "Activate preset" }).click();
        await page.getByRole("status").filter({ hasText: "Taxonomy preset activated." }).waitFor();
        await page.locator("#option-code").fill("TEST-1");
        await page.locator("#option-name").fill("Browser test tag");
        await page.getByRole("button", { name: "Add framework tag" }).click();
        await page.getByRole("status").filter({ hasText: "Framework option created." }).waitFor();
        const providerId = "40000000-0000-0000-0000-000000000001";
        const statusResult = await page.evaluate(async id => {
            const response = await fetch("/api/v1/outages", {
                method: "POST", headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ title: "Inventory test outage", type: 2, severity: 3, frequency: 3,
                    startsAt: new Date().toISOString(), endsAt: null, affectedNodeIds: [id] })
            });
            return response.status;
        }, providerId);
        assert.equal(statusResult, 201);
        const name = `Inventory UI ${Date.now()}`;
        await page.goto("http://127.0.0.1:5187/inventory/new");
        await page.locator("#new-name").focus();
        await page.keyboard.press("Tab");
        assert.equal(await page.locator("#new-kind").evaluate(element => document.activeElement === element), true,
            "registration controls must be reachable in keyboard order");
        await page.locator("#new-name").fill(name);
        await page.locator("#new-org").selectOption("10000000-0000-0000-0000-000000000001");
        await page.locator("#new-group").selectOption("30000000-0000-0000-0000-000000000001");
        await selectRequiredComponentValues(page);
        await page.getByText("Optional dependency", { exact: true }).click();
        await page.locator("#new-upstream").selectOption(providerId);
        await page.locator("#new-upstream-severity").selectOption("2");
        await page.getByRole("button", { name: "Register item" }).click();
        await page.getByRole("heading", { name, exact: true }).waitFor();
        await page.locator("#inventory-dependencies > summary").click();
        await page.locator("#inventory-history > summary").click();
        assert.match(await page.locator("main").innerText(), /Restricted/);
        assert.match(await page.locator("main").innerText(), /Proposed/);
        await page.locator("main .accord-status").first().getByText("Operational").waitFor();
        await page.getByRole("button", { name: "Approve dependency" }).click();
        await page.getByRole("status").filter({ hasText: "Dependency approved." }).waitFor();
        await page.locator("main .accord-status").first().getByText("Degraded").waitFor();
        assert.match(await page.locator("main").innerText(), /Effective: Degraded/);
        await page.getByRole("button", { name: "Edit dependency" }).click();
        await page.getByRole("button", { name: "Save dependency" }).click();
        await page.getByRole("status").filter({ hasText: "No dependency changes to save." }).waitFor();
        await page.getByRole("region", { name: "Upstream providers" })
            .getByRole("link", { name: "Demo restricted application" }).waitFor();
        assert.equal(await page.getByRole("region", { name: "Pending upstream dependencies" }).count(), 0);
        await page.locator("main .accord-status").first().getByText("Degraded").waitFor();
        await page.getByRole("button", { name: "Edit dependency" }).click();
        await page.locator("#edit-dependency-severity").selectOption("1");
        await page.getByRole("button", { name: "Save dependency" }).click();
        await page.getByRole("status").filter({ hasText: "Dependency saved and returned to Proposed for reapproval." }).waitFor();
        assert.match(await page.locator("main").innerText(), /Proposed/);
        await page.locator("main .accord-status").first().getByText("Operational").waitFor();
        await page.getByRole("button", { name: "Approve dependency" }).click();
        await page.getByRole("status").filter({ hasText: "Dependency approved." }).waitFor();
        await page.locator("main .accord-status").first().getByText("Outage").waitFor();
        page.once("dialog", dialog => dialog.accept());
        await page.getByRole("button", { name: "Remove dependency" }).click();
        await page.getByRole("status").filter({ hasText: "Dependency removed." }).waitFor();
        await page.locator("main .accord-status").first().getByText("Operational").waitFor();
        await page.locator("#inventory-edit > summary").click();
        await page.locator("#edit-description").fill("Inventory browser test");
        await page.getByRole("group", { name: "Technical owners" }).getByLabel("Demo partner").check();
        await page.getByRole("button", { name: "Save changes" }).click();
        await page.getByRole("status").filter({ hasText: "Node saved." }).waitFor();
        assert.match(await page.locator("main").innerText(), /Demo partner \(Technical\)/);
        await page.locator("#inventory-profile > summary").click();
        await page.locator("#profile-vendor").selectOption({ label: vendor });
        await page.locator("#profile-queue").fill("Browser support queue");
        await page.getByRole("button", { name: "Save profile" }).click();
        await page.getByRole("status").filter({ hasText: "Profile saved." }).waitFor();
        assert.equal(await page.locator("#profile-queue").inputValue(), "Browser support queue");
        await page.locator("#inventory-governance > summary").click();
        await page.getByLabel("TEST-1: Browser test tag").check();
        await page.getByRole("button", { name: "Save framework tags" }).click();
        await page.getByRole("status").filter({ hasText: "Framework tags saved." }).waitFor();
        assert.match(await page.locator("main").innerText(), /TEST-1: Browser test tag/);
        const nodeId = page.url().split("/").pop();
        const renamed = `${name} server update`;
        const status = await page.evaluate(async ({ id, nextName }) => {
            const response = await fetch(`/api/v1/nodes/${id}/name`, {
                method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ name: nextName })
            });
            return response.status;
        }, { id: nodeId, nextName: renamed });
        assert.equal(status, 204);
        await page.getByRole("button", { name: "Save changes" }).click();
        await page.getByRole("alert").filter({ hasText: "Your edits remain here" }).waitFor();
        const conflictAccessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(conflictAccessibility.violations.map(item => item.id), [],
            "conflict state must not have automatically detectable WCAG A/AA violations");
        await page.reload();
        await page.getByRole("heading", { name: renamed, exact: true }).waitFor();
        await page.locator("#inventory-visibility > summary").click();
        page.once("dialog", dialog => dialog.accept());
        await page.getByRole("button", { name: "Retire node" }).click();
        await page.getByRole("status").filter({ hasText: "Node retired." }).waitFor();
        assert.match(await page.locator("main").innerText(), /End of Life/);
        await page.getByRole("link", { name: "Back to inventory" }).click();
        await page.locator("#inventory-search").fill(name);
        await page.getByRole("link", { name: renamed, exact: true }).waitFor();
        assert.equal(await page.getByRole("link", { name: renamed, exact: true }).count(), 1);
        const revokeStatus = await page.evaluate(async () => {
            const response = await fetch("/api/v1/groups/30000000-0000-0000-0000-000000000002/members/20000000-0000-0000-0000-000000000004/remove", { method: "POST" });
            return response.status;
        });
        assert.equal(revokeStatus, 204);
        const partnerContext = await browser.newContext();
        try {
            const partner = await partnerContext.newPage();
            await partner.goto("http://127.0.0.1:5187");
            await partner.locator("#persona").selectOption("partner");
            await partner.getByRole("button", { name: "Sign in as persona" }).click();
            await partner.getByRole("button", { name: "Sign out" }).waitFor();
            await partner.goto("http://127.0.0.1:5187/inventory/40000000-0000-0000-0000-000000000001");
            await partner.getByText("Reference access:", { exact: false }).waitFor();
            assert.equal(await partner.getByText("Private demo details").count(), 0);
            assert.equal(await partner.getByRole("heading", { name: "Edit node" }).count(), 0);
            await partner.goto("http://127.0.0.1:5187/catalogue");
            const referenceDirectoryFields = await partner.evaluate(async () => {
                const response = await fetch("/api/v1/nodes/directory");
                const records = await response.json();
                return Object.keys(records.find(record => record.id === "40000000-0000-0000-0000-000000000001")).sort();
            });
            assert.deepEqual(referenceDirectoryFields, ["effectiveStatus", "id", "name", "nodeKind"],
                "Reference-only directory results must contain only the authorized stub fields");
            const referenceOperationalFields = await partner.evaluate(async () => {
                const response = await fetch("/api/v1/nodes/operational");
                const records = await response.json();
                return Object.keys(records.find(record => record.id === "40000000-0000-0000-0000-000000000001")).sort();
            });
            assert.deepEqual(referenceOperationalFields, ["effectiveStatus", "id", "name", "nodeKind"],
                "Reference-only operational results must contain only the authorized stub fields");
            await partner.getByLabel("Search by name, status, or authorized alias").fill("Demo restricted application");
            const referenceRow = partner.getByRole("row").filter({ hasText: "Demo restricted application" });
            await referenceRow.getByRole("link", { name: "View details for Demo restricted application" }).click();
            await partner.waitForURL("**/inventory/40000000-0000-0000-0000-000000000001");
            await partner.getByText("Reference access:", { exact: false }).waitFor();
            assert.equal(await partner.getByText("Browser support queue").count(), 0);
            const referenceDependenciesStatus = await partner.evaluate(async () =>
                (await fetch("/api/v1/nodes/40000000-0000-0000-0000-000000000001/dependencies")).status);
            assert.equal(referenceDependenciesStatus, 404,
                "Reference-only access must not reveal a node's dependencies");
            const referenceAccessibility = await new AxeBuilder({ page: partner })
                .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
            assert.deepEqual(referenceAccessibility.violations.map(item => item.id), [],
                "reference view must not have automatically detectable WCAG A/AA violations");
        } finally {
            await partnerContext.close();
        }
        console.log("Inventory browser workflow smoke checks passed.");
    } catch (error) {
        console.error("Page at failure:", page.url());
        console.error("Visible alerts:", await page.getByRole("alert").allTextContents());
        throw error;
    } finally {
        await browser.close();
    }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
