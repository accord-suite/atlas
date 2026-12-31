const assert = require("node:assert/strict");
const { execFileSync } = require("node:child_process");
const { chromium } = require("playwright-core");

const base = "http://127.0.0.1:5187";
const origin = { Origin: base };
const launchOptions = process.env.ACCORD_BROWSER_PATH
    ? { executablePath: process.env.ACCORD_BROWSER_PATH }
    : { channel: process.env.ACCORD_BROWSER_CHANNEL || "msedge" };

function sql(statement) {
    return execFileSync("psql", [
        "-X", "-A", "-t", "-h", process.env.ACCORD_TEST_SOCKET, "-U", "accord_test",
        "-d", "accord_ui_spec", "-v", "ON_ERROR_STOP=1", "-c", statement
    ], { encoding: "utf8" }).trim();
}

async function main() {
    const browser = await chromium.launch({ ...launchOptions, headless: true });
    const context = await browser.newContext();
    const page = await context.newPage();
    try {
        assert.equal((await context.request.get(`${base}/health/ready`)).status(), 503);
        assert.equal((await context.request.get(`${base}/api/system/update`)).status(), 401);
        assert.equal((await context.request.post(`${base}/api/system/update`, {
            headers: origin, data: { backupConfirmed: true }
        })).status(), 401);
        assert.equal((await context.request.get(`${base}/api/v1/nodes/inventory`)).status(), 503);

        await page.goto(`${base}/inventory/new`);
        await page.getByRole("heading", { name: "Accord is being updated" }).waitFor();
        assert.equal(await page.getByRole("navigation", { name: "Primary navigation" }).count(), 0);
        await page.getByLabel("Demo persona").selectOption("partner");
        await page.getByRole("button", { name: "Sign in as persona" }).click();
        await page.getByText("Signed in as Demo Federated Partner (FederatedPartner).").waitFor();
        assert.equal(await page.getByRole("heading", { name: "Database update" }).count(), 0);
        assert.equal((await context.request.get(`${base}/api/system/update`)).status(), 403);
        assert.equal((await context.request.post(`${base}/api/system/update`, {
            headers: origin, data: { backupConfirmed: true }
        })).status(), 403);

        await page.getByRole("button", { name: "Sign out" }).click();
        await page.getByLabel("Demo persona").selectOption("admin");
        await page.getByRole("button", { name: "Sign in as persona" }).click();
        await page.getByRole("heading", { name: "Database update" }).waitFor();
        const details = await (await context.request.get(`${base}/api/system/update`)).json();
        assert.equal(details.state, "UpdateRequired");
        assert.ok(details.pendingMigrations.length > 0);
        assert.equal((await context.request.post(`${base}/api/system/update`, {
            headers: origin, data: { backupConfirmed: false }
        })).status(), 400);
        const update = page.getByRole("button", { name: "Update database" });
        assert.equal(await update.isDisabled(), true);
        await page.getByLabel("I confirm that a database backup has been performed.").check();
        assert.equal(await update.isEnabled(), true);

        sql(`CREATE SCHEMA bootstrap_test;
            CREATE FUNCTION bootstrap_test.fail_migration() RETURNS event_trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_event_trigger_ddl_commands() WHERE object_identity = 'public.nodes') THEN
                    RAISE EXCEPTION 'injected migration failure';
                END IF;
            END $$;
            CREATE EVENT TRIGGER bootstrap_test_failure ON ddl_command_end EXECUTE FUNCTION bootstrap_test.fail_migration()`);
        await update.click();
        await page.getByRole("alert").filter({ hasText: "The update failed" }).waitFor();
        assert.equal(sql(`SELECT count(*) FROM "__EFMigrationsHistory"`), "0");
        assert.equal((await context.request.get(`${base}/api/v1/nodes/inventory`)).status(), 503);
        sql("DROP EVENT TRIGGER bootstrap_test_failure; DROP SCHEMA bootstrap_test CASCADE");

        sql(`INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
            VALUES ('99999999999999_FutureMigration', '10.0.0')`);
        await page.getByText("The database history is incompatible", { exact: false }).waitFor({ timeout: 25000 });
        sql(`DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '99999999999999_FutureMigration'`);
        await page.getByText(`${details.pendingMigrations.length} pending migration(s).`).waitFor({ timeout: 25000 });
        assert.equal(await update.isDisabled(), true);
        await page.getByLabel("I confirm that a database backup has been performed.").check();

        await update.click();
        await page.getByRole("heading", { name: "Add inventory item" }).waitFor({ timeout: 60000 });
        assert.equal((await (await context.request.get(`${base}/api/system/update/status`)).json()).state, "Current");
        assert.equal((await context.request.get(`${base}/health/ready`)).status(), 200);
        sql(`INSERT INTO users (id, display_name, external_subject_id)
            VALUES ('20000000-0000-0000-0000-000000000001', 'Impersonated system administrator', 'admin')`);
        assert.equal((await context.request.get(`${base}/api/v1/nodes/inventory`)).status(), 200);
        assert.equal(sql(`SELECT count(*) FROM "__EFMigrationsHistory"`), String(details.pendingMigrations.length));
        sql(`INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
            VALUES ('99999999999999_FutureMigration', '10.0.0')`);
        await page.getByRole("heading", { name: "Accord is being updated" }).waitFor({ timeout: 25000 });
        await page.getByText("The database history is incompatible", { exact: false }).waitFor();
        assert.equal(await page.getByRole("button", { name: "Update database" }).count(), 0);
        assert.equal((await context.request.get(`${base}/api/v1/nodes/inventory`)).status(), 503);
        sql(`DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '99999999999999_FutureMigration'`);
        await page.getByRole("heading", { name: "Add inventory item" }).waitFor({ timeout: 25000 });
        console.log("Inventory update browser checks passed.");
    } finally {
        await context.close();
        await browser.close();
    }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
