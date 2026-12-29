import { parseAsInteger, useQueryState } from "nuqs"
import { useEffect, useState } from "react"
import { useWindowSize } from "usehooks-ts"
import { pageAnchor } from "@/utils/pageAnchor"

interface RowSizeByDensity {
  normal: number
  compact: number
}

interface UseResponsivePageSizeOptions {
  page: number
  setPage: (page: number) => void
  isCompact: boolean
  columns: number
  rowHeight?: RowSizeByDensity
  minRows?: RowSizeByDensity
  reservedHeight?: number
  maxPageSize?: number
}

const DEFAULT_ROW_HEIGHT: RowSizeByDensity = { normal: 90, compact: 128 }
const DEFAULT_MIN_ROWS: RowSizeByDensity = { normal: 2, compact: 1 }
const DEFAULT_RESERVED_HEIGHT = 400
const DEFAULT_MAX_PAGE_SIZE = 100

export const useResponsivePageSize = ({
  page: currentPage,
  setPage,
  isCompact,
  columns,
  rowHeight = DEFAULT_ROW_HEIGHT,
  minRows = DEFAULT_MIN_ROWS,
  reservedHeight = DEFAULT_RESERVED_HEIGHT,
  maxPageSize = DEFAULT_MAX_PAGE_SIZE,
}: UseResponsivePageSizeOptions) => {
  const { height } = useWindowSize({ debounceDelay: 200 })
  const [urlPageSize, setUrlPageSize] = useQueryState(
    "pageSize",
    parseAsInteger,
  )

  const estimatedRowHeight = isCompact ? rowHeight.compact : rowHeight.normal
  const estimatedMinRows = isCompact ? minRows.compact : minRows.normal
  const availableHeight = Math.max(0, height - reservedHeight)

  const rowCount = Math.ceil(availableHeight / estimatedRowHeight)

  const pageSize = Math.min(
    maxPageSize,
    Math.max(estimatedMinRows, rowCount) * columns,
  )

  const [anchor, setAnchor] = useState(0)

  const index = pageAnchor(anchor, currentPage, urlPageSize ?? pageSize)

  if (anchor !== index) {
    setAnchor(index)
  }

  const page = Math.floor(index / pageSize) + 1

  useEffect(() => {
    if (urlPageSize === pageSize && currentPage === page) {
      return
    }

    void setUrlPageSize(pageSize, { history: "replace" })

    if (currentPage !== page) {
      setPage(page)
    }
  }, [urlPageSize, pageSize, page, currentPage, setPage, setUrlPageSize])

  return { page, pageSize }
}
