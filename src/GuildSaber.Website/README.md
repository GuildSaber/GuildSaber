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

## Routing

TanStack Router uses [src/pages](src/pages/) as its routes directory. Add a page there and export `Route` with `createFileRoute`. For example, [`maps/$mapId.tsx`](src/pages/maps/$mapId.tsx) matches `/maps/42`. The shared layout lives in [`__root.tsx`](src/pages/__root.tsx).

Running `pnpm run dev` or `pnpm run build` regenerates [src/routeTree.gen.ts](src/routeTree.gen.ts). Include the generated changes with your pages and leave the file unedited.

## Generated client

The dev and build scripts generate `src/client/` from the checked-in [OpenAPI document](openapi/GuildSaber.Api.json). A frontend-only change needs no local .NET build. Regenerate the client with `pnpm run api` after pulling contract changes or before running checks in a fresh checkout. Git ignores the generated files.

When changing the API contract, follow the [API standards](../../CODING_STANDARDS.md#openapi-and-client-changes). Building the API copies its updated document here. Regenerate the client and commit the updated document with the contract change.

`pnpm exec tsc` runs TypeScript 7 via the `@typescript/native` alias. The `typescript` alias provides the TypeScript 6 compiler API required by Hey API 0.99. Remove both aliases and use TypeScript 7 directly when the generator supports its API.

## Checks

Use `pnpm run format` to check formatting and `pnpm run format:fix` to apply [Oxfmt](oxfmt.config.ts). It sorts imports and Tailwind classes. [Oxlint](oxlint.config.ts) handles linting with `pnpm run lint` and `pnpm run lint:fix`.

```sh
pnpm exec tsc -p tsconfig.app.json --noEmit
pnpm test
pnpm run lint
pnpm run format
pnpm run build
```

Vite builds without type checking, so run TypeScript separately. Add regression tests for feature logic under [tests](tests/) using `node:test`.
