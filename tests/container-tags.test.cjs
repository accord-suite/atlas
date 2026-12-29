const { test } = require("node:test");
const assert = require("node:assert/strict");
const { branchTag, tagCollisions, sourceMatrix } = require("../.github/scripts/container-tags.cjs");

test("branch tags are Docker-compatible and fit the tag length limit", () => {
    assert.equal(branchTag("main"), "latest-main");
    assert.equal(branchTag("dev"), "latest-dev");
    assert.equal(branchTag("feature/initial"), "latest-feature-initial");
    assert.equal(branchTag("Feature/a@b"), "latest-feature-a-b");
    assert.equal(branchTag("a".repeat(200)).length, 128);
});

test("normalization and truncation collisions are detected", () => {
    const long = "a".repeat(121);
    const collisions = tagCollisions(["feature/initial", "feature-initial", `${long}x`, `${long}y`, "main"]);
    assert.deepEqual(collisions.get("latest-feature-initial"), ["feature/initial", "feature-initial"]);
    assert.deepEqual(collisions.get(`latest-${long}`), [`${long}x`, `${long}y`]);
    assert.equal(collisions.has("latest-main"), false);
});

test("pushes build the pushed commit and nightly builds use every branch tip", () => {
    const branches = [
        { name: "main", commit: { sha: "main-tip" } },
        { name: "feature/initial", commit: { sha: "newer-tip" } }
    ];
    assert.deepEqual(sourceMatrix(branches, "push", "refs/heads/feature/initial", "pushed-commit").include,
        [{ branch: "feature/initial", sha: "pushed-commit", tag: "latest-feature-initial", error: "" }]);
    assert.deepEqual(sourceMatrix(branches, "schedule", "refs/heads/main", "unused").include, [
        { branch: "main", sha: "main-tip", tag: "latest-main", error: "" },
        { branch: "feature/initial", sha: "newer-tip", tag: "latest-feature-initial", error: "" }
    ]);
});

test("a conflicting selected branch is flagged and oversized nightly matrices fail", () => {
    const branches = [
        { name: "feature/initial", commit: { sha: "a" } },
        { name: "feature-initial", commit: { sha: "b" } }
    ];
    assert.match(sourceMatrix(branches, "push", "refs/heads/feature/initial", "a").include[0].error,
        /feature\/initial, feature-initial/);
    const many = Array.from({ length: 257 }, (_, index) => ({ name: `branch-${index}`, commit: { sha: "x" } }));
    assert.throws(() => sourceMatrix(many, "schedule", "refs/heads/main", "x"), /256 branches/);
});

test("branch tags cannot overwrite commit tags", () => {
    const branches = [{ name: "123456abcdef", commit: { sha: "other" } }];
    assert.match(sourceMatrix(branches, "push", "refs/heads/123456abcdef", "other").include[0].error, /reserved/);
    assert.match(sourceMatrix(branches, "push", "refs/heads/main", "123456abcdef00000000").include[0].error, /conflicts/);
});
