// Walks the sources table, compiles each source's wiki markdown and its
// generated pages, and writes one JSON index per section and key under
// apps/site/src/content/.
// A source directory that does not exist yet is a warning and an empty
// index, not a failure, so the app builds before every mod's wiki lands.
import { existsSync } from "node:fs";
import { copyFile, mkdir, readdir, readFile, rm, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { hashedBasename } from "./cache.js";
import { readCatalogue, readLang } from "./catalogue.js";
import { citationsOf, collectCited, type CitedBy } from "./citations.js";
import { designCiteText, designLinkResolver, designSlug, designTop, readDesign, type DesignPage } from "./design.js";
import {
  derivedTitles,
  isHiddenFamily,
  legendNamer,
  mergeRedirects,
  planGeneratedPages,
  readRoutes,
  planKeyNames,
  renderContextOf,
  type KeyNames,
  type PlanOptions,
  type PlannedPage
} from "./generate.js";
import { handRedirectProblem, laterRedirects, readHandRedirects } from "./redirects.js";
import { nameForCode, route, takePrettifiedGameNames, type ForeignPage } from "./naming.js";
import { pictureRefusals, STATUS_FILE, writeStatus } from "./distGuard.js";
import { plantResolver, type PlantResolver, type PlantTarget } from "./plant/check.js";
import { defaultPlantOptions, type PlantOptions } from "./plant/directive.js";
import { vanillaPictures, type VanillaPictures } from "./vanilla.js";
import { plantPictures, plantStructures, type PlantPictures, type PlantStructures } from "./plant/pictures.js";
import { defaultImageOptions, publishWikiImage, type ImageOptions } from "./images.js";
import { firstParagraphSentence, renderMarkdown } from "./markdown.js";
import { plannedLinkResolver, plannedSlug, readPlanned, type LinkedWiki, type PlannedMod } from "./planned.js";
import { codeHref, factSources, readValues, type FactSources } from "./facts.js";
import { guideStages, planGuide, readDescriptors, readGoals, readStrip } from "./kinds/guide.js";
import { linkGuides } from "./kinds/guideLinks.js";
import { citedBooks, placePictures } from "./homeMap.js";
import { checkRoadmapPages, defaultRoadmapOptions, parseRoadmap, type RoadmapOptions } from "./roadmap.js";
import { defaultShapeOptions, type ShapeOptions } from "./shape.js";
import { defaultSchematicOptions, type SchematicOptions } from "./schematic.js";
import { defaultRenderOptions, type RenderOptions } from "./renders.js";
import { recordRenders, renderJobLimit, runRenderJobs, type RenderJob } from "./renderPool.js";
import { takeSelectorWarnings } from "./selectors.js";
import {
  checkRowLinks,
  libraryNav,
  noteLinkResolver,
  pdfRoute,
  planLibrary,
  readLibrary,
  type Library
} from "./library.js";
import { groupedNav, keyTabs, parseSidebar, tableTabs, type NavNode } from "./sidebar.js";
import {
  resolveGameBlocktypesDir,
  resolveExlibLangPath,
  resolveGameLangPath,
  resolveLibrarySource,
  resolveSectionSources,
  resolveSources,
  workspaceRoot,
  type ResolvedSectionSource,
  type Section,
  type ResolvedSource
} from "./sources.js";
import { checkPages, type AllowedPage } from "./pageCheck.js";
import allowedPages from "./pageAllowlist.json" with { type: "json" };
import type { Page, PageCounts, PageIndex, PageRef, SectionIndex } from "./pages.js";
import { STRINGS } from "./strings.js";
import { openShapeTools } from "./shapeTool.js";

export type { Page, PageCounts, PageIndex, PageRef, SectionIndex } from "./pages.js";

export interface BuildOptions {
  workspace?: string;
  outDir?: string;
  brandDir?: string;
  schematicsDir?: string;
  rendersDir?: string;
  plantsDir?: string;
  imagesDir?: string;
  shapesCommand?: string;
  // Whether the run requires its pictures: the shape tool must answer, the game lang must be found, a directive or
  // render that cannot be drawn is an error and a vanilla code the game lang does not know is one. Default false;
  // `main` sets it unless EXWIKI_NO_PICTURES=1.
  pictures?: boolean;
  // The pages the page check lets off. Absent, the pages are not checked; `main` sets it.
  allowedPages?: AllowedPage[];
}

// What a content run records beside its output, for the steps that turn it into a site.
export interface BuildResult {
  warnings: string[];
  // A failed check of the content itself (a plant figure that disagrees with
  // its recording): the build ran to the end, and the run is a failure.
  errors: string[];
  written: string[];
}

// A file whose name starts with an underscore is the writers' metadata (the sidebar,
// the footer, the group labels), never a page.
const isPage = (name: string): boolean => name.endsWith(".md") && !name.startsWith("_");

// A heading's inline code backticks are markdown syntax, not part of the
// human name; dropped.
function cleanHeading(text: string): string {
  return text.replace(/`/g, "").trim();
}

// The page's title and the body without it: the site chrome renders the h1,
// so a leading "# Title" line is taken off the markdown.
function splitTitle(raw: string): { title: string | null; body: string } {
  const match = /^#\s+(.+)\n?/m.exec(raw);
  if (match === null || match[1] === undefined || match.index !== 0) {
    return { title: match?.[1] !== undefined ? cleanHeading(match[1]) : null, body: raw };
  }
  return { title: cleanHeading(match[1]), body: raw.slice(match[0].length) };
}

function titleFromSlug(slug: string): string {
  return slug.replace(/-/g, " ");
}

async function readMarkdownFiles(dir: string): Promise<string[]> {
  const entries = await readdir(dir);
  return entries.filter(isPage);
}

interface BuildContext {
  warnings: string[];
  errors: string[];
  plantsDir: string;
  plantReads: PlantOptions["reads"];
  plantResolver: PlantResolver;
  plantPictures: PlantPictures;
  plantStructures: PlantStructures;
  vanilla: VanillaPictures;
  schematic: SchematicOptions;
  renders: RenderOptions;
  shapes: ShapeOptions;
  gameLangPath: string | null;
  exlibLangPath: string;
  pictures: boolean;
  imagesDir: string | undefined;
  cited: CitedBy;
  // The section each key's pages answer in; a key with two rows lists its first.
  sectionOfKey: Map<string, Section>;
}

// One key read and named, before any page of the run is generated: its own
// wiki markdown, its catalogue and the titles and slugs its pages carry.
interface Prepared {
  source: ResolvedSource;
  options: PlanOptions;
  docsDesign: DesignPage[];
  names: KeyNames;
  wiki: PlannedPage[];
  summary: string | null;
  homeTitle: string | null;
}

async function prepare(
  source: ResolvedSource,
  context: BuildContext,
  design: DesignPage[]
): Promise<Prepared> {
  const { warnings } = context;
  let files: string[] = [];
  try {
    files = await readMarkdownFiles(source.markdownDir);
  } catch {
    warnings.push(`missing source directory for ${source.section}/${source.key}: ${source.markdownDir}`);
  }

  const wiki: PlannedPage[] = [];
  let summary: string | null = null;
  let homeTitle: string | null = null;

  for (const file of files) {
    const slug = file.slice(0, -3);
    const raw = await readFile(path.join(source.markdownDir, file), "utf8");
    const { title: heading, body } = splitTitle(raw);
    const title = heading ?? titleFromSlug(slug);
    if (slug === "Home") {
      summary = firstParagraphSentence(body);
      homeTitle = title;
    }
    wiki.push({ slug, title, kind: "wiki", order: null, body, source: `${source.markdownRel}/${file}` });
  }

  const options: PlanOptions = {
    section: source.section,
    key: source.key,
    markdownDir: source.markdownDir,
    markdownRel: source.markdownRel,
    langRel: source.langRel,
    catalogue: await readCatalogue(source, context.gameLangPath, warnings),
    schematic: context.schematic,
    renders: context.renders,
    vanilla: context.vanilla,
    warnings,
    errors: context.errors,
    picturesRequired: context.pictures,
    shapes: { ...context.shapes, shapeDirs: source.shapeDirs },
    ...(source.docsDir !== null && source.release?.side !== "later"
      ? { design: design.filter((page) => page.mods.includes(source.key)) }
      : {})
  };
  return { source, options, docsDesign: design, names: await planKeyNames(options), wiki, summary, homeTitle };
}

// The pages of the run by the domain of the blocks their key ships: a
// selector that names another mod's block (smex's furnace fills cells with
// ppex's pipe outlet) links into that mod's wiki. Every key of a domain
// answers, in the order the sources table lists them, so the two rows of a
// released mod answer together, the current one first.
function pagesByDomain(prepared: Prepared[]): Map<string, ForeignPage[]> {
  const byDomain = new Map<string, ForeignPage[]>();
  for (const entry of prepared) {
    const { catalogue, section, key } = entry.options;
    if (catalogue.families.length === 0) continue;
    byDomain.set(catalogue.domain, [
      ...(byDomain.get(catalogue.domain) ?? []),
      // A hidden family answers to no other key's selector either.
      ...catalogue.families
        .filter((family) => !isHiddenFamily(entry.names.groups.hidden, family))
        .map((family) => {
          const slug = entry.names.slugs.get(family) ?? "";
          return {
            family,
            slug,
            title: entry.names.titles.get(family) ?? family.name,
            route: route(section, key, slug)
          };
        })
    ]);
  }
  return byDomain;
}

// Every family of every key by the domain of the blocks the key ships, hidden
// ones included and marked, for the plant directive's code to page check. As
// in pagesByDomain every key of a domain answers.
function plantTargets(prepared: Prepared[]): Map<string, PlantTarget[]> {
  const byDomain = new Map<string, PlantTarget[]>();
  for (const entry of prepared) {
    const { catalogue, section, key } = entry.options;
    if (catalogue.families.length === 0) continue;
    byDomain.set(catalogue.domain, [
      ...(byDomain.get(catalogue.domain) ?? []),
      ...catalogue.families.map((family) => {
        const hidden = isHiddenFamily(entry.names.groups.hidden, family);
        return {
          family,
          route: route(section, key, entry.names.slugs.get(family) ?? ""),
          title: entry.names.titles.get(family) ?? family.name,
          hidden
        };
      })
    ]);
  }
  return byDomain;
}

// The page a wiki's compact roadmap links into, and the file both forms read
// beside the wiki's markdown.
const ROADMAP_PAGE = "Roadmap";
const ROADMAP_FILE = "roadmap.json";

function roadmapOptions(markdownDir: string, markdownRel: string, context: BuildContext): RoadmapOptions {
  return {
    ...defaultRoadmapOptions(context.warnings, context.errors),
    file: path.join(markdownDir, ROADMAP_FILE),
    source: `${markdownRel}/${ROADMAP_FILE}`
  };
}

function imageOptions(markdownDir: string, context: BuildContext): ImageOptions {
  const options = { ...defaultImageOptions(context.errors), wikiDir: markdownDir };
  if (context.imagesDir !== undefined) options.publicDir = context.imagesDir;
  return options;
}

// Draws every missing render of the run before the pages are built, a few at
// a time. One dry pass of buildOne over every key records them; what the pass
// reports is dropped, and the real pass finds each render finished or
// finished in failure, which it reports against its own page. With a single
// job there is nothing to overlap and the pages draw as they come.
async function drawAhead(
  prepared: Prepared[],
  foreign: Map<string, ForeignPage[]>,
  library: Library | null,
  context: BuildContext
): Promise<void> {
  const limit = renderJobLimit();
  if (limit < 2) return;
  const lists = new Set<string[]>([context.warnings, context.errors]);
  for (const entry of prepared) {
    lists.add(entry.options.warnings);
    if (entry.options.errors !== undefined) lists.add(entry.options.errors);
  }
  const lengths = [...lists].map((list): [string[], number] => [list, list.length]);
  let jobs: RenderJob[];
  try {
    jobs = await recordRenders(async () => {
      for (const entry of prepared) await buildOne(entry, foreign, library, context);
    });
  } finally {
    for (const [list, length] of lengths) list.length = length;
  }
  await runRenderJobs(jobs, { limit });
}

async function buildOne(
  prepared: Prepared,
  foreign: Map<string, ForeignPage[]>,
  library: Library | null,
  context: BuildContext
): Promise<PageIndex> {
  const { source, summary, homeTitle } = prepared;
  const { warnings } = context;
  const options: PlanOptions = { ...prepared.options, names: prepared.names, foreign };
  const planned: PlannedPage[] = [...prepared.wiki];
  planned.push(...(await planGeneratedPages(options)));
  let facts: FactSources | null = null;
  if (source.handbook !== null && prepared.names.table !== null) {
    const naming = renderContextOf(options, prepared.names);
    facts = factSources({
      context: naming,
      values: await readValues(path.join(source.markdownDir, "_generated", "values.json")),
      renders: context.renders,
      exlibLang: await readLang(context.exlibLangPath, "exlib", warnings),
      imagesDir: source.imagesDir,
      vanilla: context.vanilla
    });
    const descriptors = await readDescriptors(
      source.handbook.descriptors,
      source.handbook.sources,
      options.catalogue.lang,
      context.errors
    );
    const goals = await readGoals(source.markdownDir, descriptors, context.errors);
    if (goals === null) warnings.push(`no guide for ${source.section}/${source.key}: ${source.markdownRel}/guide/_goals.md is missing`);
    else {
      planned.push(
        ...(await planGuide({
          section: source.section,
          key: source.key,
          markdownDir: source.markdownDir,
          markdownRel: source.markdownRel,
          descriptors,
          goals,
          context: { code: codeHref(naming) },
          errors: context.errors,
          warnings
        }))
      );
      const sources = facts;
      await linkGuides(planned, {
        domain: naming.catalogue.domain,
        steps: (await readRoutes(options))?.steps ?? [],
        href: (slug) => route(source.section, source.key, slug),
        item: {
          name: (code) => nameForCode(naming, code).text,
          href: (code) => {
            const named = nameForCode(naming, code);
            return named.route ?? (named.slug === null ? undefined : route(source.section, source.key, named.slug));
          },
          picture: async (code) => /<img [^>]*src="([^"]*)"/.exec((await sources.item(code, true)) ?? "")?.[1]
        }
      });
    }
  }
  const designPages = prepared.options.design ?? [];
  if (library !== null) {
    for (const page of designPages) {
      const found = citationsOf(page.body, library.citations, page.offset);
      for (const error of found.errors) {
        const message = `design/${page.path}.md:${error.line}: ${error.message}`;
        if (!context.errors.includes(message)) context.errors.push(message);
      }
      const cited = { section: source.section, key: source.key, slug: designSlug(page), title: page.title };
      collectCited(context.cited, cited, found.cites);
      const top = citationsOf(designCiteText(page), library.citations, 0);
      for (const error of top.errors) {
        const message = `design/${page.path}.md: lead, plate or compare: ${error.message}`;
        if (!context.errors.includes(message)) context.errors.push(message);
      }
      collectCited(context.cited, cited, top.cites);
    }
  }

  // A schematic legend names its rows through the key's own pages, so the
  // figure is rendered with that key's naming rather than the run's.
  const schematic: SchematicOptions = {
    ...context.schematic,
    legendName: legendNamer(renderContextOf(options, prepared.names), warnings)
  };

  const refs: PageRef[] = planned.map(refOf);
  // A title the generator guessed from a code is no more a name than the word
  // it is spelled with, so prose never links it.
  const derived = derivedTitles(prepared.options.catalogue, prepared.names);
  // A hidden family's own title, and its structure's where it starts one: a
  // `[[Title]]` naming either reads as plain text and warns of nothing, since
  // no page was ever meant to answer it.
  const hiddenTitles = [
    ...prepared.options.catalogue.families
      .filter((family) => isHiddenFamily(prepared.names.groups.hidden, family))
      .map((family) => prepared.names.titles.get(family) ?? family.name),
    ...prepared.names.structures
      .filter((page) => isHiddenFamily(prepared.names.groups.hidden, page.family))
      .map((page) => page.title)
  ];

  const validSlugs = new Set(refs.map((ref) => ref.slug));
  const roadmap = roadmapOptions(source.markdownDir, source.markdownRel, context);
  const images = imageOptions(source.imagesDir, context);
  if (validSlugs.has(ROADMAP_PAGE)) roadmap.page = route(source.section, source.key, ROADMAP_PAGE);
  roadmap.itemRoute = (slug) => (validSlugs.has(slug) ? route(source.section, source.key, slug) : null);
  const plant: PlantOptions = {
    ...defaultPlantOptions(warnings, context.errors),
    plants: source.plants,
    publicDir: context.plantsDir,
    resolve: context.plantResolver,
    pageRoute: (slug) => {
      const own = planned.find((entry) => entry.slug === slug);
      const page = own ?? planned.find((entry) => entry.source === `${source.markdownRel}/${slug}.md`);
      return page === undefined ? null : { route: route(source.section, source.key, page.slug), title: page.title };
    },
    picture: context.plantPictures,
    structure: context.plantStructures,
    reads: context.plantReads
  };
  const pages: Page[] = [];
  for (const page of planned) {
    const designPage = page.kind === "design" ? designPages.find((entry) => designSlug(entry) === page.slug) : undefined;
    const { html, headings } = await renderMarkdown(
      designPage === undefined ? page.body : designTop(designPage) + page.body,
      {
        section: source.section,
        key: source.key,
        validSlugs,
        warnings,
        // A broken link on a current page fails the build; a preview page's and an old mod's warn.
        broken: source.section === "preview" || source.markdownRel.startsWith("legacy/") ? warnings : context.errors,
        pages: refs,
        selfTitle: page.title,
        nolink: [...prepared.names.groups.nolink, ...derived],
        hiddenTitles,
        ...(designPage !== undefined
          ? {
              resolveLink: designLinkResolver(
                designPage,
                prepared.docsDesign,
                library?.notes ?? [],
                source.section,
                source.key,
                (owner) => context.sectionOfKey.get(owner) ?? source.section
              )
            }
          : {})
      },
      schematic,
      plant,
      { ...context.shapes, shapeDirs: source.shapeDirs },
      roadmap,
      images,
      designPage !== undefined && library !== null ? { table: library.citations } : null,
      page.directives === true && facts !== null
        ? {
            facts: { sources: facts, errors: context.errors, warnings, page: `${source.markdownRel}/${page.slug}` },
            guide: {
              errors: context.errors,
              page: `${source.markdownRel}/${page.slug}`,
              ...(page.kind === "machine" || page.kind === "station" ? { wrong: STRINGS.machinePage.wrong } : {})
            },
            mechanic: { value: (name) => facts?.value(name, undefined) ?? null, errors: context.errors, page: `${source.markdownRel}/${page.slug}` }
          }
        : null
    );
    pages.push({
      slug: page.slug,
      title: page.title,
      html,
      headings,
      kind: page.kind,
      ...(page.card !== undefined ? { card: page.card } : {}),
      ...(page.version !== undefined ? { version: page.version } : {}),
      ...(page.source !== undefined ? { source: page.source } : {})
    });
  }

  // The sidebar's order comes from the plan, not from the rendered pages: it
  // is the mechanics' own order, which no page carries into the index.
  const places = new Map(planned.map((page) => [page.slug, page]));

  let nav: NavNode[] = [];
  if (source.sidebarPath !== null) {
    try {
      nav = parseSidebar(await readFile(source.sidebarPath, "utf8"));
    } catch {
      warnings.push(`missing sidebar for ${source.section}/${source.key}: ${source.sidebarPath}`);
    }
  }

  const counts: PageCounts = {
    pages: pages.filter((page) => page.kind === "wiki").length,
    mechanics: pages.filter((page) => page.kind === "mechanic").length,
    structures: pages.filter((page) => page.kind === "structure").length,
    megablocks: pages.filter((page) => page.kind === "megablock").length,
    blocks: pages.filter((page) => page.kind === "block").length,
    items: pages.filter((page) => page.kind === "item").length,
    ...(prepared.names.table !== null
      ? {
          machines: pages.filter((page) => page.kind === "machine").length,
          stations: pages.filter((page) => page.kind === "station").length,
          parts: pages.filter((page) => page.kind === "part").length,
          materials: pages.filter((page) => page.kind === "material").length
        }
      : {})
  };

  const title = homeTitle ?? source.key;
  const onTable = new Map(prepared.names.merges.filter((merge) => merge.kind !== undefined).map((merge) => [merge.slug, merge]));
  const tablePos = new Map((prepared.names.table ?? []).map((entry, at) => [entry.address, at]));
  const grouped = pages.map((page) => {
    const design = designPages.find((entry) => designSlug(entry) === page.slug);
    return {
      slug: page.slug,
      title: page.title,
      kind: page.kind,
      order: places.get(page.slug)?.order ?? design?.order ?? null,
      coverIndex: places.get(page.slug)?.coverIndex ?? null,
      stage: design?.stage ?? null,
      group: onTable.get(page.slug)?.group ?? null,
      tablePos: tablePos.get(page.slug) ?? null
    };
  });
  const index: PageIndex = {
    section: source.section,
    key: source.key,
    title,
    pages,
    nav: groupedNav(grouped, nav, prepared.names.groups),
    summary,
    counts,
    logo: null
  };
  const stages = guideStages(planned);
  if (stages.length > 0) index.guide = stages;
  const redirects = prepared.names.table === null ? mergeRedirects(prepared.names.merges) : {};
  if (Object.keys(redirects).length > 0) index.redirects = redirects;
  if (prepared.names.table !== null) {
    index.tabs = tableTabs(grouped);
    index.nav = index.tabs
      .filter((tab) => tab.id !== "design")
      .map((tab) => ({ title: tab.title, children: tab.nav }));
  } else if (source.docsDir !== null) {
    index.tabs = keyTabs(grouped, nav, prepared.names.groups);
  }
  return index;
}

async function copyLogo(source: ResolvedSource, brandDir: string, warnings: string[]): Promise<string | null> {
  if (source.logoPath === null) return null;
  try {
    const [, hash] = /\.([0-9a-f]{8})\.[a-z]+$/.exec(await hashedBasename(source.logoPath)) ?? [];
    const fileName = `${source.section}-${source.key}.${hash}.jpg`;
    await copyFile(source.logoPath, path.join(brandDir, fileName));
    return `/brand/${fileName}`;
  } catch {
    warnings.push(`missing logo for ${source.section}/${source.key}: ${source.logoPath}`);
    return null;
  }
}

const ELEMENT_ID = /\sid="([^"]+)"/g;

// Every route the run's key pages answer at, with the element ids each page's
// HTML carries, plus the section homes and the section pages themselves, whose
// ids are not known while they render.
function runRoutes(
  indexes: PageIndex[],
  sectionSlugs: Map<string, string[]>,
  files: string[]
): Map<string, Set<string> | null> {
  const routes = new Map<string, Set<string> | null>();
  const idsOf = (page: Page): Set<string> => new Set([...page.html.matchAll(ELEMENT_ID)].map((match) => match[1] ?? ""));
  for (const index of indexes) {
    routes.set(`/${index.section}/`, new Set());
    for (const page of index.pages) {
      const at = page.slug === "Home" ? `/${index.section}/${index.key}/` : `/${index.section}/${index.key}/${page.slug}/`;
      routes.set(at, idsOf(page));
    }
  }
  for (const [section, slugs] of sectionSlugs) {
    routes.set(`/${section}/`, new Set());
    for (const slug of slugs) routes.set(`/${section}/${slug}/`, null);
  }
  for (const file of files) routes.set(file, null);
  return routes;
}

// A section's own pages. A slug a key of the section also answers at is an
// error and the page is left out, since both would claim `/<section>/<slug>/`.
// A planned mods row's pages, each at `planned/<key>` with its links resolved against the run.
function plannedPages(source: ResolvedSectionSource, mods: PlannedMod[]): PlannedPage[] {
  return mods.map((mod) => ({
    slug: plannedSlug(mod.key),
    title: mod.title,
    kind: "planned",
    order: null,
    body: mod.body,
    source: `${source.markdownRel}/${mod.file}`,
    ...(mod.summary !== null ? { summary: mod.summary } : {})
  }));
}

async function planSectionPages(
  source: ResolvedSectionSource,
  indexes: PageIndex[],
  context: BuildContext
): Promise<PlannedPage[]> {
  let files: string[] = [];
  try {
    files = (await readMarkdownFiles(source.markdownDir)).sort();
  } catch {
    context.warnings.push(`missing source directory for section ${source.section}: ${source.markdownDir}`);
  }
  const keys = new Set(indexes.filter((index) => index.section === source.section).map((index) => index.key));
  const planned: PlannedPage[] = [];
  for (const file of files) {
    const slug = file.slice(0, -3);
    if (slug === "Home") continue;
    if (keys.has(slug)) {
      context.errors.push(`section page ${source.section}/${slug} takes the slug of a key: ${source.markdownRel}/${file}`);
      continue;
    }
    const raw = await readFile(path.join(source.markdownDir, file), "utf8");
    const { title: heading, body } = splitTitle(raw);
    planned.push({
      slug,
      title: heading ?? titleFromSlug(slug),
      kind: "wiki",
      order: null,
      body,
      source: `${source.markdownRel}/${file}`
    });
  }
  return planned;
}

function refOf(page: PlannedPage): PageRef {
  return {
    slug: page.slug,
    title: page.title,
    kind: page.kind,
    ...(page.aliases !== undefined ? { aliases: page.aliases } : {})
  };
}

async function buildSection(
  source: ResolvedSectionSource,
  planned: PlannedPage[],
  routes: Map<string, Set<string> | null>,
  context: BuildContext,
  // The resolver of a page's relative links, asked for a note and a planned page.
  resolveLink?: (page: PlannedPage) => (url: string) => string | null
): Promise<SectionIndex> {
  const { warnings } = context;
  const refs: PageRef[] = planned.map(refOf);
  const plant: PlantOptions = {
    ...defaultPlantOptions(warnings, context.errors),
    plants: source.plants,
    publicDir: context.plantsDir,
    resolve: context.plantResolver,
    picture: context.plantPictures,
    structure: context.plantStructures,
    reads: context.plantReads
  };
  const roadmap = roadmapOptions(source.markdownDir, source.markdownRel, context);
  if (planned.some((page) => page.slug === ROADMAP_PAGE)) roadmap.page = `/${source.section}/${ROADMAP_PAGE}/`;
  const pages: Page[] = [];
  for (const page of planned) {
    const images = imageOptions(page.imagesFrom ?? source.markdownDir, context);
    const { html, headings } = await renderMarkdown(
      page.body,
      {
        section: source.section,
        key: "",
        validSlugs: new Set(refs.map((ref) => ref.slug)),
        warnings,
        pages: refs,
        selfTitle: page.title,
        routes,
        ...((page.kind === "note" || page.kind === "planned") && resolveLink !== undefined
          ? { resolveLink: resolveLink(page) }
          : {})
      },
      context.schematic,
      plant,
      context.shapes,
      roadmap,
      images
    );
    pages.push({
      slug: page.slug,
      title: page.title,
      html,
      headings,
      kind: page.kind,
      ...(page.summary !== undefined ? { summary: page.summary } : {}),
      ...(page.source !== undefined ? { source: page.source } : {})
    });
  }
  return { section: source.section, pages };
}

// The later side of a released mod answers for what the current side has: each
// page of the current index the later index lacks redirects there, and the
// later folder's `_redirects.md` adds the addresses whose page is gone. A hand
// redirect that names a page of the later side or a target nothing answers is
// an error.
async function planLaterRedirects(prepared: Prepared[], indexes: PageIndex[], context: BuildContext): Promise<void> {
  const ids = runRoutes(indexes, new Map(), []);
  for (const entry of prepared) {
    const { source } = entry;
    if (source.release?.side !== "later") continue;
    const index = indexes.find((candidate) => candidate.section === source.section && candidate.key === source.key);
    const current = indexes.find(
      (candidate) => candidate.key === source.key && candidate.section !== source.section && candidate.pages.length > 0
    );
    if (index === undefined || current === undefined) continue;
    const hand = await readHandRedirects(path.join(source.markdownDir, "_redirects.md"));
    const pages = new Set(index.pages.map((page) => page.slug));
    for (const [from, to] of Object.entries(hand)) {
      const problem = handRedirectProblem(from, to, pages, ids);
      if (problem !== null) context.errors.push(`${source.markdownRel}/_redirects.md: ${problem}`);
    }
    const table = prepared.find(
      (candidate) => candidate.source.key === source.key && candidate.source.release?.side === "current"
    );
    index.redirects = { ...index.redirects, ...laterRedirects(index, current, hand, table?.names.moved) };
  }
}

// Each page a roadmap item names must exist on the current side or the Coming
// next side of its key, and an alpha item's page must be on the current side.
async function checkRoadmaps(prepared: Prepared[], indexes: PageIndex[], context: BuildContext): Promise<void> {
  for (const { source } of prepared) {
    if (source.release?.side === "later") continue;
    const current = indexes.find((index) => index.section === source.section && index.key === source.key);
    if (current === undefined) continue;
    const coming = indexes.find((index) => index.key === source.key && index !== current);
    let text: string;
    try {
      text = await readFile(path.join(source.markdownDir, ROADMAP_FILE), "utf8");
    } catch {
      continue;
    }
    const roadmap = parseRoadmap(text, `${source.markdownRel}/${ROADMAP_FILE}`, []);
    if (roadmap === null) continue;
    checkRoadmapPages(
      roadmap,
      `${source.markdownRel}/${ROADMAP_FILE}`,
      new Set(current.pages.map((page) => page.slug)),
      new Set((coming?.pages ?? []).map((page) => page.slug)),
      context.errors
    );
  }
}

async function releaseStatus(source: ResolvedSource, context: BuildContext): Promise<PageIndex["status"]> {
  if (source.modinfoPath === null) return undefined;
  let text: string;
  try {
    text = await readFile(source.modinfoPath, "utf8");
  } catch {
    context.warnings.push(`no modinfo at ${source.modinfoPath}: ${source.section}/${source.key} states no release`);
    return undefined;
  }
  const { version, dependencies } = JSON.parse(text) as { version?: string; dependencies?: Record<string, string> };
  const { game, ...others } = dependencies ?? {};
  if (version === undefined || game === undefined) {
    context.errors.push(`modinfo ${source.modinfoPath} names no version or no game dependency`);
    return undefined;
  }
  const needs = Object.entries(others).map(([mod, wanted]) => ({ mod, version: wanted }));
  return { version, game, needs, download: source.download };
}

// What a key's home and index pages read: each page's picture, the books the key cites, the
// releases of its roadmap and the release its modinfo states.
async function placeHomeMaps(prepared: Prepared[], indexes: PageIndex[], context: BuildContext): Promise<void> {
  for (const { source } of prepared) {
    const index = indexes.find((entry) => entry.section === source.section && entry.key === source.key);
    if (index === undefined) continue;
    const strip = await readStrip(source.markdownDir, context.errors);
    const images = imageOptions(source.imagesDir, context);
    for (const [name, target] of Object.entries(strip)) {
      if (!target.startsWith("images/")) continue;
      strip[name] = publishWikiImage(images, target, `${source.markdownRel}/guide/_goals.md`)?.src ?? target;
    }
    placePictures(index, strip, `${source.markdownRel}/guide/_goals.md`, context.errors);
    const books = citedBooks(context.cited, source.section, source.key);
    if (books.length > 0) index.books = books;
    const status = await releaseStatus(source, context);
    if (status !== undefined) index.status = status;
    try {
      const roadmap = parseRoadmap(await readFile(path.join(source.markdownDir, ROADMAP_FILE), "utf8"), "", []);
      if (roadmap !== null && roadmap.releases.length > 0) index.releases = roadmap.releases;
    } catch {
      continue;
    }
  }
}

const here = path.dirname(fileURLToPath(import.meta.url));

// Writes an index with its pages' html left out, and each page's html to
// <dir>/text/<slug>.html, so the site loads a page's text only when it is read.
async function writeIndex(dir: string, name: string, data: { pages: Page[] }, written: string[]): Promise<void> {
  const textDir = path.join(dir, "text");
  await rm(textDir, { recursive: true, force: true });
  for (const page of data.pages) {
    const file = path.join(textDir, `${page.slug}.html`);
    await mkdir(path.dirname(file), { recursive: true });
    await writeFile(file, page.html);
    written.push(file);
  }
  const pages = data.pages.map((page) => Object.fromEntries(Object.entries(page).filter(([field]) => field !== "html")));
  const file = path.join(dir, name);
  await writeFile(file, JSON.stringify({ ...data, pages }, null, 2) + "\n");
  written.push(file);
}

export async function build(options: BuildOptions = {}): Promise<BuildResult> {
  const release = openShapeTools();
  try {
    return await buildContent(options);
  } finally {
    await release();
  }
}

async function buildContent(options: BuildOptions): Promise<BuildResult> {
  const root = options.workspace ?? workspaceRoot();
  const outDir = options.outDir ?? path.resolve(here, "../../../apps/site/src/content");
  const brandDir = options.brandDir ?? path.resolve(here, "../../../apps/site/public/brand");
  const warnings: string[] = [];
  const errors: string[] = [];
  const written: string[] = [];
  const schematic = defaultSchematicOptions(warnings, root);
  if (options.schematicsDir !== undefined) schematic.publicDir = options.schematicsDir;
  if (options.shapesCommand !== undefined) schematic.shapesCommand = options.shapesCommand;
  const renders = defaultRenderOptions();
  if (options.rendersDir !== undefined) renders.publicDir = options.rendersDir;
  if (options.shapesCommand !== undefined) renders.shapesCommand = options.shapesCommand;
  const shapes = defaultShapeOptions(warnings, null, root);
  if (options.rendersDir !== undefined) shapes.publicDir = options.rendersDir;
  if (options.shapesCommand !== undefined) shapes.shapesCommand = options.shapesCommand;
  const pictures = options.pictures ?? false;
  await rm(path.join(outDir, STATUS_FILE), { force: true });
  const gameLangPath = resolveGameLangPath(root);
  if (pictures) {
    schematic.errors = errors;
    shapes.errors = errors;
    const refusals = await pictureRefusals(shapes.shapesCommand, gameLangPath);
    if (refusals.length > 0) {
      await writeStatus(outDir, { pictures, errors: refusals.length });
      return { warnings: [], errors: refusals, written: [] };
    }
  }
  takePrettifiedGameNames();
  const context: BuildContext = {
    warnings,
    errors,
    plantsDir: options.plantsDir ?? defaultPlantOptions(warnings).publicDir,
    plantReads: new Map(),
    plantResolver: () => ({ kind: "unowned" }),
    plantPictures: () => Promise.resolve(null),
    plantStructures: () => Promise.resolve(null),
    vanilla: vanillaPictures(renders, resolveGameBlocktypesDir(root), warnings),
    schematic,
    renders,
    shapes,
    gameLangPath,
    exlibLangPath: resolveExlibLangPath(root),
    pictures,
    imagesDir: options.imagesDir,
    cited: new Map(),
    sectionOfKey: new Map()
  };

  await mkdir(brandDir, { recursive: true });

  const prepared: Prepared[] = [];
  const sources = resolveSources(root);
  for (const source of sources) if (!context.sectionOfKey.has(source.key)) context.sectionOfKey.set(source.key, source.section);
  const designKeys = new Set(sources.filter((source) => source.docsDir !== null).map((source) => source.key));
  const designs = new Map<string, DesignPage[]>();
  for (const source of sources) {
    if (source.docsDir !== null && !designs.has(source.docsDir)) {
      designs.set(source.docsDir, await readDesign(source.docsDir, designKeys, errors));
    }
  }
  for (const source of sources) {
    prepared.push(await prepare(source, context, source.docsDir === null ? [] : (designs.get(source.docsDir) ?? [])));
  }
  const foreign = pagesByDomain(prepared);
  const targets = plantTargets(prepared);
  context.plantResolver = plantResolver(targets);
  context.plantPictures = plantPictures(targets, renders, resolveGameBlocktypesDir(root), warnings);
  context.plantStructures = plantStructures(renders, root, warnings);

  const librarySource = resolveLibrarySource(root);
  let library: Library | null = null;
  if (existsSync(librarySource.booksDir) && existsSync(librarySource.researchDir)) {
    library = await readLibrary(librarySource, errors);
  } else {
    warnings.push(`missing source directory for the library: ${librarySource.booksDir}`);
  }

  await drawAhead(prepared, foreign, library, context);

  const indexes: PageIndex[] = [];
  for (const entry of prepared) {
    const index = await buildOne(entry, foreign, library, context);
    index.logo = await copyLogo(entry.source, brandDir, warnings);
    indexes.push(index);
  }
  await planLaterRedirects(prepared, indexes, context);
  await checkRoadmaps(prepared, indexes, context);
  await placeHomeMaps(prepared, indexes, context);
  if (options.allowedPages !== undefined) {
    const tabled = indexes.filter((_, at) => prepared[at]?.names.table !== null);
    errors.push(...checkPages(tabled, options.allowedPages));
  }
  for (const index of indexes) {
    const dir = path.join(outDir, index.section, index.key);
    await mkdir(dir, { recursive: true });
    await writeIndex(dir, "index.json", index, written);
  }

  const sectionSources = resolveSectionSources(root);
  const sectionPlans = new Map<ResolvedSectionSource, PlannedPage[]>();
  const plannedMods = new Map<ResolvedSectionSource, PlannedMod[]>();
  for (const source of sectionSources) {
    if (source.planned) {
      const mods = await readPlanned(source.markdownDir, source.markdownRel, errors);
      plannedMods.set(source, mods);
      sectionPlans.set(source, plannedPages(source, mods));
    } else sectionPlans.set(source, await planSectionPages(source, indexes, context));
  }
  const libraryPlan = library === null ? [] : planLibrary(library, context.cited);
  const sectionSlugs = new Map<string, string[]>(
    sectionSources.map((source) => [source.section, (sectionPlans.get(source) ?? []).map((page) => page.slug)])
  );
  if (library !== null) sectionSlugs.set("library", libraryPlan.map((page) => page.slug));
  const routes = runRoutes(
    indexes,
    sectionSlugs,
    library === null ? [] : library.books.map((book) => pdfRoute(book.id))
  );
  const wikis: LinkedWiki[] = indexes.flatMap((index) => {
    const own = sources.find((source) => source.section === index.section && source.key === index.key);
    return own === undefined ? [] : [{ markdownRel: own.markdownRel, index }];
  });
  for (const [source, planned] of sectionPlans) {
    const mods = plannedMods.get(source);
    // A link nothing answers reads as its text, so the warning is raised here.
    const resolve =
      mods === undefined ? null : plannedLinkResolver(source.section, source.markdownRel, mods, wikis, routes);
    const sectionIndex = await buildSection(
      source,
      planned,
      routes,
      context,
      resolve === null
        ? undefined
        : (page) => (url) => {
            const found = resolve(url);
            if (found === null) context.warnings.push(`broken wiki link to "${url}" in ${page.source ?? page.slug}`);
            return found;
          }
    );
    const dir = path.join(outDir, source.section);
    await mkdir(dir, { recursive: true });
    await writeIndex(dir, "section.json", sectionIndex, written);
  }

  if (library !== null) {
    const libraryIndex = await buildSection(
      { section: "library", plants: null, markdownDir: librarySource.researchDir, markdownRel: librarySource.researchRel },
      libraryPlan,
      routes,
      context,
      () => noteLinkResolver(library.notes)
    );
    checkRowLinks(library, routes, librarySource.booksRel, errors);
    libraryIndex.nav = libraryNav(library);
    const dir = path.join(outDir, "library");
    await mkdir(dir, { recursive: true });
    await writeIndex(dir, "section.json", libraryIndex, written);
  }

  // A selector compiles once for the whole run, wherever it is first asked
  // for, so the selectors that failed to compile are collected at the end.
  warnings.push(...takeSelectorWarnings());
  const unnamed = takePrettifiedGameNames();
  if (pictures) errors.push(...unnamed.map((name) => `vanilla code ${name}, which the game lang does not name`));
  else warnings.push(...unnamed.map((name) => `vanilla code ${name}`));

  const vanilla = context.vanilla.count();
  warnings.push(`vanilla pictures: ${vanilla.drawn} of ${vanilla.shown.length} game codes shown with a picture have one`);
  if (pictures) errors.push(...vanilla.missing.map((line) => `vanilla code ${line}`));

  await writeStatus(outDir, { pictures, errors: errors.length });
  return { warnings: [...new Set(warnings)], errors, written };
}



export async function main(options: BuildOptions = {}): Promise<void> {
  const result = await build({ pictures: process.env["EXWIKI_NO_PICTURES"] !== "1", allowedPages, ...options });
  for (const warning of result.warnings) console.warn(`warning: ${warning}`);
  for (const error of result.errors) console.error(`error: ${error}`);
  for (const file of result.written) console.log(`wrote ${file}`);
  if (result.errors.length > 0) process.exitCode = 1;
}

if (process.argv[1] !== undefined && fileURLToPath(import.meta.url) === path.resolve(process.argv[1])) {
  await main();
}
