import assert from "node:assert/strict"
import { test } from "node:test"
import { pageAnchor } from "../src/hooks/pageAnchor.ts"

test("resizing from ten rows to eight and back keeps the original item on page three", () => {
  const original = pageAnchor(0, 3, 10)
  const compact = pageAnchor(original, 3, 8)
  const landscape = pageAnchor(compact, 2, 14)

  assert.equal(landscape, 20)
  assert.equal(Math.floor(landscape / 10) + 1, 3)
})

test("manual navigation anchors to the new page in either direction", () => {
  assert.equal(pageAnchor(20, 4, 8), 24)
  assert.equal(pageAnchor(20, 2, 8), 8)
  assert.equal(pageAnchor(20, 1, 8), 0)
})
