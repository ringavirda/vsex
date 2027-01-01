using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using IronIndustryExpanded.Text;
using IronIndustryExpanded.Text.Progress;
using IronIndustryExpanded.Text.Sources;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The process lines iiex's sources and progress readers print, from the shipped routes, molds, dies and
/// lang, with display names from a sentence-case table.</summary>
[Collection(SharedIiex.Name)]
public class ProcessTextIiexTests(SharedIiex shared) {
  private static readonly Dictionary<string, string> Lang = LoadLang();

  private static readonly Dictionary<string, string> Names = new() {
    ["iiex:stock-bloom"] = "Shingled bloom",
    ["iiex:rollset-flat"] = "Flat roll set",
    ["iiex:rollset-flatwide"] = "Wide flat roll set",
    ["iiex:rollset-grooved"] = "Grooved roll set",
    ["iiex:merchantbar"] = "Merchant bar",
    ["iiex:merchantbarhalf"] = "Merchant bar half",
    ["iiex:squarebar"] = "Square bar",
    ["iiex:squarebarhalf"] = "Square bar half",
    ["iiex:smallsquare"] = "Small square",
    ["iiex:smallsquarehalf"] = "Small square half",
    ["iiex:stock-pile4"] = "Four-bar pile",
    ["iiex:stock-pile2"] = "Two-bar pile",
    ["iiex:stock-rodpile"] = "Rod pile",
    ["iiex:stock-merchantbar"] = "Merchant bar work item",
    ["iiex:stock-squarebar"] = "Square bar work item",
    ["iiex:stock-smallsquare"] = "Small square work item",
    ["iiex:stock-platebar"] = "Plate bar work item",
    ["iiex:boltblank"] = "Bolt blank",
    ["iiex:shaftkey"] = "Shaft key",
    ["iiex:bolt"] = "Bolt",
    ["game:rod-iron"] = "Iron rod",
    ["iiex:platebar"] = "Plate bar",
    ["iiex:nailplate"] = "Nail plate",
    ["iiex:headingrod"] = "Heading rod",
    ["iiex:rivet"] = "Rivet",
    ["iiex:pattern-castlathesaddle"] = "Lathe saddle pattern",
    ["iiex:cast-lathe-saddle"] = "Lathe saddle casting",
    ["iiex:lathe-saddle"] = "Lathe saddle",
    ["game:metalnailsandstrips-iron"] = "Iron nails and strips",
  };

  private static readonly Dictionary<string, string> SetNames = new() {
    ["iiex:item-rollset-flat"] = "Flat roll set",
    ["iiex:item-rollset-flatwide"] = "Wide flat roll set",
    ["iiex:item-rollset-grooved"] = "Grooved roll set",
  };

  private float _heat = 1100f;

  private IWorldAccessor World => shared.World.World;

  private static Dictionary<string, string> LoadLang() {
    var lang = new Dictionary<string, string>();
    foreach (
      (string domain, string dir) in new[]
      {
        ("iiex", Path.Combine(RepoPaths.Assets("iiex"), "lang")),
        ("exlib", Path.Combine(RepoPaths.Assets("exlib"), "lang")),
      }
    )
      foreach (
        JProperty p in JObject
          .Parse(File.ReadAllText(Path.Combine(dir, "en.json")))
          .Properties()
      )
        lang[p.Name.Contains(':') ? p.Name : domain + ":" + p.Name] = (string)
          p.Value!;
    return lang;
  }

  private static string Say(string key, object[] args) =>
    SetNames.TryGetValue(key, out string? name) ? name
    : Lang.ContainsKey(key) ? Format(SayIf(key, args)!, args)
    : key;

  private static string Format(string value, object[] args) =>
    string.Format(value, args);

  // The game's plural block, {p0:zero|one|many} with # for the count, then the format's own arguments.
  private static string? SayIf(string key, object[] args) {
    if (!Lang.TryGetValue(key, out string? value))
      return null;
    value = Regex.Replace(
      value,
      @"\{p(\d):([^}]*)\}",
      m => {
        int at = int.Parse(m.Groups[1].Value);
        int count =
          at < args.Length && int.TryParse($"{args[at]}", out int n) ? n : 0;
        string[] forms = m.Groups[2].Value.Split('|');
        return forms[
          count == 0 ? 0
          : count == 1 ? 1
          : 2
        ]
          .Replace("#", count.ToString());
      }
    );
    return value;
  }

  private static ProcessWords Words() =>
    new(
      Say,
      code => Names.GetValueOrDefault(code, code),
      stack => Names.GetValueOrDefault(stack.Collectible.Code.ToString(), ""),
      SayIf
    );

  // The job text without the machine tools' cuts, which the wiki file does not list.
  private sealed class WithoutCuts : IProcessTextSource {
    public string Id => JobTextSource.SourceId;

    public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) =>
      new JobTextSource()
        .Edges(world)
        .Where(e => e.Source != "exlib:machining");
  }

  private ProcessText Built(IProcessTextSource? jobs = null) {
    var text = new ProcessText();
    text.Register(new ConstructionTextSource());
    text.Register(new CraftSequenceTextSource());
    text.Register(jobs ?? new JobTextSource());
    text.Register(new RecipeDiagramTextSource());
    text.Register(new RouteTextSource());
    text.Register(new PileTextSource());
    text.Register(new CastingTextSource());
    text.Register(new GridBuildTextSource());
    text.Gate(
      "iiex:squarebar",
      "iiex:squarebarhalf",
      Structures.Machines.Stock.ItemSquareBar.FeedsPile
    );
    text.RegisterReader(new ShearProgressReader(World, null, Words));
    text.RegisterReader(
      new MillProgressReader(World, null, null, Words, _ => _heat)
    );
    text.RegisterReader(new BenchStockProgressReader(null, Say));
    text.RegisterReader(
      new ExpandedLib.Industry.Machining.MachineProgressReader(World)
    );
    text.RegisterReader(new ViceProgressReader(World, Say));
    text.Build(World);
    return text;
  }

  private ItemStack Item(string code) =>
    new(World.GetItem(new AssetLocation(code)));

  private ItemStack Piece(string item, WorkPiece piece) {
    ItemStack stack = Item(item);
    piece.ToStack(stack);
    return stack;
  }

  private IReadOnlyList<string> Lines(ItemStack stack) =>
    Built().Lines(stack, Words());

  private ItemStack Graded(string code, int? grade) {
    ItemStack stack = Item(code);
    if (grade is { } g)
      stack.Attributes.SetInt(Grades.Attribute, g);
    return stack;
  }

  // Fails when an item that enters the mill, is laid in a pile, is cut by a die or is claimed says another line than
  // its edges give (mutants: a set's edge skipped; the pile's lay edge dropped; a die edge without its action).
  [Theory]
  [InlineData(
    "iiex:stock-bloom",
    null,
    "Roll hot, flat set: merchant bar|Roll hot, wide flat set: plate bar|Roll hot, grooved set: square bar"
  )]
  [InlineData(
    "iiex:merchantbar",
    null,
    "Lay 4 in the grid: four-bar pile|Cut at the shear: 2 halves"
  )]
  [InlineData(
    "iiex:squarebar",
    null,
    "Roll hot, grooved set, then cut at the shear: 4 small squares|No. 1 iron: joins no pile"
  )]
  [InlineData(
    "iiex:squarebar",
    2,
    "Roll hot, grooved set, then cut at the shear: 4 small squares|Lay 4 in the grid: four-bar pile|Cut at the shear: 2 halves"
  )]
  [InlineData("iiex:squarebarhalf", null, "No. 1 iron: joins no pile")]
  [InlineData("iiex:squarebarhalf", 2, "Lay 4 in the grid: rod pile")]
  [InlineData(
    "iiex:smallsquare",
    null,
    "Roll hot, grooved set, then cut at the shear: 4 heading rods|Head hot at the heading machine: bolt blank|Cut at the shear: 2 small square halves"
  )]
  [InlineData("iiex:platebar", null, "Cut at the shear: 2 nail plates")]
  [InlineData(
    "iiex:nailplate",
    null,
    "Cut at the nail machine: nails and strips"
  )]
  [InlineData(
    "iiex:headingrod",
    null,
    "Head hot at the heading machine: rivet"
  )]
  public void An_item_prints_the_lines_of_its_edges(
    string code,
    int? grade,
    string expected
  ) {
    Assert.Equal(expected, string.Join("|", Lines(Graded(code, grade))));
  }

  private ProcessText BuiltByRegister() {
    var text = new ProcessText();
    text.Register(new ConstructionTextSource());
    text.Register(new CraftSequenceTextSource());
    text.Register(new JobTextSource());
    text.Register(new RecipeDiagramTextSource());
    IiexProcessText.Register(text, World);
    text.Build(World);
    return text;
  }

  // Fails when the grade gate IiexProcessText.Register sets does not stop a No. 1 square bar or its half from
  // printing the pile and the halves (mutant: the gate's predicate always true).
  [Theory]
  [InlineData("iiex:squarebar", null, false)]
  [InlineData("iiex:squarebar", 1, false)]
  [InlineData("iiex:squarebarhalf", null, false)]
  [InlineData("iiex:squarebar", 2, true)]
  [InlineData("iiex:squarebarhalf", 2, true)]
  public void The_registered_gate_keeps_no_1_iron_out_of_the_piles(
    string code,
    int? grade,
    bool piles
  ) {
    string[] lines = [.. BuiltByRegister().Lines(Graded(code, grade), Words())];

    Assert.Equal(piles, lines.Any(l => l.StartsWith("Lay 4 in the grid")));
    Assert.Equal(
      code == "iiex:squarebar" && piles,
      lines.Any(l => l.Contains("2 halves"))
    );
    Assert.Equal(!piles, lines.Contains("No. 1 iron: joins no pile"));
  }

  // Fails when the vanilla rod, which enters the mill as a welded two-bar pile, says nothing of the mill (mutant: the
  // feedstock inputs left out of the roll edges).
  [Fact]
  public void The_iron_rod_is_rolled_into_square_bars() =>
    Assert.Equal(
      "Roll hot, grooved set, then cut at the shear: 2 square bars",
      Lines(Item("game:rod-iron"))[0]
    );

  // Fails when the passes count the rungs and not the two feeds a rung takes (mutant: rungs not doubled).
  [Fact]
  public void Plate_bar_made_from_names_ten_passes() {
    Assert.Equal(
      "Made from: 1x shingled bloom, rolled on the wide flat roll set in 10 passes, 2.0 to 0.25 thick",
      Built().MadeFrom("iiex:platebar", Words())
    );
  }

  // Fails when the welding rung is counted as two passes or worded as a draft from a gauge to itself (mutant: the
  // passes detail used for every route).
  [Fact]
  public void Rod_pile_used_for_names_the_one_welding_pass() {
    string? line = Built().UsedFor("iiex:stock-rodpile", Words());

    Assert.StartsWith(
      "Used for: rolled on the grooved roll set in one welding pass, 2.0 thick, into ",
      line
    );
  }

  private ItemStack Rolled(StockForm form, string family, int passes) {
    RollSetSpec spec = ShippedRollSets.Specs[family];
    bool wide = family == MillProgressReader.ScrewedFamily;
    MillSchedule schedule = MillSchedule.For(
      spec,
      form.Name,
      ProcessRouteRegistry.Shared
    )!;
    WorkPiece piece = WorkPiece.Fresh(form);
    for (int i = 0; i < passes; i++) {
      float screw = wide ? MillFeed.NextRung(schedule, piece) ?? 0f : 0f;
      FeedPlan plan = MillFeed.Plan(spec, schedule, piece, wide, screw, null);
      Assert.Equal(FeedPlanKind.Next, plan.Kind);
      piece = MillFeed.Rolled(piece, schedule.Gaps[plan.Rung], family);
    }
    return Piece("iiex:stock-" + form.Name, piece);
  }

  private string Read(ItemStack stack, float heat) {
    _heat = heat;
    return string.Join("|", Lines(stack));
  }

  // Fails when a laid pile does not say to heat it before the sets that take it, names a rung's set wrongly, or a pile one pass
  // from its product says more than that (mutants: the heat line dropped; the weld temperature compared with <= at 900).
  [Theory]
  [InlineData(1100f, "Roll:")]
  [InlineData(900f, "Roll:")]
  [InlineData(899f, "Heat to 900 °C to weld, then roll:")]
  public void A_laid_pile_names_its_sets_after_the_heat_to_weld(
    float heat,
    string header
  ) {
    ItemStack pile = Piece("iiex:stock-pile4", WorkPiece.Fresh(Stock.Pile4));

    Assert.Equal(
      header
        + "|Wide flat set: plate|Grooved set, then cut at the shear: 4 square bars",
      Read(pile, heat)
    );
    Assert.Equal(
      "Heat to 900 °C to weld, then roll:|Grooved set, one pass: rod",
      Read(Piece("iiex:stock-rodpile", WorkPiece.Fresh(Stock.RodPile)), 20f)
    );
  }

  // Fails when a piece part rolled says another count of passes, set or stop than the set's walk gives (mutants:
  // MillStops.Last the first stop; the heat line dropped when cold; the screwed set's gap left out).
  [Theory]
  [InlineData(
    "bloom",
    "flat",
    4,
    1100f,
    "Unfinished merchant bar|2 more passes on the flat set"
  )]
  [InlineData(
    "bloom",
    "flat",
    3,
    20f,
    "Unfinished merchant bar|Heat to 900 °C, then roll:|3 more passes on the flat set"
  )]
  [InlineData(
    "bloom",
    "flatwide",
    5,
    1100f,
    "Unfinished plate bar|5 more passes on the wide flat set, gap 0.75 next"
  )]
  [InlineData(
    "pile4",
    "grooved",
    2,
    20f,
    "Heat to 900 °C, then roll:|2 more passes on the grooved set|Then the shear cuts 4 square bars"
  )]
  [InlineData(
    "pile4",
    "grooved",
    2,
    1100f,
    "2 more passes on the grooved set|Then the shear cuts 4 square bars"
  )]
  [InlineData(
    "pile4",
    "grooved",
    3,
    20f,
    "Heat to 900 °C, then roll:|1 more pass on the grooved set|Then the shear cuts 4 square bars|Or cut it now at the shear: 2 two-bar piles"
  )]
  [InlineData(
    "pile4",
    "grooved",
    3,
    1100f,
    "1 more pass on the grooved set|Then the shear cuts 4 square bars"
  )]
  [InlineData("pile4", "grooved", 4, 1100f, "Cut at the shear: 4 square bars")]
  public void A_part_rolled_piece_counts_to_the_last_stop(
    string form,
    string family,
    int passes,
    float heat,
    string expected
  ) {
    Assert.True(StockFormRegistry.Shared.TryGet(form, out StockForm? stock));

    Assert.Equal(expected, Read(Rolled(stock!, family, passes), heat));
  }

  // Fails when the line names only the first branch of the bloom's route or loses the count of the third, the grooved set's square bar (mutant: first branch only).
  [Fact]
  public void Bloom_used_for_names_the_branches_and_counts_the_rest() {
    Assert.Equal(
      "Used for: rolled on the flat roll set in 8 passes, 2.0 to 0.5 thick, into 1x merchant bar, or rolled on the wide flat roll set in 10 passes, 2.0 to 0.25 thick, into 1x plate bar, and 1 more",
      Built().UsedFor("iiex:stock-bloom", Words())
    );
  }

  // Fails when the pattern board, which says it goes into every pattern, lists the patterns it is built into (mutant:
  // the board left out of GridBuildTextSource.InEveryProduct).
  [Fact]
  public void The_pattern_board_lists_no_builds() =>
    Assert.DoesNotContain(
      Lines(Item("iiex:patternboard")),
      l => l.StartsWith("Built into")
    );

  // Fails when the casting's line drops the flask its mold station names (mutant: flask detail removed).
  [Fact]
  public void Casting_made_from_names_flask_and_pattern() {
    Assert.Equal(
      "Made from: 1x lathe saddle pattern, moulded in the long flask, closed under the cope; the pattern is kept",
      Built().MadeFrom("iiex:cast-lathe-saddle", Words())
    );
  }

  // Fails when a pattern that moulds in two flasks lists one of them twice in the handbook or prints one of them in the
  // tooltip (mutant: the process text kept on every flask edge).
  [Fact]
  public void A_pattern_of_two_flasks_is_one_handbook_entry_and_two_lines() {
    string made = Built().MadeFrom("iiex:cast-bellyhelve-propstand", Words())!;
    Assert.EndsWith("moulded in the floor flask; the pattern is kept", made);
    Assert.DoesNotContain("drag", made);
    IReadOnlyList<string> lines = Lines(
      Item("iiex:pattern-castbellyhelvepropstand")
    );
    Assert.Equal(2, lines.Count);
    Assert.StartsWith("Floor flask: ", lines[0]);
    Assert.StartsWith("Long flask, drag only: 24 x ", lines[1]);
  }

  // Fails when a pattern's held info still carries the old flask line beside the generated one (mutant: the
  // flask behaviour kept on the pattern items).
  [Fact]
  public void Pattern_used_for_is_its_flask_line() {
    Assert.Equal(
      "Used for: moulded in the long flask, closed under the cope; the pattern is kept, into 1x lathe saddle casting",
      Built().UsedFor("iiex:pattern-castlathesaddle", Words())
    );
    Item pattern = World.GetItem(
      new AssetLocation("iiex:pattern-castlathesaddle")
    );
    var info = new StringBuilder();

    pattern.GetHeldItemInfo(
      new DummySlot(new ItemStack(pattern)),
      info,
      World,
      false
    );

    Assert.DoesNotContain("patternflask", info.ToString());
  }

  // Fails when a die job prints its machine key and not the bench's name (mutant: machine key printed raw).
  [Fact]
  public void Die_job_names_its_bench() {
    ProcessText text = Built();
    ProcessWords words = Words();

    Assert.Equal(
      "Made from: 1x nail plate, cut at the nail machine",
      text.MadeFrom("game:metalnailsandstrips-iron", words)
    );
    Assert.Equal(
      "Used for: headed at the heading machine, into 1x rivet",
      text.UsedFor("iiex:headingrod", words)
    );
  }

  // Fails when the step is read as the step worked and not the steps done, or the line names no tool (mutant:
  // viceStep + 1).
  [Fact]
  public void Vice_progress_names_step_and_tool() {
    ItemStack blank = Item("iiex:cast-lathe-saddle");
    blank.Attributes.SetInt(WorkProgress.StepKey, 1);
    blank.Attributes.SetString(
      WorkProgress.RouteKey,
      "iiex:lathe saddle (on the top)"
    );
    CraftSequence sequence = ViceRoutes.Sequence(
      "iiex:lathe saddle (on the top)"
    )!;
    CraftStep step = sequence.Steps[1];
    string tools = BlockEntityWorkbench.ToolNames(World, step, "en");

    IReadOnlyList<string> lines = Lines(blank);

    Assert.Equal(
      $"Unfinished saddle: 1 of {sequence.Steps.Length} steps",
      lines[0]
    );
    Assert.StartsWith("Next: ", lines[1]);
    Assert.Contains(tools, lines[1]);
  }

  // Fails when a blank pulled out mid-step reads as unworked, or its line leaves out the step's progress
  // (mutant: the within attribute is not read).
  [Fact]
  public void Vice_progress_names_how_far_the_step_has_gone() {
    ItemStack blank = Item("iiex:gearblankspur-drilled");
    blank.Attributes.SetFloat(WorkProgress.WithinKey, 30f);
    var reader = new ViceProgressReader(
      World,
      (key, args) => key + "|" + string.Join(",", args),
      _ => true
    );

    Assert.True(reader.TryRead(blank, out ProgressState? state));

    Assert.Equal(0, state.Done);
    Assert.EndsWith(
      " - iiex:craftstep-gearcut-1-progress|8,24,35",
      state.NextText
    );
  }

  // Fails when the vice reader claims a stack no vice route takes, or stops claiming a vice route's blank.
  [Fact]
  public void Vice_reader_claims_only_vice_blanks() {
    var reader = new ViceProgressReader(World, Say);

    Assert.True(reader.Claims(Item("iiex:cast-lathe-saddle").Collectible));
    Assert.False(reader.Claims(Item("game:ingot-iron").Collectible));
  }

  // Fails when a blank saved by the vice before the shared attributes reads as unworked (mutant: WorkProgress.Within
  // drops its legacy fallback).
  [Fact]
  public void An_old_vice_save_attribute_still_reads() {
    ItemStack blank = Item("iiex:gearblankspur-drilled");
    blank.Attributes.SetFloat(WorkProgress.LegacyWithinKey, 30f);
    blank.Attributes.SetString(
      WorkProgress.LegacyRouteKey,
      "iiex:spur gear from the drilled blank (at the vice)"
    );
    var reader = new ViceProgressReader(
      World,
      (key, args) => key + "|" + string.Join(",", args),
      _ => true
    );

    Assert.True(reader.TryRead(blank, out ProgressState? state));

    Assert.EndsWith(
      " - iiex:craftstep-gearcut-1-progress|8,24,35",
      state.NextText
    );
  }

  // Fails when the tooltip of a part cut gear says nothing of how far it is (mutant: the machine reader is not
  // registered with the test's generator).
  [Fact]
  public void A_part_cut_gear_tooltip_names_the_teeth_cut() {
    ItemStack blank = Item("iiex:gearblankspur-drilled");
    blank.Attributes.SetString(
      WorkProgress.RouteKey,
      WorkProgress.MachineRoute("iiex:shaper", "slot")
    );
    blank.Attributes.SetFloat(WorkProgress.WithinKey, 12f);

    IReadOnlyList<string> lines = Lines(blank);

    Assert.Contains(lines, line => line.Contains("12 of 24 teeth"));
  }

  // Fails when a shaper gear job's tooth count is not the gear drawing's (mutant: a count changed in the config).
  [Theory]
  [InlineData("iiex:gearblanksmall-drilled", 12)]
  [InlineData("iiex:gearblankspur-drilled", 24)]
  [InlineData("iiex:gearblankbevel-turned", 24)]
  [InlineData("iiex:linegearblank-11-drilled", 16)]
  [InlineData("iiex:linegearblank-16-drilled", 24)]
  [InlineData("iiex:linegearblank-21-drilled", 32)]
  public void Shaper_gear_jobs_carry_their_teeth(string input, int teeth) {
    // Loads the shipped jobs into the shared registry read below.
    _ = World;

    Assert.Equal(teeth, TestCuts.Shipped.JobsFor("slot", input).Single().Teeth);
  }

  // Fails when the machine reader reads the strokes of a gear job as strokes, not teeth, or a piece of another kind
  // as part cut here (mutants: the teeth branch dropped; the kind lookup ignores the route's kind).
  [Fact]
  public void A_part_cut_gear_reads_in_teeth() {
    var jobs = new TestCuts();
    jobs.Contribute(
      new ExpandedLib.Industry.Machining.MachiningJob(
        "slot",
        "iiex:gearblankspur-drilled",
        "iiex:spurgear",
        1,
        "castiron",
        null,
        null,
        1,
        1,
        null,
        [],
        [],
        null
      ) {
        Strokes = 48,
        Teeth = 24,
      }
    );
    var reader = new ExpandedLib.Industry.Machining.MachineProgressReader(
      World,
      new ToolJobBridge().Of(
        ToolJobBridge.Shipped("iiex:shaper"),
        jobs,
        ExpandedLib.Industry.Machining.CuttingMaterialRegistry.Shared,
        World
      )
    );
    ItemStack blank = Item("iiex:gearblankspur-drilled");
    blank.Attributes.SetString(
      WorkProgress.RouteKey,
      WorkProgress.MachineRoute("iiex:shaper", "slot")
    );
    blank.Attributes.SetFloat(WorkProgress.WithinKey, 10f);

    Assert.True(reader.TryRead(blank, out ProgressState? state));

    Assert.Equal(5, state.Done);
    Assert.Equal(24, state.Total);
    Assert.Equal(ExpandedLib.ExlibLang.ProgressUnitTeeth, state.UnitKey);

    blank.Attributes.SetString(
      WorkProgress.RouteKey,
      WorkProgress.MachineRoute("iiex:lathe", "slot")
    );
    Assert.False(reader.TryRead(blank, out _));
  }

  // Fails when the vice reader's claim differs from the route search it replaces (mutant: Claims always true).
  [Fact]
  public void Vice_reader_claims_what_the_route_search_offers() {
    var reader = new ViceProgressReader(World, Say);
    foreach (
      string code in new[]
      {
        "iiex:cast-lathe-saddle",
        "game:ingot-iron",
        "game:plank-oak",
      }
    ) {
      var item = Item(code);
      Assert.Equal(
        ViceRoutes.For(World, item) != null,
        reader.Claims(item.Collectible)
      );
    }
  }

  // Fails when a stock a bench gave back part worked keeps the old strokes line in its held info (mutant: the old
  // line kept) or reads a different total than its die's job (mutant: strokes of another job).
  [Fact]
  public void Strokes_progress_replaces_the_old_line() {
    ItemStack stock = Item("iiex:nailplate");
    stock.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);

    IReadOnlyList<string> lines = Lines(stock);
    var info = new StringBuilder();
    stock.Collectible.GetHeldItemInfo(new DummySlot(stock), info, World, false);

    Assert.Equal(
      [
        "Unfinished iron nails and strips: 2 of 4 strokes",
        "Next: Load at the nail machine",
      ],
      lines
    );
    Assert.DoesNotContain("bench-stock-strokes", info.ToString());
  }

  // Fails when a marked small square in its stock form shows no strokes (mutant: the reader claims bench stock only).
  [Fact]
  public void A_part_worked_stock_square_shows_its_strokes() {
    ItemStack stock = Piece(
      "iiex:stock-smallsquare",
      WorkPiece.Fresh(Tests.Stock.SmallSquare)
    );
    stock.Attributes.SetInt(BlockEntityFastenerBench.StrokesDoneKey, 2);

    IReadOnlyList<string> lines = Lines(stock);

    Assert.Equal(
      [
        "Unfinished bolt blank: 2 of 4 strokes",
        "Next: Load at the heading machine",
      ],
      lines
    );
  }

  // Fails when an item an iiex edge names has no process text behaviour or prints no line (mutant: the behaviour
  // detached from castings).
  [Fact]
  public void Every_edge_item_prints_its_lines() {
    ProcessText text = ProcessText.Shared;
    ProcessWords words = ProcessWords.Of(World);
    var missing = new List<string>();
    foreach (
      string source in new[]
      {
        RouteTextSource.SourceId,
        CastingTextSource.SourceId,
        JobTextSource.SourceId,
      }
    )
      if (!text.Edges.Any(e => e.Source == source))
        missing.Add(source + ": no edges");
    foreach (
      string code in text
        .Edges.Where(e => e.Source.StartsWith("iiex:"))
        .SelectMany(e => new[] { e.Input, e.Output })
        .Where(c => c.Length > 0)
        .Distinct()
    ) {
      var location = new AssetLocation(code);
      CollectibleObject? collectible =
        (CollectibleObject?)World.GetItem(location) ?? World.GetBlock(location);
      if (collectible == null) {
        missing.Add(code + ": not loaded");
        continue;
      }
      if (collectible.GetCollectibleBehavior<ProcessTextInfo>(false) == null)
        missing.Add(code + ": no behaviour");
      else if (
        text.Edges.Any(e => e.Action != null && e.Input == code)
        && text.Lines(new ItemStack(collectible), words).Count == 0
      )
        missing.Add(code + ": no lines");
    }

    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  // Fails when exlib's lang lacks the name of a station, or the verb of a job, an edge of the loaded game says
  // (mutant: one processtext-machine key removed from exlib's en.json).
  [Fact]
  public void Exlib_lang_names_every_station_and_job_the_edges_say() {
    var missing = new SortedSet<string>();
    foreach (ProcessEdge edge in Built().Edges)
      foreach (
        string key in new[] { edge.Station, edge.Process }.OfType<string>()
      )
        if (
          (
            key.StartsWith("exlib:processtext-machine-")
            || key.StartsWith("exlib:processtext-job-")
            || key.StartsWith("exlib:processtext-step-")
          ) && !Lang.ContainsKey(key)
        )
          missing.Add(key);

    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  // Fails when the committed wiki file differs from what the generator writes for iiex (mutant: a line of the
  // file edited).
  [Fact]
  public void Export_equals_the_generator() {
    JObject built = ProcessTextExport.Build(
      Built(new WithoutCuts()),
      new ProcessWords(
        Say,
        code => code,
        stack => stack.Collectible.Code.ToString()
      ),
      "iiex"
    );

    Assert.Null(
      ProcessTextExport.Check(ProcessTextExport.PathOf("iiex"), built)
    );
  }
}
