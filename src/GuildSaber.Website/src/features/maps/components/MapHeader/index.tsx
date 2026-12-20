import HeaderBackdrop from "@/components/HeaderBackdrop"
import Image from "@/components/Image"
import { MapHeaderActions } from "@/features/maps/components/MapHeader/MapHeaderActions"
import { MapHeaderInfo } from "@/features/maps/components/MapHeader/MapHeaderInfo"
import { MapHeaderRequirements } from "@/features/maps/components/MapHeader/MapHeaderRequirements"
import { MapHeaderSkeleton } from "@/features/maps/components/MapHeader/MapHeaderSkeleton"
import { MapStats } from "@/features/maps/components/MapHeader/MapHeaderStats"
import { useMapContext } from "@/features/maps/contexts/mapContext"
import { getMapCover } from "@/features/maps/utils/beatsaver"
import { formatTime } from "@/utils/time"

const MapHeader = () => {
  const map = useMapContext()

  if (!map) {
    return <MapHeaderSkeleton />
  }

  const version = map.versions.at(0)

  if (!version) {
    return (
      <div className="flex flex-col gap-3">
        <h1 className="font-bold">Map #{map.id}</h1>
        <p className="text-sm text-muted-foreground">
          Map version unavailable.
        </p>
        <MapHeaderRequirements map={map} />
      </div>
    )
  }

  const { song, difficulty: diffKey } = version
  const cover = getMapCover(song.hash)
  const stats = {
    bpm: song.stats.bpm,
    njs: diffKey.stats.njs,
    nps: diffKey.stats.notesPerSecond,
    duration: formatTime(Number(song.stats.durationSec)),
  }

  return (
    <div className="isolate flex flex-col gap-4">
      <HeaderBackdrop src={cover} className="h-80 mask-b-from-0% xs:h-64" />

      <div className="flex flex-col items-center gap-4 xs:flex-row xs:gap-6">
        <div className="shrink-0">
          <Image
            src={cover}
            className="size-28 rounded-lg xs:size-36 md:size-44"
          />
        </div>

        <div className="flex flex-1 flex-col items-center gap-1 xs:items-start">
          <MapHeaderInfo map={map} />
          <MapStats stats={stats} className="mt-1 hidden xs:flex" />
          <MapHeaderActions map={map} className="mt-1 hidden xs:flex" />
        </div>
      </div>

      <MapStats stats={stats} className="justify-center xs:hidden" />
      <MapHeaderActions map={map} className="w-full *:flex-1 xs:hidden" />
      <MapHeaderRequirements map={map} />
    </div>
  )
}

export default MapHeader
