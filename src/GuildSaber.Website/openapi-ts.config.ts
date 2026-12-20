import "dotenv/config"
import { defineConfig } from "@hey-api/openapi-ts"
import path from "node:path"

export default defineConfig({
  input: path.join(import.meta.dirname, "openapi/GuildSaber.Api.json"),
  output: {
    path: "src/client",
    // The generated client is gitignored, so only format it during generation.
    postProcess: [{ command: "oxfmt", args: ["--no-ignore=vcs", "{{path}}"] }],
  },
  plugins: [
    "@hey-api/client-ky",
    {
      name: "@tanstack/react-query",
      queryKeys: {
        tags: true,
      },
    },
  ],
})
