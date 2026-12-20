import { GripVertical, type LucideIcon } from "lucide-react"
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useRef,
  useState,
  type ReactNode,
  type RefObject,
} from "react"
import { createPortal } from "react-dom"

export interface SidebarPortalMeta {
  title?: ReactNode
  icon: LucideIcon
}

export type CloseSidebarPortal = (onClose?: () => void) => boolean

export const SidebarPortalContext = createContext<{
  container: HTMLDivElement | null
  setContainer: (node: HTMLDivElement | null) => void
  menuSlot: HTMLDivElement | null
  setMenuSlot: (node: HTMLDivElement | null) => void
  hasContent: boolean
  meta: SidebarPortalMeta | null
  registerContent: (meta: SidebarPortalMeta) => () => void
  closeRef: RefObject<CloseSidebarPortal | null>
} | null>(null)

export const SidebarPortalProvider = ({
  children,
}: {
  children: ReactNode
}) => {
  const [container, setContainer] = useState<HTMLDivElement | null>(null)
  const [menuSlot, setMenuSlot] = useState<HTMLDivElement | null>(null)
  const [contentCount, setContentCount] = useState(0)
  const [meta, setMeta] = useState<SidebarPortalMeta | null>(null)
  const closeRef = useRef<CloseSidebarPortal>(null)

  const registerContent = useCallback((newMeta: SidebarPortalMeta) => {
    setContentCount((count) => count + 1)
    setMeta(newMeta)

    return () => {
      setContentCount((count) => count - 1)
      setMeta(null)
    }
  }, [])

  return (
    <SidebarPortalContext.Provider
      value={{
        container,
        setContainer,
        menuSlot,
        setMenuSlot,
        hasContent: contentCount > 0,
        meta,
        registerContent,
        closeRef,
      }}
    >
      {children}
    </SidebarPortalContext.Provider>
  )
}

/** Place the existing guild menu inside a page’s mobile navigation bar. */
export function MobileMenuSlot() {
  const sidebar = useContext(SidebarPortalContext)

  return (
    <div
      ref={sidebar?.setMenuSlot}
      className="ml-auto size-11 shrink-0 lg:hidden"
    />
  )
}

/** Close the mobile drawer when open and optionally move focus after it dismisses. */
export const useCloseSidebarPortal = () => {
  const closeRef = useContext(SidebarPortalContext)?.closeRef

  return useCallback<CloseSidebarPortal>(
    (onClose) => closeRef?.current?.(onClose) ?? false,
    [closeRef],
  )
}

export const SidebarPortal = ({
  children,
  title,
  icon = GripVertical,
}: { children: ReactNode } & Partial<SidebarPortalMeta>) => {
  const ctx = useContext(SidebarPortalContext)
  const registerContent = ctx?.registerContent

  useEffect(
    () => registerContent?.({ title, icon }),
    [registerContent, title, icon],
  )

  if (!ctx?.container) {
    return null
  }

  return createPortal(children, ctx.container)
}
