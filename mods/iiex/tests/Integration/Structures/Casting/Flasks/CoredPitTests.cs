using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cored pour at the pit flask: a dry core seats in the first bedded piece without one, an uncored piece casts solid and comes back as scrap, and the seated cores are drawn.</summary>
public class CoredPitTests {
  private const string Straight = "iiex:drysandcore-castpipestraight";
  private const string Bend = "iiex:drysandcore-castpipebend";
  private const string GreenStraight = "iiex:greensandcore-castpipestraight";
  private const int Units = 100;
  private const int Share = 40;

  /// <summary>A pit flask rammed and pressed <paramref name="pressed"/> times with a three-piece cored pattern.</summary>
  private static CastingCellScenes Pressed(int pressed) {
    var rig = CastingCellScenes.RammedFullPitFlask();
    for (int i = 0; i < pressed; i++)
      rig.Interact(Pattern(rig));
    return rig;
  }

  private static ItemStack Pattern(CastingCellScenes rig) =>
    rig.PatternStack(
      "castpipestraight",
      size: "pitflask",
      capacity: 3 * Units,
      outputQuantity: 3,
      share: Share,
      core: Straight
    );

  private static int Cored(CastingCellScenes rig) => rig.Cell.Cores;

  #region Seating

  [Fact]
  // Fails when a core seats in every bedded piece at once.
  public void Dry_core_seats_the_first_uncored_piece() {
    var rig = Pressed(3);

    Assert.True(rig.Interact(rig.CoreStack(Straight)));

    Assert.Null(rig.LastError);
    Assert.Equal(1, Cored(rig));
    Assert.Null(rig.Held);
  }

  [Fact]
  // Fails when a press after a core is seated takes the core's place instead of waiting for its own.
  public void A_press_after_a_core_is_seated_beds_a_piece_that_waits() {
    var rig = Pressed(1);
    rig.Interact(rig.CoreStack(Straight));

    rig.Interact(Pattern(rig));
    rig.Interact(rig.CoreStack(Straight));
    rig.Interact(rig.CoreStack(Straight));

    Assert.Equal(2, rig.Cell.Pressed);
    Assert.Equal(2, Cored(rig));
    Assert.Equal("iiex-flask-coreseat", rig.LastError);
  }

  [Fact]
  // Fails when the guard on a pit with no bedded piece is removed: a core seats on an empty pit.
  public void Nothing_waiting_refuses_coreseat() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    ItemStack core = rig.CoreStack(Straight);

    Assert.True(rig.Interact(core));

    Assert.Equal("iiex-flask-coreseat", rig.LastError);
    Assert.Equal(0, Cored(rig));
    Assert.Same(core, rig.Held);
  }

  [Fact]
  // Fails when a core is taken for a piece that already has one.
  public void Every_piece_cored_refuses_coreseat() {
    var rig = Pressed(1);
    rig.Interact(rig.CoreStack(Straight));

    rig.Interact(rig.CoreStack(Straight));

    Assert.Equal("iiex-flask-coreseat", rig.LastError);
    Assert.Equal(1, Cored(rig));
  }

  [Fact]
  // Fails when a pattern that names no core takes one.
  public void An_uncored_pattern_refuses_coreseat() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    rig.Interact(
      rig.PatternStack("rollerblanks", size: "pitflask", capacity: 200)
    );

    rig.Interact(rig.CoreStack(Straight));

    Assert.Equal("iiex-flask-coreseat", rig.LastError);
  }

  [Fact]
  // Fails when the kind check is removed: a bend's core seats in a straight's piece.
  public void Other_kind_refuses_wrongcore() {
    var rig = Pressed(2);
    ItemStack core = rig.CoreStack(Bend);

    rig.Interact(core);

    Assert.Equal("iiex-flask-wrongcore", rig.LastError);
    Assert.Equal(0, Cored(rig));
    Assert.Same(core, rig.Held);
  }

  [Fact]
  // Fails when a green core is taken as a dry one.
  public void Green_core_refuses_greencore() {
    var rig = Pressed(2);
    ItemStack core = rig.CoreStack(GreenStraight);

    rig.Interact(core);

    Assert.Equal("iiex-flask-greencore", rig.LastError);
    Assert.Equal(0, Cored(rig));
    Assert.Same(core, rig.Held);
  }

  [Fact]
  // Fails when a core is taken once metal stands in the mould: a solid casting turns into a cored one.
  public void A_core_after_the_pour_refuses_coreseat() {
    var rig = Pressed(1);
    rig.Pour(Units, 1500f);

    rig.Interact(rig.CoreStack(Straight));

    Assert.Equal("iiex-flask-coreseat", rig.LastError);
    Assert.Equal(0, Cored(rig));
  }

  [Fact]
  // Fails when the core is asked after the station's verbs: hardened metal then answers handfull.
  public void A_core_at_a_hardened_casting_refuses_coreseat() {
    var rig = Pressed(1);
    rig.Pour(Units, 1500f).CoolToHardened();

    rig.Interact(rig.CoreStack(Straight));

    Assert.Equal("iiex-flask-coreseat", rig.LastError);
    Assert.Equal(0, Cored(rig));
  }

  [Fact]
  // Fails when cc_cores is not read back: a reloaded pit forgets its cores.
  public void Cores_saved_and_loaded() {
    var rig = Pressed(2);
    rig.Interact(rig.CoreStack(Straight));
    var tree = new TreeAttribute();
    rig.Cell.ToTreeAttributes(tree);
    ReflectionHelpers.SetField(rig.Cell, "_cores", 0);

    rig.Cell.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(1, tree.GetInt("cc_cores"));
    Assert.Equal(1, Cored(rig));
  }

  [Fact]
  // Fails when a pour is refused for a missing core.
  public void Pouring_is_never_refused_for_a_missing_core() {
    var rig = Pressed(2);

    rig.PourUntilFull(1500f);

    Assert.Equal(
      2 * Units + Share,
      rig.Cell.GetBehavior<ExpandedLib.Industry.Molten.BEBehaviorMoltenCell>()!.CellAmount
    );
  }

  [Fact]
  // Fails when the HUD does not turn from the core wanted to the count once every piece is cored.
  public void The_hud_names_the_core_until_every_piece_has_one() {
    var rig = Pressed(2);
    rig.Interact(rig.CoreStack(Straight));
    Assert.Equal(["exlib:sandstation-core"], CoreLines(rig));

    rig.Interact(rig.CoreStack(Straight));

    Assert.Equal(["exlib:sandstation-cored"], CoreLines(rig));
  }

  private static string[] CoreLines(CastingCellScenes rig) {
    var dsc = new StringBuilder();
    rig.Cell.GetBlockInfo(rig.Player, dsc);
    return
    [
      .. dsc.ToString()
        .Split('\n', System.StringSplitOptions.TrimEntries)
        .Where(line => line.Contains("core")),
    ];
  }

  #endregion

  #region Shake-out

  private static CastingCellScenes Poured(int pressed, int cored) {
    var rig = Pressed(pressed);
    for (int i = 0; i < cored; i++)
      rig.Interact(rig.CoreStack(Straight));
    rig.PourUntilFull(1500f).CoolToHardened();
    rig.InteractEmptyHanded();
    return rig;
  }

  [Fact]
  // Fails when the cored count is ignored: all three full pieces yield and no scrap comes back.
  public void Uncored_piece_returns_scrap() {
    var rig = Poured(3, 2);

    Assert.Equal(
      2,
      Assert
        .Single(
          rig.Harvested,
          s => s.Collectible.Code.ToString() == "iiex:cast-castpipestraight"
        )
        .StackSize
    );
    Assert.Contains(
      rig.Harvested,
      s => s.Collectible.Code.ToString() == rig.ScrapCode
    );
  }

  [Fact]
  // Fails when the scrap of the uncored piece is not returned: units go in and fewer come out.
  public void Mass_in_equals_mass_out_with_one_uncored() {
    var rig = Poured(3, 2);

    int parts = rig
      .Harvested.Where(s =>
        s.Collectible.Code.ToString() == "iiex:cast-castpipestraight"
      )
      .Sum(s => s.StackSize);
    int scrapBits = rig
      .Harvested.Where(s => s.Collectible.Code.ToString() == rig.ScrapCode)
      .Sum(s => s.StackSize);

    Assert.Equal(3 * Units + Share, parts * Units + scrapBits * 5);
  }

  [Fact]
  // Fails when the cores are not cleared at shake-out: the next impression starts with its pieces cored.
  public void Shake_out_clears_the_cores() {
    var rig = Poured(2, 2);

    Assert.Equal(0, Cored(rig));
  }

  #endregion

  #region Drawing

  private static Shape Filling(string kind) =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"pitflask-filling-castpipe{kind}.json"
        )
      )
    )!;

  private static string[] Paths(Shape shape) =>
    [.. ExShapeElements.AllPaths(shape)];

  [Theory]
  [InlineData("straight", 4)]
  [InlineData("bend", 2)]
  [InlineData("tjunction", 2)]
  [InlineData("xjunction", 2)]
  [InlineData("junction", 1)]
  [InlineData("corner", 1)]
  // Fails when the group is always shown: a piece with no core still draws one, or the seated one is cut.
  public void Seated_core_is_drawn(string kind, int pieces) {
    Shape shape = Filling(kind);
    bool loose = shape.Elements.Any(e => e.Name == "Core1");
    string Core(int piece) =>
      loose ? $"Core{piece}" : $"Piece{piece}/Bedded/Core{piece}";

    string[] none = Paths(SandStationLogic.PrunedToPressed(shape, pieces, 0));
    string[] one = Paths(SandStationLogic.PrunedToPressed(shape, pieces, 1));

    Assert.Contains(Core(1), Paths(shape));
    Assert.DoesNotContain(Core(1), none);
    Assert.Contains(Core(1), one);
    if (pieces > 1)
      Assert.DoesNotContain(Core(pieces), one);
  }

  /// <summary>The filling, its piece count and its mirrored twin of every casting job that names a core.</summary>
  public static TheoryData<string, int> CoredFillings() {
    var data = new TheoryData<string, int>();
    string jobs = Path.Combine(RepoPaths.Assets("iiex"), "config", "jobs");
    foreach (
      string file in Directory
        .EnumerateFiles(jobs, "*.json", SearchOption.AllDirectories)
        .Order()
    ) {
      JObject job = JObject.Parse(File.ReadAllText(file));
      if (job["work"]?["core"] == null)
        continue;
      string filling = ((string)job["show"]!["filling"]!).Split(':')[1];
      int pieces = (int?)job["outputs"]![0]!["quantity"] ?? 1;
      data.Add(filling, pieces);
      data.Add($"{filling}-right", pieces);
    }
    return data;
  }

  [Theory]
  [MemberData(nameof(CoredFillings))]
  // Fails when a cored filling draws a core outside its Core<k> group: the round column head's core back among the loose sand, or one piece's group renamed.
  public void Every_cored_filling_groups_the_core_of_each_piece(
    string filling,
    int pieces
  ) {
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", $"{filling}.json")
      )
    )!;

    string[] none = Paths(SandStationLogic.PrunedToPressed(shape, pieces, 0));
    string[] all = Paths(
      SandStationLogic.PrunedToPressed(shape, pieces, pieces)
    );

    for (int k = 1; k <= pieces; k++) {
      string[] group = [$"Core{k}", $"Piece{k}/Bedded/Core{k}"];
      Assert.Single(all.Intersect(group));
      Assert.Empty(none.Intersect(group));
    }
    Assert.NotEqual(all, none);
  }

  [Fact]
  // Fails when the entity hands the mesh no cored count: the drawing shows every core of a pit with none seated.
  public void The_entity_draws_only_the_seated_cores() {
    var rig = Pressed(3);
    int Limit() =>
      (int)
        typeof(BlockEntitySandStation)
          .GetProperty(
            "CoredLimit",
            System.Reflection.BindingFlags.NonPublic
              | System.Reflection.BindingFlags.Instance
          )!
          .GetValue(rig.Cell)!;

    Assert.Equal(0, Limit());
    rig.Interact(rig.CoreStack(Straight));
    Assert.Equal(1, Limit());
  }

  #endregion

  #region Patterns

  [Theory]
  [InlineData("straight")]
  [InlineData("bend")]
  [InlineData("tjunction")]
  [InlineData("xjunction")]
  [InlineData("junction")]
  [InlineData("corner")]
  // Fails when a pipe pattern drops its core or names another kind's.
  public void Each_pipe_pattern_names_its_dry_core(string shape) {
    Assert.True(
      CastingJobSeeds.TryFor(
        $"castpipe{shape}",
        "pitflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    Assert.Equal(
      $"iiex:{CoreItemDefinitions.DryPrefix}castpipe{shape}",
      spec!.Core
    );
  }

  private static MoldSpec PitMold(string type) {
    Assert.True(
      CastingJobSeeds.TryFor(
        type,
        "pitflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  [Theory]
  [InlineData("baseround", "round")]
  [InlineData("shaftround", "round")]
  [InlineData("headround", "round")]
  [InlineData("basesquare", "square")]
  [InlineData("shaftsquare", "square")]
  [InlineData("headsquare", "square")]
  // Fails when a column pattern drops its core or names the other section's.
  public void Each_column_pattern_names_its_dry_core(
    string part,
    string section
  ) {
    Assert.Equal(
      $"iiex:{CoreItemDefinitions.DryPrefix}castcolumn{section}",
      PitMold($"castcolumn{part}").Core
    );
  }

  [Theory]
  [InlineData("baseround", "round-base", 710, 3, 300)]
  [InlineData("basesquare", "square-base", 770, 3, 295)]
  [InlineData("headsquare", "square-head", 940, 3, 295)]
  // Fails when a column row pours a count other than the filling's Piece groups, loses its head share, or sets a cavity outside its piece's level sand (mutant: the round base row's units 700, or its share 0).
  public void A_column_row_pours_its_drawn_pieces_and_head(
    string part,
    string output,
    int units,
    int pieces,
    int share
  ) {
    MoldSpec spec = PitMold($"castcolumn{part}");
    JArray elements = (JArray)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "casting",
            $"pitflask-filling-castcolumn{part}.json"
          )
        )
      )["elements"]!;
    var levels = elements
      .Where(e => ((string)e["name"]!).StartsWith("Piece"))
      .Select(e =>
        e["children"]!.Single(c => (string)c["name"]! == "Level")["children"]!
      )
      .Select(sand =>
        (
          X1: sand.Min(b => (float)b["from"]![0]!),
          X2: sand.Max(b => (float)b["to"]![0]!),
          Z1: sand.Min(b => (float)b["from"]![2]!),
          Z2: sand.Max(b => (float)b["to"]![2]!)
        )
      )
      .ToList();

    Assert.Equal($"iiex:castcolumn-{output}", spec.Output.Code.ToString());
    Assert.Equal(pieces, levels.Count);
    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal(share, spec.Share);
    Assert.Equal(pieces, spec.Cavity.Length);
    for (int k = 0; k < pieces; k++) {
      Assert.InRange(spec.Cavity[k].X1, levels[k].X1, levels[k].X2);
      Assert.InRange(spec.Cavity[k].X2, levels[k].X1, levels[k].X2);
      Assert.InRange(spec.Cavity[k].Z1, levels[k].Z1, levels[k].Z2);
      Assert.InRange(spec.Cavity[k].Z2, levels[k].Z1, levels[k].Z2);
    }
  }

  #endregion
}
