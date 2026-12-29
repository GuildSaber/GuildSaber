import assert from "node:assert/strict"
import { test } from "node:test"
import type {
  CheckpointProgress,
  LineProgress,
  ProfileItemProgress,
} from "@/client"
import {
  equilibriumDots,
  skillEquilibrium,
} from "../src/features/players/utils/skillEquilibrium.ts"

const visible = (name: string, isEarned = true): CheckpointProgress => ({
  type: "Visible",
  achievement: { id: 1, info: { name, color: 0 } },
  isEarned,
  requirement: { type: "Milestone" },
  unsatisfiedPrerequisiteGroups: [],
})

const line = (id: number, name: string, current: string): LineProgress => ({
  id,
  name,
  current: visible(current),
  next: null,
})

const categories = (...names: string[]) =>
  names.map((name) => ({ contextId: 2, info: { name } }))

const items = (...lines: LineProgress[]): ProfileItemProgress[] =>
  lines.map((progress) => ({ type: "Line", progress }))

const tech = line(1, "Tech", "Lvl 1")
const speed = line(2, "Speed", "Lvl 1")
const pair = categories("Tech", "Speed")
const summary = (...lines: LineProgress[]) =>
  skillEquilibrium(pair, 2, { mainLine: null, profileItems: items(...lines) })

test("BSCC levels 1, 1, 2, 3 use the sample deviation for the selected context", () => {
  const result = skillEquilibrium(
    [
      ...pair,
      ...categories("Stamina", "Vibro"),
      { contextId: 1, info: { name: "Tech" } },
    ],
    2,
    {
      mainLine: null,
      profileItems: [
        ...items(
          speed,
          line(3, "Stamina", "Lvl 2"),
          tech,
          line(4, "Vibro", "Lvl 3"),
          line(5, "Other", "Lvl 9"),
        ),
        { type: "Achievement", checkpoint: visible("Lvl 9") },
      ],
    },
  )

  assert.ok(result)
  assert.equal(result.average, 1.75)
  assert.ok(Math.abs(result.equilibrium - 45.28987955678068) < 1e-10)
  assert.deepEqual(result.levels, [
    { name: "Tech", level: 1 },
    { name: "Speed", level: 1 },
    { name: "Stamina", level: 2 },
    { name: "Vibro", level: 3 },
  ])
})

test("each distinct category needs exactly one matching line outside the main line", () => {
  const profile = { mainLine: null, profileItems: items(tech, speed) }
  assert.equal(skillEquilibrium(categories("Tech"), 2, profile), undefined)
  assert.equal(
    skillEquilibrium(categories("Tech", "tech"), 2, profile),
    undefined,
  )
  assert.equal(
    skillEquilibrium(pair, 2, { ...profile, mainLine: tech }),
    undefined,
  )
  assert.equal(summary(tech), undefined)
  assert.equal(summary(tech, speed, line(3, "TECH", "Lvl 2")), undefined)
  assert.equal(summary(tech, line(2, "sPeEd", "LVL 01"))?.equilibrium, 100)
})

test("Skill Equilibrium reads the level before a category label", () => {
  const result = summary(
    line(1, "Tech", "Lvl 2 - Tech"),
    line(2, "Speed", "Lvl 12 - Speed"),
  )

  assert.deepEqual(result?.levels, [
    { name: "Tech", level: 2 },
    { name: "Speed", level: 12 },
  ])
  assert.equal(result?.average, 7)
})

test("only an unsigned 32-bit level with the exact Lvl prefix qualifies", () => {
  for (const name of [
    "Level 2",
    "Lvl +2",
    "Lvl -2",
    "Lvl 1.5",
    "Lvl 2x - Speed",
    "Lvl  2",
    "Lvl 2 ",
    "Lvl 4294967296",
    "Lvl 4294967296 - Speed",
  ]) {
    assert.equal(summary(tech, line(2, "Speed", name)), undefined, name)
  }
  assert.equal(
    summary(tech, line(2, "Speed", "Lvl 4294967295"))?.average,
    2147483648,
  )
})

test("unstarted lines count as zero only with a visible next level", () => {
  const first = { current: null, next: visible("Lvl 1", false) }
  const unstarted = { ...tech, ...first }
  const hidden = { type: "Hidden" } as const

  assert.equal(summary(unstarted, speed)?.equilibrium, 0)
  assert.equal(summary(unstarted, { ...speed, ...first })?.equilibrium, 100)
  assert.equal(summary({ ...unstarted, next: null }, speed), undefined)
  assert.equal(summary({ ...unstarted, next: hidden }, speed), undefined)
  assert.equal(summary({ ...unstarted, current: hidden }, speed), undefined)
})

test("the five dots clamp to range and round halfway values to even like the mod", () => {
  assert.deepEqual(
    [-20, 10, 11, 30, 50, 51, 70, 90, 91, 120].map(equilibriumDots),
    [0, 0, 1, 2, 2, 3, 4, 4, 5, 5],
  )
})
