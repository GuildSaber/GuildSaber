import assert from "node:assert/strict"
import { test } from "node:test"
import { formatTime } from "../src/utils/time.ts"

test("song durations round to whole seconds before crossing minute and hour boundaries", () => {
  assert.equal(formatTime(0), "0:00")
  assert.equal(formatTime(59.9), "1:00")
  assert.equal(formatTime(60), "1:00")
  assert.equal(formatTime(61.3), "1:01")
  assert.equal(formatTime(3599.9), "1:00:00")
  assert.equal(formatTime(3600), "1:00:00")
})

test("total pause durations preserve milliseconds without floating point artifacts", () => {
  assert.equal(formatTime(0, "milliseconds"), "0:00")
  assert.equal(formatTime(5, "milliseconds"), "0:05")
  assert.equal(formatTime(5.001, "milliseconds"), "0:05.001")
  assert.equal(formatTime(59.9999, "milliseconds"), "1:00")
  assert.equal(formatTime(61.3, "milliseconds"), "1:01.3")
  assert.equal(formatTime(3661.25, "milliseconds"), "1:01:01.25")
})

test("invalid durations are distinct from a zero duration", () => {
  assert.equal(formatTime(Number.NaN), "–")
  assert.equal(formatTime(Infinity), "–")
  assert.equal(formatTime(-1, "milliseconds"), "–")
})
