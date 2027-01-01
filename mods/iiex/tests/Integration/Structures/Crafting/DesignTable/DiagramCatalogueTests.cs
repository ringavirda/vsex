using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using ImageSurface = Cairo.ImageSurface;

namespace IronIndustryExpanded.Tests;

/// <summary>The design table's category column, lists and uses, read from the diagrams' design attributes.</summary>
[Collection(ItemViewsCollection.Name)]
public class DiagramCatalogueTests(DiagramCatalogueTests.CatalogueWorld shared)
  : IClassFixture<DiagramCatalogueTests.CatalogueWorld>,
    IDisposable {
  /// <summary>The loaded game and its recipes, shared by every case.</summary>
  public sealed class CatalogueWorld : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    // The mod's start points the reader at the world's log, which fails a test on the warnings its
    // unregistered diagrams draw.
    public CatalogueWorld() => DiagramTypes.Logger = null;

    public void Dispose() => World.Dispose();
  }

  private const string Canal = "iiex:diagram-molten-canal";

  private readonly List<GridRecipe> _recipes = [];

  private IWorldAccessor World => shared.World.World;

  private static readonly PropertyInfo ReleaseOverride =
    typeof(ExReleases).GetProperty(
      "Override",
      BindingFlags.NonPublic | BindingFlags.Static
    )!;

  private readonly object? _priorOverride = ReleaseOverride.GetValue(null);

  public void Dispose() {
    ReleaseOverride.SetValue(null, _priorOverride);
    foreach (GridRecipe recipe in _recipes)
      World.GridRecipes.Remove(recipe);
    DiagramTypes.Logger = null;
  }

  private Item Diagram(string type, object? design = null) =>
    Diagram("test", type, design);

  private Item Diagram(string domain, string type, object? design) {
    string code = domain + ":diagram-" + type;
    Item item =
      World.GetItem(new AssetLocation(code)) ?? shared.World.RegisterItem(code);
    if (design != null)
      item.Attributes = new JsonObject(JObject.FromObject(new { design }));
    return item;
  }

  // Each fragment names a warning the test means to draw; any other fails it.
  private static RecordingLogger Listening(params string[] expected) {
    var logger = new RecordingLogger();
    foreach (string fragment in expected)
      logger.Expect(EnumLogType.Warning, fragment);
    DiagramTypes.Logger = logger;
    return logger;
  }

  internal static void LoadName(
    WindowRig rig,
    string domain,
    string key,
    string name
  ) {
    string path = Path.GetTempFileName();
    File.WriteAllText(path, new JObject { [key] = name }.ToString());
    rig.LoadLang(domain, path);
    File.Delete(path);
  }

  // Two add-ons with a trade of their own, one with a trade nobody has and one with no design. The shown
  // names order the trades against their codes.
  private (Item Fan, Item Kite, Item Unknown, Item None) Fixtures(WindowRig rig) {
    LoadName(rig, "fanblower", "diagramtrade-fans", "Zephyr fans");
    LoadName(rig, "kites", "diagramtrade-kites", "Aerial kites");
    return (
      Diagram("fanblower", "fan", new { trade = "fanblower:fans" }),
      Diagram("kites", "box", new { trade = "kites:kites" }),
      Diagram("oddmod", "widget", new { trade = "widgets" }),
      Diagram("baremod", "thing", null)
    );
  }

  private void Keyed(Item diagram, Block made, bool consume = false) {
    var stack = new ItemStack(made);
    var recipe = new GridRecipe {
      Name = new AssetLocation("iiex:test keyed " + _recipes.Count),
      Width = 1,
      Height = 1,
      Output = new CraftingRecipeIngredient { ResolvedItemStack = stack },
      Attributes = new JsonObject(
        JObject.FromObject(
          new { diagram = diagram.Code.ToString(), consumeDiagram = consume }
        )
      ),
    };
    World.GridRecipes.Add(recipe);
    _recipes.Add(recipe);
  }

  private static Block Made(string path, object attributes) {
    var block = TestBlocks.Configure(new Block(), "iiex:" + path, 61000);
    block.Attributes = new JsonObject(JObject.FromObject(attributes));
    return block;
  }

  private static WindowRig EnglishRig() {
    var rig = new WindowRig(1f, 800, 600);
    rig.LoadLang(
      "iiex",
      Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
    );
    return rig;
  }

  private Item Canal_() => World.GetItem(new AssetLocation(Canal));

  // Fails when the kind or systems are not read from the attribute: the canal is then an item with no system.
  [Fact]
  public void The_attribute_gives_kind_systems_and_stage() {
    Item canal = Canal_();

    Assert.Equal("set", DiagramTypes.Kind(World, canal));
    Assert.Equal(["molten"], DiagramTypes.Systems(World, canal));
    Assert.Equal(1, DiagramTypes.Stage(World, canal));
    Assert.Equal("casting", DiagramTypes.Trade(World, canal));
  }

  // Fails when the default kind is always item: a diagram whose recipe makes a layout block is not a multiblock.
  [Fact]
  public void A_type_with_no_kind_takes_it_from_its_recipes() {
    Item layout = Diagram("zz-layout");
    Keyed(layout, Made("zz-layout", new { multiblockLayout = new { } }));
    Item filler = Diagram("zz-filler");
    Keyed(filler, Made("zz-filler", new { fillerOffsets = new { } }));
    Item plain = Diagram("zz-plain");

    Assert.Equal("multiblock", DiagramTypes.Kind(World, layout));
    Assert.Equal("megablock", DiagramTypes.Kind(World, filler));
    Assert.Equal("item", DiagramTypes.Kind(World, plain));
  }

  // Fails when the default takes the first system given instead of none: a type with no design lists under a system.
  [Fact]
  public void A_type_with_no_design_has_no_system() {
    Item plain = Diagram("zz-none");

    Assert.Empty(DiagramTypes.Systems(World, plain));
    Assert.DoesNotContain(
      plain,
      DiagramTypes
        .SystemCodes.SelectMany(c =>
          DiagramCatalogue.Diagrams(World, new DiagramCategory(c, false))
        )
        .ToList()
    );
  }

  // Fails when the kind listing is dropped: a diagram with systems is found under its systems only.
  [Fact]
  public void A_type_lists_under_each_system_and_its_kind() {
    Item two = Diagram(
      "zz-two",
      new {
        trade = "pipes",
        kind = "set",
        systems = new[] { "molten", "steam" },
      }
    );

    foreach (string system in new[] { "molten", "steam" })
      Assert.Contains(
        two,
        DiagramCatalogue.Diagrams(World, new DiagramCategory(system, false))
      );
    Assert.Contains(
      two,
      DiagramCatalogue.Diagrams(World, new DiagramCategory("set", true))
    );
    Assert.DoesNotContain(
      two,
      DiagramCatalogue.Diagrams(World, new DiagramCategory("fire", false))
    );
    Assert.DoesNotContain(
      two,
      DiagramCatalogue.Diagrams(World, new DiagramCategory("item", true))
    );
  }

  // Fails when a shipped type loses its design: it lists under Other, and outside our trades.
  // Fails when a diagram lists under two trades: it is counted twice.
  [Fact]
  public void Every_loaded_diagram_has_exactly_one_trade() {
    List<Item> diagrams =
    [
      .. World.Items.Where(i =>
        RecipeDiagram.IsDiagram(i) && i.Code.Domain == "iiex"
      ),
    ];

    Assert.NotEmpty(diagrams);
    Assert.Empty(
      diagrams
        .Where(d =>
          DiagramTypes.TradeCodes.Count(t =>
            DiagramCatalogue.InTrade(World, t).Contains(d)
          ) != 1
        )
        .Select(d => d.Code.ToString())
    );
    Assert.Equal(
      diagrams.Count,
      DiagramTypes.TradeCodes.Sum(t =>
        DiagramCatalogue.InTrade(World, t).Count(d => d.Code.Domain == "iiex")
      )
    );
  }

  // Fails when another mod's trade is not listed, stands before ours, is ordered by code instead of shown
  // name, or Other is not last.
  [Fact]
  public void Another_mods_trade_is_listed_after_ours_by_name_then_Other() {
    using WindowRig rig = EnglishRig();
    var (fan, kite, unknown, none) = Fixtures(rig);

    IReadOnlyList<string> entries = DiagramCatalogue.Entries(World);

    Assert.Equal(
      [
        .. DiagramTypes.TradeCodes.Where(t =>
          DiagramCatalogue.InTrade(World, t).Count > 0
        ),
        "kites:kites",
        "fanblower:fans",
        "other",
      ],
      entries
    );
    Assert.Equal([fan], DiagramCatalogue.InTrade(World, "fanblower:fans"));
    Assert.Equal("Zephyr fans", DiagramCatalogue.TradeName("fanblower:fans"));
    Assert.Equal([kite], DiagramCatalogue.InTrade(World, "kites:kites"));
    Assert.Contains(unknown, DiagramCatalogue.InTrade(World, "other"));
    Assert.Contains(none, DiagramCatalogue.InTrade(World, "other"));
  }

  // Fails when a trade of ours is listed with no diagram loaded in it, or its place is by a name in the code.
  [Fact]
  public void A_trade_with_no_diagram_is_not_listed() {
    foreach (string empty in DiagramTypes.TradeCodes) {
      List<Item> diagrams =
      [
        .. World.Items.Where(i =>
          RecipeDiagram.IsDiagram(i) && DiagramTypes.Trade(World, i) != empty
        ),
      ];
      ICoreAPI api = World.Api;
      var world = Substitute.For<IWorldAccessor>();
      world.Api.Returns(api);
      world.Items.Returns(diagrams);

      IReadOnlyList<string> entries = DiagramCatalogue.Entries(world);

      Assert.DoesNotContain(empty, entries);
      Assert.All(
        entries,
        t => Assert.NotEmpty(DiagramCatalogue.InTrade(World, t))
      );
    }
  }

  // Fails when a missing or unknown trade is dropped silently, the report leaves out the item or the field,
  // or it is repeated at every read.
  [Fact]
  public void A_missing_or_unknown_trade_is_reported_once() {
    RecordingLogger logger = Listening(
      "diagram-quiet",
      "diagram-cog",
      "diagram-stageonly",
      "diagram-half"
    );
    Item missing = Diagram("baremod", "quiet", null);
    Item unknown = Diagram("oddmod", "cog", new { trade = "cogs" });
    Item tradeless = Diagram("oddmod", "stageonly", new { stage = 2 });
    Item halved = Diagram("oddmod", "half", new { trade = "oddmod:" });

    foreach (Item item in new[] { missing, unknown, tradeless, halved }) {
      Assert.Equal("other", DiagramTypes.Trade(World, item));
      Assert.Equal("other", DiagramTypes.Trade(World, item));
    }

    Assert.Equal(
      [
        "[iiex] diagram baremod:diagram-quiet has no 'design' attribute; listed under Other.",
        "[iiex] diagram oddmod:diagram-cog: design.trade 'cogs' is no trade; listed under Other.",
        "[iiex] diagram oddmod:diagram-stageonly: design.trade '' is no trade; listed under Other.",
        "[iiex] diagram oddmod:diagram-half: design.trade 'oddmod:' is no trade; listed under Other.",
      ],
      logger.Warnings
    );
  }

  // Fails when our own domain before a trade makes it a foreign one, or an unknown name of ours is kept.
  [Fact]
  public void Our_trades_may_carry_our_domain() {
    RecordingLogger logger = Listening("diagram-sail");

    Assert.Equal(
      "power",
      DiagramTypes.Trade(
        World,
        Diagram("oddmod", "shaft", new { trade = "iiex:power" })
      )
    );
    Assert.Equal(
      "other",
      DiagramTypes.Trade(
        World,
        Diagram("oddmod", "sail", new { trade = "iiex:sails" })
      )
    );
    Assert.Single(logger.Warnings);
  }

  // Fails when the stage sort is reversed or dropped: the canal (stage 1) is not first and the diagrams no
  // stage needs are not last.
  [Fact]
  public void A_trade_lists_by_stage_then_by_name() {
    IReadOnlyList<Item> casting = DiagramCatalogue.InTrade(World, "casting");
    List<int> stages = [.. casting.Select(d => DiagramTypes.Stage(World, d))];

    Assert.Equal(stages.Order(), stages);
    Assert.Equal(Canal, casting[0].Code.ToString());
    Assert.Equal(int.MaxValue, stages[^1]);
    Assert.Contains(stages, s => s == 3);
    var sameStage = casting
      .Where(d => DiagramTypes.Stage(World, d) == 3)
      .Select(d => new ItemStack(d).GetName())
      .ToList();
    Assert.Equal(
      sameStage.Order(StringComparer.CurrentCultureIgnoreCase),
      sameStage
    );
  }

  // Fails when the search is limited to one trade, or to our trades: a diagram outside them is not found by name.
  // Fails when the match is case sensitive: an upper-case name finds nothing.
  [Fact]
  public void Search_matches_names_across_trades() {
    using WindowRig rig = EnglishRig();
    Fixtures(rig);
    foreach (string trade in DiagramCatalogue.Entries(World)) {
      Item diagram = DiagramCatalogue.InTrade(World, trade)[0];

      IReadOnlyList<Item> hits = new DiagramSearch(World).Find(
        new ItemStack(diagram).GetName().ToUpperInvariant()
      );

      Assert.Contains(diagram, hits);
    }
    Assert.Equal(
      World.Items.Count(RecipeDiagram.IsDiagram),
      new DiagramSearch(World).Find(" ").Count
    );
  }

  // Fails when the search reads the diagrams' own names alone, or a part of the drilling machine, the puddling
  // furnace or the shaper is carved under another machine's diagram alone.
  [Theory]
  [InlineData(
    "sole plate pattern",
    "drillingpress,furnace-puddlinghearth,lathe,mpenergy-takeoff"
  )]
  [InlineData("handwheel", "mpenergy-breastwheel,pipe-fittings")]
  [InlineData("coupling box", "mpenergy-disengagingcoupling,mpenergy-takeoff")]
  [InlineData("SLIDE PATTERN", "lathe,shaper")]
  [InlineData("riveted tuyere", "furnace-blast,furnace-cupola")]
  [InlineData("tuyere core box", "furnace-blast,furnace-cupola")]
  public void Search_finds_a_diagram_by_what_it_makes(string text, string types) {
    using WindowRig rig = EnglishRig();

    Assert.Equal(
      types.Split(','),
      new DiagramSearch(World)
        .Find(text)
        .Select(d => d.Variant["type"])
        .Order(StringComparer.Ordinal)
    );
  }

  // Fails when a recipe that takes the diagram as an ingredient is not read, or a withheld product is.
  // Fails when the names are read again at a search: a product added later is found.
  [Fact]
  public void Search_reads_the_shipped_products_once() {
    using WindowRig rig = EnglishRig();
    ReleaseOverride.SetValue(null, "alpha");
    Item canal = Canal_();
    Item withheld = World.Items.First(i =>
      i?.Code != null && ExReleases.WithheldCodes.Contains(i.Code.ToString())
    );
    Item casting = World.GetItem(new AssetLocation("iiex:castslide"));
    var hidden = new GridRecipe {
      Output = new CraftingRecipeIngredient {
        ResolvedItemStack = new ItemStack(withheld),
      },
      ResolvedIngredients =
      [
        new CraftingRecipeIngredient { Code = canal.Code },
      ],
    };
    var shown = new GridRecipe {
      Output = new CraftingRecipeIngredient {
        ResolvedItemStack = new ItemStack(casting),
      },
      ResolvedIngredients =
      [
        null!,
        new CraftingRecipeIngredient { Code = canal.Code },
      ],
    };
    var before = new DiagramSearch(World);
    foreach (GridRecipe recipe in new[] { hidden, shown }) {
      World.GridRecipes.Add(recipe);
      _recipes.Add(recipe);
    }
    var after = new DiagramSearch(World);

    Assert.DoesNotContain(canal, before.Find("slide casting"));
    Assert.Contains(canal, after.Find("slide casting"));
    Assert.DoesNotContain(canal, after.Find(new ItemStack(withheld).GetName()));
  }

  // Fails when a diagram is listed by the casting trade for its kind of casting instead of by what first spends it.
  [Theory]
  [InlineData("item-stock", "forming", 7)]
  [InlineData("bellyhelve", "forming", 5)]
  [InlineData("furnace-hollowfire", "furnaces", 7)]
  [InlineData("furnace-hollowfireair", "furnaces", 7)]
  [InlineData("smokestack", "furnaces", 7)]
  [InlineData("ore-beddingfloor", "furnaces", 3)]
  [InlineData("item-gearblank", "power", 4)]
  [InlineData("bearing-plain", "power", 4)]
  [InlineData("item-column", "casting", int.MaxValue)]
  public void A_diagram_stands_where_its_products_are_first_spent(
    string type,
    string trade,
    int stage
  ) {
    Item diagram = World.GetItem(new AssetLocation("iiex:diagram-" + type));

    Assert.Equal(trade, DiagramTypes.Trade(World, diagram));
    Assert.Equal(stage, DiagramTypes.Stage(World, diagram));
  }

  // Fails when item-rollersgrooved-top is left out of SchematicTypes: the diagram item is not loaded.
  // Fails when a schematic's design is removed: it lists under Other.
  [Fact]
  public void Roller_schematics_are_drafted_at_the_table() {
    foreach (
      string type in new[]
      {
        "rollersflat-top",
        "rollersflat-bottom",
        "rollersgrooved-top",
        "rollersgrooved-bottom",
        "rollersflatwide",
      }
    ) {
      Item diagram = World.GetItem(
        new AssetLocation("iiex:diagram-item-" + type)
      );

      Assert.NotNull(diagram);
      Assert.Equal("item", DiagramTypes.Kind(World, diagram));
      Assert.Equal("forming", DiagramTypes.Trade(World, diagram));
    }
  }

  // Fails when the station grouping is dropped: the canal's products are not under the bench.
  // Fails when Uses lists a product per variant: the canal then has sixty-four tiles, not eight.
  [Fact]
  public void Uses_lists_bench_recipes_under_the_bench() {
    using WindowRig rig = EnglishRig();
    Item canal = Canal_();

    IReadOnlyList<DiagramProducts> uses = DiagramCatalogue.Uses(World, canal);

    DiagramProducts bench = Assert.Single(uses, u => u.Station != null);
    Assert.StartsWith("crafting-workbench", bench.Station!.Code.Path);
    Assert.Equal(7, bench.Products.Count);
    Assert.Equal(56, bench.Products.Sum(layout => layout.Count));
    Assert.All(
      bench.Products.SelectMany(layout => layout),
      p => Assert.Contains("canal", p.Collectible.Code.Path)
    );
  }

  // Fails when DiagramCatalogue stops dropping recipes whose product the release withholds: the alpha lists a
  // later-release pattern. Fails when it drops by a blanket rule: the later release stops listing it.
  [Fact]
  public void Uses_leaves_out_a_product_the_release_withholds() {
    ExReleases.Declare("iiex", "alpha", ["alpha", "later"]);
    ReleaseOverride.SetValue(null, "alpha");
    string withheld = ExReleases
      .WithheldCodes.Where(c =>
        c.StartsWith("iiex:pattern-castbreastwheellarge")
      )
      .Order()
      .First();
    Assert.True(
      IiexReleases.LaterCodes.Any(w =>
        Vintagestory.API.Util.WildcardUtil.Match(w, withheld["iiex:".Length..])
      )
    );
    Item diagram = Diagram("zz-withheld");
    Keyed(diagram, Made(withheld["iiex:".Length..], new { }));

    Assert.Empty(DiagramCatalogue.Uses(World, diagram));
    Assert.Equal(
      DiagramFate.Kept,
      DiagramCatalogue.KeptOrSpent(World, diagram)
    );

    ReleaseOverride.SetValue(null, "later");

    DiagramProducts later = Assert.Single(
      DiagramCatalogue.Uses(World, diagram)
    );
    Assert.Equal(
      withheld,
      Assert.Single(Assert.Single(later.Products)).Collectible.Code.ToString()
    );
  }

  // Fails when the ingredient's IsTool is ignored: a tool-held diagram in the hand grid reads as spent.
  // Fails when the flag is inverted: a spent diagram reads as kept and the shipped canal as spent.
  [Fact]
  public void Kept_or_spent_follows_consumeDiagram() {
    Block block = Made("zz-product", new { });
    Item spent = Diagram("zz-spent");
    Keyed(spent, block, consume: true);
    Item both = Diagram("zz-both");
    Keyed(both, block, consume: true);
    Keyed(both, block);

    Assert.Equal(
      DiagramFate.Kept,
      DiagramCatalogue.KeptOrSpent(World, Canal_())
    );
    Assert.Equal(
      DiagramFate.Kept,
      DiagramCatalogue.KeptOrSpent(
        World,
        World.GetItem(new AssetLocation("iiex:diagram-mpenergy-flywheel"))
      )
    );
    Assert.Equal(DiagramFate.Spent, DiagramCatalogue.KeptOrSpent(World, spent));
    Assert.Equal(DiagramFate.Both, DiagramCatalogue.KeptOrSpent(World, both));
  }

  // Fails when one insignia png is deleted: that system has no mark.
  [Fact]
  public void Every_system_has_its_insignia() {
    string folder = Path.Combine(
      RepoPaths.Assets("iiex"),
      "textures",
      "gui",
      "diagram",
      "insignia"
    );

    Assert.All(
      DiagramTypes.SystemCodes,
      s => Assert.True(File.Exists(Path.Combine(folder, s + ".png")), s)
    );
  }

  // Fails when a pattern diagram of an item-* type carries a system again, so it lists under that system as well as
  // under its kind (mutant: "molten" put on any item-* entry of DiagramItemDefinitions.Designs).
  [Fact]
  public void Pattern_diagrams_list_under_their_kind_only() {
    List<Item> patterns =
    [
      .. World.Items.Where(i =>
        i?.Code?.Domain == "iiex" && i.Code.Path.StartsWith("diagram-item-")
      ),
    ];

    Assert.NotEmpty(patterns);
    Assert.All(
      patterns,
      p => {
        Assert.Equal("item", DiagramTypes.Kind(World, p));
        Assert.Empty(DiagramTypes.Systems(World, p));
      }
    );
  }

  // Fails when the code check is removed: an unknown system stays in the list and an unknown kind is kept.
  [Fact]
  public void An_unknown_code_is_dropped() {
    RecordingLogger logger = Listening("design.kind", "design.systems");
    Item odd = Diagram(
      "zz-odd",
      new {
        trade = "pipes",
        kind = "banana",
        systems = new[] { "molten", "bogus" },
      }
    );

    Assert.Equal(["molten"], DiagramTypes.Systems(World, odd));
    Assert.Equal("item", DiagramTypes.Kind(World, odd));
    Assert.Equal(
      [
        "[iiex] diagram test:diagram-zz-odd: design.kind 'banana' is unknown; using item.",
        "[iiex] diagram test:diagram-zz-odd: design.systems 'bogus' is unknown; dropped.",
      ],
      logger.Warnings
    );
  }
}

/// <summary>The design table's window with another mod's trade and a diagram under Other, over a world
/// of its own.</summary>
[Collection(ItemViewsCollection.Name)]
public class DesignTableTradesTests(DiagramCatalogueTests.CatalogueWorld shared)
  : IClassFixture<DiagramCatalogueTests.CatalogueWorld> {
  // Fails when another mod's trade has no row or no insignia from its own domain, the column needs a scroll for
  // nine trades, or the chosen diagram of that trade does not open its row.
  [Fact]
  public void The_table_shows_nine_trades() {
    IWorldAccessor world = shared.World.World;
    Item fan = shared.World.RegisterItem("fanblower:diagram-fan");
    fan.Attributes = new JsonObject(
      JObject.FromObject(new { design = new { trade = "fanblower:fans" } })
    );
    fan.Variant = new(new Dictionary<string, string> { ["type"] = "fan" });
    shared.World.RegisterItem("baremod:diagram-thing");
    using WindowRig rig = WindowTestRig.Open(world, 1f, "en", (_, _) => { });
    DiagramCatalogueTests.LoadName(
      rig,
      "fanblower",
      "diagramtrade-fans",
      "Fans and blowers"
    );
    DiagramCatalogueTests.LoadName(
      rig,
      "fanblower",
      "item-diagram-fan",
      "Fan diagram"
    );
    DiagramCatalogueTests.LoadName(
      rig,
      "fanblower",
      "diagramdesc-fan",
      "Plans a fan blower."
    );

    var mark = new AssetLocation(
      "fanblower:textures/gui/diagram/insignia/trade/fans.png"
    );
    rig.Api.Assets.Exists(mark).Returns(true);
    rig.Api.Render.GetOrLoadTexture(mark)
      .Returns(_ => {
        using var png = new ImageSurface(
          Path.Combine(
            Path.GetDirectoryName(WindowTestRig.InsigniaFile("fans"))!,
            "..",
            "air.png"
          )
        );
        return rig.Api.Gui.LoadCairoTexture(png, false);
      });

    var dialog = new GuiDialogDesignTable(
      "Drawing Table",
      new DummyInventory(rig.Api, 3),
      new BlockPos(0, 1, 0),
      rig.Api,
      fan.Code.ToShortString()
    );
    var pane = (DiagramCategoryPane)dialog.SingleComposer["categories"];

    Assert.Equal(9, DiagramCatalogue.Entries(world).Count);
    Assert.Equal(7, pane.Selected);
    Assert.True(pane.TotalHeight <= (float)pane.Bounds.InnerHeight);
    Assert.Empty(WindowLayout.Check(dialog.SingleComposer));
    using WindowFrame frame = rig.Render(dialog);
    if (Environment.GetEnvironmentVariable("EXMOD_WINDOW_OUT") is { } folder)
      frame.Save(Path.Combine(folder, "designtable-nine-trades.png"));

    double left = pane.Bounds.renderX - frame.OriginX;
    double top = pane.Bounds.renderY - frame.OriginY;
    double row = ElementBounds.scaled(DiagramCategoryPane.CellHeight);
    List<int> marked =
    [
      .. frame
        .Draws.Where(d =>
          d.Kind == "texture"
          && Math.Abs(d.X - (left + ElementBounds.scaled(3))) < 0.01
          && Math.Abs(
            d.Width - ElementBounds.scaled(DiagramCategoryPane.InsigniaSize)
          ) < 0.01
        )
        .Select(d => (int)((d.Y - top) / row))
        .Order(),
    ];
    Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], marked);
  }
}
