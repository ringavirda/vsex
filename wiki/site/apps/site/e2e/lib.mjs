// What the e2e files share: a static server that answers the way
// infra/nginx/exwiki.conf does, and the browsers installed here.
import { existsSync, readFileSync, statSync } from "node:fs";
import { readFile } from "node:fs/promises";
import { createServer } from "node:http";
import { dirname, extname, join, normalize, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium, firefox, webkit } from "playwright";

const here = dirname(fileURLToPath(import.meta.url));
export const dist = resolve(process.env["E2E_DIST"] ?? join(here, "..", "dist"));
export const confPath = resolve(
  process.env["E2E_NGINX_CONF"] ?? join(here, "..", "..", "..", "infra", "nginx", "exwiki.conf")
);

export const TYPES = {
  ".html": "text/html",
  ".js": "application/javascript",
  ".mjs": "application/javascript",
  ".css": "text/css",
  ".json": "application/json",
  ".svg": "image/svg+xml",
  ".png": "image/png",
  ".jpg": "image/jpeg",
  ".webp": "image/webp",
  ".woff": "font/woff",
  ".woff2": "font/woff2",
  ".wasm": "application/wasm",
  ".pdf": "application/pdf"
};

/**
 * The parts of an nginx server block the site depends on.
 *
 * @param text Contents of the conf file.
 * @returns `headers`: each `location /prefix/` block's `add_header` pairs, keyed by prefix;
 *   `errorPage`: the `error_page 404` target; `redirects`: each `location ~ regex` block that only
 *   returns a redirect, in file order; `fallbacks`: for each `location /prefix/` whose `try_files`
 *   ends in a named location that only returns a redirect, that prefix, status and target.
 */
export function parseConf(text) {
  const headers = {};
  for (const block of text.matchAll(/location\s+(\/\S*)\s*\{([^}]*)\}/g)) {
    const pairs = [...block[2].matchAll(/add_header\s+(\S+)\s+"([^"]*)"/g)].map((m) => [
      m[1],
      m[2]
    ]);
    if (pairs.length > 0) headers[block[1]] = pairs;
  }
  const errorPage = /error_page\s+404\s+(\S+);/.exec(text)?.[1] ?? "/404.html";
  const redirects = [
    ...text.matchAll(/location\s+~\s+(\S+)\s*\{\s*return\s+(30\d)\s+(\S+);\s*\}/g)
  ].map((m) => ({ pattern: new RegExp(m[1]), status: Number(m[2]), target: m[3] }));
  const named = new Map(
    [...text.matchAll(/location\s+(@\w+)\s*\{\s*return\s+(30\d)\s+(\S+);\s*\}/g)].map((m) => [
      m[1],
      { status: Number(m[2]), target: m[3] }
    ])
  );
  const fallbacks = [];
  for (const block of text.matchAll(/location\s+(\/\S*)\s*\{([^}]*)\}/g)) {
    const name = /try_files\s[^;]*\s(@\w+);/.exec(block[2])?.[1];
    const redirect = named.get(name);
    if (redirect !== undefined) fallbacks.push({ prefix: block[1], ...redirect });
  }
  return { headers, errorPage, redirects, fallbacks };
}

/**
 * What the production server answers for `url`: a redirect of the conf, else the file, else the directory's
 * index.html, else the 404 page with status 404 (`try_files $uri $uri/index.html =404`
 * and `error_page 404`; a directory with no index.html is a 403). Under the prefix of a fallback,
 * a path with neither file nor index.html is its redirect instead. The query is ignored, and
 * a redirect drops it.
 *
 * @param root Directory served.
 * @param url Request target, as sent.
 * @param conf Result of parseConf.
 * @returns status, file path (empty for a redirect or a 403), response headers (`location` on a
 *   redirect) and the path as requested.
 */
export function resolveRequest(root, url, conf) {
  let path;
  try {
    path = normalize(decodeURIComponent((url ?? "/").split("?")[0] ?? "/"));
  } catch {
    path = "/\0";
  }
  for (const { pattern, status, target } of conf.redirects) {
    const match = pattern.exec(path);
    if (match === null) continue;
    const location = target.replace(/\$(\d)/g, (_, group) => match[Number(group)] ?? "");
    return { status, file: "", headers: { location }, path };
  }
  let file = join(root, path);
  if (!file.startsWith(root) || path.includes("\0")) file = "";
  const fallback = conf.fallbacks.find((f) => path.startsWith(f.prefix));
  if (fallback !== undefined) {
    const found =
      file !== "" &&
      existsSync(file) &&
      (!statSync(file).isDirectory() || existsSync(join(file, "index.html")));
    if (!found)
      return {
        status: fallback.status,
        file: "",
        headers: { location: fallback.target },
        path
      };
  }
  let status = 200;
  if (file !== "" && existsSync(file) && statSync(file).isDirectory()) {
    file = join(file, "index.html");
    if (!existsSync(file))
      return { status: 403, file: "", headers: { "content-type": "text/html" }, path };
  }
  if (file === "" || !existsSync(file)) {
    status = 404;
    file = join(root, conf.errorPage);
  }
  const headers = { "content-type": TYPES[extname(file)] ?? "application/octet-stream" };
  if (status === 200) {
    const prefix = Object.keys(conf.headers)
      .filter((p) => path.startsWith(p))
      .sort((a, b) => b.length - a.length)[0];
    for (const [name, value] of conf.headers[prefix ?? ""] ?? [])
      headers[name.toLowerCase()] = value;
  }
  return { status, file, headers, path };
}

/**
 * Serves `root` on a free loopback port the way the production nginx does.
 *
 * @param root Directory to serve.
 * @returns The origin and a function that stops the server.
 */
export async function startServer(root) {
  const conf = parseConf(readFileSync(confPath, "utf8"));
  const server = createServer(async (req, res) => {
    const answer = resolveRequest(root, req.url, conf);
    const body = existsSync(answer.file) ? await readFile(answer.file) : Buffer.from("not found");
    res.writeHead(answer.status, answer.headers);
    res.end(req.method === "HEAD" ? undefined : body);
  });
  await new Promise((done) => server.listen(0, "127.0.0.1", done));
  return {
    origin: `http://127.0.0.1:${server.address().port}`,
    close: () => new Promise((done) => server.close(done))
  };
}

const ENGINES = { chromium, firefox, webkit };

/**
 * The browsers the click tests run in: every Playwright engine installed here,
 * or the comma-separated E2E_BROWSERS.
 *
 * @returns Engine names, chromium first.
 */
export function installedEngines() {
  const wanted = process.env["E2E_BROWSERS"];
  if (wanted) return wanted.split(",");
  return Object.keys(ENGINES).filter((name) => existsSync(ENGINES[name].executablePath()));
}

export function launch(name) {
  return ENGINES[name].launch();
}
