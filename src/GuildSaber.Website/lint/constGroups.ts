import { defineRule, type ESTree } from "@oxlint/plugins"

function isComponentOrHook(node: ESTree.Node) {
  if (
    node.type !== "FunctionDeclaration" &&
    node.type !== "FunctionExpression" &&
    node.type !== "ArrowFunctionExpression"
  ) {
    return false
  }

  const binding =
    node.parent.type === "VariableDeclarator" ? node.parent.id : node.id

  return (
    binding?.type === "Identifier" && /^(?:[A-Z]|use[A-Z])/.test(binding.name)
  )
}

function groupOf({ id, init }: ESTree.VariableDeclarator) {
  if (init?.type === "CallExpression") {
    const { callee } = init
    const name =
      callee.type === "MemberExpression" && !callee.computed
        ? callee.property
        : callee

    if (name.type === "Identifier") {
      if (name.name === "useState" || name.name === "useReducer") {
        return "state"
      }

      if (/^use[A-Z]/.test(name.name)) {
        return "hook"
      }
    }
  }

  if (
    init?.type === "ArrowFunctionExpression" ||
    init?.type === "FunctionExpression"
  ) {
    return "handler"
  }

  if (
    id.type === "Identifier" &&
    /^(?:is|has|can|should|show|needs)[A-Z]/.test(id.name)
  ) {
    return "condition"
  }

  return "value"
}

export const constGroups = defineRule({
  meta: {
    type: "layout",
    fixable: "whitespace",
    messages: {
      separate:
        "Separate different groups of const declarations with a blank line.",
      compactState: "Keep consecutive state declarations together.",
      splitState:
        "Group state declarations together after checking their dependencies.",
    },
  },
  create({ sourceCode, report }) {
    return {
      BlockStatement({ parent, body }) {
        if (!isComponentOrHook(parent)) {
          return
        }

        let previous: ESTree.VariableDeclaration | undefined = undefined
        let previousGroup: ReturnType<typeof groupOf> | undefined = undefined
        let seenState = false

        for (const statement of body) {
          if (
            statement.type !== "VariableDeclaration" ||
            statement.kind !== "const" ||
            statement.declarations.length !== 1
          ) {
            previous = undefined
            previousGroup = undefined
            seenState = false

            continue
          }

          const group = groupOf(statement.declarations[0])

          if (group === "state" && seenState && previousGroup !== "state") {
            report({ node: statement, messageId: "splitState" })
          }

          if (previous) {
            const [, start] = previous.range
            const [end] = statement.range
            const gap = sourceCode.text.slice(start, end)
            const blank = /\n[ \t]*\r?\n/.test(gap)

            if (group !== previousGroup && !blank) {
              // Insert after the first line so trailing and leading comments stay with their declaration.
              const offset = start + gap.indexOf("\n") + 1
              report({
                node: statement,
                messageId: "separate",
                fix: (fixer) =>
                  fixer.insertTextBeforeRange(
                    [offset, offset],
                    offset === start ? "\n\n" : "\n",
                  ),
              })
            } else if (
              group === "state" &&
              previousGroup === "state" &&
              blank &&
              !gap.trim()
            ) {
              report({
                node: statement,
                messageId: "compactState",
                fix: (fixer) =>
                  fixer.replaceTextRange(
                    [start, end],
                    gap.slice(gap.lastIndexOf("\n")),
                  ),
              })
            }
          }

          seenState ||= group === "state"
          previous = statement
          previousGroup = group
        }
      },
    }
  },
})
