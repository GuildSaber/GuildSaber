# Keep categories in their context

Each category belongs to one context and has a globally unique ID. Ranked maps, achievements, and XP rules use categories from their own context, so a guild can revise an experimental ranking independently. A context copy gets new category IDs and remaps its references to those copies.

The temporary legacy map import targets each guild's default context.

A guild leader can select one source context and one target context in the same guild for one-way sync of ranked maps and categories. The target keeps local category and map IDs so its achievement definitions and derived progress stay independent. The source stays editable and the target's categories and ranked maps are read-only while linked. [Score verdicts belong to the guild](0006-guild-wide-score-verdicts.md).

Enabling sync requires an empty target or a matching previous copy. Disabling sync keeps both rankings and allows independent edits. Clearing rankings requires a separate confirmation and is blocked while sync is active or achievements reference the categories or maps.
