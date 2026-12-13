# Agent guidelines — Gateway

Shared module: [`AgentKit/`](AgentKit/) → [GamersCommunity.AgentKit](https://github.com/Bari77/GamersCommunity.AgentKit)

- [`AgentKit/AGENTS.base.md`](AgentKit/AGENTS.base.md)
- [`AgentKit/ENGINEERING_STANDARDS.md`](AgentKit/ENGINEERING_STANDARDS.md)
- [`AgentKit/POLICY.md`](AgentKit/POLICY.md)
- Optional: [`AGENTS.override.md`](AGENTS.override.md)

## Repo-specific

- Routing tables in `appsettings*.json`: keep Public/Private scopes intentional.
- Never name a game here: games announce their own routes (`docs/ROUTING.md`).
- Bus-only Platform RPC stays off HTTP — see `docs/ROUTING.md`.
- Prefer **GamersCommunity.Core** for shared helpers.
