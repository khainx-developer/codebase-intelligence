import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

// The API listens on 5088. The browser calls /api/..., and the proxy strips the
// prefix so /api/workspaces reaches http://localhost:5088/workspaces.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      "/api": {
        target: "http://localhost:5088",
        changeOrigin: true,
        rewrite: (path) => path.replace(/^\/api/, ""),
      },
    },
  },
  test: {
    // The default worker pool fails to load vitest on this Windows setup ("failed to find the current suite").
    // vmForks runs the same node-environment tests without that failure.
    pool: "vmForks",
  },
});
