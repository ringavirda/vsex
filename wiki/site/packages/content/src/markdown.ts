// The unified pipeline that turns one wiki page's markdown into HTML: GFM,
// the schematic directive (schematic.ts), wiki-link rewriting, raw HTML
// passthrough (the wiki's warning callouts are blockquotes, but stray `<br>`
// occurs in the source), heading ids and their list, and Shiki syntax
// highlighting through CSS variables so the site's stylesheet can switch the
// theme with the rest of the page. A page's YAML frontmatter is parsed out
// rather than rendered.
import { unified } from "unified";
import remarkParse from "remark-parse";
import remarkGfm from "remark-gfm";
import remarkFrontmatter from "remark-frontmatter";
import remarkDirective from "remark-directive";
import remarkRehype from "remark-rehype";
import rehypeRaw from "rehype-raw";
import rehypeSlug from "rehype-slug";
import rehypeAutolinkHeadings from "rehype-autolink-headings";
import rehypeShikiFromHighlighter, { type RehypeShikiCoreOptions } from "@shikijs/rehype/core";
import { bundledLanguages, getSingletonHighlighter, type Highlighter } from "shiki";
import rehypeStringify from "rehype-stringify";
import { toString as hastToString } from "hast-util-to-string";
import { visit, EXIT } from "unist-util-visit";
import type { Root as HastRoot, Element, Text } from "hast";
import type { Paragraph, Root as MdastRoot, Parent as MdastParent } from "mdast";
import { toString as mdastToString } from "mdast-util-to-string";
import { remarkCite, type CiteOptions } from "./citations.js";
import { wikiLinks, type WikiLinksOptions } from "./wikiLinks.js";
import { autoLinks } from "./autoLinks.js";
import { defaultShapeOptions, shapeDirective, type ShapeOptions } from "./shape.js";
import { defaultSchematicOptions, schematicDirective, type SchematicOptions } from "./schematic.js";
import { defaultPlantOptions, plantDirective, type PlantOptions } from "./plant/directive.js";
import { defaultImageOptions, rehypeWikiImages, type ImageOptions } from "./images.js";
import { defaultRoadmapOptions, roadmapDirective, type RoadmapOptions } from "./roadmap.js";
import { factDirectives, LEAF_FACTS, TEXT_FACTS, type FactOptions } from "./facts.js";
import { GUIDE_CONTAINERS, GUIDE_TEXT, guideDirectives, type GuideOptions } from "./kinds/guide.js";
import { MECHANIC_CONTAINERS, mechanicDirectives, type MechanicOptions } from "./kinds/mechanic.js";
import { MACHINE_CONTAINERS, machineDirectives } from "./kinds/machine.js";

// A full stop not immediately followed by a digit: the sentence's own end,
// as opposed to the dot inside a version number like "0.8".
const SENTENCE_END = /\.(?!\d)/;

// The first paragraph of a page, cut at its first full stop, as plain text
// (markdown syntax collapsed away). Null when the body has no paragraph. A directive line (`::roadmap{compact}` heading the page)
// is not a paragraph.
export function firstParagraphSentence(markdown: string): string | null {
  const tree: MdastRoot = unified().use(remarkParse).use(remarkDirective).parse(markdown);
  const paragraph = tree.children.find((node): node is Paragraph => node.type === "paragraph");
  if (paragraph === undefined) return null;
  const text = mdastToString(paragraph).replace(/\s+/g, " ");
  const stopAt = SENTENCE_END.exec(text)?.index;
  return (stopAt === undefined ? text : text.slice(0, stopAt + 1)).trim();
}

// remark-directive reads any unbackticked `word:word` in prose as an inline
// directive and a bare `::name` line as a leaf one ("Ratio 1:2" would lose
// everything after the colon). `::schematic{...}`, `::shape{...}`,
// `::plant{...}`, `::roadmap` and the inline `:plant{...}` are the only
// directives this pipeline understands, and their plugins run after this one;
// a page with `DirectiveOptions` adds the fact directives and the guide's and
// the mechanic's blocks. Every other directive node becomes the literal source text it came from.
function remarkRestoreUnknownDirectives({ withFacts }: { withFacts: boolean }) {
  return (tree: MdastRoot, file: { value: string | Uint8Array }): void => {
    const source = String(file.value);
    visit(tree, (node, index, parent): void => {
      if (index === undefined || parent === undefined) return;
      const isDirective =
        node.type === "textDirective" || node.type === "leafDirective" || node.type === "containerDirective";
      if (!isDirective) return;
      if (node.type === "leafDirective" && ["schematic", "shape", "plant", "roadmap"].includes(node.name)) return;
      if (node.type === "textDirective" && node.name === "plant") return;
      if (withFacts) {
        if (node.type === "textDirective" && (TEXT_FACTS as readonly string[]).includes(node.name)) return;
        if (node.type === "textDirective" && (GUIDE_TEXT as readonly string[]).includes(node.name)) return;
        if (node.type === "leafDirective" && (LEAF_FACTS as readonly string[]).includes(node.name)) return;
        if (node.type === "containerDirective" && (GUIDE_CONTAINERS as readonly string[]).includes(node.name)) return;
        if (node.type === "containerDirective" && (MECHANIC_CONTAINERS as readonly string[]).includes(node.name)) return;
        if (node.type === "containerDirective" && (MACHINE_CONTAINERS as readonly string[]).includes(node.name)) return;
      }

      const start = node.position?.start.offset;
      const end = node.position?.end.offset;
      const raw = start !== undefined && end !== undefined ? source.slice(start, end) : "";
      const replacement = node.type === "textDirective" ? { type: "text", value: raw } : {
        type: "paragraph",
        children: [{ type: "text", value: raw }]
      };
      (parent as MdastParent).children.splice(index, 1, replacement as never);
    });
  };
}

// The wiki's source markdown marks a warning blockquote with a leading
// warning-sign glyph; anything else, or the bare word, still reads as one.
const WARNING_GLYPH = "\u26A0";

function isWarning(text: string): boolean {
  const trimmed = text.trimStart();
  return trimmed.startsWith(WARNING_GLYPH) || /^warning\b/i.test(trimmed);
}

// Removes the leading glyph (and the whitespace after it) from a blockquote's
// first text node, once the callout's label already carries that meaning.
function dropLeadingGlyph(node: Element): void {
  visit(node, "text", (text: Text) => {
    const trimmed = text.value.trimStart();
    if (trimmed.length === 0) return;
    if (trimmed.startsWith(WARNING_GLYPH)) {
      text.value = trimmed.slice(WARNING_GLYPH.length).trimStart();
    }
    return EXIT;
  });
}

// Turns a `<blockquote>` into a callout panel: a "Warning" or "Note" label
// followed by the quote's own content, styled through the `callout` class.
function rehypeCallouts() {
  return (tree: HastRoot): void => {
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "blockquote") return;
      const warning = isWarning(hastToString(node));
      if (warning) dropLeadingGlyph(node);
      node.tagName = "div";
      node.properties["className"] = ["callout", warning ? "callout-warning" : "callout-note"];
      const label: Element = {
        type: "element",
        tagName: "p",
        properties: { className: ["callout-label"] },
        children: [{ type: "text", value: warning ? "Warning" : "Note" }]
      };
      node.children.unshift(label);
    });
  };
}

// An absolute URL, as opposed to a wiki-internal path (wikiLinks.ts rewrites
// those to start with "/" first).
const ABSOLUTE_URL = /^[a-z][a-z0-9+.-]*:\/\//i;

// The same arrow as the site's IconExternal (apps/site/src/icons.tsx). The
// article HTML is a plain string, outside the React tree, so the icon is a
// hast node here.
const EXTERNAL_ICON: Element = {
  type: "element",
  tagName: "svg",
  properties: {
    className: ["icon-external"],
    viewBox: "0 0 20 20",
    width: "14",
    height: "14",
    fill: "none",
    stroke: "currentColor",
    strokeWidth: "1.5",
    strokeLinecap: "round",
    strokeLinejoin: "round",
    ariaHidden: "true"
  },
  children: [
    {
      type: "element",
      tagName: "path",
      properties: { d: "M8.5 5H15v6.5M15 5L5 15" },
      children: []
    }
  ]
};

// Marks a link to somewhere off the wiki with the external-link arrow and
// opens it in a new tab; a link to a kept book PDF opens in a new tab without
// the arrow; any other wiki-internal link (rewritten by wikiLinks.ts to a
// root-relative path) is left untouched.
function rehypeExternalLinks() {
  return (tree: HastRoot): void => {
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "a") return;
      const href = node.properties["href"];
      if (typeof href !== "string") return;
      const external = ABSOLUTE_URL.test(href);
      if (!external && !href.startsWith("/books/")) return;
      node.properties["target"] = "_blank";
      node.properties["rel"] = ["noopener", "noreferrer"];
      if (!external) return;
      node.children.push(structuredClone(EXTERNAL_ICON));
    });
  };
}

const LANGUAGE_CLASS = /^language-(.+)$/;

const SHIKI_OPTIONS: RehypeShikiCoreOptions = {
  themes: { light: "github-light", dark: "github-dark" },
  defaultColor: false,
  addLanguageClass: true
};

type HastTransform = (tree: HastRoot) => Promise<void> | undefined;

let highlighter: Promise<Highlighter> | undefined;

type BundledLanguage = keyof typeof bundledLanguages;

function isBundled(lang: string): lang is BundledLanguage {
  return Object.hasOwn(bundledLanguages, lang);
}

// The grammars a language highlights nested code with (a yaml fence inside a
// markdown fence), which Shiki leaves to the caller to load.
async function embeddedLanguages(lang: BundledLanguage): Promise<BundledLanguage[]> {
  const registrations = (await bundledLanguages[lang]()).default;
  return registrations.flatMap((r) => r.embeddedLangsLazy ?? []).filter(isBundled);
}

// Shiki highlighting with each grammar, and the grammars it embeds, loaded the
// first time a page fences code in it; the highlighter is shared by every
// render in the process. A fence language Shiki does not bundle is left as a
// plain code block.
function rehypeHighlight() {
  return async (tree: HastRoot): Promise<void> => {
    highlighter ??= getSingletonHighlighter({ themes: ["github-light", "github-dark"], langs: [] });
    const shiki = await highlighter;
    const langs = new Set<BundledLanguage>();
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "code") return;
      const raw = node.properties["className"];
      const classes = Array.isArray(raw) ? raw : [];
      for (const c of classes) {
        const match = typeof c === "string" ? LANGUAGE_CLASS.exec(c) : null;
        if (match?.[1] !== undefined && isBundled(match[1])) langs.add(match[1]);
      }
    });
    const missing = [...langs].filter((lang) => !shiki.getLoadedLanguages().includes(lang));
    for (const lang of missing) for (const embedded of await embeddedLanguages(lang)) langs.add(embedded);
    const unloaded = [...langs].filter((lang) => !shiki.getLoadedLanguages().includes(lang));
    if (unloaded.length > 0) await shiki.loadLanguage(...unloaded);
    // The core transformer reads only the tree.
    const highlight = rehypeShikiFromHighlighter(shiki, SHIKI_OPTIONS) as HastTransform;
    await highlight(tree);
  };
}

// Stamps a fenced code block's `<pre>` with `data-language`, read off the
// `language-*` class Shiki adds to its `<code>` (via `addLanguageClass`); the
// stylesheet reads that attribute to show the language name in the corner.
function rehypeCodeLanguage() {
  return (tree: HastRoot): void => {
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "pre") return;
      const code = node.children.find(
        (child): child is Element => child.type === "element" && child.tagName === "code"
      );
      // Shiki's own hast nodes carry a plain `class` string, not the
      // `className` array hastscript would normalize it to.
      const raw = code?.properties["className"] ?? code?.properties["class"];
      const classes = Array.isArray(raw) ? raw : typeof raw === "string" ? raw.split(/\s+/) : [];
      const className = classes.find((c): c is string => typeof c === "string");
      const match = className !== undefined ? LANGUAGE_CLASS.exec(className) : null;
      if (match?.[1] !== undefined) node.properties["dataLanguage"] = match[1];
    });
  };
}

// An image as a figure, with a caption when it has alt text.
function imageFigure(image: Element): Element {
  const alt = image.properties["alt"];
  const caption: Element[] =
    typeof alt === "string" && alt.trim() !== ""
      ? [{ type: "element", tagName: "figcaption", properties: {}, children: [{ type: "text", value: alt }] }]
      : [];
  return { type: "element", tagName: "figure", properties: {}, children: [image, ...caption] };
}

// A paragraph holding nothing but a single image becomes a figure at full
// content width, with a caption when the image has alt text; one holding
// nothing but several images (consecutive lines, no blank line between)
// becomes a `div.image-grid` of such figures. The schematic figure is already
// a `<figure class="schematic">` and is left alone.
function rehypeImageFigures() {
  return (tree: HastRoot): void => {
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "p") return;
      const images = node.children.filter(
        (child): child is Element => child.type === "element" && child.tagName === "img"
      );
      const rest = node.children.filter((child) => !(child.type === "text" && child.value.trim() === ""));
      if (images.length === 0 || rest.length !== images.length) return;

      const image = images[0];
      if (images.length === 1 && image !== undefined) {
        node.tagName = "figure";
        node.children = imageFigure(image).children;
        return;
      }
      node.tagName = "div";
      node.properties = { className: ["image-grid"] };
      node.children = images.map(imageFigure);
    });
  };
}

// Every image after the page's first loads lazily: the first is the one a
// reader sees on arrival, the rest wait below the fold.
function rehypeLazyImages() {
  return (tree: HastRoot): void => {
    let first = true;
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "img") return;
      if (first) {
        first = false;
        return;
      }
      node.properties["loading"] = "lazy";
      node.properties["decoding"] = "async";
    });
  };
}

export interface Heading {
  id: string;
  text: string;
  depth: number;
}

// What a page that names facts and uses the guide's and the mechanic's blocks carries.
export interface DirectiveOptions {
  facts: FactOptions;
  guide: GuideOptions;
  mechanic: MechanicOptions;
}

export interface RenderedMarkdown {
  html: string;
  headings: Heading[];
}

const HEADING_TAG = /^h([1-6])$/;

function collectHeadings(target: Heading[]) {
  return (tree: HastRoot): void => {
    visit(tree, "element", (node: Element) => {
      const match = HEADING_TAG.exec(node.tagName);
      if (match?.[1] === undefined) return;
      const id = typeof node.properties["id"] === "string" ? node.properties["id"] : "";
      target.push({ id, text: hastToString(node), depth: Number(match[1]) });
    });
  };
}

// Fenced blocks and code spans, which hold text as written.
const CODE = /(```[\s\S]*?```|~~~[\s\S]*?~~~|``[\s\S]*?``|`[^`]*`)/;

// A newton metre however written, `N*m` or `kN.m`, with a dot between its units, outside code.
function unitDots(source: string): string {
  return source
    .split(CODE)
    .map((part, at) => (at % 2 === 1 ? part : part.replace(/\b(k?N)[*.]m\b/g, "$1&#183;m")))
    .join("");
}

export async function renderMarkdown(
  source: string,
  links: WikiLinksOptions,
  schematic: SchematicOptions = defaultSchematicOptions(links.warnings),
  plant: PlantOptions = defaultPlantOptions(links.warnings),
  shape: ShapeOptions = defaultShapeOptions(links.warnings, null),
  roadmap: RoadmapOptions = defaultRoadmapOptions(links.warnings),
  images: ImageOptions = defaultImageOptions(),
  cite: CiteOptions | null = null,
  directives: DirectiveOptions | null = null
): Promise<RenderedMarkdown> {
  const headings: Heading[] = [];
  const page = `${links.key === "" ? links.section : `${links.section}/${links.key}`}: ${links.selfTitle ?? "page"}`;
  const file = await unified()
    .use(remarkParse)
    .use(remarkGfm)
    .use(remarkFrontmatter, ["yaml"])
    .use(remarkDirective)
    .use(remarkRestoreUnknownDirectives, { withFacts: directives !== null })
    .use(schematicDirective, schematic, page)
    .use(shapeDirective, shape, page)
    .use(roadmapDirective, roadmap)
    .use(plantDirective, plant, page)
    .use(guideDirectives, directives?.guide ?? null)
    .use(mechanicDirectives, directives?.mechanic ?? null)
    .use(machineDirectives, directives === null ? null : {})
    .use(factDirectives, directives?.facts ?? null)
    .use(remarkCite, cite)
    .use(wikiLinks, links)
    .use(remarkRehype, { allowDangerousHtml: true })
    .use(rehypeRaw)
    .use(rehypeSlug)
    .use(rehypeAutolinkHeadings, {
      behavior: "append",
      properties: (heading) => ({
        className: ["heading-anchor"],
        ariaLabel: `Link to ${hastToString(heading)}`,
        tabIndex: -1
      })
    })
    .use(autoLinks, links)
    .use(rehypeCallouts)
    .use(rehypeWikiImages, images, `${links.section}/${links.key === "" ? "" : `${links.key}/`}${links.selfTitle ?? "page"}`)
    .use(rehypeImageFigures)
    .use(rehypeLazyImages)
    .use(rehypeExternalLinks)
    .use(rehypeHighlight)
    .use(rehypeCodeLanguage)
    .use(() => collectHeadings(headings))
    .use(rehypeStringify, { allowDangerousHtml: true })
    .process(unitDots(source));

  return { html: String(file), headings };
}
