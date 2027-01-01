// What a public host owes its readers, checked against the build and the nginx
// config: held URLs still answer, nothing but hashed assets is cached for long,
// an unknown URL is a real 404, the search index is shipped, and the first load
// stays within its size budget. No page is visited except for the budget.
import assert from "node:assert/strict";
import { readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative } from "node:path";
import { after, before, describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import { gunzipSync, gzipSync } from "node:zlib";
import { chromium } from "playwright";
import { confPath, dist, parseConf, resolveRequest, startServer } from "./lib.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const conf = parseConf(readFileSync(confPath, "utf8"));

// Gzipped bytes of the scripts and stylesheets the first load fetches.
const BUDGET = {
  "/": { script: 290_600, stylesheet: 12_400 },
  "/current/iiex/parts/shaft/": { script: 277_000, stylesheet: 12_400 }
};

const MASCOT_BUDGET = 80_000;

const ONE_DAY = 86400;

function lines(file) {
  return readFileSync(join(here, file), "utf8")
    .split("\n")
    .map((line) => line.trim())
    .filter((line) => line !== "" && !line.startsWith("#"));
}

function* files(dir) {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) yield* files(path);
    else yield path;
  }
}

// Follows one redirect of the conf.
function html(url) {
  let answer = resolveRequest(dist, url, conf);
  const { location } = answer.headers;
  if (location !== undefined) answer = resolveRequest(dist, location, conf);
  return { status: answer.status, text: readFileSync(answer.file, "utf8") };
}

const REFRESH = /<meta http-equiv="refresh" content="0; url=([^"]+)"/;

function isPage(text) {
  return /<h1[ >]/.test(text) && !/<title>Not found/.test(text);
}

// What a reader holding `url` ends on: the page itself, or the page its
// moved-stub sends to, with its anchor. Null when that is not a real page or the page lacks the anchor.
function landing(url) {
  const first = html(url);
  if (first.status !== 200) return null;
  const refresh = REFRESH.exec(first.text);
  if (refresh === null) return isPage(first.text) ? url : null;
  const [path, anchor] = refresh[1].split("#");
  const second = html(path);
  const anchored = anchor === undefined || second.text.includes(` id="${decodeURIComponent(anchor)}"`);
  return second.status === 200 && !REFRESH.test(second.text) && isPage(second.text) && anchored
    ? refresh[1]
    : null;
}

describe("public URLs", () => {
  const held = lines("live-urls.txt");
  const allowed = new Map(
    lines("live-urls.allowed.txt").map((line) => {
      const [url, ...reason] = line.split(/\s+/);
      return [url, reason.join(" ")];
    })
  );

  it("lists the live site's pages", () => {
    assert.ok(held.length > 100, `live-urls.txt holds ${held.length} URLs`);
    assert.ok(held.every((url) => url.startsWith("/") && url.endsWith("/")));
  });

  it("gives every allow-listed URL a reason", () => {
    for (const [url, reason] of allowed) assert.ok(reason.length > 10, `${url} has no reason`);
  });

  it("answers every URL on the list with its page or a redirect to one", () => {
    const gone = held.filter((url) => !allowed.has(url) && landing(url) === null);
    assert.deepEqual(gone, []);
  });
});

describe("the host", () => {
  let server;
  before(async () => {
    server = await startServer(dist);
  });
  after(async () => {
    await server.close();
  });

  const get = (path) => fetch(server.origin + path);

  it("sends an old modder page to the same page of the current version", async () => {
    for (const [from, to] of [
      ["/modders/0.8/", "/modders/0.9/"],
      ["/modders/0.8", "/modders/0.9"],
      ["/modders/0.8/Block-Networks/", "/modders/0.9/Block-Networks/"]
    ]) {
      const response = await fetch(server.origin + from, { redirect: "manual" });
      assert.equal(response.status, 301, from);
      assert.equal(response.headers.get("location"), to);
      assert.equal((await get(to)).status, 200, to);
    }
    assert.equal((await get("/modders/0.7/")).status, 200);
  });

  // Fails with the server ignoring the `try_files` fallback of /preview/iiex/.
  it("sends any other old iiex address to the roadmap", async () => {
    const response = await fetch(server.origin + "/preview/iiex/x/", { redirect: "manual" });
    assert.equal(response.status, 301);
    assert.equal(response.headers.get("location"), "/current/iiex/Roadmap/");
    assert.equal((await get("/current/iiex/Roadmap/")).status, 200);
  });

  it("answers an old iiex address with a refresh to the page that took it over", async () => {
    const response = await fetch(server.origin + "/preview/iiex/blocks/casting/sandbed/", {
      redirect: "manual"
    });
    assert.equal(response.status, 200);
    assert.equal(REFRESH.exec(await response.text())?.[1], "/current/iiex/stations/sandbed/");
  });

  it("caches for long only the content-hashed assets", () => {
    const long = (headers) => {
      const value = headers["cache-control"] ?? "";
      const age = Number(/max-age=(\d+)/.exec(value)?.[1] ?? 0);
      return /immutable/.test(value) || age > ONE_DAY;
    };
    const unhashed = [];
    const wrong = [];
    for (const file of files(dist)) {
      const url = "/" + relative(dist, file);
      const { headers } = resolveRequest(dist, url, conf);
      if (url.startsWith("/assets/")) {
        if (!/-[A-Za-z0-9_-]{8}\.[a-z0-9]+$/.test(url)) unhashed.push(url);
        if (!long(headers)) wrong.push(`${url} is not cached long`);
      } else if (long(headers)) {
        wrong.push(`${url} is cached long`);
      }
    }
    assert.deepEqual(unhashed, []);
    assert.deepEqual(wrong, []);
  });

  it("has every HTML page revalidate on load", () => {
    const pages = [...files(dist)]
      .filter((file) => file.endsWith(".html"))
      .map((file) => "/" + relative(dist, file));
    assert.ok(pages.length > 100);
    for (const url of pages) {
      const value = resolveRequest(dist, url, conf).headers["cache-control"];
      assert.equal(value, "no-cache", `${url} carries Cache-Control: ${value}`);
    }
  });

  it("loads the app from hashed assets only", () => {
    const text = html("/").text;
    const refs = [...text.matchAll(/(?:src|href)="(\/assets\/[^"]+)"/g)].map((m) => m[1]);
    assert.ok(refs.some((ref) => ref.endsWith(".js")) && refs.some((ref) => ref.endsWith(".css")));
    for (const ref of refs) {
      assert.ok(/-[A-Za-z0-9_-]{8}\.[a-z0-9]+$/.test(ref), `${ref} is not hashed`);
      assert.equal(resolveRequest(dist, ref, conf).status, 200);
    }
  });

  for (const path of [
    "/no-such-page/",
    "/current/iiex/no-such-page/",
    "/current/iiex/parts/nope",
    "/assets/gone.js"
  ]) {
    it(`answers ${path} with a 404 and the 404 page`, async () => {
      const response = await get(path);
      assert.equal(response.status, 404);
      assert.match(response.headers.get("content-type") ?? "", /^text\/html/);
      assert.match(await response.text(), /<title>Not found/);
    });
  }

  it("answers a page with 200 and its own document", async () => {
    const response = await get("/current/iiex/");
    assert.equal(response.status, 200);
    assert.doesNotMatch(await response.text(), /<title>Not found/);
  });

  it("ships the search index", async () => {
    const entry = JSON.parse(readFileSync(join(dist, "pagefind", "pagefind-entry.json"), "utf8"));
    const lang = entry.languages.en;
    assert.ok(lang.page_count > 100, `the index covers ${lang.page_count} pages`);
    for (const name of [
      "pagefind.js",
      "pagefind-worker.js",
      "pagefind-entry.json",
      `pagefind.${lang.hash}.pf_meta`,
      `wasm.${lang.wasm}.pagefind`
    ]) {
      const response = await get(`/pagefind/${name}`);
      assert.equal(response.status, 200, `/pagefind/${name}`);
      await response.arrayBuffer();
    }
    assert.ok(readdirSync(join(dist, "pagefind", "index")).length > 0);
    assert.ok(readdirSync(join(dist, "pagefind", "fragment")).length > 0);
  });

  it("ships none of pagefind's own interface", () => {
    const unused = readdirSync(join(dist, "pagefind")).filter((name) => /-(ui|highlight)\.(js|css)$/.test(name));
    assert.deepEqual(unused, []);
  });

  it("indexes every article once", () => {
    const dir = join(dist, "pagefind", "fragment");
    const seen = new Map();
    const twice = [];
    for (const name of readdirSync(dir)) {
      const data = gunzipSync(readFileSync(join(dir, name))).toString("utf8");
      const { url, content } = JSON.parse(data.slice(data.indexOf("{")));
      if (seen.has(content)) twice.push(`${url} repeats ${seen.get(content)}`);
      else seen.set(content, url);
    }
    assert.ok(seen.size > 100, `the index holds ${seen.size} articles`);
    assert.deepEqual(twice, []);
  });
});

describe("the first load", () => {
  let server;
  let browser;
  before(async () => {
    server = await startServer(dist);
    browser = await chromium.launch();
  });
  after(async () => {
    await browser?.close();
    await server.close();
  });

  for (const [path, limit] of Object.entries(BUDGET)) {
    it(`of ${path} stays within its script and stylesheet budget`, async () => {
      const page = await (await browser.newContext()).newPage();
      const sizes = { script: 0, stylesheet: 0 };
      const pending = [];
      page.on("response", (response) => {
        const type = response.request().resourceType();
        if (type in sizes)
          pending.push(response.body().then((body) => (sizes[type] += gzipSync(body).length)));
      });
      await page.goto(server.origin + path, { waitUntil: "networkidle" });
      await Promise.all(pending);
      await page.context().close();
      for (const type of Object.keys(sizes)) {
        assert.ok(
          sizes[type] <= limit[type],
          `${type} is ${sizes[type]} B gzipped, over the ${limit[type]} B budget`
        );
      }
    });
  }

  it("loads the front page's mascot within its image budget", async () => {
    const page = await (await browser.newContext()).newPage();
    let bytes = 0;
    const pending = [];
    page.on("response", (response) => {
      if (response.url().endsWith("/brand/mascot.webp"))
        pending.push(response.body().then((body) => (bytes += body.length)));
    });
    await page.goto(server.origin + "/", { waitUntil: "networkidle" });
    await Promise.all(pending);
    await page.context().close();
    assert.ok(bytes > 0, "the front page did not load the mascot");
    assert.ok(bytes <= MASCOT_BUDGET, `the mascot is ${bytes} B, over the ${MASCOT_BUDGET} B budget`);
  });
});
