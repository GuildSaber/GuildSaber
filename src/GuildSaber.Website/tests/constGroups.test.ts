import { describe, it } from "node:test"
import { RuleTester } from "oxlint/plugins-dev"
import { constGroups } from "../lint/constGroups.ts"
import { noJsxSpace, noMiddleDot } from "../lint/index.ts"

RuleTester.describe = describe
RuleTester.it = it

const jsx = new RuleTester({
  languageOptions: { parserOptions: { lang: "tsx" } },
})

jsx.run("no-jsx-space", noJsxSpace, {
  valid: [
    "const label = <p>Rank {rank}</p>",
    "const label = <p title={' '}>Rank</p>",
    'const label = <p>{"Rank "}{rank}</p>',
  ],
  invalid: [
    {
      code: "const label = <p>Rank{' '}{rank}</p>",
      errors: [{ messageId: "jsxSpace" }],
    },
  ],
})

jsx.run("no-middle-dot", noMiddleDot, {
  valid: ["const label = <p>Rank, points</p>"],
  invalid: [
    {
      code: `const label = <p>Rank ${String.fromCodePoint(183)} points</p>`,
      errors: [{ messageId: "middleDot", line: 1, column: 22 }],
    },
    {
      code: "const label = <p>Rank &middot; points &#183; passes</p>",
      errors: [{ messageId: "middleDot" }, { messageId: "middleDot" }],
    },
  ],
})

const grouped = `const Player = () => {
  const [page, setPage] = useState(1)
  const [filters, dispatch] = useReducer(reducer, {})

  const scores = useScores(filters)

  const count = scores.length

  const isFirstPage = page === 1
  const hasScores = count > 0
  const canReset = !isFirstPage

  const handleReset = () => setPage(1)
}`

new RuleTester().run("const-groups", constGroups, {
  valid: [
    grouped,
    "const count = 3\nconst hasScores = count > 0",
    `function formatScore(score) {
  const points = score.points
  const isValid = points > 0

  return isValid ? points : 0
}`,
  ],
  invalid: [
    {
      name: "separates state, hooks, values, conditions and handlers",
      code: grouped.replaceAll("\n\n", "\n"),
      output: grouped,
      errors: [
        { messageId: "separate", line: 4 },
        { messageId: "separate", line: 5 },
        { messageId: "separate", line: 6 },
        { messageId: "separate", line: 9 },
      ],
    },
    {
      name: "keeps adjacent state declarations together in custom hooks",
      code: `function useFilters() {
  const [page, setPage] = useState(1)

  const [sort, setSort] = React.useState("Points")
}`,
      output: `function useFilters() {
  const [page, setPage] = useState(1)
  const [sort, setSort] = React.useState("Points")
}`,
      errors: [{ messageId: "compactState" }],
    },
    {
      name: "reports split state without reordering declarations",
      code: `function Player() {
  const [page, setPage] = useState(1)

  const offset = page * 10

  const [limit, setLimit] = useState(offset)
}`,
      output: null,
      errors: [{ messageId: "splitState" }],
    },
  ],
})
