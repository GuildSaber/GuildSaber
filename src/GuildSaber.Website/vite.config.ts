import tailwindcss from "@tailwindcss/vite"
import { tanstackRouter } from "@tanstack/router-plugin/vite"
import react from "@vitejs/plugin-react"
import { isIPv4 } from "node:net"
import path from "node:path"
import { defineConfig, loadEnv } from "vite"
import { VitePWA as vitePwa } from "vite-plugin-pwa"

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
      vitePwa({
        manifest: {
          id: "/",
          name: "GuildSaber",
          short_name: "GuildSaber",
          description:
            "Explore Beat Saber guilds, ranked maps, scores and achievements.",
          start_url: "/",
          scope: "/",
          display: "standalone",
          theme_color: "#121315",
          background_color: "#121315",
          icons: [
            { src: "/icons/icon-192.png", sizes: "192x192", type: "image/png" },
            { src: "/icons/icon-512.png", sizes: "512x512", type: "image/png" },
            {
              src: "/icons/maskable-512.png",
              sizes: "512x512",
              type: "image/png",
              purpose: "maskable",
            },
          ],
        },
        includeAssets: [
          "gsLogo.svg",
          "icons/apple-touch-icon.png",
          "images/*.svg",
        ],
        workbox: {
          globPatterns: ["**/*.{html,js,css,woff2}"],
          navigateFallbackAllowlist: [
            /^\/(?:auth|privacy-policy)?\/?(?:\?|$)/,
            /^\/(?:players|maps|guilds)\/[^/?]+\/?(?:\?|$)/,
            /^\/guilds\/[^/?]+\/contexts\/[^/?]+\/achievement-graph\/?(?:\?|$)/,
          ],
        },
      }),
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
      },
    },
    preview: {
      host: "localhost",
      proxy: {},
    },
  }
})
