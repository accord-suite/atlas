function branchTag(branch) {
    const name = branch.toLowerCase().replace(/[^a-z0-9_.-]+/g, "-")
        .replace(/^-+|-+$/g, "").slice(0, 121);
    if (!name) throw new Error("Branch name cannot be converted to a Docker tag.");
    return `latest-${name}`;
}

function tagCollisions(branches) {
    const byTag = new Map();
    for (const branch of branches) {
        const tag = branchTag(branch);
        const names = byTag.get(tag) || [];
        names.push(branch);
        byTag.set(tag, names);
    }
    return new Map([...byTag].filter(([, names]) => names.length > 1));
}

function sourceMatrix(branches, eventName, ref, sha) {
    const selected = eventName === "schedule"
        ? branches.map(branch => ({ branch: branch.name, sha: branch.commit.sha }))
        : [{ branch: ref.replace(/^refs\/heads\//, ""), sha }];
    if (selected.length > 256)
        throw new Error("GitHub Actions matrices support at most 256 branches; split the nightly build before publishing.");
    const names = [...new Set([...branches.map(branch => branch.name), ...selected.map(item => item.branch)])];
    const collisions = tagCollisions(names);
    return { include: selected.map(item => {
        const tag = branchTag(item.branch);
        const duplicate = collisions.get(tag) || [];
        const hashTag = `latest-${item.sha.slice(0, 12)}`;
        const hashBranches = names.filter(name => branchTag(name) === hashTag);
        const error = duplicate.length > 0
            ? `Branches ${duplicate.join(", ")} normalize to the same tag.`
            : /^latest-[0-9a-f]{12}$/.test(tag)
                ? `Branch ${item.branch} uses the reserved commit-tag format.`
                : hashBranches.length > 0
                    ? `Commit tag ${hashTag} conflicts with branch ${hashBranches.join(", ")}.`
                    : "";
        return { ...item, tag, error };
    }) };
}

module.exports = { branchTag, tagCollisions, sourceMatrix };
