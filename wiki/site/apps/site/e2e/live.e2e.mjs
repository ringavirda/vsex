// A short read-only check of a running site, for the minutes after a ship:
// `E2E_BASE_URL=https://exwiki.felled-stars.org pnpm e2e:live`. One browser
// session for the interactive parts and plain GETs for the rest, at most
// MAX_REQUESTS requests to the site in all, nothing written. With no
// E2E_BASE_URL it serves E2E_DIST locally, which is how the check itself is tried.
import assert from "node:assert/strict";
import { after, before, describe, it } from "node:test";
import { chromium } from "playwright";
import { dist, startServer } from "./lib.mjs";

const MAX_REQUESTS = 40;
const USER_AGENT = "Mozilla/5.0 (compatible; site-smoke)";
const STATIC_ASSET = /\.(png|jpe?g|webp|svg|woff2?)(\?|$)/;

let local;
let base;
let browser;
let page;
const requests = [];
const problems = [];

before(async () => {
  base = (process.env["E2E_BASE_URL"] ?? "").replace(/\/+$/, "");
  if (base === "") {
    local = await startServer(dist);
    base = local.origin;
  }
  browser = await chromium.launch();
  const context = await browser.newContext({
    viewport: { width: 1440, height: 900 },
    userAgent: USER_AGENT
  });
  // Pictures and fonts are not what is being smoked, so they are not fetched.
  await context.route("**/*", (route) => {
    if (["image", "font"].includes(route.request().resourceType())) return route.abort();
    requests.push(route.request().url());
    return route.continue();
  });
  page = await context.newPage();
  page.setDefaultTimeout(15000);
  page.on("pageerror", (error) => problems.push(`page error: ${error.message}`));
  page.on("console", (message) => {
    if (message.type() === "error" && !STATIC_ASSET.test(message.location().url))
      problems.push(`console: ${message.text()}`);
  });
  await page.goto(base + "/current/iiex/", { waitUntil: "networkidle" });
});

after(async () => {
  await browser?.close();
  await local?.close();
});

async function get(path) {
  requests.push(base + path);
  return fetch(base + path, { headers: { "user-agent": USER_AGENT } });
}

const text = async (path) => {
  const response = await get(path);
  assert.equal(response.status, 200, `${path} answered ${response.status}`);
  return response.text();
};

describe(`the site at ${process.env["E2E_BASE_URL"] ?? "a local copy of the build"}`, () => {
  it("serves the landing page with its three sections", async () => {
    const html = await text("/");
    assert.match(html, /<h1[ >]/);
    for (const path of ["/modders/", "/current/", "/preview/"])
      assert.ok(html.includes(`href="${path}"`), `no link to ${path}`);
  });

  it("serves a part page with its picture", async () => {
    const html = await text("/current/iiex/parts/shaft/");
    assert.match(html, /<h1[ >]/);
    assert.ok(html.includes('class="block-render"'));
  });

  it("finds a page by search", async () => {
    const input = page.locator(".site-search input").first();
    await input.click();
    await input.pressSequentially("cast iron shaft");
    await page.locator(".search-title").first().waitFor();
  });

  it("moves between the mod's tabs", async () => {
    const tabs = page.locator(".key-tabs");
    for (const name of ["Parts", "Guide"]) {
      await tabs.getByRole("link", { name, exact: true }).click();
      await tabs.locator('[aria-current="page"]', { hasText: name }).waitFor();
    }
  });

  it("serves a Library book", async () => {
    assert.match(await text("/library/manufactureofiro00overrich/"), /<h1[ >]/);
  });

  it("sends an old furnace core URL to the page that replaced it", async () => {
    const stub = await text("/preview/iiex/blocks/furnace/blastcore/");
    const target = /<meta http-equiv="refresh" content="0; url=([^"]+)"/.exec(stub)?.[1];
    assert.equal(target, "/current/iiex/machines/coldblastfurnace/");
    assert.match(await text(target), /<h1[ >]/);
  });

  it("answers an unknown URL with 404", async () => {
    const response = await get("/no-such-page-smoke/");
    assert.equal(response.status, 404);
    await response.arrayBuffer();
  });

  it("stayed within its request budget and logged no errors", () => {
    console.log(`${requests.length} requests`);
    assert.ok(
      requests.length <= MAX_REQUESTS,
      `${requests.length} requests: ${requests.join(" ")}`
    );
    assert.deepEqual(problems, []);
  });
});
