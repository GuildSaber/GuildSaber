import { createContext, useContext, type FC, type ReactNode } from "react"
import type { RankedMap } from "@/client"

const MapContext = createContext<RankedMap | undefined>(undefined)

interface MapContextProviderProps {
  map?: RankedMap
  children: ReactNode
}

export const MapContextProvider: FC<MapContextProviderProps> = ({
  map,
  children,
}) => <MapContext.Provider value={map}>{children}</MapContext.Provider>

export const useMapContext = (): RankedMap | undefined => useContext(MapContext)
