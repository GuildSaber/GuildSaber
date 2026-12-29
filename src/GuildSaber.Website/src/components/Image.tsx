import { useCallback, useState, type ComponentProps } from "react"
import { cn } from "@/lib/utils"

interface Props extends ComponentProps<"img"> {
  banner?: boolean
}

const Image = ({ src, banner, className, onLoad, ...props }: Props) => {
  const fallback = (() => {
    if (banner) {
      return "/images/fallback-banner.svg"
    }

    return "/images/fallback.svg"
  })()

  const [erroredSrc, setErroredSrc] = useState<typeof src>()
  const [loadedSrc, setLoadedSrc] = useState<typeof src>()

  const imgSrc = !src || src === erroredSrc ? fallback : src

  const isLoaded = imgSrc === loadedSrc

  // A cached cover can already be ready before the browser dispatches load.
  const checkCachedImage = useCallback(
    (image: HTMLImageElement | null) => {
      if (image?.complete && image.naturalWidth > 0) {
        setLoadedSrc(imgSrc)
      }
    },
    [imgSrc],
  )

  const handleError = () => setErroredSrc(src)

  const handleLoad: ComponentProps<"img">["onLoad"] = (e) => {
    setLoadedSrc(imgSrc)
    onLoad?.(e)
  }

  return (
    <div className="grid">
      <div
        aria-hidden
        className={cn(
          "pointer-events-none col-start-1 row-start-1 bg-input transition-opacity duration-100",
          isLoaded ? "opacity-0" : "animate-pulse opacity-100",
          className,
        )}
      />
      <img
        ref={checkCachedImage}
        data-slot="image"
        src={imgSrc}
        onError={handleError}
        onLoad={handleLoad}
        className={cn(
          "col-start-1 row-start-1 transition-opacity duration-100",
          isLoaded ? "opacity-100" : "opacity-0",
          className,
        )}
        {...props}
      />
    </div>
  )
}

export default Image
