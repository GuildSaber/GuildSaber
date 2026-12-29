import { ChevronRight, Contact, Medal, Plus, Route, Search } from "lucide-react"
import { useMemo } from "react"
import { isDefined } from "remeda"
import type { Workbench } from "@/features/achievement-editor/components/AchievementWorkbench/useWorkbench"
import type { GraphAchievementLine } from "@/features/achievement-editor/graph/graphLayout"
import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import {
  CatalogResults,
  type CatalogItem,
} from "@/features/achievement-editor/components/AchievementWorkbench/CatalogResults"
import {
  byName,
  colorHex,
  formatCheckpointCount,
} from "@/features/achievement-editor/utils/achievementDisplay"

type Achievement = Workbench["model"]["achievements"][number]

function catalogItem(item: Achievement, lineName?: string): CatalogItem {
  const { id, name, nameQualifier, requirementLabel } = item
  const showQualifier =
    nameQualifier &&
    nameQualifier !== lineName &&
    !requirementLabel.endsWith(`, ${nameQualifier}`)

  return {
    id,
    name,
    detail: showQualifier
      ? `${nameQualifier} (${requirementLabel})`
      : requirementLabel,
    color: colorHex(item.color),
    hidden: item.hidden,
    excluded: item.excludeFromRankedMaps,
  }
}

function achievementEntries(
  achievements: readonly Achievement[],
  line?: GraphAchievementLine,
): CatalogItem[] {
  if (!line) {
    return achievements.map((item) => catalogItem(item)).sort(byName)
  }

  const byId = new Map(achievements.map((item) => [item.id, item]))

  return line.achievementIds.flatMap((id) => {
    const item = byId.get(id)

    return item ? catalogItem(item, line.name) : []
  })
}

export function GraphCatalog({ workbench }: { workbench: Workbench }) {
  const { model, selection, graph, select, pick, view, isDesktop, busy } =
    workbench
  const { mainLineId, achievements } = model
  const { lines } = graph

  const kind = pick ? "achievement" : workbench.catalog.kind
  const search = pick?.search ?? workbench.catalog.search
  const selectedLine = pick
    ? lines.find(({ id }) => id === pick.lineId)
    : model.focusedLine
  const scopedLine = kind === "achievement" ? selectedLine : undefined
  const selectedId = selection?.kind === kind ? selection.id : undefined
  const excludedId =
    pick?.kind === "prerequisite" ? model.activeAchievement?.id : undefined

  const inDrawer = !isDesktop
  const viewingProfile = selection?.kind === "profile"
  const inHeader =
    isDesktop && kind === (view === "lines" ? "line" : "achievement")

  const canCreate = !pick && workbench.creating !== kind && !inHeader
  const hasItems =
    kind === "achievement" ? achievements.length > 0 : lines.length > 0

  const picked = useMemo(() => (pick ? new Set(pick.ids) : undefined), [pick])
  const entries = useMemo<CatalogItem[]>(() => {
    if (kind === "achievement") {
      return achievementEntries(achievements, scopedLine)
    }

    return lines
      .map(({ id, name, achievementIds }) => ({
        id,
        name,
        detail: formatCheckpointCount(achievementIds.length),
      }))
      .sort(byName)
  }, [kind, achievements, lines, scopedLine])

  const outsideLine =
    scopedLine &&
    !picked &&
    isDefined(selectedId) &&
    !scopedLine.achievementIds.includes(selectedId)
      ? model.activeAchievement
      : undefined

  const query = search.trim().toLowerCase()
  const idFilter = query.replace(/^#/, "")
  const items = entries.filter(
    (item) =>
      item.name.toLowerCase().includes(query) ||
      item.detail.toLowerCase().includes(query) ||
      String(item.id) === idFilter,
  )

  if (outsideLine && !query) {
    items.unshift({
      id: outsideLine.id,
      name: outsideLine.info.name,
      detail: "Selected outside this line",
      color: colorHex(outsideLine.info.color),
      hidden: outsideLine.hideUntilEarned,
      excluded: outsideLine.excludeFromRankedMaps,
    })
  }

  const label = scopedLine && !outsideLine ? "checkpoint" : kind
  const catalogCount = items.length === 1 ? label : `${label}s`
  const emptyLabel = scopedLine
    ? "No checkpoints in this line yet"
    : `No ${kind}s yet`

  const onSelect = (id: number) => {
    if (pick) {
      workbench.selectFromGraph(id)

      return
    }

    select({
      selection: { kind, id },
      lineId: kind === "line" ? id : undefined,
      view: kind === "line" ? "lines" : model.views.viewFor(id, view),
      recenter: true,
    })
  }

  const onFocusLine = (line: GraphAchievementLine | null) => {
    if (pick) {
      workbench.filterPick({ lineId: line?.id })
    } else {
      workbench.focusLine(line, true)
    }
  }

  const onSearch = (value: string) => {
    if (pick) {
      workbench.filterPick({ search: value })
    } else {
      workbench.searchCatalog(value)
    }
  }

  const profileDefaults = !picked && (
    <div
      className={inDrawer ? "shrink-0 border-b pb-1" : "shrink-0 border-t pt-2"}
    >
      <Button
        type="button"
        variant={viewingProfile ? "secondary" : "ghost"}
        size="sm"
        className="w-full justify-start max-lg:min-h-11"
        aria-pressed={viewingProfile}
        disabled={busy}
        onClick={() => select({ selection: { kind: "profile" } })}
      >
        <Contact aria-hidden /> Profile defaults
        {inDrawer && (
          <ChevronRight className="ml-auto text-muted-foreground" aria-hidden />
        )}
      </Button>
    </div>
  )

  return (
    <section
      aria-label="Achievement and line catalog"
      className="flex h-full min-h-0 min-w-0 flex-col gap-2.5 [@media(max-height:740px)]:gap-1.5"
    >
      {!picked && (
        <ToggleGroup
          type="single"
          value={kind}
          onValueChange={(value) => {
            if (value === "achievement" || value === "line") {
              workbench.changeCatalog(value)
            }
          }}
          spacing={1}
          size="sm"
          className="grid w-full shrink-0 grid-cols-[1.4fr_1fr] rounded-lg border bg-card p-1"
          aria-label="Catalog item type"
        >
          <ToggleGroupItem
            value="achievement"
            className="gap-1.5 px-1 text-xs max-lg:min-h-10"
          >
            <Medal className="size-3.5" /> Achievements
          </ToggleGroupItem>
          <ToggleGroupItem
            value="line"
            className="gap-1.5 px-1 text-xs max-lg:min-h-10"
          >
            <Route className="size-3.5" /> Lines
          </ToggleGroupItem>
        </ToggleGroup>
      )}
      {inDrawer && profileDefaults}
      {hasItems && (
        <div className="grid shrink-0 gap-2 max-lg:landscape:sm:grid-cols-[repeat(auto-fit,minmax(10rem,1fr))]">
          {kind === "achievement" && lines.length > 0 && (
            <Select
              value={String(selectedLine?.id ?? "all")}
              disabled={busy}
              onValueChange={(value) =>
                onFocusLine(
                  lines.find(({ id }) => String(id) === value) ?? null,
                )
              }
            >
              <SelectTrigger
                aria-label="Filter by achievement line"
                className="w-full min-w-0 cursor-pointer max-lg:min-h-10 [&_[data-slot=select-value]]:truncate"
              >
                <SelectValue />
              </SelectTrigger>
              <SelectContent
                align="start"
                collisionPadding={8}
                className="w-(--radix-select-trigger-width)"
              >
                <SelectItem
                  value="all"
                  className="cursor-pointer max-lg:min-h-10"
                >
                  All achievements
                </SelectItem>
                {lines.map((line) => (
                  <SelectItem
                    key={line.id}
                    value={String(line.id)}
                    className="cursor-pointer wrap-anywhere max-lg:min-h-10"
                  >
                    {line.name}
                  </SelectItem>
                ))}
                {selectedLine?.id === "draft" && (
                  <SelectItem value="draft" disabled>
                    {selectedLine.name}
                  </SelectItem>
                )}
              </SelectContent>
            </Select>
          )}
          <div className="relative">
            <Search className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              type="search"
              aria-label={
                kind === "achievement" ? "Search achievements" : "Search lines"
              }
              className="pl-8 text-base max-lg:min-h-10 lg:text-sm"
              placeholder="Name or ID"
              value={search}
              onChange={(event) => onSearch(event.target.value)}
            />
          </div>
        </div>
      )}
      {(hasItems || canCreate || Boolean(pick)) && (
        <div className="flex shrink-0 flex-wrap items-center justify-between gap-2 border-b pb-2">
          <span className="text-xs text-muted-foreground" role="status">
            {items.length} {catalogCount}
            {picked && ` (${picked.size} picked)`}
          </span>
          {picked && inDrawer && (
            <Button
              size="sm"
              className="min-h-10"
              onClick={workbench.finishPicking}
            >
              Done picking
            </Button>
          )}
          {canCreate && (
            <Button
              size="sm"
              variant="outline"
              className="max-lg:min-h-10"
              disabled={busy}
              onClick={() => workbench.start(kind)}
            >
              <Plus aria-hidden />
              {kind === "achievement" ? "New achievement" : "New line"}
            </Button>
          )}
        </div>
      )}
      <CatalogResults
        items={items}
        catalog={kind}
        lineId={scopedLine?.id}
        mainLineId={mainLineId}
        picked={picked}
        selectedId={selectedId}
        excludedId={excludedId}
        busy={busy}
        onSelect={onSelect}
        emptyLabel={hasItems && query ? "No matches" : emptyLabel}
      />
      {!inDrawer && profileDefaults}
    </section>
  )
}
