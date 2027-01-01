using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The wiki's route, value and release files: the ways the bill engine knows for iiex's items, every one of
/// them, and that the committed files are what the tree writes.</summary>
[Collection(ItemViewsCollection.Name)]
public class WikiRoutesGuards(
  ITestOutputHelper output,
  WikiRoutesGuards.Loaded loaded
) : IClassFixture<WikiRoutesGuards.Loaded> {
  /// <summary>One load of the game with its recipes received, and the routes built from it, each made on first
  /// use; the tests only read them.</summary>
  public sealed class Loaded : IDisposable {
    private readonly Lazy<TestWorld> _world;
    private readonly Lazy<JObject> _routes;

    public Loaded() {
      _world = new(() => {
        TestWorld world = CraftWalkGuards.LoadWithRecipes();
        world.ReceiveRecipes();
        return world;
      });
      _routes = new(() => BuildRoutes(_world.Value));
    }

    public TestWorld World => _world.Value;

    public JObject Routes => _routes.Value;

    public void Dispose() {
      if (!_world.IsValueCreated)
        return;
      _world.Value.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private const string Mod = "iiex";
  private const string Slag = "iiex:slag";
  private const string TapCinder =
    "iiex:" + FettleItemDefinitions.TapCinderCode;

  // Slag units one slag item is chipped from: MoltenChisel.BuildRecovery's units per bit.
  private const int UnitsPerSlag = 5;

  // Laid items in the bed the burden step shows: enough that the lime is more than one.
  private const int BurdenBed = 60;

  /// <summary>The codes that have fewer steps making them than they must.</summary>
  /// <param name="routes">The routes file.</param>
  /// <param name="ways">Full code to the number of steps that must make it.</param>
  /// <returns>One line for each short code; empty when every code has its steps.</returns>
  public static IReadOnlyList<string> Short(
    JObject routes,
    IReadOnlyDictionary<string, int> ways
  ) =>
    [
      .. ways.Select(w =>
          (w.Key, Have: Making(routes, w.Key).Count(), Need: w.Value)
        )
        .Where(w => w.Have < w.Need)
        .Select(w => $"{w.Key}: {w.Have} of {w.Need} ways exported"),
    ];

  private static IEnumerable<JObject> Making(JObject routes, string code) =>
    ((JArray)routes["steps"]!)
      .Cast<JObject>()
      .Where(s => (string?)s["makes"]!["code"] == code);

  private static IEnumerable<string> Codes(JObject step) =>
    new[] { (string)step["makes"]!["code"]! }
      .Concat(((JArray)step["takes"]!).Select(t => (string)t["code"]!))
      .Concat(step["station"] is { } st ? [(string)st!] : []);

  private static IEnumerable<string> StationsOf(JObject routes, string code) =>
    Making(routes, code).Select(s => (string?)s["station"] ?? "hand");

  // The withheld patterns name iiex codes: a game code of the same path ships.
  private static bool IsLater(string code) =>
    IiexReleases.LaterCodes.Any(w =>
      WildcardUtil.Match(new AssetLocation(Mod, w), new AssetLocation(code))
    );

  // A mirrored hand drops and picks as its drawn hand, so no player holds it.
  private static bool IsMirroredHand(IWorldAccessor world, string code) =>
    world.GetBlock(new AssetLocation(code)) is { } block
    && block.GetBehavior<BlockBehaviorExSideChoice>()?.DrawnHand(world)
      is { } drawn
    && drawn != block;

  private JObject Routes => loaded.Routes;

  private static JObject BuildRoutes(TestWorld world) {
    Dictionary<string, string> lang = Lang();
    JObject routes = WikiRoutesExport.Build(
      world.World,
      Mod,
      code => IsLater(code) || IsMirroredHand(world.World, code),
      edge => PourHeat(world.World, edge),
      code => NameOf(lang, code)
    );
    AddFurnaces(routes, world.World, lang);
    MarkFeeds(routes);
    Premise.NotEmpty((JArray)routes["steps"]!, "wiki route steps");
    return routes;
  }

  // A piece the mill takes in is its work item, still between the rolls and never a product.
  private static void MarkFeeds(JObject routes) {
    foreach (JObject step in ((JArray)routes["steps"]!).Cast<JObject>()) {
      JToken[] takes = [.. (JArray)step["takes"]!];
      if (
        takes.Length == 1
        && StockFormRegistry.Shared.EntersAs((string)takes[0]["code"]!)
          == (string)step["makes"]!["code"]!
      )
        step["feed"] = true;
    }
  }

  // The furnaces' work is no bill edge: each of these takes its counts from the constants of the bill that works
  // the furnace out, for one full box of metal on a bed of one full box of coke, one round at the charging door or one bed.
  private static void AddFurnaces(
    JObject routes,
    IWorldAccessor world,
    Dictionary<string, string> lang
  ) {
    var steps = (JArray)routes["steps"]!;
    var names = (JObject)routes["names"]!;
    string[] replaced =
    [
      CupolaBill.CastIron,
      "iiex:hearthmetal-pigiron",
      BlastFurnaceBill.Burden,
      BloomeryBill.Ball,
      Slag,
      TapCinder,
    ];
    foreach (
      JToken old in steps
        .Where(s => replaced.Contains((string)s["makes"]!["code"]!))
        .ToArray()
    )
      old.Remove();

    double pigs = Math.Floor(
      (double)ItemChargingBox.MetalMeasure / ItemPig.PigUnits
    );
    double charged = pigs * ItemPig.PigUnits;
    double cast =
      charged
      * IiexValues.CupolaCastIronPerMeltCycle
      / IiexValues.CupolaBlastMixPerMeltCycle;
    JObject melt = Furnace(
      "melt-castiron",
      CupolaBill.CastIron,
      Math.Floor(Math.Round(cast, 3)),
      "iiex:furnace-cupolahearth-*",
      [(CupolaBill.Pig, pigs), (CupolaBill.Coke, ItemChargingBox.ItemMeasure)],
      (int)IiexValues.CupolaCastIronMeltingPoint
    );
    melt["takes"]![1]!["bed"] = true;
    steps.Add(melt);

    double lime = Math.Round(BurdenBed * IiexValues.BfDefaultFluxFrac);
    steps.Add(
      Furnace(
        "burden",
        BlastFurnaceBill.Burden,
        BurdenBed / IiexValues.BurdenLaidItemsPerItem,
        "iiex:ore-beddingfloor-*",
        [
          (FettleItemDefinitions.CrushedOre, BurdenBed - lime),
          (BlastFurnaceBill.CrushedLimestone, lime),
        ],
        null,
        "hand"
      )
    );
    foreach (
      (string code, float slagPerOre) in new[]
      {
        (CupolaBill.Coke, IiexValues.BfSlagPerOreUnit),
        (BloomeryBill.Charcoal, IiexValues.BfSlagPerOreUnitCharcoal),
      }
    ) {
      string by = code[(code.IndexOf(':') + 1)..];
      double burden =
        BlockEntityTunnelDoor.BurdenBoxesFor(code)
        * ItemChargingBox.ItemMeasure;
      double laid = burden * IiexValues.BurdenLaidItemsPerItem;
      double ore = laid - Math.Round(laid * IiexValues.BfDefaultFluxFrac);
      (string, double)[] round =
      [
        (BlastFurnaceBill.Burden, burden),
        (
          code,
          BlockEntityTunnelDoor.CokeBoxesPerRound * ItemChargingBox.ItemMeasure
        ),
      ];
      steps.Add(
        Furnace(
          "smelt-pig-" + by,
          "iiex:hearthmetal-pigiron",
          Math.Floor(ore * IiexValues.BfIronPerOreUnit),
          "iiex:furnace-coldblasthearth-*",
          round,
          null
        )
      );
      steps.Add(
        Furnace(
          "slag-" + by,
          Slag,
          Math.Floor(ore * slagPerOre / UnitsPerSlag),
          "iiex:furnace-coldblasthearth-*",
          round,
          null
        )
      );
    }
    steps.Add(
      Furnace(
        "tapcinder",
        TapCinder,
        IiexValues.PuddlingCinderPerHeat,
        "iiex:furnace-puddlinghearth-*",
        [(CupolaBill.Pig, PuddlingHearthLayout.PigCapacity)],
        null
      )
    );

    const double perHeat =
      (double)PuddlingHearthLayout.PigCapacity
      * ItemPig.PigUnits
      / WroughtBallItemDefinitions.BallUnits;
    steps.Add(
      Furnace(
        "puddle-ball",
        BloomeryBill.Ball,
        perHeat,
        "iiex:furnace-puddlinghearth-*",
        [
          (CupolaBill.Pig, PuddlingHearthLayout.PigCapacity),
          (BloomeryBill.Fettle, FettleItemDefinitions.PerBed),
        ],
        null
      )
    );
    foreach (
      string code in steps
        .Cast<JObject>()
        .SelectMany(Codes)
        .Where(c => !c.Contains('*') && names[c] == null)
    )
      if (NameOf(lang, code) is { } name)
        names[code] = name;
    routes["names"] = new JObject(
      names.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
    );
  }

  private static JToken Number(double value) =>
    value == Math.Floor(value) ? new JValue((long)value) : new JValue(value);

  private static JObject Furnace(
    string id,
    string makes,
    double count,
    string station,
    (string Code, double Count)[] takes,
    int? heat,
    string mode = "machine"
  ) {
    var step = new JObject {
      ["id"] = id,
      ["makes"] = new JObject { ["code"] = makes, ["count"] = Number(count) },
      ["takes"] = new JArray(
        takes.Select(t => new JObject {
          ["code"] = t.Code,
          ["count"] = Number(t.Count),
        })
      ),
      ["station"] = station,
      ["mode"] = mode,
    };
    if (heat != null)
      step["heat"] = heat;
    return step;
  }

  private static int? PourHeat(IWorldAccessor world, BillEdge edge) =>
    edge.Source != "iiex:casting"
      ? null
      : edge
        .Inputs.Where(i => i.Use == BillUse.Kept)
        .SelectMany(i =>
          CastingWork.SpecsOf(
            (CollectibleObject?)world.GetItem(new AssetLocation(i.Code))
              ?? world.GetBlock(new AssetLocation(i.Code))
          )
        )
        .Select(s => (int?)s.MinPourTemp)
        .FirstOrDefault(t => t > 0);

  private static Dictionary<string, string> Lang() {
    var lang = new Dictionary<string, string>();
    string install = VsAssemblyResolver.InstallPath!;
    foreach (
      string file in new[]
      {
        Path.Combine(install, "assets", "survival", "lang", "en.json"),
        Path.Combine(install, "assets", "game", "lang", "en.json"),
        Path.Combine(RepoPaths.Assets("exlib"), "lang", "en.json"),
        Path.Combine(RepoPaths.Assets(Mod), "lang", "en.json"),
      }.Where(File.Exists)
    )
      foreach (JProperty p in JObject.Parse(File.ReadAllText(file)).Properties())
        lang[p.Name] = (string)p.Value!;
    return lang;
  }

  private static string? NameOf(Dictionary<string, string> lang, string code) {
    string path = new AssetLocation(code).Path;
    if (
      path.StartsWith("hearthmetal-", StringComparison.Ordinal)
      && (
        lang.GetValueOrDefault("metal-" + path["hearthmetal-".Length..])
        ?? lang.GetValueOrDefault("material-" + path["hearthmetal-".Length..])
      )
        is { } metal
    )
      return "Liquid " + metal.ToLowerInvariant();
    foreach (string prefix in new[] { "item", "block" }) {
      if (lang.TryGetValue($"{prefix}-{path}", out string? exact))
        return exact;
      string head = prefix + "-";
      foreach ((string key, string value) in lang)
        if (
          key.StartsWith(head, StringComparison.Ordinal)
          && key.Contains('*')
          && WildcardUtil.Match(key[head.Length..], path)
        )
          return value;
    }
    return null;
  }

  // Fails when a file the wiki reads differs from what the tree writes (mutant: a step of routes.json edited).
  [Fact]
  public void The_committed_files_are_what_the_tree_writes() {
    Assert.Null(
      WikiRoutesExport.Check(
        WikiRoutesExport.PathOf(Mod, "routes.json"),
        Routes
      )
    );
    Assert.Null(
      WikiRoutesExport.Check(
        WikiRoutesExport.PathOf(Mod, "values.json"),
        Values()
      )
    );
    Assert.Null(
      WikiRoutesExport.Check(
        WikiRoutesExport.PathOf(Mod, "releases.json"),
        new JObject { ["later"] = new JArray(IiexReleases.LaterCodes) }
      )
    );
  }

  private static JObject Values() {
    var config = new IiexConfig();
    var values = new JObject();
    foreach (
      PropertyInfo p in typeof(IiexConfig)
        .GetProperties()
        .Where(p =>
          p.PropertyType == typeof(float)
          || p.PropertyType == typeof(int)
          || p.PropertyType == typeof(double)
        )
        .OrderBy(p => p.Name, StringComparer.Ordinal)
    )
      values[p.Name] = Number(
        p.PropertyType == typeof(float)
          ? Math.Round((float)p.GetValue(config)!, 4)
          : Convert.ToDouble(p.GetValue(config))
      );
    values["TwinTubBlowerAirOnCoke"] = Number(
      Math.Round(
        BlastOperatingPoint.CapacityM3s(
          config.BfBlastDemandKCoke,
          config.TwinTubBlowerCeilingKPa
        ) * 1000
      )
    );
    // A fraction of full speed.
    values["TwinTubBlowerSpeedForCharcoal"] = Number(
      Math.Round(
        config.BfBlastNeedCharcoal / config.TwinTubBlowerOutputPerSecond,
        2
      )
    );
    values[nameof(LedgerBook.MaxChoices)] = LedgerBook.MaxChoices;
    values[nameof(LedgerBook.MaxHeads)] = LedgerBook.MaxHeads;
    values[nameof(LedgerBook.MaxCount)] = LedgerBook.MaxCount;
    values[nameof(LedgerBook.MaxOpen)] = LedgerBook.MaxOpen;
    return new JObject {
      ["values"] = new JObject(
        values
          .Properties()
          .OrderBy(p => p.Name, StringComparer.Ordinal)
          .Select(p => new JProperty(p.Name, p.Value))
      ),
    };
  }

  // Fails when an item the code makes two ways exports one way, or a game item iiex makes is left out (mutants: the
  // exporter reads only the first edge of a code; the die job source left unregistered; IsLater matches the path alone).
  [Fact]
  public void An_item_made_two_ways_has_both() {
    var ways = new Dictionary<string, int> {
      ["iiex:castshaft-faced"] = 2,
      ["iiex:mpenergy-shaft-main-ns"] = 2,
      ["iiex:canalplate"] = 1,
      ["iiex:canalplateforged"] = 1,
      ["iiex:bolt"] = 2,
      ["game:metalnailsandstrips-iron"] = 1,
    };

    Assert.Empty(Short(Routes, ways));
    Assert.Equal(
      ["iiex:crafting-workbench-*", "iiex:forming-drillingpress-n"],
      StationsOf(Routes, "iiex:mpenergy-shaft-main-ns")
        .Order(StringComparer.Ordinal)
    );
    Assert.Contains(
      "iiex:forming-nailcutter-*",
      StationsOf(Routes, "game:metalnailsandstrips-iron")
    );
  }

  /// <summary>The steps that take a diagram and name no station, the building of a block whose frame a stationed step
  /// makes on the same diagram excepted.</summary>
  /// <param name="routes">The routes file.</param>
  /// <returns>One line for each such step's id; empty when every step keyed to a diagram names the block it is
  /// made at.</returns>
  public static IReadOnlyList<string> Unstationed(JObject routes) =>
    [
      .. ((JArray)routes["steps"]!)
        .Cast<JObject>()
        .Where(s =>
          s["station"] == null
          && Diagrams(s)
            .Any(d =>
              !((JArray)routes["steps"]!)
                .Cast<JObject>()
                .Any(o =>
                  o["station"] != null
                  && Unturned(o) == Unturned(s)
                  && Diagrams(o).Contains(d)
                )
            )
        )
        .Select(s => (string)s["id"]!),
    ];

  // A block laid along the other axis is built from the same frame.
  private static string Unturned(JObject step) =>
    Regex.Replace((string)step["makes"]!["code"]!, "-(ns|we)$", "");

  private static IEnumerable<string> Diagrams(JObject step) =>
    ((JArray)step["takes"]!)
      .Select(t => (string)t["code"]!)
      .Where(c =>
        new AssetLocation(c).Path.StartsWith(
          "diagram-",
          StringComparison.Ordinal
        )
      );

  // Fails when a step keyed to a diagram reads as made by hand (mutant: GridBillSource gives the bench to a craft
  // sequence only).
  [Fact]
  public void A_diagram_recipe_names_the_bench_it_is_made_at() {
    Assert.Empty(Unstationed(Routes));
    Assert.Contains(
      "iiex:crafting-workbench-*",
      StationsOf(Routes, "iiex:furnace-coldblasthearth-n")
    );
  }

  // Fails when a finding no row names passes (mutant: Unstationed returns an empty list), a building step beside its
  // stationed frame is named, or a stationed step on another diagram excuses one.
  [Fact]
  [PlantedDefect(typeof(WikiRoutesGuards), nameof(Unstationed))]
  public void A_diagram_step_with_no_station_is_named() {
    var routes = JObject.Parse(
      """{"steps":[{"id":"a","makes":{"code":"t:a"},"takes":[{"code":"t:diagram-a"}]},{"id":"b","makes":{"code":"t:b-ns"},"station":"t:bench","takes":[{"code":"t:diagram-a"}]},{"id":"c","makes":{"code":"t:c"},"takes":[{"code":"t:plate"}]},{"id":"d","makes":{"code":"t:b-we"},"takes":[{"code":"t:diagram-a"},{"code":"t:plate"}]},{"id":"e","makes":{"code":"t:b-ns"},"takes":[{"code":"t:diagram-e"}]}]}"""
    );

    Assert.Equal(["a", "e"], Unstationed(routes));
  }

  // Fails when a finding no row names passes (mutant: Short returns an empty list).
  [Fact]
  [PlantedDefect(typeof(WikiRoutesGuards), nameof(Short))]
  public void A_code_with_too_few_steps_is_named() {
    var routes = JObject.Parse(
      """{"steps":[{"makes":{"code":"t:a"}},{"makes":{"code":"t:b"}},{"makes":{"code":"t:b"}}]}"""
    );

    Assert.Equal(
      ["t:a: 1 of 2 ways exported", "t:c: 0 of 1 ways exported"],
      Short(
        routes,
        new Dictionary<string, int> {
          ["t:a"] = 2,
          ["t:b"] = 2,
          ["t:c"] = 1,
        }
      )
    );
  }

  /// <summary>The exported codes that are no code a player can hold or place.</summary>
  /// <param name="world">A world with its items and blocks loaded.</param>
  /// <param name="routes">The routes file.</param>
  /// <returns>One line for each code a step makes, takes or gives off that is neither a registered item nor a block's
  /// held code, and for each station that is no registered block; empty when every code is real. Patterns and
  /// <c>@</c> codes are skipped.</returns>
  public static IReadOnlyList<string> Unheld(
    IWorldAccessor world,
    JObject routes
  ) {
    var found = new SortedSet<string>(StringComparer.Ordinal);
    foreach (JObject step in ((JArray)routes["steps"]!).Cast<JObject>()) {
      IEnumerable<string> held = new[] { (string)step["makes"]!["code"]! }
        .Concat(((JArray)step["takes"]!).Select(t => (string)t["code"]!))
        .Concat(
          ((JArray?)step["byproducts"] ?? []).Select(b => (string)b["code"]!)
        );
      foreach (string code in held.Where(Plain)) {
        var at = new AssetLocation(code);
        bool item = world.GetItem(at) is { Id: not 0 };
        bool block =
          world.GetBlock(at) is { Id: not 0 }
          && WikiRoutesExport.Held(world, code) == code;
        if (!item && !block)
          found.Add($"{code}: no item, and no block held by that code");
      }
      if (
        step["station"] is { } station
        && Plain((string)station!)
        && world.GetBlock(new AssetLocation((string)station!))
          is not { Id: not 0 }
      )
        found.Add($"{(string)station!}: station is no registered block");
    }
    return [.. found];
  }

  private static bool Plain(string code) =>
    !code.Contains('*') && !code.Contains('@');

  // Fails when an exported code is no item and no block's held code (mutants: Held returns the placed code, which
  // names the shaft block -n; the unregistered code a step names).
  [Fact]
  public void Every_exported_code_is_one_the_player_holds() {
    TestWorld world = loaded.World;

    // The brass bush blank is poured from iiex:hearthmetal-brass; the hearth metal block has pigiron and castiron only.
    IReadOnlyList<string> unheld =
    [
      .. Unheld(world.World, Routes)
        .Where(l =>
          !l.StartsWith("iiex:hearthmetal-brass:", StringComparison.Ordinal)
        ),
    ];

    Assert.True(unheld.Count == 0, string.Join("\n", unheld));
    string[] made =
    [
      .. Routes["steps"]!.Select(s => (string)s["makes"]!["code"]!),
    ];
    Assert.Contains("iiex:furnace-twintubblower-n", made);
    Assert.DoesNotContain("iiex:furnace-twintubblowermirror-n", made);
    Assert.DoesNotContain("iiex:forming-lathemirror-n", made);
    Assert.DoesNotContain(
      "forming-lathemirror",
      Routes.ToString(),
      StringComparison.Ordinal
    );
  }

  // Fails when a finding no row names passes (mutant: Unheld returns an empty list).
  [Fact]
  [PlantedDefect(typeof(WikiRoutesGuards), nameof(Unheld))]
  public void An_unregistered_code_is_named() {
    TestWorld world = loaded.World;
    var routes = JObject.Parse(
      """{"steps":[{"makes":{"code":"iiex:nosuchthing"},"takes":[{"code":"iiex:bolt"}],"station":"iiex:nosuchstation"}]}"""
    );

    Assert.Equal(
      [
        "iiex:nosuchstation: station is no registered block",
        "iiex:nosuchthing: no item, and no block held by that code",
      ],
      Unheld(world.World, routes)
    );
  }

  private static double Taken(JObject step, string code) =>
    ((JArray)step["takes"]!)
      .Where(t => (string?)t["code"] == code)
      .Sum(t => (double)t["count"]!);

  private JObject Step(string id) =>
    ((JArray)Routes["steps"]!)
      .Cast<JObject>()
      .Single(s => (string?)s["id"] == id);

  // Fails when the bed its bench recipe pays is counted a second time as a stage (mutant: ConstructionBillSource skips
  // no stage): 66 brick and 18 mortar.
  [Fact]
  public void A_breast_wheel_takes_its_bed_once() {
    JObject wheel = Step("mpenergy-breastwheel-normal-red-n");

    Assert.Equal(60, Taken(wheel, "game:burnedbrick-red"));
    Assert.Equal(16, Taken(wheel, "game:mortar"));
  }

  // Fails when the cupola's bed reads as coke spent on each box of metal, or a round of the blast furnace as a bed
  // (mutant: the bed is not marked).
  [Fact]
  public void Only_the_cupolas_coke_is_a_bed() {
    string[] beds =
    [
      .. ((JArray)Routes["steps"]!)
        .SelectMany(s =>
          s["takes"]!.Select(t => (Id: (string)s["id"]!, Take: t))
        )
        .Where(t => (bool?)t.Take["bed"] == true)
        .Select(t => $"{t.Id} {t.Take["code"]}"),
    ];

    Assert.Equal(["melt-castiron game:coke"], beds);
  }

  // Fails when the iron fitted to the laid walls and stack foot is left out of the furnace's sum or counted wrong
  // (mutants: no fittings registered; the bolts of a run of bands paid at each cell).
  [Theory]
  [InlineData("iiex:castplate-casing", 71, 22)]
  [InlineData("iiex:castbuckstay", 37, 4)]
  [InlineData("iiex:band", 9, 0)]
  [InlineData("iiex:bolt", 17, 10)]
  public void A_puddling_furnace_takes_its_casing(
    string code,
    double casing,
    double parts
  ) {
    string[] built =
    [
      "furnace-puddlinghearth-n",
      "furnace-puddlingfirebox-n",
      "furnace-puddlingroof-n",
      "furnace-puddlingtop-n",
      "furnace-puddlingpull-n",
    ];

    Assert.Equal(
      casing,
      PuddlingCasingBill.Inputs().Single(i => i.Code == code).Quantity
    );
    Assert.Equal(casing + parts, built.Sum(id => Taken(Step(id), code)));
  }

  // Fails when a furnace's step is no charge as the player tips it in (mutants: the cupola makes one melt cycle; the
  // burden of both fuels is coke's).
  [Theory]
  [InlineData("melt-castiron", 720, "iiex:pig", 10, "game:coke", 12)]
  [InlineData("smelt-pig-coke", 2907, "iiex:burden", 60, "game:coke", 12)]
  [InlineData(
    "smelt-pig-charcoal",
    1742,
    "iiex:burden",
    36,
    "game:charcoal",
    12
  )]
  public void A_furnace_step_is_a_charge_as_the_player_tips_it(
    string id,
    double makes,
    string stock,
    double stocked,
    string fuel,
    double burned
  ) {
    JObject step = Step(id);

    Assert.Equal(makes, (double)step["makes"]!["count"]!);
    Assert.Equal(stocked, Taken(step, stock));
    Assert.Equal(burned, Taken(step, fuel));
  }

  // Fails when a step of a pour or a cut drops what it uses and gives back (mutant: kept inputs dropped).
  [Fact]
  public void A_kept_pattern_stays_kept_and_a_pour_has_its_heat() {
    JObject pour = Making(Routes, "iiex:castshaft")
      .First(s => s["heat"] != null);

    Assert.Contains(
      ((JArray)pour["takes"]!).Cast<JObject>(),
      t =>
        (string?)t["code"] == "iiex:pattern-castshaft"
        && (bool?)t["kept"] == true
    );
    Assert.Equal(
      "u",
      (string?)
        ((JArray)pour["takes"]!)
          .Cast<JObject>()
          .First(t => (string?)t["unit"] != null)["unit"]
    );
  }

  // Fails when a code a step names has no lang name (mutant: the lang lookup skips block names).
  [Fact]
  public void Every_exact_code_has_a_lang_name() {
    var names = (JObject)Routes["names"]!;
    string[] unnamed =
    [
      .. ((JArray)Routes["steps"]!)
        .Cast<JObject>()
        .SelectMany(Codes)
        .Distinct()
        .Where(c => !c.Contains('*') && !c.Contains('@') && names[c] == null)
        .Order(StringComparer.Ordinal),
    ];

    Assert.True(unnamed.Length == 0, string.Join("\n", unnamed));
  }
}
