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
        assert.equal(details.pendingMigrations.length, 3);
        assert.equal((await context.request.post(`${base}/api/system/update`, {
            headers: origin, data: { backupConfirmed: false }
        })).status(), 400);
        const update = page.getByRole("button", { name: "Update database" });
        assert.equal(await update.isDisabled(), true);
        await page.getByLabel("I confirm that a database backup has been performed.").check();
        assert.equal(await update.isEnabled(), true);

        sql("UPDATE nodes SET name = 'Demo restricted application' WHERE id = '40000000-0000-0000-0000-000000000002'");
        await update.click();
        await page.getByRole("alert").filter({ hasText: "The update failed" }).waitFor();
        assert.equal(sql(`SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228181803_UniqueInventoryNodeNames'`), "0");
        assert.equal((await context.request.get(`${base}/api/v1/nodes/inventory`)).status(), 503);
        sql("UPDATE nodes SET name = 'Demo internal application' WHERE id = '40000000-0000-0000-0000-000000000002'");

        sql(`INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
            VALUES ('99999999999999_FutureMigration', '10.0.0')`);
        await page.getByText("The database history is incompatible", { exact: false }).waitFor({ timeout: 25000 });
        sql(`DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '99999999999999_FutureMigration'`);
        await page.getByText("3 pending migration(s).").waitFor({ timeout: 25000 });
        assert.equal(await update.isDisabled(), true);
        await page.getByLabel("I confirm that a database backup has been performed.").check();

        sql(`INSERT INTO dependency_edges
            (id,source_node_id,target_node_id,edge_severity,approval_status,relationship_type,request_direction,created_by_user_id,created_at)
            VALUES
            ('50000000-0000-0000-0000-000000000001','40000000-0000-0000-0000-000000000001','40000000-0000-0000-0000-000000000002',2,1,2,0,'20000000-0000-0000-0000-000000000001',now()),
            ('50000000-0000-0000-0000-000000000002','40000000-0000-0000-0000-000000000001','40000000-0000-0000-0000-000000000002',2,0,1,0,'20000000-0000-0000-0000-000000000001',now())`);
        await update.click();
        await page.getByRole("alert").filter({ hasText: "The update failed" }).waitFor();
        await page.getByText("2 pending migration(s).").waitFor();
        assert.equal(sql(`SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228181803_UniqueInventoryNodeNames'`), "1");
        assert.equal(sql(`SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228190000_UnifyDependencyRelationships'`), "0");
        sql(`UPDATE dependency_edges SET ended_at = now(), ended_by_user_id = '20000000-0000-0000-0000-000000000001'
            WHERE id = '50000000-0000-0000-0000-000000000002'`);

        await update.click();
        await page.getByRole("heading", { name: "Add inventory item" }).waitFor({ timeout: 60000 });
        assert.equal((await (await context.request.get(`${base}/api/system/update/status`)).json()).state, "Current");
        assert.equal((await context.request.get(`${base}/health/ready`)).status(), 200);
        assert.equal((await context.request.get(`${base}/api/v1/nodes/inventory`)).status(), 200);
        assert.equal(sql(`SELECT count(*) FROM "__EFMigrationsHistory" WHERE "MigrationId" IN
            ('20261228181803_UniqueInventoryNodeNames','20261228190000_UnifyDependencyRelationships',
             '20261228191737_ComponentCatalog')`), "3");
        assert.equal(sql(`SELECT count(*) FROM dependency_edges WHERE id = '50000000-0000-0000-0000-000000000001'
            AND relationship_type = 1 AND edge_severity = 1 AND approval_status = 1`), "1");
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
