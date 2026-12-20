import { useImperativeHandle, useRef, useState, type RefObject } from "react"
import type {
  CloseSidebarPortal,
  SidebarPortalMeta,
} from "@/components/SideBar/SidebarPortal"
import {
  Sheet,
  SheetContent,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet"

const preventAutoFocus = (event: Event) => event.preventDefault()

const bindSheetViewport = (sheet: HTMLDivElement | null) => {
  const viewport = window.visualViewport

  if (!sheet || !viewport) {
    return
  }

  // A mobile keyboard can resize or shift the visual viewport independently of dvh.
  const resize = () => {
    if (viewport.scale === 1) {
      sheet.style.height = `${viewport.height}px`
      sheet.style.top = `${viewport.offsetTop}px`
    }
  }

  resize()
  viewport.addEventListener("resize", resize)
  viewport.addEventListener("scroll", resize)

  return () => {
    viewport.removeEventListener("resize", resize)
    viewport.removeEventListener("scroll", resize)
  }
}

interface Props {
  meta: SidebarPortalMeta
  setContainer: (node: HTMLDivElement | null) => void
  closeRef: RefObject<CloseSidebarPortal | null>
}

const SidebarPortalSheet = ({ meta, setContainer, closeRef }: Props) => {
  const [open, setOpen] = useState(false)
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
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>
        <button
          type="button"
          aria-label={
            typeof meta.title === "string" ? `Open ${meta.title}` : "Open panel"
          }
          className="fixed top-1/2 right-0 z-40 flex min-h-16 min-w-11 -translate-y-1/2 items-center justify-center rounded-l-lg border border-r-0 bg-background/80 p-2 pr-3 shadow-lg focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring lg:hidden"
        >
          <meta.icon aria-hidden="true" className="size-5" />
        </button>
      </SheetTrigger>

      <SheetContent
        ref={bindSheetViewport}
        aria-describedby={undefined}
        className="inset-y-auto top-0 h-dvh w-full gap-0 outline-hidden sm:max-w-md [&>button:last-child]:top-1.5 [&>button:last-child]:right-2 [&>button:last-child]:grid [&>button:last-child]:size-11 [&>button:last-child]:place-items-center"
        onOpenAutoFocus={preventAutoFocus}
        onCloseAutoFocus={(event) => {
          const focus = onCloseFocus.current
          onCloseFocus.current = undefined

          if (focus) {
            event.preventDefault()
            focus()
          }
        }}
      >
        <SheetHeader>
          <SheetTitle>{meta.title ?? "Panel"}</SheetTitle>
        </SheetHeader>

        <div
          ref={setContainer}
          className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-4 pb-4"
        />
      </SheetContent>
    </Sheet>
  )
}

export default SidebarPortalSheet
