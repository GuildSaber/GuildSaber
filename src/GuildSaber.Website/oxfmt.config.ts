import { defineConfig } from "oxfmt"

export default defineConfig({
  ignorePatterns: [
    "pnpm-lock.yaml",
    "openapi/GuildSaber.Api.json",
    "src/routeTree.gen.ts",
  ],
  printWidth: 80,
  tabWidth: 2,
  insertFinalNewline: true,
  semi: false,
  sortPackageJson: false,
  sortTailwindcss: {
    stylesheet: "src/index.css",
    functions: ["clsx", "twMerge", "cn", "cva"],
  },
  sortImports: {
    newlinesBetween: false,
    internalPattern: ["@/"],
    groups: [
      "type-import",
      ["value-builtin", "value-external"],
      "type-internal",
      "value-internal",
      ["type-parent", "type-sibling", "type-index"],
      ["value-parent", "value-sibling", "value-index"],
      "unknown",
    ],
  },
})
