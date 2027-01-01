import { describe, expect, it, afterEach } from "vitest";
import { copyFile, mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import type * as SourcesModule from "../src/sources.js";
import {
  domainBlocktypeDirs,
  resolveGameBlocktypesDir,
  resolveGameInstall,
  resolveGameLangPath,
  resolveLibrarySource,
  resolveSectionSources,
  resolveSources,
  workspaceRoot
} from "../src/sources.js";

const here = path.dirname(fileURLToPath(import.meta.url));
const fixtureWorkspace = path.resolve(here, "fixtures/workspace");

const savedInstall = process.env["VINTAGE_STORY"];
const savedLegacy = process.env["EXWIKI_LEGACY"];

afterEach(() => {
  if (savedInstall === undefined) delete process.env["VINTAGE_STORY"];
  else process.env["VINTAGE_STORY"] = savedInstall;
  if (savedLegacy === undefined) delete process.env["EXWIKI_LEGACY"];
  else process.env["EXWIKI_LEGACY"] = savedLegacy;
});

function source(key: string) {
  const found = resolveSources(fixtureWorkspace).find((row) => row.key === key);
  if (found === undefined) throw new Error(`no source row for ${key}`);
  return found;
}

describe("resolveSources", () => {
  it("gives a mod's asset tree, lang file and design docs as absolute paths", () => {
    const iiex = source("iiex");

    expect(iiex.dataDir).toBe(path.join(fixtureWorkspace, "mods/iiex/assets/iiex"));
    expect(iiex.langPath).toBe(path.join(fixtureWorkspace, "mods/iiex/assets/iiex/lang/en.json"));
    expect(iiex.docsDir).toBe(path.join(fixtureWorkspace, "wiki/pages/iiex/design"));
  });

  // Fails if a row's withheld list or former route is not resolved, or one is given to a row that names none.
  it("gives iiex its withheld list and former route, and no other row either", () => {
    const iiex = source("iiex");

    expect(iiex.releasesPath).toBe(path.join(fixtureWorkspace, "wiki/pages/iiex/_generated/releases.json"));
    expect(iiex.former).toBe("/preview/iiex/");
    const others = resolveSources(fixtureWorkspace).filter((row) => row.key !== "iiex");
    expect(others.every((row) => row.releasesPath === null && row.former === null)).toBe(true);
    expect(resolveSources(fixtureWorkspace).filter((row) => row.key === "iiex").map((row) => row.section)).toEqual(["current"]);
  });

  // Fails if a key of no mod of the tree gets shape folders, or the two folders swap places.
  it("gives a mod of the tree its shapes and then the wiki's drawings", () => {
    expect(source("iiex").shapeDirs).toEqual([
      path.join(fixtureWorkspace, "mods/iiex/assets/iiex/shapes"),
      path.join(fixtureWorkspace, "wiki/drawings")
    ]);
    expect(source("bbm").shapeDirs).toEqual([
      path.join(fixtureWorkspace, "mods/bbm/assets/bbm/shapes"),
      path.join(fixtureWorkspace, "wiki/drawings")
    ]);
    expect(source("exlib").shapeDirs).toBe(null);
    expect(source("0.9").shapeDirs).toBe(null);
  });

  // Fails if bbm has no owner, or its goldens and assets are searched in the other order.
  it("searches a sample mod's goldens and then its shipped blocktypes", () => {
    expect(domainBlocktypeDirs("bbm", fixtureWorkspace)).toEqual([
      path.join(fixtureWorkspace, "mods/bbm/tests/Data/goldens/bbm/blocktypes"),
      path.join(fixtureWorkspace, "mods/bbm/tests/goldens/bbm/blocktypes"),
      path.join(fixtureWorkspace, "mods/bbm/assets/bbm/blocktypes")
    ]);
  });

  // Fails if a row of ppex or smex, or the current section's, reads the previous mods' checkout.
  it("reads ppex, smex and the current section from the tree with EXWIKI_LEGACY set", () => {
    process.env["EXWIKI_LEGACY"] = "/previous";
    for (const mod of ["ppex", "smex"]) {
      const row = source(mod);
      expect([row.markdownDir, row.dataDir, row.langPath, row.logoPath]).toEqual(
        [
          `wiki/pages/${mod}`,
          `mods/${mod}/assets/${mod}`,
          `mods/${mod}/assets/${mod}/lang/en.json`,
          `mods/${mod}/moddb/${mod}_logo_mini.jpg`
        ].map((rel) => path.join(fixtureWorkspace, rel))
      );
      expect(domainBlocktypeDirs(mod, fixtureWorkspace)[2]).toBe(
        path.join(fixtureWorkspace, `mods/${mod}/assets/${mod}/blocktypes`)
      );
    }
    expect(source("ppex").plants).toEqual({
      drawio: path.join(fixtureWorkspace, "wiki/drawings/ppex-setups.drawio"),
      setups: null,
      recordings: path.join(fixtureWorkspace, "mods/ppex/tests/EndToEnd/Recordings/1.22")
    });
    expect(source("exlib").markdownDir).toBe(path.join(fixtureWorkspace, "wiki/pages/current/exlib"));
    expect(resolveSectionSources(fixtureWorkspace)[0]?.markdownDir).toBe(path.join(fixtureWorkspace, "wiki/pages/current"));
  });

  it("leaves a key that ships no blocks without a data directory", () => {
    expect(source("0.9").dataDir).toBe(null);
    expect(source("0.9").langPath).toBe(null);
    expect(source("exlib").dataDir).toBe(null);
  });
});

describe("resolveLibrarySource", () => {
  it("reads the books and the notes under the wiki's library pages", () => {
    const library = resolveLibrarySource(fixtureWorkspace);

    expect([library.booksDir, library.researchDir]).toEqual([
      path.join(fixtureWorkspace, "wiki/pages/library/books"),
      path.join(fixtureWorkspace, "wiki/pages/library/notes")
    ]);
    expect(library.booksRel).toBe("wiki/pages/library/books");
  });
});

describe("EXWIKI_LEGACY", () => {
  // Fails if the variable is ignored, or moves a path that does not lead legacy/.
  it("replaces the leading legacy/ of every path and no other", () => {
    process.env["EXWIKI_LEGACY"] = "/previous";
    const old = source("0.7");

    expect(old.markdownDir).toBe("/previous/docs/wiki");
    expect(old.sidebarPath).toBe("/previous/docs/wiki/_Sidebar.md");
    expect(old.markdownRel).toBe("legacy/docs/wiki");
    expect(source("iiex").markdownDir).toBe(path.join(fixtureWorkspace, "wiki/pages/iiex"));
  });

  // Fails if an empty value is taken as a directory.
  it("leaves the legacy/ paths under the tree when empty", () => {
    process.env["EXWIKI_LEGACY"] = "";

    expect(source("0.7").markdownDir).toBe(path.join(fixtureWorkspace, "legacy/docs/wiki"));
  });
});

describe("resolveGameLangPath", () => {
  it("takes the install VINTAGE_STORY names", () => {
    process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, ".game/1.21");

    expect(resolveGameLangPath(fixtureWorkspace)).toBe(
      path.join(fixtureWorkspace, ".game/1.21/assets/game/lang/en.json")
    );
  });

  it("falls back to the highest .game version holding a game lang file", () => {
    delete process.env["VINTAGE_STORY"];

    expect(resolveGameLangPath(fixtureWorkspace)).toBe(
      path.join(fixtureWorkspace, ".game/1.22/assets/game/lang/en.json")
    );
  });

  it("falls back when VINTAGE_STORY names an install without one", () => {
    process.env["VINTAGE_STORY"] = path.join(fixtureWorkspace, "lib");

    expect(resolveGameLangPath(fixtureWorkspace)).toBe(
      path.join(fixtureWorkspace, ".game/1.22/assets/game/lang/en.json")
    );
  });

  it("is null when the workspace has no game install", async () => {
    delete process.env["VINTAGE_STORY"];
    const empty = await mkdtemp(path.join(os.tmpdir(), "exwiki-nogame-"));
    try {
      expect(resolveGameLangPath(empty)).toBe(null);
    } finally {
      await rm(empty, { recursive: true, force: true });
    }
  });
});

describe("resolveGameBlocktypesDir", () => {
  // Fails if a suffixed install such as 1.22-server, which sorts above 1.22 by name, is taken.
  it("takes the highest .game version named a plain dotted version", async () => {
    delete process.env["VINTAGE_STORY"];
    const root = await mkdtemp(path.join(os.tmpdir(), "exwiki-blocktypes-"));
    try {
      for (const version of ["1.21", "1.22", "1.22-server"]) {
        await mkdir(path.join(root, ".game", version, "assets/survival/blocktypes"), { recursive: true });
      }
      expect(resolveGameBlocktypesDir(root)).toBe(path.join(root, ".game/1.22/assets/survival/blocktypes"));
    } finally {
      await rm(root, { recursive: true, force: true });
    }
  });
});

describe("resolveGameInstall", () => {
  // Fails if a server install, which sorts above 1.22 by name and may hold a textures folder, is taken.
  it("takes the highest plain-versioned .game install that holds textures", async () => {
    delete process.env["VINTAGE_STORY"];
    const root = await mkdtemp(path.join(os.tmpdir(), "exwiki-install-"));
    try {
      for (const version of ["1.21", "1.22", "1.22-server"]) {
        await mkdir(path.join(root, ".game", version, "assets/survival/textures"), { recursive: true });
      }
      expect(resolveGameInstall(root)).toBe(path.join(root, ".game/1.22"));
    } finally {
      await rm(root, { recursive: true, force: true });
    }
  });

  // Fails if VINTAGE_STORY naming a textureless server install is returned instead of the client one.
  it("passes over a VINTAGE_STORY install that holds no textures", async () => {
    const root = await mkdtemp(path.join(os.tmpdir(), "exwiki-install-"));
    try {
      await mkdir(path.join(root, ".game/1.22/assets/survival/textures"), { recursive: true });
      await mkdir(path.join(root, ".game/1.22-server"), { recursive: true });
      process.env["VINTAGE_STORY"] = path.join(root, ".game/1.22-server");
      expect(resolveGameInstall(root)).toBe(path.join(root, ".game/1.22"));
    } finally {
      await rm(root, { recursive: true, force: true });
    }
  });
});

describe("workspaceRoot", () => {
  const savedWorkspace = process.env["EXWIKI_WORKSPACE"];
  let tmp = "";

  afterEach(async () => {
    if (savedWorkspace === undefined) delete process.env["EXWIKI_WORKSPACE"];
    else process.env["EXWIKI_WORKSPACE"] = savedWorkspace;
    if (tmp !== "") await rm(tmp, { recursive: true, force: true });
    tmp = "";
  });

  // A copy of sources.ts placed at <tmp>/<repo>/packages/content/src, so its own location decides the root.
  async function workspaceFrom(repo: string): Promise<string> {
    tmp = await mkdtemp(path.join(os.tmpdir(), "exwiki-root-"));
    const dir = path.join(tmp, repo, "packages/content/src");
    await mkdir(dir, { recursive: true });
    await copyFile(path.join(here, "../src/sources.ts"), path.join(dir, "sources.ts"));
    process.env["EXWIKI_WORKSPACE"] = "";
    const copy = (await import(pathToFileURL(path.join(dir, "sources.ts")).href)) as typeof SourcesModule;
    return copy.workspaceRoot();
  }

  // Fails if the walk is dropped: the module lies six directories down, past the fallback.
  it("walks up to vsex.slnx", async () => {
    tmp = await mkdtemp(path.join(os.tmpdir(), "exwiki-root-"));
    await writeFile(path.join(tmp, "vsex.slnx"), "");
    const marked = tmp;
    const dir = path.join(marked, "a/b/c/packages/content/src");
    await mkdir(dir, { recursive: true });
    await copyFile(path.join(here, "../src/sources.ts"), path.join(dir, "sources.ts"));
    process.env["EXWIKI_WORKSPACE"] = "";
    const copy = (await import(pathToFileURL(path.join(dir, "sources.ts")).href)) as typeof SourcesModule;
    expect(copy.workspaceRoot()).toBe(marked);
  });

  // Fails if the fallback is dropped: with no marker the result would be the filesystem root or throw.
  it("falls back to five directories above the module when no ancestor holds the marker", async () => {
    const root = await workspaceFrom("wiki/site");
    expect(root).toBe(path.join(tmp));
  });

  it("returns EXWIKI_WORKSPACE when it is set", () => {
    process.env["EXWIKI_WORKSPACE"] = path.join(os.tmpdir(), "elsewhere");
    expect(workspaceRoot()).toBe(path.join(os.tmpdir(), "elsewhere"));
  });
});
