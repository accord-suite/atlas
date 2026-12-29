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
    try {
        await page.goto(url);
        await page.locator("#persona").selectOption("admin");
        await page.getByRole("button", { name: "Sign in as persona" }).click();
        await page.getByText("Signed in as Demo System Administrator (SystemAdmin).").waitFor();
        await page.getByRole("link", { name: "Open operational dashboard" }).click();
        await page.getByRole("heading", { name: "Operations dashboard and service-desk triage" }).waitFor();
        assert.equal((await context.request.get(`${url}/api/status/summary`)).status(), 404);
        await page.goto(url);
        await page.getByRole("button", { name: "Sign out" }).click();
        await page.getByRole("button", { name: "Sign in as persona" }).waitFor();
        assert.equal((await context.request.get(`${url}/api/demo/session`)).status(), 401);
        console.log("Impersonation and inventory landing checks passed.");
    } finally {
        await context.close();
        await browser.close();
    }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
