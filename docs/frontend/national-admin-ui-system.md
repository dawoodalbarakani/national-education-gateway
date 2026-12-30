# National administration UI system

## Purpose and visual direction

The national administration workspace is an operational governance console for authorized national administrators. Its visual language uses a restrained institutional palette: deep teal for primary actions and focus, warm neutral surfaces for long-form registry work, and muted slate text for metadata. The audit timeline prioritizes event identity, action, timestamp, actor, and reason without visual noise.

Arabic is the default interface language. Pages set the document direction to RTL; identifiers, UUIDs, codes, and correlation values use `bdi` or explicit LTR direction so mixed-direction strings remain readable.

## Frontend foundation

- Next.js App Router and React Server Components remain the default; client components are limited to interactive workspaces.
- Tailwind CSS v4 is configured through the official `@tailwindcss/postcss` plugin.
- shadcn/ui uses the `new-york` style, CSS-variable theming, TypeScript, and the existing `@/*` source alias.
- Primitive source lives under `src/components/ui`; shared class composition lives in `src/lib/utils.ts`.
- Existing route-specific CSS Modules may remain where they provide stable, isolated styling. New reusable controls should use the shared primitives and semantic tokens.
- Icons use Lucide React. Avoid decorative icon-only controls without accessible names.

## Semantic theme tokens

| Token | Role |
| --- | --- |
| `background` / `foreground` | Main page canvas and readable text |
| `card` / `card-foreground` | Registry panels and content surfaces |
| `primary` / `primary-foreground` | Primary action and focus identity |
| `secondary` / `secondary-foreground` | Supporting actions and low-emphasis states |
| `muted` / `muted-foreground` | Metadata, hints, and empty states |
| `border` / `input` / `ring` | Structural boundaries, form controls, and keyboard focus |
| `destructive` | Validation and failure states |

Use semantic tokens instead of introducing one-off hex colors in new components. Status colors must communicate a real state and must not be used as decoration.

## Interaction and accessibility

- Use native form semantics and explicit labels; associate every input with an `id`.
- Preserve visible keyboard focus and disabled states.
- Provide loading, empty, error, and success states with actionable recovery.
- Keep the primary action obvious and avoid competing primary buttons in a single view.
- Respect `prefers-reduced-motion`; loading animation must become static when reduced motion is requested.
- Target WCAG 2.1 AA contrast and keyboard operability.
- At narrow widths, filters and event metadata stack vertically; tables or long identifiers must not force page-level horizontal scrolling.
- Destructive or irreversible governance actions require server-side authorization and explicit confirmation/reason; hiding controls is never an authorization boundary.

## Audit explorer behavior

The audit explorer keeps its filters until the user submits them, preserves the current page when a cursor request fails, and retains a local stack of previously visited pages so administrators can return to newer events without issuing a new request. Each API request remains independently authenticated and authorized. The UI displays registry metadata only and does not infer or expose tenant operational data.

## Review checklist

- [ ] Arabic RTL and mixed LTR identifiers remain readable.
- [ ] Keyboard focus is visible and controls have accessible labels.
- [ ] Loading, empty, authorization, validation, and network-failure states are actionable.
- [ ] Filters are responsive and submit intentionally rather than fetching on every keystroke.
- [ ] Cursor navigation supports older and newer visited pages.
- [ ] No tenant operational data or privileged actions are exposed by frontend-only assumptions.
- [ ] Typecheck, lint, frontend tests, and production build pass in CI.
