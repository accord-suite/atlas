const assert = require("node:assert/strict");
const { request } = require("playwright-core");
const { setTimeout: delay } = require("node:timers/promises");

async function main() {
    const origin = "http://127.0.0.1:5187";
    const api = await request.newContext({ baseURL: origin, extraHTTPHeaders: { Origin: origin } });
    const mailpit = "http://127.0.0.1:8025/api/v1";
    async function post(path, data, status = 200) {
        const response = await api.post(`/api/${path}`, { data });
        assert.equal(response.status(), status, await response.text());
        if (status !== 204) return response.json();
    }
    try {
        await post("demo/session", { personaId: "admin" });
        const app = "40000000-0000-0000-0000-000000000001";
        const server = "40000000-0000-0000-0000-000000000002";
        const edge = await post(`v1/nodes/${app}/dependencies`, { providerNodeId: server }, 201);
        await post(`v1/nodes/${app}/dependencies/${edge.id}/approval`, { approvalStatus: 1 }, 204);
        const incident = await post("v1/outages", {
            title: "Mailpit fixture", type: 2, severity: 3, frequency: 3,
            startsAt: new Date(Date.now() - 60000).toISOString(), affectedNodeIds: [server]
        }, 201);
        const notes = ["Investigating the interruption", "Recovery in progress"];
        for (const message of notes) await post(`v1/outages/${incident.id}/updates`, { message });
        const deadline = Date.now() + 30000;
        let messages;
        do {
            await delay(300);
            messages = (await (await fetch(`${mailpit}/messages`)).json()).messages;
        } while (messages.length < 6 && Date.now() < deadline);
        assert.equal(messages.length, 6);
        const delivered = await Promise.all(messages.map(m => fetch(`${mailpit}/message/${m.ID}`).then(r => r.json())));
        for (const address of ["direct@example.test", "partner@example.test"]) {
            const inbox = delivered.filter(m => m.To.length === 1 && m.To[0].Address === address);
            assert.equal(inbox.length, 3);
            assert.equal(inbox.filter(m => m.Text.includes("outage.created")).length, 1);
            for (const note of notes) assert.equal(inbox.filter(m => m.Text.includes(note)).length, 1);
            for (const m of inbox) {
                assert.match(m.Text, /Demo internal application/);
                assert.equal(m.Text.includes("Demo restricted application"), address === "partner@example.test");
            }
        }
        console.log("Mailpit verified 6 emails: creation + 2 distinct updates for direct and downstream partners, with restricted names filtered.");
    } finally { await api.dispose(); }
}

main().catch(error => { console.error(error); process.exitCode = 1; });
