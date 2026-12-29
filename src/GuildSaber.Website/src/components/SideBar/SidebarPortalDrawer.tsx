import { useImperativeHandle, useRef, useState, type RefObject } from "react"
import type {
  CloseSidebarPortal,
  SidebarPortalMeta,
} from "@/components/SideBar/SidebarPortal"
import {
  Drawer,
  DrawerContent,
  DrawerTitle,
  DrawerTrigger,
} from "@/components/ui/drawer"

interface Props {
  meta: SidebarPortalMeta
  setContainer: (node: HTMLDivElement | null) => void
  closeRef: RefObject<CloseSidebarPortal | null>
}

const SidebarPortalDrawer = ({ meta, setContainer, closeRef }: Props) => {
  const [open, setOpen] = useState(false)

  const heading = useRef<HTMLHeadingElement>(null)
  const onCloseFocus = useRef<(() => void) | undefined>(undefined)

  useImperativeHandle(
    closeRef,
    () => (onClose) => {
      if (!open) {
        return false
      }

      onCloseFocus.current = onClose
      setOpen(false)

      return true
    },
    [open],
  )

  return (
    <Drawer open={open} onOpenChange={setOpen}>
      <DrawerTrigger asChild>
        <button
          type="button"
          aria-label={
            typeof meta.title === "string" ? `Open ${meta.title}` : "Open panel"
          }
          className="fixed top-1/2 right-0 z-40 flex min-h-16 min-w-11 -translate-y-1/2 items-center justify-center rounded-l-lg border border-r-0 bg-background/80 p-2 pr-3 shadow-lg focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring lg:hidden"
        >
          <meta.icon aria-hidden="true" className="size-5" />
        </button>
      </DrawerTrigger>

      <DrawerContent
        aria-describedby={undefined}
        className="h-[92dvh] outline-hidden"
        onOpenAutoFocus={(event) => {
          event.preventDefault()
          heading.current?.focus()
        }}
        onCloseAutoFocus={(event) => {
          const focus = onCloseFocus.current
          onCloseFocus.current = undefined

          if (focus) {
            event.preventDefault()
            focus()
          }
        }}
      >
        <DrawerTitle ref={heading} tabIndex={-1} className="sr-only">
          {meta.title ?? "Panel"}
        </DrawerTitle>

        <div
          ref={setContainer}
          // At the top, leave downward swipes to the drawer and upward swipes to native scrolling.
          onScroll={({ currentTarget }) => {
            currentTarget.toggleAttribute(
              "data-scrolled",
              currentTarget.scrollTop > 0,
            )
          }}
          className="min-h-0 flex-1 touch-pan-down overflow-y-auto overscroll-contain px-4 pt-4 pb-[calc(1rem+env(safe-area-inset-bottom))] data-scrolled:touch-auto"
        />
      </DrawerContent>
    </Drawer>
  )
}

export default SidebarPortalDrawer
