// Gives every test a shared render cache of its own, so a render one test filed
// is never served to the next and no test touches the machine's cache.
import { mkdtemp, rm } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { afterEach, beforeEach } from "vitest";

let root = "";

beforeEach(async () => {
  root = await mkdtemp(path.join(os.tmpdir(), "exwiki-shared-"));
  process.env["EXWIKI_RENDER_CACHE"] = root;
});

afterEach(async () => {
  delete process.env["EXWIKI_RENDER_CACHE"];
  await rm(root, { recursive: true, force: true });
});
