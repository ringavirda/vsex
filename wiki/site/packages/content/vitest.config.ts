import { defineConfig } from "vitest/config";

export default defineConfig({
  // A setup hook that builds many sites takes over 10 s on a loaded machine.
  test: { setupFiles: ["./test/isolateRenderCache.ts"], hookTimeout: 60_000 }
});
