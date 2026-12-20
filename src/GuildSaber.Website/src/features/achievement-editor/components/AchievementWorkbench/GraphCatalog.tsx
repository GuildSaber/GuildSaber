import {
  Check,
  ChevronRight,
  Contact,
  EyeOff,
  Flag,
  MapPinOff,
  Medal,
  Plus,
  Route,
  Search,
} from "lucide-react"
import { useEffect, useMemo, useRef } from "react"
import type { AchievementLineDefinitionResponse } from "@/client"
import type {
  GraphAchievement,
  GraphAchievementLine,
} from "@/features/achievement-editor/graph/graphLayout"
import { Button } from "@/components/ui/button"
import { ButtonGroup } from "@/components/ui/button-group"
import { Input } from "@/components/ui/input"
import { InspectorSelect } from "@/features/achievement-editor/components/InspectorControls"
import {
  byName,
  colorHex,
} from "@/features/achievement-editor/utils/achievementDisplay"
import { cn } from "@/lib/utils"

interface Props {
  inDrawer: boolean
  achievements: ReadonlyArray<
    GraphAchievement & { color: number | string; requirementLabel: string }
  >
  lines: readonly AchievementLineDefinitionResponse[]
  selectedLine?: GraphAchievementLine
  mainLineId: number | null
  pickedIds?: readonly number[]
  excludedId?: number
  onFinishPicking: () => void
  onCreate?: () => void
  onOpenProfile: () => void
  viewingProfile: boolean
  onFocusLine: (line: GraphAchievementLine | null) => void
  catalog: "achievement" | "line"
  selectedId?: number
  search: string
  busy: boolean
  onCatalogChange: (kind: Props["catalog"]) => void
  onSearch: (search: string) => void
  onSelect: (id: number) => void
}

export const GraphCatalog = ({
  inDrawer,
  achievements,
  lines,
  selectedLine,
  mainLineId,
  pickedIds,
  excludedId,
  onFinishPicking,
  onCreate,
  onOpenProfile,
  viewingProfile,
  onFocusLine,
  catalog,
  selectedId,
  search,
  busy,
  onCatalogChange,
  onSearch,
  onSelect,
}: Props) => {
  const list = useRef<HTMLUListElement>(null)
  const scopedLine = catalog === "achievement" ? selectedLine : undefined
  const picked = useMemo(() => pickedIds && new Set(pickedIds), [pickedIds])
  const achievementsById = useMemo(
    () => new Map(achievements.map((item) => [item.id, item])),
    [achievements],
  )
  const outsideLine =
    scopedLine &&
    !picked &&
    selectedId !== undefined &&
    !scopedLine.achievementIds.includes(selectedId)
      ? achievementsById.get(selectedId)
      : undefined
  const hasItems =
    catalog === "achievement" ? achievements.length > 0 : lines.length > 0
  const catalogAchievements = scopedLine
    ? scopedLine.achievementIds.flatMap(
        (achievementId) => achievementsById.get(achievementId) ?? [],
      )
    : achievements
  const query = search.trim().toLowerCase()
  const idFilter = query.replace(/^#/, "")
  const catalogItems = (
    catalog === "achievement"
      ? catalogAchievements.map((achievement) => ({
          id: achievement.id,
          name: achievement.name,
          detail:
            achievement.nameQualifier &&
            achievement.nameQualifier !== scopedLine?.name &&
            !achievement.requirementLabel.endsWith(
              ` · ${achievement.nameQualifier}`,
            )
              ? `${achievement.nameQualifier} · ${achievement.requirementLabel}`
              : achievement.requirementLabel,
          color: colorHex(achievement.color),
          hidden: achievement.hidden,
          excluded: achievement.excludeFromRankedMaps,
        }))
      : lines.map((line) => ({
          id: line.id,
          name: line.name,
          detail: `${line.achievementIds.length} checkpoint${line.achievementIds.length === 1 ? "" : "s"}`,
          color: undefined,
          hidden: false,
          excluded: false,
        }))
  ).filter(
    (item) =>
      item.name.toLowerCase().includes(query) ||
      item.detail.toLowerCase().includes(query) ||
      String(item.id) === idFilter,
  )

  if (!scopedLine) {
    catalogItems.sort(byName)
  }

  if (outsideLine && !query) {
    catalogItems.unshift({
      id: outsideLine.id,
      name: outsideLine.name,
      detail: "Selected · Outside this line",
      color: colorHex(outsideLine.color),
      hidden: outsideLine.hidden,
      excluded: outsideLine.excludeFromRankedMaps,
    })
  }

  const label = scopedLine && !outsideLine ? "checkpoint" : catalog
  const catalogCount = catalogItems.length === 1 ? label : `${label}s`
  const emptyLabel = scopedLine
    ? "No checkpoints in this line yet"
    : `No ${catalog}s yet`

  useEffect(() => {
    const results = list.current
    const selected = results?.querySelector("button[aria-pressed=true]")

    if (!results || !selected || pickedIds || selectedId === undefined) {
      return
    }

    // Reveal the row without moving focus or scrolling the editor behind the catalog.
    const row = selected.getBoundingClientRect()
    const bounds = results.getBoundingClientRect()
    results.scrollTop +=
      Math.min(0, row.top - bounds.top) +
      Math.max(0, row.bottom - bounds.bottom)
  }, [catalog, pickedIds, selectedId, scopedLine?.id])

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
        onClick={onOpenProfile}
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
      className="flex h-full min-h-0 min-w-0 flex-col gap-3 scheme-light dark:scheme-dark"
    >
      {!picked && (
        <ButtonGroup
          className="grid w-full shrink-0 grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)] rounded-lg bg-muted/60 p-1"
          aria-label="Catalog item type"
        >
          <Button
            type="button"
            variant={catalog === "achievement" ? "secondary" : "ghost"}
            size="sm"
            className="min-w-0 px-1 text-xs max-lg:min-h-10"
            aria-pressed={catalog === "achievement"}
            onClick={() => onCatalogChange("achievement")}
          >
            <Medal className="size-3.5" /> Achievements
          </Button>
          <Button
            type="button"
            variant={catalog === "line" ? "secondary" : "ghost"}
            size="sm"
            className="min-w-0 px-1 text-xs max-lg:min-h-10"
            aria-pressed={catalog === "line"}
            onClick={() => onCatalogChange("line")}
          >
            <Route className="size-3.5" /> Lines
          </Button>
        </ButtonGroup>
      )}
      {inDrawer && profileDefaults}
      {hasItems && (
        <div className="grid shrink-0 gap-2 max-lg:landscape:sm:grid-cols-[repeat(auto-fit,minmax(10rem,1fr))]">
          {catalog === "achievement" && lines.length > 0 && (
            <InspectorSelect
              aria-label="Filter by achievement line"
              value={selectedLine?.id ?? ""}
              disabled={busy}
              onChange={({ currentTarget }) =>
                onFocusLine(
                  lines.find(({ id }) => String(id) === currentTarget.value) ??
                    null,
                )
              }
              className="truncate max-lg:min-h-10 max-lg:text-base"
            >
              <option value="">All achievements</option>
              {lines.map((line) => (
                <option key={line.id} value={line.id}>
                  {line.name}
                </option>
              ))}
              {selectedLine?.id === "draft" && (
                <option value="draft" disabled>
                  {selectedLine.name}
                </option>
              )}
            </InspectorSelect>
          )}
          <div className="relative">
            <Search className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              type="search"
              aria-label={
                catalog === "achievement"
                  ? "Search achievements"
                  : "Search lines"
              }
              className="pl-8 text-base max-lg:min-h-10 lg:text-sm"
              placeholder="Name or ID"
              value={search}
              onChange={(event) => onSearch(event.target.value)}
            />
          </div>
        </div>
      )}
      {(hasItems || onCreate || picked) && (
        <div className="flex shrink-0 flex-wrap items-center justify-between gap-2 border-b pb-2">
          <span className="text-xs text-muted-foreground" role="status">
            {catalogItems.length} {catalogCount}
            {picked && ` · ${picked.size} picked`}
          </span>
          {picked && inDrawer && (
            <Button size="sm" className="min-h-10" onClick={onFinishPicking}>
              Done picking
            </Button>
          )}
          {!picked && onCreate && (
            <Button
              size="sm"
              variant="outline"
              className="max-lg:min-h-10"
              disabled={busy}
              onClick={onCreate}
            >
              <Plus aria-hidden />
              {catalog === "achievement" ? "New achievement" : "New line"}
            </Button>
          )}
        </div>
      )}
      <ul
        ref={list}
        className="min-h-22 flex-1 space-y-0.5 overflow-y-auto overscroll-contain p-1"
        aria-label={
          catalog === "achievement" ? "Achievements" : "Achievement lines"
        }
      >
        {catalogItems.map((item) => {
          const isSelected = picked?.has(item.id) ?? selectedId === item.id

          return (
            <li key={item.id}>
              <Button
                type="button"
                variant="ghost"
                className={cn(
                  "h-auto w-full min-w-0 justify-start border border-transparent px-2 py-1.5 text-left font-normal focus-visible:ring-inset has-[>svg]:px-2 max-lg:min-h-11",
                  isSelected && "border-primary/30 bg-primary/10",
                )}
                aria-pressed={isSelected}
                disabled={busy || item.id === excludedId}
                title={item.name}
                onClick={() => onSelect(item.id)}
              >
                {item.color ? (
                  <span
                    className="size-2 shrink-0 rounded-full"
                    style={{ backgroundColor: item.color }}
                  />
                ) : (
                  <Route className="size-3.5 shrink-0 text-muted-foreground" />
                )}
                <span className="min-w-0 flex-1">
                  <span className="block truncate text-xs font-medium">
                    {item.name}
                  </span>
                  <span className="mt-0.5 block truncate text-[11px] text-muted-foreground">
                    {item.detail}
                  </span>
                </span>
                {picked && isSelected && (
                  <Check
                    className="size-4 shrink-0 text-primary"
                    aria-hidden="true"
                  />
                )}
                {item.hidden && (
                  <span title="Hidden until earned">
                    <EyeOff
                      className="size-3.5 shrink-0 text-muted-foreground"
                      aria-label="Hidden until earned"
                    />
                  </span>
                )}
                {item.excluded && (
                  <span title="Hidden on ranked maps">
                    <MapPinOff
                      className="size-3.5 shrink-0 text-muted-foreground"
                      aria-label="Hidden on ranked maps"
                    />
                  </span>
                )}
                {catalog === "line" && item.id === mainLineId && (
                  <span title="Main line">
                    <Flag
                      className="size-3.5 shrink-0 text-primary"
                      aria-label="Main line"
                    />
                  </span>
                )}
              </Button>
            </li>
          )
        })}
        {!catalogItems.length && (
          <li className="p-3 text-center text-xs text-muted-foreground">
            {hasItems && query ? "No matches" : emptyLabel}
          </li>
        )}
      </ul>
      {!inDrawer && profileDefaults}
    </section>
  )
}
