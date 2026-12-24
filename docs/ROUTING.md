# 🧭 Gateway Routing Configuration

This document explains the **typed routing configuration** introduced in the Gateway that defines:

-   microservice routes and their message queues,
-   allowed tables and actions,
-   and their respective **access scopes** (`Public` or `Private`).

---

## 🎮 Games are not configured here

The settings only describe the `platform` microservice. Each game announces its own routes on the bus (Core `docs/GAME_REGISTRATION.md`) and `GameRouteRegistry` keeps them in memory. A game is routed when it announced itself **and** the Platform lists it as enabled; withdrawing it in the administration closes its routes within a second. Nothing has to change in this repository to add or remove a game.

A game cannot take the id of a configured microservice, cannot choose its queue (`{id}_queue`) and cannot make `Create`, `Update` or `Delete` public.

Looking-for-group feeds share one SignalR hub: `/hubs/lfg?game={id}`. Messages are forwarded as the game wrote them.

---

## 📦 Overview

The configuration is defined in `appsettings.json` under the `GatewayRouting` section.

```json
"GatewayRouting": {
  "Microservices": [
    {
      "Id": "platform",
      "Queue": "platform_queue",
      "Scope": "Private",
      "Tables": [
        {
          "Name": "Countries",
          "Scope": "Public",
          "Actions": [
            { "Name": "List", "Scope": "Public" }
          ]
        },
        {
          "Name": "GameTypes",
          "Scope": "Private",
          "Actions": [
            { "Name": "List", "Scope": "Public" }
          ]
        }
      ]
    }
  ]
}
```

---

## ⚙️ Hierarchical structure

| Level                   | Class               | Description                                                                                                          |
| ----------------------- | ------------------- | -------------------------------------------------------------------------------------------------------------------- |
| 🧱 **Microservice**     | `MicroserviceRoute` | Identifies the microservice (`Id`) and its RabbitMQ queue. Defines a **default scope** for all its resources.        |
| 📄 **Table / Resource** | `TableRoute`        | Represents a logical resource (e.g. `Users`, `GameTypes`). Can override the microservice scope.                      |
| ⚡ **Action**           | `ActionRoute`       | Represents a specific operation (`List`, `Create`, `Update`, etc.). Can override both table and microservice scopes. |

---

## 🔁 Scope Inheritance Diagram

```mermaid
graph TD
    A[Microservice Scope] -->|Inherited if undefined| B[Table Scope]
    B -->|Inherited if undefined| C[Action Scope]
    C --> D{Effective Access}
    D -->|Public| E[Accessible without JWT]
    D -->|Private| F[JWT Required]
    D -->|Undefined / Missing| G[Access Denied]
```

---

## 🔒 Access scope rules

Each configuration node may define an **access scope**:

-   `Public` → accessible without authentication
-   `Private` → requires a valid access token (see [AUTHENTICATION.md](AUTHENTICATION.md))

Scopes are **inherited hierarchically**:

> **Action → Table → Microservice**

Meaning:

1. If an **action** defines a scope → it takes priority.
2. If not, the **table’s** scope applies.
3. If the table has no explicit scope, the **microservice’s** scope is used.
4. If a table or microservice is **not defined at all**, access is denied.

---

### 🔍 Examples

| Configuration                             | Example Route                  | Evaluated Action | Effective Scope        |
| ----------------------------------------- | ------------------------------ | ---------------- | ---------------------- |
| `GameTypes` (Private) → `List` (Public)   | `/api/platform/GameTypes`      | `List`           | 🟢 Public              |
| `GameTypes` (Private) → no action defined | `/api/platform/GameTypes/123`  | `Get`            | 🔒 Private             |
| `Countries` (Public) → no action override | `/api/platform/Countries/123`  | `Get`            | 🟢 Public              |
| `Players.Resolve` (Public)                | `/api/{game}/Players/actions/Resolve` | `Resolve` | 🟢 Public              |
| Undefined table                           | `/api/platform/Users`          | Any              | ❌ Denied (BadRequest) |

---

## 🧩 Implicit CRUD actions

| HTTP Verb                       | Default Action | Example Path                |
| ------------------------------- | -------------- | --------------------------- |
| `GET /api/{ms}/{table}`         | `List`         | `/api/platform/GameTypes`   |
| `GET /api/{ms}/{table}/{id}`    | `Get`          | `/api/platform/GameTypes/1` |
| `POST /api/{ms}/{table}`        | `Create`       | `/api/platform/GameTypes`   |
| `PUT /api/{ms}/{table}/{id}`    | `Update`       | `/api/platform/GameTypes/1` |
| `DELETE /api/{ms}/{table}/{id}` | `Delete`       | `/api/platform/GameTypes/1` |

These are mapped internally using  
`RequireAuthorizationIfNotPublic("List")`, `"Create"`, `"Get"`, etc.,  
so that the **correct action scope** is applied even when not present in the URL.

---

## 🔐 Authorization resolution

All route authorization is delegated to `GatewayRouter`, which enforces the following logic:

```csharp
if (action.HasExplicitScope)
    return action.Scope == AccessScope.Public;

if (table.HasExplicitScope)
    return table.Scope == AccessScope.Public;

return microservice.Scope == AccessScope.Public;
```

If none are defined or the resource is missing, access is denied by default.

---

## 🧰 Validation

Startup validation ensures the configuration is consistent:

-   No duplicate microservice IDs
-   Each microservice defines a queue
-   No duplicate table names within a microservice
-   No duplicate action names within a table
-   No empty or null identifiers

Invalid configurations will block startup with a clear error message.

Example:

```
Invalid GatewayRouting configuration:
 - Duplicate table 'Users' found in microservice 'Platform'.
 - Microservice 'Platform' has no defined queue.
```

Validation is automatically triggered on startup via:

```csharp
builder.Services
    .AddSingleton<IValidateOptions<GatewayRoutingSettings>, GatewayRoutingValidator>();

builder.Services
    .AddOptions<GatewayRoutingSettings>()
    .Bind(builder.Configuration.GetSection("GatewayRouting"))
    .ValidateOnStart();
```

---

## ⚡ Behavior summary

| Case                     | Result                                            |
| ------------------------ | ------------------------------------------------- |
| Undefined microservice   | ❌ Access denied                                  |
| Undefined table          | ❌ Access denied                                  |
| Undefined action         | ❌ Access denied, unless the table lists no action |
| Table marked `Public`    | 🟢 All CRUD actions are public unless overridden  |
| Table marked `Private`   | 🔒 All CRUD actions are private unless overridden |
| Action defined `Public`  | 🟢 Always public (overrides table)                |
| Action defined `Private` | 🔒 Always private (overrides table)               |
| Mixed scopes             | Action > Table > Microservice                     |

---

## 🧠 Design goals

-   ✅ Centralized configuration for routing, access, and queues
-   ✅ Strong typing (`GatewayRoutingSettings`)
-   ✅ Hierarchical scope inheritance
-   ✅ Early validation at startup
-   ✅ Fine-grained control down to per-action level
-   ✅ Default-deny for safety

---

## 🧾 Example extension in `Program.cs`

```csharp
builder.Services
    .AddSingleton<IValidateOptions<GatewayRoutingSettings>, GatewayRoutingValidator>();

builder.Services
    .AddOptions<GatewayRoutingSettings>()
    .Bind(builder.Configuration.GetSection("GatewayRouting"))
    .ValidateOnStart();

var gatewayRouting = builder.Configuration
    .GetSection("GatewayRouting")
    .Get<GatewayRoutingSettings>()!;

app.MapGatewayEndpoints(gatewayRouting);
```

---

## 💡 Tips

-   Keep scopes explicit for public endpoints (`Scope: "Public"`) to avoid surprises.
-   Avoid defining “catch-all” microservices without any table list — they will block all access.
-   `PerMinute` on an action adds its own allowance, per IP address, on top of the general limit. Use it for a form open
    to visitors, such as `Reports.Submit`.
-   Validation will help detect inconsistencies early, before any deployment.

---

## Bus-only vs Gateway (Platform)

Not every `IBusService` is an HTTP Gateway resource.

| Kind | Examples | Rule |
|------|----------|------|
| **Gateway-routed** | Users, Friends (List/Get/Create/Update/**Delete**), Conversations, Messages, Posts, … | Declared under `GatewayRouting` → Public/Private as configured |
| **Bus-only RPC** | `Friends.AreFriends`, managed Conversation ENSURE_* helpers | Called by game Consumers via Core `Platform*Client` on `platform_queue` — **do not** add HTTP actions |
| **Bus-only RPC** | `Accounts.*` (register, login, Google, refresh, logout, delete) | Called by `/api/auth/*` of the Gateway, which signs the tokens — **never** declare it as a resource |
| **Internal catalog (not on bus)** | Cities, FriendStatuses, EventsUsersStatuses | Seed / FK helpers. Marked `[BusInternal]` in Platform.Consumer — excluded from Scrutor bus registration and **not** in GatewayRouting |

There is **no** `template` microservice on the main Gateway: the Template never announces itself.
