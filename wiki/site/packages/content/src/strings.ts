// Every user-facing label the site and the content build hold in code, read
// from strings.json so an owner edits one file instead of hunting through
// components and generators for the text they want to change.
import raw from "./strings.json" with { type: "json" };

export interface SectionStrings {
  title: string;
  blurb: string;
  note?: string;
}

export interface Strings {
  sections: {
    modders: SectionStrings;
    current: SectionStrings;
    preview: SectionStrings;
    library: SectionStrings;
  };
  // The preview section's two groups: the planned mods, and the later parts of the released one.
  planned: {
    title: string;
    intro: string;
    later: string;
  };
  kinds: {
    planned: string;
    mechanic: string;
    structure: string;
    megablock: string;
    block: string;
    item: string;
    book: string;
    note: string;
    library: string;
    design: string;
  };
  tabs: {
    wiki: string;
    guides: string;
    design: string;
  };
  pageTable: {
    tabs: {
      guide: string;
      machines: string;
      stations: string;
      parts: string;
      materials: string;
      mechanics: string;
      design: string;
      library: string;
    };
    kinds: {
      guide: string;
      machine: string;
      station: string;
      part: string;
      material: string;
    };
    cards: {
      guide: string;
      machines: string;
      stations: string;
      parts: string;
      materials: string;
      mechanics: string;
      design: string;
    };
    map: {
      strip: string;
      releases: string;
      page: string;
      pages: string;
    };
    library: {
      intro: string;
      none: string;
      all: string;
    };
  };
  groups: {
    start: string;
    other: string;
    guides: string;
    design: string;
    foundations: string;
    overview: string;
    processes: string;
    machines: string;
    mechanics: string;
    structures: string;
    megablocks: string;
    blocks: string;
    items: string;
    partOf: string;
    madeBy: string;
    drives: string;
    drivenBy: string;
    usedIn: string;
    books: string;
    notes: string;
    citedBy: string;
    otherSources: string;
  };
  ui: {
    showAll: string;
    notFoundTitle: string;
    notFoundBack: string;
    editPage: string;
    commentDesign: string;
    contents: string;
    onThisPage: string;
    filterPages: string;
    previous: string;
    next: string;
    cell: string;
    cells: string;
    heroTitle: string;
    heroLine: string;
    brand: string;
  };
  search: {
    placeholder: string;
    scope: string;
    everything: string;
    count: string;
    none: string;
    more: string;
  };
  later: {
    line: string;
    link: string;
  };
  // The release line under a mod's title.
  release: {
    testing: string;
    download: string;
    version: string;
    needs: string;
    and: string;
    game: string;
  };
  front: {
    mascotAlt: string;
    startTitle: string;
    startText: string;
    startLink: string;
    roadmapLink: string;
    serverLink: string;
    lookTitle: string;
    lookText: string;
    lookLink: string;
    whyTitle: string;
    whyText: string;
    whyLibrary: string;
    whyDesign: string;
    lookSearch: string;
    lookSearchLabel: string;
    // A mod's line on its tiles, by `section/key`, in place of its home's first sentence.
    lines: Record<string, string>;
    // `{mod}` is the successor's name.
    successor: string;
    tags: Record<string, string>;
    modders: string;
  };
  designPage: {
    lead: string;
    compare: string;
    point: string;
    book: string;
    game: string;
    same: string;
    changed: string;
    leftOut: string;
  };
  guidePage: {
    need: string;
    have: string;
    wrong: string;
    good: string;
    // `{n}` is a step's number and `{m}` how many steps the guide has.
    stepOf: string;
    allSteps: string;
    // The accessible name of the bar and of the grid of steps.
    stepsLabel: string;
    previousStep: string;
    nextStep: string;
    previous: string;
    next: string;
    // `{n}` is the guide page's step and `{title}` its title.
    from: string;
    feeds: string;
    keys: Record<string, string>;
  };
  machinePage: {
    jump: { before: string; build: string; run: string; makes: string; wrong: string; numbers: string };
    before: string;
    build: string;
    craft: string;
    // `{name}` is the station's name.
    benchCaption: string;
    ways: string;
    waysElsewhere: string;
    buildIntro: string;
    run: string;
    wrong: string;
    makes: string;
    numbers: string;
    size: string;
    blocks: string;
    // `{n}` is the stage's place among the built ones.
    stage: string;
    kept: string;
    // `{from}` is what a charge takes, `{bed}` what the furnace holds under it.
    bed: string;
    // `{n}` is a count of hits, of seconds or of degrees Celsius; `{gaps}` the roll gaps in order.
    hits: string;
    hit: string;
    // The tool of a step worked with an empty hand.
    bareHands: string;
    seconds: string;
    passes: string;
    heat: string;
    makesHead: { makes: string; from: string; work: string };
    byproduct: string;
    byproducts: string;
    otherParts: string;
  };
  libraryPage: {
    figures: string;
    uses: string;
    page: string;
    says: string;
    does: string;
  };
  part: {
    how: string;
    showWhole: string;
    showOwn: string;
    takes: string;
    usedIn: string;
    wrong: string;
    hand: string;
    machine: string;
    kept: string;
    bed: string;
    loop: string;
    folded: string;
    foldedOne: string;
    hits: string;
    hit: string;
    bareHands: string;
    liquidMetal: string;
    blockMark: string;
    seconds: string;
    passes: string;
    heat: string;
    per: string;
    any: string;
    kinds: { colour: string; wood: string; metal: string; tier: string; variant: string };
    ofOne: string;
    everything: string;
    scroll: string;
    members: string;
    heatNeeded: string;
    viaHand: string;
    viaAt: string;
    makes: string;
    stack: string;
    code: string;
    more: string;
    tackleName: string;
    tackleCode: string;
    tackleUsed: string;
    tackleWays: string;
  };
  plant: {
    play: string;
    pause: string;
    time: string;
    steady: string;
    minutes: string;
    seconds: string;
    legend: {
      spacing: string;
      arrow: string;
      stateSample: string;
      state: string;
      media: Record<string, string>;
    };
  };
}

export const STRINGS: Strings = raw;
