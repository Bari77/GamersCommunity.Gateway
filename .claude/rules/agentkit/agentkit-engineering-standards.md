# AgentKit — engineering standards (summary)

Synced from `GamersCommunity.AgentKit/claude/rules/`. The canonical document is `AgentKit/ENGINEERING_STANDARDS.md` (submodule at the repo root): read the relevant section before any change to architecture, packaging, federation, migrations, seeds or authorization.

## Ownership

- Generic .NET → **Core**. Generic Angular UI / SDK / widgets → **DevKit** (`@gamerscommunity-dev/gc-*`). Game-only domain stays in the game repo; never put LoL/WoW specifics into Core, DevKit, Platform or Gateway.
- A game **pillar** change (Consumer host, migrate/seed pipeline, federation bootstrap, compose) also updates **Games.Template** in the same change set.
- Shared projects (Platform, Gateway, DevKit, CI) stay game-agnostic: no hard-coded game lists.

## Backend

- **Migrations** only through the Database project's `Add-Migration.ps1` **(hook: hand edits under `Migrations/` are refused)**.
- **No seed rows** in the EF model or migrations (`HasData` / `InsertData`) **(hook: new calls are refused)**. Reference data = class-based seeds under `Seed/`, framework in Core.

## Frontend

- Nebular design system; English `$localize` / `i18n` source strings.
- **Published `@gamerscommunity-dev/*` only**: no `file:`, path, `.tgz` or `dist` dependency **(hook on `package.json` edits)**. Flow: change DevKit → publish → bump consumers from the registry.
- **Lockstep**: every `@gamerscommunity-dev/gc-*` in a Front on the same version **(hook on `package.json` edits)**.
- **SemVer** (DevKit and Core): patch = fix only; minor = additive, backward compatible; major = breaking. The release takes the most severe change. Never ship additive API as a patch.
- **Federation**: `provideGameRemoteKernel(...)` on the remote `app.config.ts` **and** on the exported routes' `providers`; never `providedIn: "root"` for services that need the kernel tokens (`GC_ENVIRONMENT`, membership).
- **Authorization**: Platform's Nebular ACL covers shell resources only; game remotes own their ranks and capabilities. Never add per-game ACL matrices to Platform.
- Player / guild / team sheets use workspace grids.
