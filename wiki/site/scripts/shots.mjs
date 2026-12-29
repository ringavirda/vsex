// Screenshots the built site at both widths the design spec cares about.
// Run after `pnpm dist`: serves apps/site/dist through `vite preview` and
// writes one PNG per route and width under .shots/ (gitignored), plus each
// page's title, the first 200 characters of its body text and any console
// error, to stdout. The routes are the list below, not the live site's own.
import { spawn } from "node:child_process";
import { mkdir } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "playwright";

const here = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(here, "..");
const siteDir = path.join(repoRoot, "apps", "site");
const shotsDir = path.join(repoRoot, ".shots");

const PORT = 4174;
const ORIGIN = `http://127.0.0.1:${PORT}`;

const ROUTES = [
  ["landing", "/"],
  ["modders", "/modders/"],
  ["modders-0-9", "/modders/0.9/"],
  ["getting-started", "/modders/0.9/Getting-Started/"],
  ["first-machine", "/modders/0.9/First-Machine/"],
  ["current", "/current/"],
  ["current-smex", "/current/smex/"],
  ["current-smex-structure", "/current/smex/structures/door/"],
  ["current-ppex-getting-started", "/current/ppex/Getting-started/"],
  ["preview", "/preview/"],
  ["preview-iiex", "/preview/iiex/"],
  ["preview-iiex-roadmap", "/preview/iiex/Roadmap/"],
  // The prerendered file directly: `vite preview` has no SPA fallback for an
  // arbitrary unmatched path the way the production nginx config does.
  ["not-found", "/404.html"]
];

const WIDTHS = [
  [1280, "desktop"],
  [400, "phone"]
];

async function waitForServer() {
  for (let attempt = 0; attempt < 50; attempt++) {
    try {
      if ((await fetch(ORIGIN)).ok) return;
    } catch {
      // Not listening yet.
    }
    await new Promise((resolve) => setTimeout(resolve, 200));
  }
  throw new Error(`shots: ${ORIGIN} never answered`);
}

async function stopServer(server) {
  server.kill();
  await new Promise((resolve) => server.once("exit", resolve));
}

async function run() {
  await mkdir(shotsDir, { recursive: true });

  const server = spawn(
    "pnpm",
    ["exec", "vite", "preview", "--port", String(PORT), "--strictPort", "--host", "127.0.0.1"],
    { cwd: siteDir, stdio: "inherit" }
  );

  try {
    await waitForServer();

    const browser = await chromium.launch();
    try {
      for (const [width, tag] of WIDTHS) {
        const page = await browser.newPage({ viewport: { width, height: 900 } });
        const errors = [];
        page.on("console", (msg) => {
          if (msg.type() === "error") errors.push(msg.text());
        });

        for (const [name, route] of ROUTES) {
          errors.length = 0;
          await page.goto(`${ORIGIN}${route}`, { waitUntil: "networkidle" });
          await page.screenshot({ path: path.join(shotsDir, `${name}-${tag}.png`), fullPage: true });
          const title = await page.title();
          const text = (await page.textContent("body")) ?? "";
          console.log(`${name} (${tag})`, title, "|", text.replace(/\s+/g, " ").trim().slice(0, 200));
          for (const error of errors) console.log(`  console error: ${error}`);
        }

        await page.close();
      }
    } finally {
      await browser.close();
    }
  } finally {
    await stopServer(server);
  }
}

await run();
