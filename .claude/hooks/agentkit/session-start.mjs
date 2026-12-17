#!/usr/bin/env node
// AgentKit SessionStart hook for Claude Code.
//
// Synced into each product repo at .claude/hooks/agentkit/session-start.mjs.
// Cloud sessions and plain clones often leave the AgentKit submodule empty, which hides
// ENGINEERING_STANDARDS.md and the other documents the rules point to. This checks it out.
// It never fails the session: any problem is reported to Claude as context.

import { existsSync } from "node:fs";
import { join } from "node:path";
import { spawnSync } from "node:child_process";

const root = process.env.CLAUDE_PROJECT_DIR || process.cwd();
const marker = join(root, "AgentKit", "ENGINEERING_STANDARDS.md");

if (!existsSync(join(root, ".gitmodules")) || existsSync(marker)) process.exit(0);

const r = spawnSync("git", ["submodule", "update", "--init", "AgentKit"], {
    cwd: root,
    encoding: "utf8",
    timeout: 45_000,
});

const message = existsSync(marker)
    ? "AgentKit submodule was empty and has been checked out (git submodule update --init AgentKit)."
    : `AgentKit submodule is not checked out (${(r.stderr || r.error?.message || "unknown error").trim().split("\n")[0]}). ` +
      "The rules in .claude/rules/agentkit still apply; AgentKit/ENGINEERING_STANDARDS.md is unavailable until " +
      "`git submodule update --init AgentKit` succeeds.";

process.stdout.write(
    JSON.stringify({ hookSpecificOutput: { hookEventName: "SessionStart", additionalContext: message } }),
);
