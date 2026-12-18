import { fileURLToPath, URL } from "node:url";
import { defineConfig, loadEnv } from "vite";
import vue from "@vitejs/plugin-vue";
import tailwindcss from "@tailwindcss/vite";

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), "");
  const port = Number(env.VITE_PORT || 9949);
  const apiBase = env.VITE_API_BASE_URL || "http://localhost:44369";

  return {
    base: env.VITE_PUBLIC_PATH || "/",
    plugins: [vue(), tailwindcss()],
    resolve: {
      alias: {
        "@": fileURLToPath(new URL("./src", import.meta.url))
      }
    },
    server: {
      port,
      host: "0.0.0.0",
      proxy: {
        "/api": {
          target: apiBase,
          changeOrigin: true,
          secure: false
        },
        "/hubs": {
          target: apiBase,
          changeOrigin: true,
          secure: false,
          ws: true
        }
      }
    },
    build: {
      target: "es2020",
      sourcemap: false
    }
  };
});
