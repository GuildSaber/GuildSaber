import assert from "node:assert/strict"
import { test, type TestContext } from "node:test"
import { createReplayPress } from "../src/features/maps/utils/replayPress.ts"

const touch = {
  pointerType: "touch",
  isPrimary: true,
  clientX: 10,
  clientY: 20,
}

const setup = (t: TestContext) => {
  t.mock.timers.enable({ apis: ["setTimeout"] })
  const open = t.mock.fn()
  const press = createReplayPress(open)

  const click = (detail = 1) => {
    const event = {
      detail,
      preventDefault: t.mock.fn(),
      stopPropagation: t.mock.fn(),
    }
    press.onClickCapture(event)

    return event.stopPropagation.mock.callCount() === 0
  }

  return { press, open, click }
}

test("a short tap or a mouse hold plays the replay without opening the link picker", (t) => {
  const { press, open, click } = setup(t)
  press.onPointerDown(touch)
  t.mock.timers.tick(200)
  press.onPointerUp()
  assert.ok(click())
  t.mock.timers.tick(600)
  assert.equal(open.mock.callCount(), 0)

  press.onPointerDown({ ...touch, pointerType: "mouse" })
  t.mock.timers.tick(1000)
  press.onPointerUp()
  assert.ok(click())
  assert.equal(open.mock.callCount(), 0)
})

test("a steady hold opens the link picker once and suppresses only its release click", (t) => {
  const { press, open, click } = setup(t)
  press.onPointerDown(touch)
  press.onPointerMove({ clientX: 12, clientY: 22 })
  t.mock.timers.tick(499)
  assert.equal(open.mock.callCount(), 0)
  t.mock.timers.tick(1)
  assert.equal(open.mock.callCount(), 1)
  press.onPointerUp()
  assert.equal(click(), false)
  assert.ok(click(0))
  press.onPointerDown(touch)
  press.onPointerUp()
  assert.ok(click())
})

test("scrolling or cancelling the touch prevents both replay actions", (t) => {
  const { press, open, click } = setup(t)
  press.onPointerDown(touch)
  press.onPointerMove({ clientX: 10, clientY: 42 })
  t.mock.timers.tick(600)
  press.onPointerUp()
  assert.equal(click(), false)
  press.onPointerDown(touch)
  press.onPointerCancel()
  t.mock.timers.tick(600)
  assert.equal(click(), false)
  assert.equal(open.mock.callCount(), 0)
})
