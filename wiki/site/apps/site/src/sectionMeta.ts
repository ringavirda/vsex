// Shared section labels and the preview section's development note, read by
// the header, the section homes and the breadcrumbs alike. The text itself
// lives in packages/content/src/strings.json.
import { STRINGS } from "@exwiki/content/strings";
import type { Section } from "@exwiki/content";

export interface SectionMeta {
  title: string;
  // The landing card's one sentence: fixed copy for the section as a whole,
  // not derived from any one key's Home page.
  blurb: string;
  note?: string;
}

export const SECTION_META: Record<Section, SectionMeta> = STRINGS.sections;

// The older mods by `section/key`, each with the mod that succeeds it and where that one is described.
export const SUCCESSORS: Record<string, { name: string; to: string }> = {
  "current/smex": { name: "Steel Industry Expanded", to: "/preview/planned/siex/" },
  "current/ppex": { name: "Iron Industry Expanded", to: "/current/iiex/" }
};

// The published older line by `section/key`: its pages stand behind the current mods' in a search.
export const OLDER_MODS: readonly string[] = ["current/smex", "current/ppex", "current/exlib", "modders/0.7"];

export const SECTION_ORDER: { section: Section; to: string }[] = [
  { section: "modders", to: "/modders/" },
  { section: "current", to: "/current/" },
  { section: "preview", to: "/preview/" }
];

export const HEADER_LINKS: { section: Section; to: string }[] = [...SECTION_ORDER, { section: "library", to: "/library/" }];
