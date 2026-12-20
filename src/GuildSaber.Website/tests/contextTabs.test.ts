import assert from "node:assert/strict"
import { test } from "node:test"
import {
  splitContextTabs,
  visibleContextCount,
} from "../src/features/guilds/utils/contextTabs.ts"

const layout = {
  widths: [84, 110, 106, 140],
  gap: 4,
  menuWidth: 60,
  activeIndex: 0,
}

test("all context tabs can use the full width when the menu is unnecessary", () => {
  assert.equal(visibleContextCount({ ...layout, available: 452 }), 4)
  assert.equal(visibleContextCount({ ...layout, available: 451 }), 3)
  assert.equal(visibleContextCount({ ...layout, available: 372 }), 3)
  assert.equal(visibleContextCount({ ...layout, available: 371 }), 2)
})

test("the active context replaces the last visible tab and the others keep their order", () => {
  const contexts = ["Main", "Tech", "Speed", "Winter Cup"]
  const activeIndex = 3
  const count = visibleContextCount({ ...layout, activeIndex, available: 300 })

  assert.deepEqual(splitContextTabs(contexts, activeIndex, count), {
    visible: ["Main", "Winter Cup"],
    hidden: ["Tech", "Speed"],
  })
  assert.deepEqual(splitContextTabs(contexts, 1, count), {
    visible: ["Main", "Tech"],
    hidden: ["Speed", "Winter Cup"],
  })
  assert.deepEqual(splitContextTabs(contexts, activeIndex, 4), {
    visible: contexts,
    hidden: [],
  })
})

test("a long active label remains accessible even when it must be truncated", () => {
  const count = visibleContextCount({
    ...layout,
    activeIndex: 3,
    available: 180,
  })

  assert.equal(count, 1)
  assert.deepEqual(splitContextTabs([1, 2, 3, 4], 3, count), {
    visible: [4],
    hidden: [1, 2, 3],
  })
})
