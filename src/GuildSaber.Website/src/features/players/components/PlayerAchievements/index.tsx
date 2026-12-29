import { LoaderCircle, Medal, Pencil } from "lucide-react"
import { lazy, Suspense, useState } from "react"
import type { MemberAchievementProgress, ProfileItemProgress } from "@/client"
import { Button } from "@/components/ui/button"
import { Separator } from "@/components/ui/separator"
import {
  ProfileItemType,
  CheckpointVisibility,
} from "@/features/achievement-editor/utils/achievementTypes"
import AchievementTile from "@/features/players/components/PlayerAchievements/AchievementTile"

const ProfileEditor = lazy(
  () =>
    import("@/features/players/components/PlayerAchievements/ProfileEditor"),
)

const renderItem = (item: ProfileItemProgress) => {
  if (item.type === ProfileItemType.Line) {
    return (
      <li key={`line-${item.progress.id}`} className="min-w-0">
        <AchievementTile line={item.progress} compact />
      </li>
    )
  }

  if (item.checkpoint.type === CheckpointVisibility.Visible) {
    return (
      <li
        key={`achievement-${item.checkpoint.achievement.id}`}
        className="min-w-0"
      >
        <AchievementTile checkpoint={item.checkpoint} />
      </li>
    )
  }

  return null
}

interface Props {
  progress: MemberAchievementProgress
  contextId: number
  playerId: number
  isSelf: boolean
}

const PlayerAchievements = ({
  progress,
  contextId,
  playerId,
  isSelf,
}: Props) => {
  const [editing, setEditing] = useState(false)

  const items = progress.profileItems.map(renderItem).filter(Boolean)

  const startEditing = () => setEditing(true)
  const stopEditing = () => setEditing(false)

  if (!items.length && !isSelf) {
    return null
  }

  const preview = (
    <>
      {isSelf && (
        <Button
          variant="ghost"
          size="sm"
          onClick={startEditing}
          disabled={editing}
          aria-busy={editing}
          className="max-lg:h-11"
        >
          {editing ? <LoaderCircle className="animate-spin" /> : <Pencil />}
          Edit
        </Button>
      )}
      {items.length ? (
        <ul className="col-span-full grid grid-cols-[repeat(auto-fill,minmax(min(100%,14rem),1fr))] gap-x-4 gap-y-2">
          {items}
        </ul>
      ) : (
        <p className="col-span-full text-sm text-muted-foreground">
          Pin achievements or lines to your profile.
        </p>
      )}
    </>
  )

  return (
    <>
      <section
        aria-labelledby="player-achievements"
        className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-2 max-lg:pr-9"
      >
        <h2
          id="player-achievements"
          className="flex items-center gap-2 font-semibold"
        >
          <Medal aria-hidden className="size-4" /> Achievements
        </h2>
        {isSelf && editing ? (
          <Suspense fallback={preview}>
            <ProfileEditor
              contextId={contextId}
              playerId={playerId}
              onDone={stopEditing}
              pending={preview}
            />
          </Suspense>
        ) : (
          preview
        )}
      </section>

      <Separator className="h-0.5!" />
    </>
  )
}

export default PlayerAchievements
