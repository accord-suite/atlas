const assert = require("node:assert/strict");
const { chromium } = require("playwright-core");
const AxeBuilder = require("@axe-core/playwright").default;

const url = "http://127.0.0.1:5187";
const launchOptions = process.env.ACCORD_BROWSER_PATH
    ? { executablePath: process.env.ACCORD_BROWSER_PATH }
    : { channel: process.env.ACCORD_BROWSER_CHANNEL || "msedge" };

async function main() {
    const browser = await chromium.launch({ ...launchOptions, headless: true });
    const context = await browser.newContext();
    const page = await context.newPage();
    try {
        await page.goto(url);
        await page.locator("#persona").selectOption("admin");
        await page.getByRole("button", { name: "Sign in as persona" }).click();
        await page.getByText("Signed in as Demo System Administrator (SystemAdmin).").waitFor();
        const accessibility = await new AxeBuilder({ page })
            .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
        assert.deepEqual(accessibility.violations.map(item => item.id), []);
        await page.getByRole("link", { name: "Open operational dashboard" }).click();
        await page.getByRole("heading", { name: "My dashboard" }).waitFor();
        await page.getByText("Last successful update:").waitFor();
        const services = await (await context.request.get(`${url}/api/v1/nodes/operational`)).json();
        const owned = await (await context.request.get(`${url}/api/v1/nodes/mine`)).json();
        const checks = await (await context.request.get(`${url}/api/v1/outages/health-check-requests/mine`)).json();
        const outages = await (await context.request.get(`${url}/api/v1/outages`)).json();
        const overview = page.locator(".dashboard-metrics");
        for (const [label, count] of [
            ["Visible services", services.length], ["Owned services", owned.length],
            ["Health checks", checks.length],
            ["Maintenance", outages.filter(item => item.type === "Planned" && ["Active", "Scheduled"].includes(item.status)).length]
        ]) {
            assert.equal(await overview.locator("div").filter({ hasText: label }).locator("strong").innerText(), String(count));
        }
        if (process.env.ACCORD_UI_SCREENSHOT) await page.screenshot({ path: process.env.ACCORD_UI_SCREENSHOT });
        await page.setViewportSize({ width: 320, height: 800 });
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
        await page.getByRole("button", { name: "Menu", exact: true }).click();
        await page.getByRole("navigation", { name: "Primary navigation" }).getByRole("link", { name: "Inventory", exact: true }).click();
        await page.getByRole("heading", { name: "Inventory items" }).waitFor();
        await page.setViewportSize({ width: 1280, height: 720 });
        assert.equal((await context.request.get(`${url}/api/status/summary`)).status(), 404);
        await page.goto(url);
        await page.getByRole("button", { name: "Sign out" }).click();
        await page.getByRole("button", { name: "Sign in as persona" }).waitFor();
        assert.equal((await context.request.get(`${url}/api/demo/session`)).status(), 401);
        for (const [role, primary] of [["analyst", "/governance"], ["desk", "/triage"], ["incident", "/outages"], ["partner", "/attestations"]]) {
            await page.locator("#persona").selectOption(role);
            await page.getByRole("button", { name: "Sign in as persona" }).click();
            await page.locator(`.home-quick-links a:first-child[href="${primary}"]`).waitFor();
            assert.equal(await page.locator('#app-navigation a[href^="/administration/"]').count(), 0);
            assert.equal(await page.locator('#app-navigation a[href="/governance"]').count(), role === "analyst" ? 1 : 0);
            await page.locator('#app-navigation a[href="/outages"]').click();
            await page.locator("#incident-list").waitFor();
            assert.equal(await page.locator("#declare-outage").count(), role === "incident" ? 1 : 0);
            await page.locator('#app-navigation a[href="/"]').click();
            await page.getByRole("button", { name: "Sign out" }).click();
            await page.locator("#persona").waitFor();
            assert.equal(await page.locator("#app-navigation a").count(), 1);
        }
        console.log("Impersonation and inventory landing checks passed.");
    } finally {
        await context.close();
        await browser.close();
    }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
