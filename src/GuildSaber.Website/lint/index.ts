import { definePlugin, defineRule } from "@oxlint/plugins"
import { constGroups } from "./constGroups.ts"

export const noJsxSpace = defineRule({
  meta: {
    type: "layout",
    messages: {
      jsxSpace:
        "Use inline text, a template literal or a layout gap instead of a standalone JSX space.",
    },
  },
  create({ report }) {
    return {
      JSXExpressionContainer({ parent, expression }) {
        if (
          parent.type !== "JSXAttribute" &&
          expression.type === "Literal" &&
          expression.value === " "
        ) {
          report({ node: expression, messageId: "jsxSpace" })
        }
      },
    }
  },
})

export const noMiddleDot = defineRule({
  meta: {
    type: "suggestion",
    messages: {
      middleDot:
        "Replace the middle dot with words, punctuation or layout spacing.",
    },
  },
  create({ sourceCode, report }) {
    return {
      Program() {
        const pattern = /\u00b7|\\u00b7|\\xb7|&(?:middot|#0*183|#x0*b7);/gi

        for (const match of sourceCode.text.matchAll(pattern)) {
          const start = sourceCode.getLocFromIndex(match.index)
          const end = sourceCode.getLocFromIndex(match.index + match[0].length)

          report({ loc: { start, end }, messageId: "middleDot" })
        }
      },
    }
  },
})

export default definePlugin({
  meta: { name: "guildsaber" },
  rules: {
    "const-groups": constGroups,
    "no-jsx-space": noJsxSpace,
    "no-middle-dot": noMiddleDot,
  },
})
