---
paths:
  - "**/*.Front/src/**/*.{html,ts,scss}"
---

# AgentKit — loading states: skeletons, never disappearing UI

Synced from `GamersCommunity.AgentKit/claude/rules/`. Applies to every Angular Front (shell and games).

## Rules

1. **The structure always stays on screen.** A menu, a navigation button, a tab, a section header, a card, a table header or a sheet frame is never removed from the DOM because its data has not arrived yet. Users find the same landmarks in the same places before and after loading.
2. **Everything that comes from a server request renders as a skeleton while loading**: menus, sheets, lists, tables, counters, avatars, labels. No empty area, no hidden content, no full-block spinner in place of the content.
3. **The skeleton has the shape of the real content**: same container classes, roughly the same number of rows and columns, same dimensions. Data arriving must not shift the layout.
4. **A container that does not depend on the server shows immediately**, without waiting for the rest of the page.
5. **No navigation blocker** (resolver, full-screen overlay) to hide a page that already has skeletons. Initial loading happens when the component mounts.

## How

- Use `<gc-skeleton>` and `<gc-skeleton-text>` from `@gamerscommunity-dev/gc-ui` (standalone components, import them in the component). `gc-skeleton` takes `width`, `height`, `radius` and `shape` (`"rect" | "circle"`); `gc-skeleton-text` takes `lines`, `lineHeight`, `gap` and `lastLineWidth`. They already carry the grey shimmer animation.
- Do not create a local skeleton component: every dumb, data-agnostic UI primitive belongs in `@gamerscommunity-dev/gc-ui` (`GamersCommunity.DevKit`, `packages/ui`).
- Reuse the real element's classes and add a `--skeleton` modifier that disables interaction (`cursor: default; pointer-events: none;`).
- Mark the loading container with `aria-busy="true"`.
- For a `resource()`, the loading state must cover `idle` as well as `loading`, otherwise the view renders empty during the first change-detection cycle. It must exclude `reloading`, where the previous value is still displayable: a skeleton there would hide data already on screen after a user action. In Platform, `ResourceUtils.isPending()` (`@shared/utils/resource.utils`) does exactly this; prefer it over `isLoading()`.

## Examples

```html
<!-- ❌ BAD: the menu disappears, users lose their landmarks -->
@if (store.loading()) {
    <gc-skeleton width="5.5rem" height="2.5rem" />
} @else {
    <button [nbPopover]="menu">Items</button>
}

<!-- ✅ GOOD: the menu stays in place, only its content is a skeleton -->
<button [nbPopover]="menu">Items</button>

<ng-template #menu>
    @if (store.loading()) {
        @for (item of itemPlaceholders; track item) {
            <div class="menu-item menu-item--skeleton" aria-busy="true">
                <gc-skeleton width="20px" height="20px" radius="4px" />
                <gc-skeleton width="8rem" height="0.9rem" />
            </div>
        }
    }
    @for (item of store.items(); track item.id) { ... }
</ng-template>
```

```html
<!-- ❌ BAD: a generic block that looks nothing like the final content -->
<gc-skeleton width="100%" height="12rem" />

<!-- ✅ GOOD: the skeleton has the shape of the real card -->
<div class="item-card item-card--skeleton">
    <gc-skeleton width="3.5rem" height="3.5rem" radius="0.5rem" />
    <div class="item-card__meta">
        <gc-skeleton width="45%" height="0.7rem" />
        <gc-skeleton width="75%" height="1.05rem" />
    </div>
</div>
```

For a table, keep the real column header and render skeleton cells for a few placeholder rows. For a sheet, keep the frame, the section titles and the static labels, and render only the server values as skeletons.
