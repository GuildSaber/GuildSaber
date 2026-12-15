# Issue tracker

Use GitHub Issues in `GuildSaber/GuildSaber` for tickets and specs. Pass `--repo GuildSaber/GuildSaber` to `gh` when running from a fork or another checkout.

Track requests in issues and use pull requests for implementation review.

## Issues

- Publish a ticket or spec with `gh issue create --title "..." --body-file <file>`.
- Fetch a ticket with `gh issue view <number> --json number,title,body,labels,comments`.
- List tickets with `gh issue list` and the relevant `--state` and `--label` filters.
- Add or remove triage labels with `gh issue edit <number> --add-label <label>` or `--remove-label <label>`.
- Post a resolution with `gh issue comment <number> --body-file <file>`, then close the ticket with `gh issue close <number>`.

## Parent issues and blockers

- Attach a child issue with `gh issue create --parent <parent>` or `gh issue edit <parent> --add-sub-issue <child>`.
- Record a dependency with `gh issue create --blocked-by <blocker>` or `gh issue edit <child> --add-blocked-by <blocker>`.
- Count open blockers with `gh api repos/GuildSaber/GuildSaber/issues/<number> --jq .issue_dependencies_summary.blocked_by`. A ticket is unblocked when all its blockers are closed.
- If native links are unavailable, put `Part of #<parent>` or `Blocked by: #<blocker>` in the child issue body.

## Wayfinding

- Keep the map in an issue labelled `wayfinder:map`. Add tickets as its sub-issues with the corresponding `wayfinder:research`, `wayfinder:prototype`, `wayfinder:grilling`, or `wayfinder:task` label.
- Pick the first open, unblocked, unassigned child in map order. Claim it with `gh issue edit <number> --add-assignee @me`.
- When closing a child, update the map's decisions with a summary and a link to the child issue.
