# GuildSaber.Website

The website uses React, TypeScript, Vite and Tailwind CSS. See [AGENTS.md](AGENTS.md) for component conventions, routing and API examples.

## Run the website

Use Node.js 24 and pnpm, both available in the [Nix development shell](../../README.md#nix-development-environment). Run these commands from `src/GuildSaber.Website` in the repository so the formatter picks up the root [EditorConfig](../../.editorconfig).

```sh
pnpm install --frozen-lockfile
pnpm run dev:ext
```

Open [localhost:5044](http://localhost:5044). This uses the shared development API at `https://api-dev.guildsaber.com`. Writes affect shared data. For a local API at `http://localhost:5042`, use `pnpm run dev` instead.

## Generated client

The dev and build scripts generate `src/client/` from the checked-in [OpenAPI document](openapi/GuildSaber.Api.json). A frontend-only change needs no local .NET build. Regenerate the client with `pnpm run api` after pulling contract changes or before running checks in a fresh checkout. Git ignores the generated files.

When changing the API contract, follow the [API standards](../../CODING_STANDARDS.md#openapi-and-client-changes). Building the API copies its updated document here. Regenerate the client and commit the updated document with the contract change.

## Checks

```sh
pnpm exec tsc -p tsconfig.app.json --noEmit
pnpm test
pnpm run lint
pnpm run format
pnpm run build
```

Vite builds without type checking, so run TypeScript separately. Add regression tests for feature logic under [tests](tests/) using `node:test`.
