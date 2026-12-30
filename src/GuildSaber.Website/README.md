# GuildSaber.Website

The website uses React, TypeScript, Vite and Tailwind CSS. See [AGENTS.md](AGENTS.md) for component conventions, routing and API examples.

## Run the website

Use Node.js 24 and pnpm, both available in the [Nix development shell](../../README.md#nix-development-environment). Run these commands from `src/GuildSaber.Website` in the repository so the formatter picks up the root [EditorConfig](../../.editorconfig).

```sh
pnpm install --frozen-lockfile
pnpm run dev:ext
```

Open [localhost:5044](http://localhost:5044). This uses the shared development API at `https://api-dev.guildsaber.com`. Writes affect shared data. For a local API at `http://localhost:5042`, use `pnpm run dev` instead.

To test Cube Community sign-in, run the [local API](../GuildSaber.Api/README.md#sign-in-with-cube-community) and `pnpm run dev`. Use [localhost:5044/auth](http://localhost:5044/auth) with that exact hostname so the browser sends the authentication cookies to the registered callback. Link BeatLeader or ScoreSaber in [Cube Community settings](https://cube.community/settings/linking) first.

For the achievement editor, run the [local API](../GuildSaber.Api/README.md) from the same branch as the website. The Aspire AppHost starts both services. If you start the API separately, use `pnpm run dev` and sign in locally. A pair of 404 responses for `/contexts/{contextId}/achievement-configuration` and `/contexts/{contextId}/categories` can mean the shared API predates the editor.

## Test the PWA

Start the local API, then run `pnpm run build` and `pnpm run preview`. Open [localhost:4173](http://localhost:4173) in a regular browser window. The development server on port 5044 does not register a service worker.

- Choose **Install GuildSaber** in the sidebar or mobile menu when the browser offers installation. On an iPhone, open the deployed HTTPS site in Safari and follow [Apple’s Home Screen instructions](https://support.apple.com/guide/iphone/iph42ab2f3a7/ios).
- After the first online visit, reload a player or map page offline. Reconnect to reopen the same page. The service worker caches only static files. Scores, profiles and sign-in require the network.
- To test an update, keep the preview open, change the frontend and rebuild. Reload to check for updates. Choose **Update** when you are ready to switch versions.

Keep the navigation allowlist in [vite.config.ts](vite.config.ts) in sync with new page routes. Leave API endpoints, sign-in callbacks and the Encore redirect outside it.

## Routing

TanStack Router uses [src/pages](src/pages/) as its routes directory. Add a page there and export `Route` with `createFileRoute`. For example, [`maps/$mapId.tsx`](src/pages/maps/$mapId.tsx) matches `/maps/42`. The shared layout lives in [`__root.tsx`](src/pages/__root.tsx).

Running `pnpm run dev` or `pnpm run build` regenerates [src/routeTree.gen.ts](src/routeTree.gen.ts). Include the generated changes with your pages and leave the file unedited.

## Generated client

The dev and build scripts generate `src/client/` from the checked-in [OpenAPI document](openapi/GuildSaber.Api.json). A frontend-only change needs no local .NET build. Regenerate the client with `pnpm run api` after pulling contract changes or before running checks in a fresh checkout. Git ignores the generated files.

When changing the API contract, follow the [API standards](../../CODING_STANDARDS.md#openapi-and-client-changes). Building the API copies its updated document here. Regenerate the client and commit the updated document with the contract change.

`pnpm exec tsc` runs TypeScript 7 via the `@typescript/native` alias. The `typescript` alias provides the TypeScript 6 compiler API required by Hey API 0.99. Remove both aliases and use TypeScript 7 directly when the generator supports its API.

## Checks

Use `pnpm run format` to check formatting and `pnpm run format:fix` to apply [Oxfmt](oxfmt.config.ts). It sorts imports and Tailwind classes. [Oxlint](oxlint.config.ts) handles linting with `pnpm run lint` and `pnpm run lint:fix`.

`pnpm run lint` runs the regular checks across the project, then `pnpm run lint:typed` checks the application, including the achievement editor, with TypeScript type information. Tests use the regular checks only.

Keep short helpers private to the file that uses them. Move shared or substantial logic into a named feature module. Use typed constants for API variants and Remeda when it simplifies collection operations or type guards.

The [local Oxlint rules](lint/index.ts) group consecutive `const` declarations in components and hooks by role. Keep state together and separate other hooks, derived values, conditions and handlers with blank lines. The fixer only changes whitespace. If state declarations are split, check their dependencies before moving them. Use inline text or template literals for spaces between words and CSS gaps between controls. Standalone JSX spaces and middle dots fail lint.

```sh
pnpm exec tsc -p tsconfig.app.json --noEmit
pnpm test
pnpm run lint
pnpm run format
pnpm run build
```

Vite builds without type checking, so run TypeScript separately. Add regression tests for feature logic under [tests](tests/) using `node:test`.
