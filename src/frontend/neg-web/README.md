# NEG Web Application

The web application uses the Next.js App Router with React and TypeScript.

## Structure

- `src/app/`: route segments, layouts, loading and not-found boundaries.
- `src/config/`: validated, non-secret application configuration.
- `src/components/`: reusable UI components.
- `src/lib/`: framework-independent frontend utilities.
- `public/`: static assets served from the application root.

Use App Router route groups (for example, `(public)` and `(admin)`) to organize layouts without changing public URLs. Keep route-specific UI close to its route and promote components to `components/` only when they are reused.

## Environment

Only explicitly public values may use the `NEXT_PUBLIC_` prefix. Never put secrets, tokens, private service URLs, or credentials in public environment variables.

- `NEXT_PUBLIC_APP_NAME`: optional display name; defaults to `National Education Gateway`. When provided, it must contain 1–100 non-whitespace characters.

Copy `.env.example` to `.env.local` for local development. Do not commit real environment values.

## Commands

Run from the repository root:

```bash
pnpm dev:web
pnpm test:web
pnpm lint:web
pnpm typecheck:web
pnpm build:web
```

## UI conventions

- Arabic is the default language and the document direction is RTL.
- Keep layouts mobile-first and keyboard accessible.
- Use semantic HTML and visible focus states.
- Shared design tokens belong in `src/app/globals.css`; reusable interactive primitives belong in `src/components/`.
