#!/usr/bin/env node
// AgentKit guard: PreToolUse hook for Claude Code.
//
// Synced into each product repo at .claude/hooks/agentkit/guard.mjs by
// AgentKit/scripts/sync-claude.mjs. Edit the copy in AgentKit, never the synced one.
//
// It turns the AgentKit rules that can be checked mechanically into hard decisions:
//   deny -> Claude Code refuses the tool call and shows Claude the reason
//   ask  -> the developer must confirm the call in a permission prompt
// Anything else exits 0 with no output, and the normal permission flow continues.
//
// Escape hatches (set by the developer in .claude/settings.local.json "env", never by Claude):
//   AGENTKIT_ALLOW_SERVERS=1  allow dotnet run / ng serve / npm start / compose up
//   AGENTKIT_ALLOW_GIT=1      commit / push without a confirmation prompt

import { readFileSync, existsSync } from "node:fs";

// Shared npm packages. @bari77 is the scope from before the GamersCommunity-Dev organization; @bari77/babelary still uses it.
const SHARED_SCOPE = /^@(gamerscommunity-dev|bari77)\//;
const SHARED_KIT = /^@(gamerscommunity-dev|bari77)\/gc-/;

const SERVER_PATTERNS = [
    [/\bdotnet\s+(?:\S+\s+)*?(run|watch)\b/, "dotnet run / dotnet watch"],
    [/\b(?:npm|pnpm|yarn|bun)\s+(?:run\s+)?(?:start|serve|dev)(?::[\w-]+)?(?=$|[\s;&|)])/, "npm start / serve / dev"],
    [/\b(?:ng|nx)\s+serve\b/, "ng serve"],
    [/\bdocker[\s-]+compose\b[^;&|\n]*\bup\b/, "docker compose up"],
    [/\bpodman[\s-]+compose\b[^;&|\n]*\bup\b/, "podman compose up"],
];

const GIT_WRITE = /\bgit\s+(?:-[Cc]\s+\S+\s+|--?[\w-]+(?:=\S+)?\s+)*(commit|push)\b/;
const PROTECTED_PATH = /\.claude[\\/](?:settings(?:\.local)?\.json|hooks[\\/]agentkit|rules[\\/]agentkit)|(?:^|[\\/\s])\.githooks[\\/]/;
const SHELL_WRITE = /(>|\btee\b|\bsed\s+-i|\bperl\s+-i|\bcp\b|\bmv\b|\brm\b|\bln\b|Set-Content|Out-File|Add-Content|Remove-Item|Copy-Item|Move-Item|writeFile|\bnode\s+-e|\bpython3?\s+-c)/;

export function decide(input, env = process.env) {
    const tool = input?.tool_name ?? "";
    const ti = input?.tool_input ?? {};
    if (tool === "Bash" || tool === "PowerShell") {
        return checkCommand(String(ti.command ?? ""), env);
    }
    if (["Write", "Edit", "MultiEdit", "NotebookEdit"].includes(tool)) {
        return checkFileWrite(tool, ti);
    }
    return null;
}

function checkCommand(cmd, env) {
    if (env.AGENTKIT_ALLOW_SERVERS !== "1") {
        for (const [re, label] of SERVER_PATTERNS) {
            if (re.test(cmd)) {
                return deny(
                    `AgentKit: never start long-lived servers (${label}). The developer owns terminals. ` +
                        "One-shot builds and tests are fine (dotnet build/test, npm ci/test, ng build/test). " +
                        "Ask the developer to run it, or they can set AGENTKIT_ALLOW_SERVERS=1 in .claude/settings.local.json.",
                );
            }
        }
    }
    if (PROTECTED_PATH.test(cmd) && SHELL_WRITE.test(cmd)) {
        return deny(
            "AgentKit: .claude/settings*.json, .claude/hooks/agentkit, .claude/rules/agentkit and .githooks are synced from AgentKit. " +
                "Change GamersCommunity.AgentKit and run AgentKit/scripts/sync-claude.mjs instead.",
        );
    }
    if (/\bnpm\s+pkg\s+set\b[^;&|\n]*\bscripts\.(?:pre|post)install\b/.test(cmd)) {
        return deny("AgentKit: no install-time script hacks (ENGINEERING_STANDARDS §5.3).");
    }
    const git = cmd.match(GIT_WRITE);
    if (git && env.AGENTKIT_ALLOW_GIT !== "1") {
        return ask(
            `AgentKit: git ${git[1]} only when the developer explicitly asked for it. Confirm to let it run.`,
        );
    }
    return null;
}

function checkFileWrite(tool, ti) {
    const raw = String(ti.file_path ?? ti.notebook_path ?? "");
    const p = raw.replace(/\\/g, "/");
    if (!p) return null;

    if (PROTECTED_PATH.test(p)) {
        return deny(
            "AgentKit: this file is synced from GamersCommunity.AgentKit (claude/). " +
                "Edit it there and run AgentKit/scripts/sync-claude.mjs. Repo-only rules go in .claude/rules/ outside agentkit/.",
        );
    }
    if (/\/node_modules\//.test(p)) {
        return deny("AgentKit: never patch node_modules (ENGINEERING_STANDARDS §5.3).");
    }
    if (/\/Migrations\/[^/]+\.cs$/i.test(p)) {
        return deny(
            "AgentKit: EF migrations are generated only by the Database project's Add-Migration.ps1 " +
                "(ENGINEERING_STANDARDS §4.4). Do not write or edit migration files by hand.",
        );
    }

    const before = existsSync(raw) ? safeRead(raw) : "";
    const after = applyEdit(tool, ti, before);
    if (after === null) return null;

    if (/\.cs$/i.test(p)) {
        const added = count(after, /\.(HasData|InsertData)\s*\(/g) - count(before, /\.(HasData|InsertData)\s*\(/g);
        if (added > 0) {
            return deny(
                "AgentKit: no seed rows in the EF model or migrations (HasData / InsertData). " +
                    "Reference data goes in class-based seeds under Seed/ (ENGINEERING_STANDARDS §4.5).",
            );
        }
    }
    if (/(^|\/)package\.json$/.test(p)) {
        return checkPackageJson(before, after);
    }
    return null;
}

function checkPackageJson(beforeText, afterText) {
    const after = parseJson(afterText);
    if (!after) return null;
    const before = parseJson(beforeText) ?? {};

    const hook = (pkg, name) => pkg?.scripts?.[name];
    for (const name of ["preinstall", "install", "postinstall"]) {
        if (hook(after, name) !== undefined && hook(after, name) !== hook(before, name)) {
            return deny(
                `AgentKit: no "${name}" script hacks that rewrite packages or patch node_modules (ENGINEERING_STANDARDS §5.3).`,
            );
        }
    }

    const deps = (pkg) => ({
        ...(pkg?.dependencies ?? {}),
        ...(pkg?.devDependencies ?? {}),
        ...(pkg?.peerDependencies ?? {}),
        ...(pkg?.optionalDependencies ?? {}),
    });
    const a = deps(after);
    const b = deps(before);
    for (const [name, spec] of Object.entries(a)) {
        if (!SHARED_SCOPE.test(name) || b[name] === spec) continue;
        if (/^(file:|link:|portal:|\.{0,2}\/|[A-Za-z]:[\\/])|\.tgz$|[\\/]dist\b/.test(String(spec))) {
            return deny(
                `AgentKit: ${name} must come from the registry, not "${spec}". Publish DevKit and bump the version (ENGINEERING_STANDARDS §5.3).`,
            );
        }
    }

    const lockstep = (d) => [...new Set(Object.entries(d).filter(([n]) => SHARED_KIT.test(n)).map(([, v]) => String(v)))];
    const versions = lockstep(a);
    if (versions.length > 1 && lockstep(b).length <= 1) {
        return deny(
            `AgentKit: all @gamerscommunity-dev/gc-* packages must stay on one lockstep version, found ${versions.join(", ")} (ENGINEERING_STANDARDS §5.3).`,
        );
    }
    return null;
}

function applyEdit(tool, ti, before) {
    if (tool === "Write") return String(ti.content ?? "");
    if (tool === "Edit") return replace(before, ti.old_string, ti.new_string, ti.replace_all);
    if (tool === "MultiEdit" && Array.isArray(ti.edits)) {
        let text = before;
        for (const e of ti.edits) text = replace(text, e.old_string, e.new_string, e.replace_all);
        return text;
    }
    return null;
}

function replace(text, oldS, newS, all) {
    if (typeof oldS !== "string" || typeof newS !== "string") return text;
    if (oldS === "") return newS + text;
    return all ? text.split(oldS).join(newS) : text.replace(oldS, () => newS);
}

const count = (s, re) => (s.match(re) ?? []).length;
const parseJson = (s) => {
    try {
        return JSON.parse(s);
    } catch {
        return null;
    }
};
const safeRead = (f) => {
    try {
        return readFileSync(f, "utf8");
    } catch {
        return "";
    }
};

const deny = (reason) => ({ permissionDecision: "deny", permissionDecisionReason: reason });
const ask = (reason) => ({ permissionDecision: "ask", permissionDecisionReason: reason });

async function main() {
    let raw = "";
    for await (const chunk of process.stdin) raw += chunk;
    let input;
    try {
        input = JSON.parse(raw);
    } catch {
        process.stderr.write("AgentKit guard: could not read hook input.\n");
        process.exit(2);
    }
    const decision = decide(input);
    if (decision) {
        process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: "PreToolUse", ...decision } }));
    }
    process.exit(0);
}

if (process.argv[1]?.replace(/\\/g, "/").endsWith("/guard.mjs")) {
    await main();
}
