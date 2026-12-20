import tailwindcss from "@tailwindcss/vite"
import { tanstackRouter } from "@tanstack/router-plugin/vite"
import react from "@vitejs/plugin-react"
import { isIPv4 } from "node:net"
import path from "node:path"
import { defineConfig, loadEnv } from "vite"

// https://vite.dev/config/
export default defineConfig(({ command, mode }) => {
  const apiUrl = loadEnv(mode, process.cwd(), "VITE_").VITE_API_URL

  if (command === "build" && apiUrl) {
    const url = new URL(apiUrl, "https://guildsaber.com")
    const host = url.hostname.replace(/\.$/, "")

    if (
      url.protocol !== "https:" ||
      host === "localhost" ||
      host.endsWith(".localhost") ||
      host === "[::1]" ||
      (isIPv4(host) && host.startsWith("127."))
    ) {
      throw new Error(
        "VITE_API_URL must be a same-origin path or a non-loopback HTTPS URL for a build.",
      )
    }
  }

  const target =
    apiUrl && URL.canParse(apiUrl) ? apiUrl : "http://localhost:5042"

  return {
    plugins: [
      tanstackRouter({
        routesDirectory: "./src/pages",
        autoCodeSplitting: true,
        quoteStyle: "double",
      }),
      react(),
      tailwindcss(),
    ],
    build: {
      rolldownOptions: {
        output: {
          codeSplitting: {
            // Keep the shared React runtime cacheable across page updates.
            groups: [
              {
                name: "react",
                test: /node_modules[\\/](?:react|react-dom)[\\/]/,
              },
            ],
          },
        },
      },
    },
    resolve: {
      alias: {
        "@": path.resolve(import.meta.dirname, "./src"),
      },
    },
    server: {
      port: 5044,
      host: "0.0.0.0",
      proxy: {
        "^/api(?:/|$)": { target, rewrite: (url) => url.slice(4) },
        "^/(signin-beatleader|signin-discord|auth/callback)(?:[/?]|$)": {
          target,
        },
      },
    },
    preview: {
      host: "localhost",
      proxy: {},
    },
  }
})
