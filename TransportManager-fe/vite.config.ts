import basicSsl from "@vitejs/plugin-basic-ssl";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

export default defineConfig({
  plugins: [basicSsl(), react()],
  server: {
    https: {},
    port: 5173,
    proxy: {
      "/api": {
        target: "https://localhost:7155",
        changeOrigin: true,
        secure: false,
      },
    },
  },
  build: {
    outDir: "../TransportManager-be/TransportManager.Api/wwwroot",
    emptyOutDir: true,
  },
  test: {
    environment: "jsdom",
    setupFiles: "./src/test/setup.ts",
    css: true,
  },
});
