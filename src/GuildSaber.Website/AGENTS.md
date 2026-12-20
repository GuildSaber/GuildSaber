# GuildSaber.Website

Use the [website README](README.md) for setup, client generation and checks. The [repository guide](../../AGENTS.md) links the shared vocabulary and architecture decisions.

## Components and navigation

- Start with the closest feature in [src/features](src/features/). Put route composition in [src/pages](src/pages/). Follow the [router](src/router.tsx) for lazy pages and load heavy views such as charts only when opened.
- Keep feature-specific helpers in named modules under `src/features/<feature>/utils/`. Import those modules directly. Use [src/utils/](src/utils/) for shared helpers such as date formatting and URL handling.
- Use `@/` for imports from `src`. Reuse [shared components](src/components/) and [UI primitives](src/components/ui/) for buttons, fields, sheets and dialogs. Use the [theme tokens](src/index.css) for colors.
- Put page controls in [SidebarPortal](src/components/SideBar/SidebarPortal.tsx). For a custom mobile bottom bar, use `MobileMenuSlot` to keep the guild menu reachable at the bottom right. See the [achievement editor](src/pages/guilds/AchievementGraph.tsx).
- Check the changed flow on desktop and a narrow phone. Verify keyboard focus, touch targets, scrolling and access to the last action with the bottom bar visible.

## Guilds and contexts

- Resolve the active guild and context with [useGuildRoute](src/features/guilds/hooks/useGuildRoute.ts). Build guild links with `contextPath` and pass the default context ID. Use [useSelectContext](src/features/guilds/hooks/useSelectContext.ts) to switch contexts and clear context-specific filters. Keep shareable filters in the URL with [nuqs](src/features/guilds/hooks/useGuildMapFilters.tsx).
- [Synced contexts](../../docs/adr/0005-categories-belong-to-contexts.md) keep distinct IDs and achievements. Use the map's own context for [leaderboard points](src/features/maps/utils/leaderboardPoints.ts). For achievement visibility, lines and profile defaults, follow the [achievement API guide](../../docs/agents/achievement-api.md).
- Read the viewer through [useSession](src/features/auth/hooks/useSession.tsx). Reuse [membership checks](src/features/guilds/utils/membership.ts) to distinguish a pending application from a joined member.

## Requests and caching

- Import generated types and requests from `@/client` and query helpers from `@/client/@tanstack/react-query.gen`. The [configured client](src/lib/client.ts) handles credentials and the required write header. Pass the query signal through custom requests.
- The [query client](src/lib/queryClient.ts) keeps previous results by default. Include the viewer in keys for personal data. Set `placeholderData: undefined` when switching viewers, guilds or contexts could show the wrong data. For pagination, [useGuildMaps](src/features/guilds/hooks/useGuildMaps.ts) shows how to keep results within the same scope.
- After writes, invalidate the affected queries. See [useJoinGuild](src/features/guilds/hooks/useJoinGuild.ts) for handling validation errors and refreshing the session after a conflicting change.
