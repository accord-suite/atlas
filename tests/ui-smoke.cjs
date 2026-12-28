const assert = require("node:assert/strict");
const { chromium } = require("playwright-core");

const url = "http://127.0.0.1:5187";
const launchOptions = process.env.ACCORD_BROWSER_PATH
    ? { executablePath: process.env.ACCORD_BROWSER_PATH }
    : { channel: process.env.ACCORD_BROWSER_CHANNEL || "msedge" };

async function main() {
    const browser = await chromium.launch({ ...launchOptions, headless: true });
    const context = await browser.newContext();
    const page = await context.newPage();
    const signInButton = page.getByRole("button", { name: "Sign in as persona" });
    const signOutButton = page.getByRole("button", { name: "Sign out" });
    const refreshButton = page.getByRole("button", { name: "Refresh status" });
    const outageButton = () => page.getByRole("button", { name: /^(Declare|Resolve) outage$/ });

    async function signIn() {
        await signInButton.waitFor();
        await page.locator("#persona").selectOption("admin");
        await signInButton.click();
        await signOutButton.waitFor();
        await outageButton().waitFor();
    }

    async function expectExpired() {
        await signInButton.waitFor();
        assert.match(await page.getByRole("alert").innerText(), /session has expired/i);
        assert.equal(await signOutButton.count(), 0);
    }

    try {
        await page.goto(url);
        await signIn();
        if (await page.getByRole("button", { name: "Resolve outage" }).count()) {
            await page.getByRole("button", { name: "Resolve outage" }).click();
            await page.getByRole("button", { name: "Declare outage" }).waitFor();
        }

        let statusRequests = 0;
        const statusRoute = "**/api/status/summary";
        const countingRoute = route => {
            statusRequests++;
            return route.continue();
        };
        await page.route(statusRoute, countingRoute);
        await page.evaluate(() => {
            window.testDocumentHidden = true;
            Object.defineProperty(document, "hidden", { configurable: true, get: () => window.testDocumentHidden });
            document.dispatchEvent(new Event("visibilitychange"));
        });
        await page.waitForTimeout(31500);
        assert.equal(statusRequests, 0, "hidden tabs must not poll for status");
        await Promise.all([
            page.waitForResponse(response => response.url().endsWith("/api/status/summary")),
            page.evaluate(() => {
                window.testDocumentHidden = false;
                document.dispatchEvent(new Event("visibilitychange"));
            })
        ]);
        await page.waitForTimeout(31500);
        assert.ok(statusRequests >= 2, "visible tabs must refresh on focus and continue polling");
        await page.unroute(statusRoute, countingRoute);
        await page.evaluate(() => {
            delete document.hidden;
            delete window.testDocumentHidden;
        });

        let requests = 0;
        let release;
        let reached;
        const requestReached = new Promise(resolve => { reached = resolve; });
        const gate = new Promise(resolve => { release = resolve; });
        const outageRoute = "**/api/demo/outage";
        await page.route(outageRoute, async route => {
            requests++;
            reached();
            await gate;
            await route.continue();
        });
        await outageButton().click();
        await Promise.race([
            requestReached,
            new Promise((_, reject) => setTimeout(() => reject(new Error("Outage request was not sent.")), 10000))
        ]);
        assert.equal(await outageButton().isDisabled(), true);
        await outageButton().evaluate(button => { button.click(); button.click(); });
        assert.equal(requests, 1, "duplicate clicks must not issue another outage request");
        release();
        await page.getByRole("button", { name: "Resolve outage" }).waitFor();
        await page.unroute(outageRoute);

        const resolveRoute = "**/api/demo/resolve";
        await page.route(resolveRoute, route => route.fulfill({ status: 403 }));
        await outageButton().click();
        await page.getByRole("alert").waitFor();
        assert.match(await page.getByRole("alert").innerText(), /HTTP 403/);
        assert.equal(await signOutButton.count(), 1, "403 must not clear the session");
        assert.equal(await outageButton().isEnabled(), true, "failed action must be re-enabled");
        await page.unroute(resolveRoute);

        let releaseService;
        let sawService;
        const serviceReached = new Promise(resolve => { sawService = resolve; });
        const serviceGate = new Promise(resolve => { releaseService = resolve; });
        const serviceRoute = "**/api/demo/services";
        await page.route(serviceRoute, async route => {
            const response = await route.fetch();
            sawService();
            await serviceGate;
            await route.fulfill({ response });
        });
        await page.locator("#demo-register > summary").click();
        await page.locator("#service-name").fill(`UI service ${Date.now()}`);
        await page.getByRole("button", { name: "Register service" }).click();
        await Promise.race([
            serviceReached,
            new Promise((_, reject) => setTimeout(() => reject(new Error("Service request was not sent.")), 10000))
        ]);
        await outageButton().click();
        await page.getByRole("button", { name: "Declare outage" }).waitFor();
        await page.waitForFunction(() => [...document.querySelectorAll("button")]
            .some(button => button.textContent.trim() === "Declare outage" && !button.disabled));

        let releaseReconciliation;
        let sawReconciliation;
        const reconciliationReached = new Promise(resolve => { sawReconciliation = resolve; });
        const reconciliationGate = new Promise(resolve => { releaseReconciliation = resolve; });
        await page.route(statusRoute, async route => {
            sawReconciliation();
            await reconciliationGate;
            await route.continue();
        });
        releaseService();
        await Promise.race([
            reconciliationReached,
            new Promise((_, reject) => setTimeout(() => reject(new Error("Status reconciliation was not requested.")), 10000))
        ]);
        assert.equal(await page.getByRole("button", { name: "Declare outage" }).count(), 1,
            "an older mutation response must not overwrite newer status");
        releaseReconciliation();
        await page.waitForFunction(() => [...document.querySelectorAll("button")]
            .some(button => button.textContent.trim() === "Register service" && !button.disabled));
        await page.unroute(statusRoute);
        await page.unroute(serviceRoute);

        await page.route(outageRoute, route => route.fulfill({ status: 401 }));
        await outageButton().click();
        await expectExpired();
        await page.unroute(outageRoute);
        await signIn();

        await page.route("**/api/demo/sign-out", route => route.fulfill({ status: 401 }));
        await signOutButton.click();
        await expectExpired();
        await page.unroute("**/api/demo/sign-out");
        await signIn();

        let releaseOld;
        let sawOld;
        let interceptOld = true;
        const oldRequestReached = new Promise(resolve => { sawOld = resolve; });
        const oldGate = new Promise(resolve => { releaseOld = resolve; });
        await page.route(statusRoute, async route => {
            if (!interceptOld) return route.continue();
            interceptOld = false;
            sawOld();
            await oldGate;
            await route.fulfill({ status: 401 });
        });
        await refreshButton.click();
        await oldRequestReached;
        assert.equal(await refreshButton.isDisabled(), true);
        await signOutButton.click();
        await signIn();
        releaseOld();
        await refreshButton.waitFor({ state: "visible" });
        await page.waitForFunction(() => !document.querySelector("button[disabled]") ||
            [...document.querySelectorAll("button")].some(button => button.textContent.trim() === "Refresh status" && !button.disabled));
        assert.equal(await signOutButton.count(), 1, "a stale 401 must not clear a newer session");
        await page.unroute(statusRoute);

        await page.route("**/api/demo/services", route => route.fulfill({ status: 401 }));
        await page.locator("#demo-register > summary").click();
        await page.locator("#service-name").fill("Expired session test");
        await page.getByRole("button", { name: "Register service" }).click();
        await expectExpired();
        await page.unroute("**/api/demo/services");
        await signIn();

        await page.route(statusRoute, route => route.fulfill({ status: 401 }));
        await refreshButton.click();
        await expectExpired();
        await page.unroute(statusRoute);
        await signIn();

        const incidentTitle = `UI smoke ${Date.now()}`;
        await page.locator("#incident-title").fill(incidentTitle);
        const serviceId = await page.locator("#incident-service option").nth(1).getAttribute("value");
        await page.locator("#incident-service").selectOption(serviceId);
        await page.getByRole("button", { name: "Declare incident" }).click();
        await page.getByRole("cell", { name: incidentTitle, exact: true }).waitFor();
        await page.locator("#timeline-incident").selectOption({ label: `${incidentTitle} (Active)` });
        await page.getByRole("button", { name: "Load timeline" }).click();
        await page.locator("#timeline-message").fill("Unsaved timeline update");
        assert.equal(await page.locator("#timeline-incident").isDisabled(), true);
        page.once("dialog", dialog => dialog.dismiss());
        await page.getByRole("button", { name: `Resolve ${incidentTitle}` }).click();
        assert.equal(await page.locator("#timeline-message").inputValue(), "Unsaved timeline update");
        await page.getByRole("button", { name: "Discard update" }).click();
        assert.equal(await page.locator("#timeline-incident").isEnabled(), true);
        const timelineRoute = "**/api/demo/incidents/*/updates";
        await page.route(timelineRoute, route => route.fulfill({ status: 401 }));
        await page.getByRole("button", { name: "Load timeline" }).click();
        await expectExpired();
        await page.unroute(timelineRoute);
        await signIn();
        await page.getByRole("button", { name: `Resolve ${incidentTitle}` }).click();
        await page.getByRole("button", { name: `Resolve ${incidentTitle}` }).waitFor({ state: "detached" });
        if (await page.getByRole("button", { name: "Resolve outage" }).count())
            await page.getByRole("button", { name: "Resolve outage" }).click();
        console.log("Browser session-expiry, request guards, stale-response, and polling checks passed.");
    } finally {
        await context.close();
        await browser.close();
    }
}

main().catch(error => {
    console.error(error);
    process.exitCode = 1;
});
