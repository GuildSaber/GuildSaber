// A resize can change the page number while keeping the same item on screen.
// Only anchor to the start of a page when navigation moves that item out of view.
export const pageAnchor = (index: number, page: number, pageSize: number) => {
  const size = Math.max(1, pageSize)
  const first = Math.max(0, page - 1) * size

  return index >= first && index < first + size ? index : first
}
