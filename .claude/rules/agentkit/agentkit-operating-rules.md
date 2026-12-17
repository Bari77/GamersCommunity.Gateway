# AgentKit — operating rules

Synced from `GamersCommunity.AgentKit/claude/rules/`. Do not edit this copy: change AgentKit and run `node AgentKit/scripts/sync-claude.mjs`.

Rules marked **(hook)** are enforced by `.claude/hooks/agentkit/guard.mjs`: the tool call is refused or needs the developer's confirmation. Do not try to work around a refusal (other spellings, scripts, wrappers); ask the developer instead.

## Always

- **Never start long-lived servers** **(hook)**: no `dotnet run` / `dotnet watch`, `npm start` / `npm run start|serve|dev`, `ng serve`, `docker compose up`. The developer owns terminals. One-shot `dotnet build` / `dotnet test` / `npm ci` / `npm test` / `ng build` are fine.
- **Commit or push only when the developer explicitly asked** **(hook: confirmation prompt)**. Never amend, rebase or force-push shared history unless asked.
- **No `postinstall` / `preinstall` hacks** that rewrite another package or patch `node_modules` **(hook)**.
- Never edit `.claude/settings*.json`, `.claude/hooks/agentkit/`, `.claude/rules/agentkit/` or `.githooks/` in a product repo **(hook)**: they come from AgentKit, and `git pull` keeps them current.
- Search **Games.Template**, the sibling game, **Core** and **DevKit** before inventing a new pattern. Prefer extracting structural twins over copy-paste across LoL ↔ WoW ↔ Template.
- Prefer small, reviewable changes that match existing patterns; no big-bang rewrites.
- After a change, the one lint command is `./scripts/Lint-Workspace.ps1` in **GamersCommunity.Local** (`-Only <Repo>` to scope).

## Precedence (highest first)

1. The developer's instruction in the current conversation.
2. The repo's `AGENTS.override.md` (imported by `CLAUDE.md`).
3. The repo's thin `AGENTS.md` (imported by `CLAUDE.md`).
4. These AgentKit rules, `AgentKit/AGENTS.base.md` and `AgentKit/ENGINEERING_STANDARDS.md`.

An override may add or narrow rules for one repo; it never lifts a safety rail (published packages only, generated migrations only, no `providedIn: "root"` for kernel services, no unsolicited commit/push/server start). See `AgentKit/POLICY.md`.

## Language

Reply to each developer in the language they write in (the team is English- and French-speaking). Everything committed stays in **English**: code, comments, docs, `AGENTS*` files, rules, commit messages and user-facing product strings (i18n source).
