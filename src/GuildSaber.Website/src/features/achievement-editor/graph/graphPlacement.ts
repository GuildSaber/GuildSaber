import type {
  GraphAchievement,
  GraphAchievementLine,
} from "@/features/achievement-editor/graph/graphLayout"

interface PrerequisiteGraph {
  requirements: ReadonlyMap<number, ReadonlySet<number>>
  dependants: ReadonlyMap<number, readonly number[]>
}

interface Path {
  ids: number[]
  bottom: number
  top: number
}

export function arrangeAchievementGraph(
  achievements: readonly GraphAchievement[],
  lines: readonly GraphAchievementLine[],
) {
  const ids = new Set(achievements.map(({ id }) => id))
  const requirements = new Map<number, Set<number>>()
  const dependants = new Map<number, number[]>()

  for (const achievement of achievements) {
    const sources = new Set(
      achievement.prerequisiteGroups
        .flatMap((group) => group.achievementIds)
        .filter((id) => ids.has(id)),
    )
    requirements.set(achievement.id, sources)

    for (const id of sources) {
      const targets = dependants.get(id) ?? []
      targets.push(achievement.id)
      dependants.set(id, targets)
    }
  }

  const checkpointSteps = new Map<number, number>()
  for (const line of lines) {
    for (const [step, id] of line.achievementIds.entries()) {
      if (!checkpointSteps.has(id)) {
        checkpointSteps.set(id, step)
      }
    }
  }

  const isConnected = (achievement: GraphAchievement) =>
    checkpointSteps.has(achievement.id) ||
    achievement.prerequisiteGroups.length > 0 ||
    dependants.has(achievement.id)
  const connected = achievements.filter(isConnected)
  const prerequisites = { requirements, dependants }
  const ranks = dependencyRanks(connected, prerequisites, checkpointSteps)

  return { ranks, tracks: achievementTracks(ranks, lines, prerequisites) }
}

function dependencyRanks(
  achievements: readonly GraphAchievement[],
  { requirements, dependants }: PrerequisiteGraph,
  checkpointSteps: ReadonlyMap<number, number>,
) {
  const visited = new Set<number>()
  const finished: number[] = []

  for (const { id } of achievements) {
    const pending = [{ id, expanded: false }]

    for (let entry = pending.pop(); entry; entry = pending.pop()) {
      if (entry.expanded) {
        finished.push(entry.id)
      } else if (!visited.has(entry.id)) {
        visited.add(entry.id)
        pending.push({ id: entry.id, expanded: true })

        for (const target of dependants.get(entry.id) ?? []) {
          if (!visited.has(target)) {
            pending.push({ id: target, expanded: false })
          }
        }
      }
    }
  }

  // Walking the reversed graph in finish order keeps cycles together while ranking their dependants above them.
  // A tier has room for every possible join in the graph. Only occupied rows are emitted.
  const tierSize = achievements.length + 1
  const ranks = new Map<number, number>()

  for (const id of finished.reverse()) {
    if (ranks.has(id)) {
      continue
    }

    const component = new Set([id])
    const sources = new Set<number>()
    let checkpointStep = 0
    let highestSource = -1

    for (const member of component) {
      checkpointStep = Math.max(
        checkpointStep,
        checkpointSteps.get(member) ?? 0,
      )

      for (const source of requirements.get(member) ?? []) {
        const sourceRank = ranks.get(source)

        if (sourceRank === undefined) {
          component.add(source)
        } else {
          sources.add(source)
          highestSource = Math.max(highestSource, sourceRank)
        }
      }
    }

    // Finish joins above their inputs before parallel paths advance to their next step.
    const nextRow =
      sources.size > 1
        ? highestSource + 1
        : (Math.floor(highestSource / tierSize) + 1) * tierSize
    const rank = Math.max(checkpointStep * tierSize, nextRow)
    for (const member of component) {
      ranks.set(member, rank)
    }
  }

  const rows = new Map(
    [...new Set(ranks.values())]
      .sort((a, b) => a - b)
      .map((rank, index) => [rank, index]),
  )

  const rowById = new Map(
    [...ranks].map(([id, rank]) => [id, rows.get(rank) ?? 0]),
  )

  // A free-standing prerequisite can sit just below its first consumer without moving an entire path.
  for (const [id, row] of rowById) {
    if (!checkpointSteps.has(id) && !requirements.get(id)?.size) {
      const targets = dependants.get(id) ?? []

      if (targets.length) {
        rowById.set(
          id,
          Math.max(
            row,
            Math.min(...targets.map((target) => rowById.get(target) ?? row)) -
              1,
          ),
        )
      }
    }
  }

  return rowById
}

/** Each path keeps a column from its first to its last row, including the gaps between its nodes. */
function achievementTracks(
  ranks: ReadonlyMap<number, number>,
  lines: readonly GraphAchievementLine[],
  { requirements, dependants }: PrerequisiteGraph,
): number[][] {
  const previous = new Set<number>()
  const next = new Map<number, number>()
  const link = (source: number, target: number) => {
    if (
      (ranks.get(source) ?? Infinity) < (ranks.get(target) ?? -1) &&
      !next.has(source) &&
      !previous.has(target)
    ) {
      next.set(source, target)
      previous.add(target)
    }
  }

  // Authored lines get first choice. A checkpoint shared between lines is drawn once.
  const claimed = new Set<number>()
  for (const line of lines) {
    let last: number | undefined = undefined

    for (const id of line.achievementIds) {
      if (!ranks.has(id) || claimed.has(id)) {
        continue
      }

      if (last !== undefined) {
        link(last, id)
      }

      last = id
      claimed.add(id)
    }
  }

  // Continue unambiguous prerequisite paths before choosing a branch at a fork or a join.
  const edges = [...ranks.keys()]
    .filter((target) => !claimed.has(target))
    .flatMap((target) =>
      [...(requirements.get(target) ?? [])]
        .filter((source) => !claimed.has(source))
        .map((source) => ({
          source,
          target,
          branches:
            (dependants.get(source)?.length ?? 0) +
            (requirements.get(target)?.size ?? 0),
        })),
    )
  edges.sort(
    (a, b) =>
      a.branches - b.branches || a.source - b.source || a.target - b.target,
  )
  for (const { source, target } of edges) {
    link(source, target)
  }

  const paths: Path[] = []
  for (const [start, bottom] of ranks) {
    if (!previous.has(start)) {
      const ids = [start]

      for (let id = next.get(start); id !== undefined; id = next.get(id)) {
        ids.push(id)
      }

      paths.push({ ids, bottom, top: ranks.get(ids[ids.length - 1]) ?? bottom })
    }
  }

  paths.sort(
    (a, b) =>
      b.ids.length - a.ids.length ||
      b.top - b.bottom - (a.top - a.bottom) ||
      a.ids[0] - b.ids[0],
  )
  const tracks: Path[][] = []
  const trackById = new Map<number, Path[]>()
  const neighborTracks = (ids: Iterable<number> | undefined) =>
    Array.from(ids ?? [], (id) => trackById.get(id)).filter(
      (track) => track !== undefined,
    )
  const fits = (track: Path[], path: Path) =>
    track.every(
      (occupied) =>
        occupied === path ||
        occupied.top < path.bottom ||
        occupied.bottom > path.top,
    )

  for (const path of paths) {
    const targets = path.ids.flatMap((id) => neighborTracks(dependants.get(id)))
    const neighbors = targets.length
      ? targets
      : path.ids.flatMap((id) => neighborTracks(requirements.get(id)))
    const indices = neighbors
      .map((track) => tracks.indexOf(track))
      .sort((a, b) => a - b)
    const anchor =
      indices[Math.floor(indices.length / 2)] ?? (tracks.length - 1) / 2
    let nearest = -1

    for (const [index, track] of tracks.entries()) {
      if (
        nearest !== -1 &&
        Math.abs(index - anchor) >= Math.abs(nearest - anchor)
      ) {
        continue
      }

      if (fits(track, path)) {
        nearest = index
      }
    }

    if (nearest === -1) {
      const outer = tracks.length % 2 ? tracks.length : 0
      nearest = neighbors.length ? anchor + 1 : outer
      tracks.splice(nearest, 0, [])
    }

    const track = tracks[nearest]
    track.push(path)

    for (const id of path.ids) {
      trackById.set(id, track)
    }
  }

  // Revisit short branches after all their neighbors and all reusable columns are known.
  for (const path of paths.reverse()) {
    const current = trackById.get(path.ids[0])
    const members = new Set(path.ids)
    const neighbors = path.ids.flatMap((id) =>
      [...(requirements.get(id) ?? []), ...(dependants.get(id) ?? [])].filter(
        (other) => !members.has(other),
      ),
    )

    if (!current || !neighbors.length) {
      continue
    }

    const indices = neighborTracks(neighbors).map((track) =>
      tracks.indexOf(track),
    )
    const travel = (index: number) =>
      indices.reduce((sum, neighbor) => sum + Math.abs(neighbor - index), 0)
    let best = tracks.indexOf(current)
    let bestTravel = travel(best)

    for (const [index, track] of tracks.entries()) {
      const distance = travel(index)

      if (distance < bestTravel && fits(track, path)) {
        best = index
        bestTravel = distance
      }
    }

    // Opening a gap shifts the columns on its right. Prefer reuse unless the average
    // connection saves more than one column of travel by widening the graph.
    const gap = indices.sort((a, b) => a - b)[Math.floor(indices.length / 2)]
    const gapTravel = indices.reduce(
      (sum, neighbor) =>
        sum + (neighbor < gap ? gap - neighbor : neighbor + 1 - gap),
      0,
    )

    if (current.length > 1 && gapTravel + indices.length < bestTravel) {
      best = gap
      tracks.splice(gap, 0, [])
    }

    const destination = tracks[best]

    if (destination !== current) {
      current.splice(current.indexOf(path), 1)
      destination.push(path)
      for (const id of path.ids) {
        trackById.set(id, destination)
      }
    }
  }

  return tracks
    .filter((track) => track.length)
    .map((track) => track.flatMap(({ ids }) => ids))
}
