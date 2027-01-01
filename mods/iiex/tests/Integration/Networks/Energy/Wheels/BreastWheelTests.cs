using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Recipes.Grid.Networks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The breast wheel megablocks: both sizes' footprints, cores and ports, placement over solid and water
/// cells, the staged bills and the port that joins the "mpshaft" run once the rim gearing is paid.</summary>
public class BreastWheelTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  private static ExBlockDef Def(string size) =>
    BlockBreastWheel.Definitions("iiex").ElementAt(size == "large" ? 1 : 0);

  private static ExBlockDef MirrorDef(string size) =>
    BlockBreastWheel.Definitions("iiex").ElementAt(size == "large" ? 3 : 2);

  private static JArray Stages(string size) => DefinitionStages.Of(Def(size));

  private static JArray Offsets(string size) =>
    (JArray)
      DefinitionLayouts.Resolved(Def(size))["attributes"]!["fillerOffsets"]!;

  private static (int X, int Y, int Z) Cell(JToken o) =>
    ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!);

  #region Diagram

  // Fails when the large wheel's bench recipe is keyed to another diagram than the normal wheel's, or the two recipes
  // stop being told apart by layout: a 2 x 1 laid BM for the normal wheel and a 2 x 1 laid MB for the large.
  [Fact]
  public void Breast_wheel_diagram_serves_both_wheels() {
    JObject[] grids =
    [
      .. (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", typeof(BlockBreastWheel).Assembly)
            .OfType<ExRecipeDef>()
            .Single(d => d.Code == "breastwheel")
            .ToJson()
      ).Cast<JObject>(),
    ];

    JObject Grid(string output) =>
      grids.Single(g => (string)g["output"]!["code"]! == output);
    JObject normal = Grid("iiex:mpenergy-breastwheel-normal-{brick}-n");
    JObject large = Grid("iiex:mpenergy-breastwheel-large-{brick}-n");

    Assert.Equal(2, grids.Length);
    foreach (JObject grid in new[] { normal, large })
      Assert.Equal(
        "iiex:diagram-mpenergy-breastwheel",
        (string)grid["attributes"]!["diagram"]!
      );
    Assert.Equal("BM", (string)normal["ingredientPattern"]!);
    Assert.Equal("MB", (string)large["ingredientPattern"]!);
    Assert.Equal(21, (int)large["ingredients"]!["B"]!["quantity"]!);
  }

  #endregion

  #region Held

  // Fails when a size's definition drops the hidden hold: that size's bed is held in the hand as a drawn course.
  [Fact]
  public void Every_bed_variant_is_hidden_in_the_hand() {
    TestWorld world = Stand();
    Block[] beds =
    [
      .. world.World.Blocks.Where(b =>
        b.Code?.ToString().StartsWith("iiex:mpenergy-breastwheel-") == true
      ),
    ];

    Assert.Equal(2 * 7 * 4, beds.Length);
    Assert.All(
      beds,
      b =>
        Assert.Equal("hidden", b.Attributes?["itemViews"]?["held"]?.AsString())
    );
  }

  #endregion

  #region Footprint

  // Fails when a cell is added to or dropped from a wheel's footprint, or two rows name one cell.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void The_footprint_has_the_planned_cell_count(string size) {
    Assert.Equal(
      size == "large" ? 286 : 90,
      Offsets(size).Select(Cell).Distinct().Count()
    );
  }

  // Fails when the port moves off the gear-side wall's outer face or a second cell hosts a node.
  [Theory]
  [InlineData("normal", 1, 2, -1)]
  [InlineData("large", 2, 3, -2)]
  public void Only_the_port_cell_hosts_a_main_size_node_on_the_gear_side_wall(
    string size,
    int x,
    int y,
    int z
  ) {
    JToken port = Assert.Single(Offsets(size), o => o["behaviors"] is JArray);

    Assert.Equal((x, y, z), Cell(port));
    JToken member = Assert.Single((JArray)port["behaviors"]!);
    Assert.Equal("mpshaft", (string)member["properties"]!["networkType"]!);
    Assert.Equal("north", (string)member["face"]!);
  }

  #endregion

  #region Placement

  private static TestWorld Stand() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    IndustryModule.RegisterNetworkTypes(world.Networks);
    Define(
      world,
      ExDefinitions
        .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
        .Single()
    );
    foreach (ExBlockDef def in BlockBreastWheel.Definitions("iiex"))
      Define(world, def);
    return world;
  }

  private static void Define(TestWorld world, ExBlockDef def) {
    foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
      world.DefineBlock(def, variant);
  }

  private static string Code(string size) =>
    $"iiex:mpenergy-breastwheel-{size}-cream-n";

  private static bool TryPlace(TestWorld world, string size, out string failure) {
    Block held = world.World.GetBlock(new AssetLocation(Code(size)));
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(Origin.X + 0.5, Origin.Y, Origin.Z + 4.5);
    failure = "";
    return held.TryPlaceBlock(
      world.World,
      player.Player,
      new ItemStack(held),
      new BlockSelection {
        Position = Origin.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      ref failure
    );
  }

  private static BlockPos? PrincipalAt(TestWorld world, BlockPos pos) =>
    (world.GetBlockEntity(pos) as BlockEntityStructureFiller)?.Principal;

  // Fails when a size's placed fillers stop covering its footprint, or one answers for another principal.
  [Theory]
  [InlineData("normal", 90)]
  [InlineData("large", 286)]
  public void A_placed_wheel_holds_every_cell_with_the_core_as_its_principal(
    string size,
    int fillers
  ) {
    using TestWorld world = Stand();

    Assert.True(TryPlace(world, size, out string failure), failure);

    var held = Offsets(size)
      .Select(Cell)
      .Where(c => PrincipalAt(world, Origin.AddCopy(c.X, c.Y, c.Z)) == Origin)
      .ToList();
    Assert.Equal(fillers, held.Count);
    Assert.Equal(
      size == "large" ? (2, 3, -2) : (1, 2, -1),
      Cell(Assert.Single(Offsets(size), o => o["behaviors"] is JArray))
    );
    Assert.Equal(
      Code(size),
      world.World.BlockAccessor.GetBlock(Origin).Code.ToString()
    );
  }

  // Fails when HasRoom accepts any cell: a solid block in the footprint no longer refuses the placement.
  [Theory]
  [InlineData("normal", 1, 4, 0)]
  [InlineData("large", -3, 7, -2)]
  public void A_solid_cell_in_the_footprint_refuses_the_placement(
    string size,
    int x,
    int y,
    int z
  ) {
    using TestWorld world = Stand();
    world.Place(
      Origin.AddCopy(x, y, z),
      TestBlocks.Configure(new Block(), "game:rock-granite", 200)
    );

    Assert.False(TryPlace(world, size, out _));
    Assert.Equal(0, world.World.BlockAccessor.GetBlock(Origin).Id);
  }

  // Fails when HasRoom counts water as taken: the tail race could not be dug into a stream.
  [Fact]
  public void A_water_cell_in_the_footprint_does_not_refuse_the_placement() {
    using TestWorld world = Stand();
    var water = TestBlocks.Configure(
      new BlockForFluidsLayer(),
      "game:water-still-7",
      201
    );
    water.LiquidCode = "water";
    water.MatterState = EnumMatterState.Liquid;
    world.Place(Origin.AddCopy(-2, 0, 0), water);

    Assert.True(TryPlace(world, "normal", out string failure), failure);
  }

  #endregion

  #region Stages

  private static (string Code, int Quantity)[] Bill(string size, int stage) =>
    [
      .. ((JArray)Stages(size)[stage]["requireStacks"]!).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static string[] Codes(string size, int stage) =>
    [.. Bill(size, stage).Select(b => b.Code)];

  // Courses of masonry above the bed: the large wheel's breast is five blocks high.
  private static int Courses(string size) => size == "large" ? 5 : 3;

  // The ironwork stages after the bed and the courses, in build order; the normal wheel has no middle ring, no second
  // sole stage and no separate sluice stage.
  private static readonly string[] LargeIron =
  [
    "soles",
    "axle",
    "centresN",
    "centresS",
    "middle",
    "shroudsN",
    "shroudsS",
    "solesA",
    "solesB",
    "pinion",
    "pentrough",
    "sluice",
  ];

  private static readonly string[] NormalIron =
  [
    "soles",
    "axle",
    "centresN",
    "centresS",
    "shroudsN",
    "shroudsS",
    "sole",
    "pinion",
    "pentrough",
  ];

  private static int Iron(string size, string name) {
    string[] order = size == "large" ? LargeIron : NormalIron;
    int at = Array.IndexOf(order, name == "sluice" ? order[^1] : name);
    return Courses(size) + 1 + at;
  }

  private static JToken Stage(string size, int stage) => Stages(size)[stage];

  // Fails when the stage count moves off the bed, a stage a course, and the ironwork a part a stage.
  [Theory]
  [InlineData("normal", 13)]
  [InlineData("large", 18)]
  public void The_wheel_is_built_in_a_bed_the_courses_and_the_ironwork_by_part(
    string size,
    int count
  ) {
    Assert.Equal(count, Stages(size).Count);
  }

  private static string ShapeFile(string size) =>
    Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "mpenergy",
      size == "large" ? "breastwheellarge.json" : "breastwheel.json"
    );

  // Fails when the drawing is shifted off its footprint along the run: the wheel's origin is the core's cell, one cell
  // (16 voxels) past the gear-side wall for the large wheel.
  [Theory]
  [InlineData("normal", 0)]
  [InlineData("large", -16)]
  public void The_drawing_sits_on_the_footprint_along_the_run(
    string size,
    int origin
  ) {
    JArray elements = (JArray)
      JObject.Parse(File.ReadAllText(ShapeFile(size)))["elements"]!;
    Assert.All(elements, e => Assert.Equal(origin, (double)e["from"]![2]!, 3));
  }

  private static string[] ShapeLeaves(string size) {
    string path = ShapeFile(size);
    var leaves = new List<string>();
    void Walk(JToken? elements, string prefix) {
      foreach (JToken e in elements ?? new JArray()) {
        string name = prefix + (string)e["name"]!;
        if (e["children"] is not JArray { Count: > 0 } kids)
          leaves.Add(name);
        else
          Walk(kids, name + "/");
      }
    }
    Walk(JObject.Parse(File.ReadAllText(path))["elements"], "");
    return [.. leaves];
  }

  private static string[] MasonryLeaves(string size) =>
    [.. ShapeLeaves(size).Where(l => l.StartsWith("Masonry/"))];

  private static string[] Shown(string size, int completed) {
    using var world = new TestWorld();
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(Wheel(world, size), "rcc")!;
    rcc.CurrentCompletedStage = completed;
    string[] shown = rcc.getShapeElements();
    return [.. ShapeLeaves(size).Where(l => ExShapeElements.Matches(l, shown))];
  }

  private static string[] MasonryShown(string size, int completed) =>
    [.. Shown(size, completed).Where(l => l.StartsWith("Masonry/"))];

  // Fails when a course stage reveals masonry of a higher course, or the bed stage reveals any wall: all of it in
  // stage 1.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void A_course_stage_reveals_only_the_courses_laid(string size) {
    string[] bed = MasonryShown(size, 0);
    Assert.NotEmpty(bed);
    Assert.All(bed, l => Assert.StartsWith("Masonry/TailRace/", l));

    for (int laid = 1; laid <= Courses(size); laid++) {
      string[] shown = MasonryShown(size, laid);
      Assert.Contains(shown, l => l.EndsWith($"Column{laid - 1}"));
      Assert.DoesNotContain(
        shown,
        l => l.EndsWith($"Column{laid}") && l.Contains("/Breast/")
      );
      Assert.All(
        shown.Where(l => l.Contains("/Piers/")),
        l => Assert.True(int.Parse(l[^1..]) < laid, l)
      );
    }
  }

  // Fails when a masonry element of the shape belongs to no stage, so the finished wheel lacks it.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void The_bed_and_the_courses_raise_every_masonry_element(string size) {
    Assert.Equal(
      MasonryLeaves(size).Order(),
      MasonryShown(size, Courses(size)).Order()
    );
  }

  private static int Paid(string size, int stage, string code) =>
    Bill(size, stage).Where(b => b.Code.Contains(code)).Sum(b => b.Quantity);

  // Fails when the stage bills stop summing to the wheel's brick and mortar totals, or a course stage pays no mortar.
  [Theory]
  [InlineData("normal", 60, 16)]
  [InlineData("large", 126, 29)]
  public void The_masonry_stages_pay_the_whole_brick_and_mortar_bill(
    string size,
    int bricks,
    int mortar
  ) {
    int[] stages = [.. Enumerable.Range(0, Courses(size) + 1)];
    Assert.Equal(bricks, stages.Sum(i => Paid(size, i, "burnedbrick")));
    Assert.Equal(mortar, stages.Sum(i => Paid(size, i, "mortar")));
    Assert.All(stages, i => Assert.True(Paid(size, i, "mortar") >= 1));
  }

  // Fails when a masonry stage's brick or mortar share moves off the volume it lays (the far wall's included), the
  // bed first.
  [Theory]
  [InlineData("normal", new[] { 6, 20, 18, 16 }, new[] { 2, 5, 5, 4 })]
  [InlineData(
    "large",
    new[] { 21, 27, 28, 24, 21, 5 },
    new[] { 5, 6, 6, 6, 5, 1 }
  )]
  public void Each_masonry_stage_pays_its_share_of_the_bill(
    string size,
    int[] bricks,
    int[] mortar
  ) {
    int[] stages = [.. Enumerable.Range(0, Courses(size) + 1)];
    Assert.Equal(bricks, stages.Select(i => Paid(size, i, "burnedbrick")));
    Assert.Equal(mortar, stages.Select(i => Paid(size, i, "mortar")));
  }

  // Fails when a course stage raises a Pier path in place of the far wall's blocks, or leaves one far column out of
  // its course.
  [Theory]
  [InlineData("normal", 6, 3)]
  [InlineData("large", 8, 4)]
  public void Each_course_raises_the_far_wall_blocks_of_its_height(
    string size,
    int columns,
    int courses
  ) {
    Assert.DoesNotContain(ShapeLeaves(size), l => l.Contains("/Piers/Pier"));
    for (int course = 0; course < courses; course++) {
      string[] before = Shown(size, course);
      string[] added = [.. Shown(size, course + 1).Except(before)];
      Assert.All(
        Enumerable.Range(0, columns),
        column => Assert.Contains($"Masonry/Piers/Far{column}{course}", added)
      );
      Assert.DoesNotContain(added, l => l.Contains("/Piers/Pier"));
    }
  }

  // Fails when the bench recipe pays more or less than the bed stage records, so the courses are paid twice or the
  // dismantle refunds less than the recipe took.
  [Theory]
  [InlineData("normal", 0)]
  [InlineData("large", 1)]
  public void The_bench_recipe_pays_the_bed_stage_bill(string size, int at) {
    JToken recipe = JArray.FromObject(
      EnergyRecipeDefinitions
        .Definitions("iiex")
        .Single(d => d.Location.ToString().Contains("breastwheel"))
        .ToJson()
    )[at];
    JToken ingredients = recipe["ingredients"]!;
    Assert.Equal(
      Paid(size, 0, "burnedbrick"),
      (int)ingredients["B"]!["quantity"]!
    );
    Assert.Equal(Paid(size, 0, "mortar"), (int)ingredients["M"]!["quantity"]!);
    Assert.Equal(2, ((JObject)ingredients).Count);
  }

  // Fails when a course stage stops naming the trowel, or the bed takes a tool.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void Course_stages_name_the_trowel(string size) {
    Assert.Null(Stage(size, 0)["tool"]);
    for (int course = 1; course <= Courses(size); course++) {
      JToken stage = Stage(size, course);
      Assert.Equal("iiex:trowel-*", (string?)stage["tool"]);
    }
  }

  private static string Part(string size, string stage) =>
    (size, stage) switch {
      ("normal", "centresN") =>
        @"^(Centres/BossN|Arms/ArmN\d+[ab]|Arms/Brace0[135]/)",
      ("normal", "centresS") =>
        @"^(Centres/BossS|Arms/ArmS\d+[ab]|Arms/Brace0[246]/)",
      ("large", "centresN") =>
        @"^(Centres/BossN|Arms/ArmN\d+[abc]$|Arms/Brace\d+/Brace\d+N[abc]$)",
      ("large", "centresS") =>
        @"^(Centres/BossS|Arms/ArmS\d+[abc]$|Arms/Brace\d+/Brace\d+S[abc]$)",
      (_, "middle") => @"^MiddleRing/",
      (_, "shroudsN") => @"^Shrouds/North/",
      (_, "shroudsS") => @"^Shrouds/South/",
      (_, "solesA") =>
        @"^(Sole/Sole(0\d|1\d|2[0-4])[NMS]$|Buckets/B(0\d|1\d|2[0-4])/|Stays/Plane[12]/)",
      (_, "solesB") =>
        @"^(Sole/Sole(2[5-9]|[34]\d)[NMS]$|Buckets/B(2[5-9]|[34]\d)/|Stays/Plane[34]/)",
      ("large", "pentrough") => @"^Pentrough/(?!Bearing)",
      ("large", "sluice") => @"^(Pentrough/Bearing|Shuttle/|Sluice/)",
      _ => throw new ArgumentException(stage),
    };

  // Fails when a split ironwork stage reveals the elements of another part (the old single stage's elements in its
  // first half), or the stages together leave a drawn element unraised.
  [Theory]
  [InlineData("normal", "centresN")]
  [InlineData("normal", "centresS")]
  [InlineData("normal", "shroudsN")]
  [InlineData("normal", "shroudsS")]
  [InlineData("large", "centresN")]
  [InlineData("large", "centresS")]
  [InlineData("large", "middle")]
  [InlineData("large", "shroudsN")]
  [InlineData("large", "shroudsS")]
  [InlineData("large", "solesA")]
  [InlineData("large", "solesB")]
  [InlineData("large", "pentrough")]
  [InlineData("large", "sluice")]
  public void A_split_stage_reveals_only_its_own_part(string size, string stage) {
    int at = Iron(size, stage);
    string[] before = Shown(size, at - 1);
    string[] added = [.. Shown(size, at).Except(before)];

    Assert.NotEmpty(added);
    Assert.All(added, l => Assert.Matches(Part(size, stage), l));
  }

  // Fails when a drawn element belongs to no stage, so the finished wheel lacks it.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void The_stages_together_raise_every_drawn_element(string size) {
    Assert.Equal(
      ShapeLeaves(size).Where(l => !l.StartsWith("Water/")).Order(),
      Shown(size, Stages(size).Count - 1).Order()
    );
  }

  private static int Sum(
    string size,
    string[] stages,
    System.Func<string, bool> match
  ) =>
    stages.Sum(n =>
      Bill(size, Iron(size, n)).Where(b => match(b.Code)).Sum(b => b.Quantity)
    );

  // Fails when the split bills stop summing to the old totals, the ring shrouds leave the gear side's stage, or the
  // centres, soles and pentrough pay other than a centre casting, 3 casing plates, and 2 (normal) or 6 (large), or any bolt.
  [Theory]
  [InlineData("normal", 2, 8, 0, 0, 12, 4, 4, 0, 0, 3)]
  [InlineData("large", 2, 48, 0, 8, 16, 4, 20, 0, 16, 7)]
  public void The_split_bills_sum_to_the_old_totals(
    string size,
    int centrePlates,
    int rods,
    int centreBolts,
    int middle,
    int shrouds,
    int shroudBolts,
    int plates,
    int plateBolts,
    int stays,
    int beams
  ) {
    bool large = size == "large";
    string[] centres = large
      ? ["centresN", "centresS", "middle"]
      : ["centresN", "centresS"];
    string[] shroudStages = ["shroudsN", "shroudsS"];
    string[] soles = large ? ["solesA", "solesB"] : ["sole"];
    string[] pentrough = large ? ["pentrough", "sluice"] : ["pentrough"];
    bool Bolt(string c) => c == "iiex:bolt";

    Assert.Equal(
      centrePlates,
      Sum(size, centres, c => c == "iiex:cast-breastwheel-centre")
    );
    Assert.Equal(3, Sum(size, ["soles"], c => c == "iiex:castplate-casing"));
    Assert.Equal(rods, Sum(size, centres, c => c == "game:rod-iron"));
    Assert.Equal(centreBolts, Sum(size, centres, Bolt));
    Assert.Equal(middle, Sum(size, centres, c => c.Contains("middlering")));
    Assert.Equal(
      shrouds,
      Sum(size, ["shroudsN"], c => c.EndsWith("-ringshroud"))
    );
    Assert.Equal(0, Sum(size, ["shroudsS"], c => c.EndsWith("-ringshroud")));
    Assert.Equal(shrouds, Sum(size, ["shroudsS"], c => c.EndsWith("-shroud")));
    Assert.Equal(0, Sum(size, ["shroudsN"], c => c.EndsWith("-shroud")));
    Assert.Equal(shroudBolts, Sum(size, shroudStages, Bolt));
    Assert.Equal(plates, Sum(size, soles, c => c.Contains("metalplate")));
    Assert.Equal(plateBolts, Sum(size, soles, Bolt));
    Assert.Equal(stays, Sum(size, soles, c => c.Contains("stays")));
    Assert.Equal(beams, Sum(size, pentrough, c => c.EndsWith("-beam")));
    Assert.Equal(0, Sum(size, pentrough, Bolt));
    Assert.Equal(0, Sum(size, ["soles"], Bolt));
    Assert.Equal(
      large ? 6 : 2,
      Sum(size, ["pentrough"], c => c == "iiex:castplate-casing")
    );
  }

  // Fails when the axle or the rim gearing pays a different shaft than SH1's main, or the sluice other than two
  // pinions.
  [Fact]
  public void The_axle_and_pinion_pay_the_main_shaft_and_the_sluice_two_pinions() {
    Assert.Equal(
      ("iiex:mpenergy-shaft-main-ns", 3),
      Bill("normal", Iron("normal", "axle"))
        .Single(b => b.Code.Contains("shaft-main"))
    );
    Assert.Equal(
      ("iiex:mpenergy-shaft-main-ns", 5),
      Bill("large", Iron("large", "axle"))
        .Single(b => b.Code.Contains("shaft-main"))
    );
    Assert.Equal(
      ("iiex:mpenergy-shaft-main-ns", 1),
      Bill("normal", Iron("normal", "pinion"))
        .Single(b => b.Code.Contains("shaft-main"))
    );
    Assert.Equal(
      ("iiex:pinion", 2),
      Bill("normal", Iron("normal", "sluice"))
        .Single(b => b.Code == "iiex:pinion")
    );
  }

  // Fails when a fat payment returns to the axle stage or the rim gearing stage.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void The_axle_and_rim_gearing_stages_take_no_grease(string size) {
    foreach (int stage in new[] { Iron(size, "axle"), Iron(size, "pinion") })
      Assert.DoesNotContain(Codes(size, stage), c => c.Contains("fat"));
  }

  // Fails when the axle or rim gearing stage pays no bolt bundle for the plummers' cap bolts it draws (four, then two),
  // or pays by the count of items instead of bundles.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void The_plummer_stages_pay_a_bolt_bundle_for_their_cap_bolts(
    string size
  ) {
    foreach (string stage in new[] { "axle", "pinion" })
      Assert.Equal(
        1,
        Bill(size, Iron(size, stage))
          .Single(b => b.Code == "iiex:bolt")
          .Quantity
      );
  }

  // Fails when a stage pays other than a bundle for each eight bolts its added elements draw (the plummers' four and two,
  // a shroud side's twelve or sixteen), or pays bolts for a stage that draws none.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void Each_stage_pays_the_bolts_its_elements_draw(string size) {
    string[] before = Shown(size, 0);
    for (int stage = 1; stage < Stages(size).Count; stage++) {
      string[] now = Shown(size, stage);
      int drawn = now.Except(before)
        .Count(l => l.Split('/')[^1].Contains("Bolt"));
      before = now;

      Assert.Equal(
        BoltBundles.Of(drawn),
        Bill(size, stage).Where(b => b.Code == "iiex:bolt").Sum(b => b.Quantity)
      );
    }
  }

  // Fails when the large wheel's sluice shaft or shrouds fall back to the normal wheel's counts.
  [Fact]
  public void The_large_wheel_takes_the_drawn_counts() {
    Assert.Equal(
      ("game:rod-iron", 1),
      Bill("normal", Iron("normal", "sluice"))
        .Single(b => b.Code == "game:rod-iron")
    );
    Assert.Equal(
      ("game:rod-iron", 2),
      Bill("large", Iron("large", "sluice"))
        .Single(b => b.Code == "game:rod-iron")
    );
    Assert.Equal(
      12,
      Bill("normal", Iron("normal", "shroudsN"))
        .First(b => b.Code.Contains("shroud"))
        .Quantity
    );
    Assert.Equal(
      16,
      Bill("large", Iron("large", "shroudsN"))
        .First(b => b.Code.Contains("shroud"))
        .Quantity
    );
  }

  private sealed class StubBlockEntity : BlockEntity;

  // A construction behaviour on a bare block entity, its stages read from the shipped table and every code in them
  // registered so a refund resolves.
  private static ExRightClickConstructable Wheel(TestWorld world, string size) {
    var items = new List<CollectibleObject>();
    foreach (JToken stage in Stages(size))
      foreach (JToken ingredient in (JArray?)stage["requireStacks"] ?? []) {
        string code = ((string)ingredient["code"]!)
          .Replace("{brick}", "cream")
          .Replace("*", "iron")
          .Replace("{metal}", "iron");
        if (items.Any(i => i.Code.ToString() == code))
          continue;
        if ((string?)ingredient["type"] == "block") {
          var block = TestBlocks.Configure(new Block(), code, 300 + items.Count);
          world.Register(block);
          items.Add(block);
        } else
          items.Add(world.RegisterItem(code));
      }
    List<CollectibleObject> all = [.. world.World.Collectibles.Union(items)];
    world.World.Collectibles.Returns(all);

    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), Code(size), 4999),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    behavior.Initialize(
      world.Api,
      new JsonObject(
        (JObject)
          DefinitionLayouts.Resolved(Def(size))["entityBehaviors"]!.Single(b =>
            (string?)b["name"] == "ExRightClickConstructable"
          )["properties"]!
      )
    );
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(behavior, "rcc")!;
    rcc.StoredWildCards["brick"] = "cream";
    return behavior;
  }

  // Fails when a dismantle returns the last built stage only: stage 4 must give back the bills of stages 1 to 4.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void Dismantling_at_stage_four_returns_the_bills_of_stages_one_to_four(
    string size
  ) {
    using var world = new TestWorld();
    ExRightClickConstructable wheel = Wheel(world, size);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(wheel, "rcc")!;
    rcc.CurrentCompletedStage = 3;

    ItemStack[] refund = wheel.GetConstructionDrops(1f, new Random(1));

    (string, int)[] expected =
    [
      .. Enumerable
        .Range(0, 4)
        .SelectMany(i => Bill(size, i))
        .Select(b =>
          (
            b.Code.Replace("{brick}", "cream").Replace("{metal}", "iron"),
            b.Quantity
          )
        ),
    ];
    Assert.Equal(
      expected,
      refund.Select(s => (s.Collectible.Code.ToString(), s.StackSize))
    );
  }

  // Fails when a wheel broken before its first course gives nothing (mutant: GetDrops always empty), when one with a
  // course gives its block beside the bed's materials (mutant: GetDrops asks no stage), or when either drops its facing.
  [Theory]
  [InlineData("normal", 0, "iiex:mpenergy-breastwheel-normal-cream-n")]
  [InlineData("large", 0, "iiex:mpenergy-breastwheel-large-cream-n")]
  [InlineData("normal", 1, null)]
  [InlineData("large", 1, null)]
  public void A_wheel_gives_its_block_until_its_first_course(
    string size,
    int stage,
    string? block
  ) {
    var w = new FacingWorld(BlockBreastWheel.Definitions("iiex").ToArray());
    var wheel = w
      .Defined.OfType<BlockBreastWheel>()
      .Single(b =>
        b.Variant["type"] == "breastwheelmirror"
        && b.Variant["size"] == size
        && b.Variant["brick"] == "cream"
        && b.Variant["side"] == "s"
      );
    var be = new BlockEntityBreastWheel { Block = wheel, Pos = Origin.Copy() };
    RccFake.Plant(be, stage, 3);
    w.World.Place(Origin, wheel, be);

    ItemStack[] drops = wheel.GetDrops(w.World.World, Origin, null);

    Assert.Equal(
      block == null ? [] : [(block, 1)],
      drops.Select(s => (s.Collectible.Code.ToString(), s.StackSize))
    );
  }

  // Fails when a port picks a lip half with no main shaft blocktype to read its face from, instead of keeping both.
  [Fact]
  public void With_no_main_shaft_registered_a_port_keeps_both_halves() {
    using TestWorld world = PortLips.World(
      BlockBreastWheel.Definitions("iiex"),
      shafts: false
    );

    Assert.Null(
      BlockBreastWheel.HiddenLips(
        PortLips.Block(world, "iiex:mpenergy-breastwheel-normal-red-n"),
        world.World
      )
    );
  }

  // Fails when the pinion shaft's port stops hiding the lip half its world face leaves to the shaft. The mirrored
  // port looks the other way, so it hides what the drawn hand of the opposite side hides.
  [Theory]
  [InlineData("breastwheel", "normal", "n", "LipN")]
  [InlineData("breastwheel", "normal", "s", "LipS")]
  [InlineData("breastwheel", "large", "n", "LipN")]
  [InlineData("breastwheel", "large", "s", "LipS")]
  [InlineData("breastwheelmirror", "normal", "n", "LipS")]
  [InlineData("breastwheelmirror", "normal", "s", "LipN")]
  [InlineData("breastwheelmirror", "large", "n", "LipS")]
  [InlineData("breastwheelmirror", "large", "s", "LipN")]
  public void The_pinion_port_hides_the_lip_half_its_world_face_leaves(
    string type,
    string size,
    string side,
    string hidden
  ) {
    using TestWorld world = PortLips.World(
      BlockBreastWheel.Definitions("iiex")
    );

    Assert.Equal(
      ["CouplingN" + hidden],
      BlockBreastWheel.HiddenLips(
        PortLips.Block(world, $"iiex:mpenergy-{type}-{size}-red-{side}"),
        world.World
      )
    );
  }

  #endregion

  #region The port

  private sealed class PortMember : BEBehaviorBreastWheelPort {
    public PortMember(BlockEntity be, string side = "n")
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.FromFirstLetter(side)];
    }
  }

  private sealed class DrivenShaft : BlockEntityCastIronShaft { }

  private sealed class LippedShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public LippedShaft() => Behaviors.Add(new BEBehaviorTurningParts(this));

    public float Drive { get; set; }

    public int DriveSense => 1;

    public float DriveTorque(float speed) => Drive;
  }

  private static BlockCastIronShaft ShaftBlock(string orientation = "ns") {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{orientation}",
      703,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  // The index of the finished wheel's last stage.
  private static int Last(string size) => Stages(size).Count - 1;

  private static void PlantRcc(BlockEntity wheel, int completed) =>
    RccFake.Plant(
      wheel,
      completed,
      Last(wheel.Block.Variant["size"] ?? "normal") + 1
    );

  private static BlockPos PortAt => Origin.AddCopy(1, 2, -1);

  [Fact]
  public void A_wheel_on_a_missing_block_is_marked_dirty_without_a_run() {
    using var world = new TestWorld();
    var block = TestBlocks.Configure(
      new Block(),
      "iiex:mpenergy-breastwheel-large-cream-n",
      1
    );
    block.IsMissing = true;
    var wheel = new BlockEntityBreastWheel();
    world.Place(Origin, block, wheel);
    world.Initialize(wheel);

    wheel.MarkDirty();

    Assert.False(wheel.PinionFitted);
  }

  private static (
    TestWorld World,
    BlockEntityBreastWheel Wheel,
    BlockPos Shaft
  ) PortScene(int completed, string size = "normal", string side = "n") {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var block = TestBlocks.Configure(
      new BlockBreastWheel(),
      $"iiex:mpenergy-breastwheel-{size}-cream-{side}",
      1,
      ("type", "breastwheel"),
      ("size", size),
      ("brick", "cream"),
      ("side", side)
    );
    DeclaredConstruction.On(block);
    var wheel = new BlockEntityBreastWheel();
    world.Place(Origin, block, wheel);
    BlockPos portAt = block.PortCell(Origin);
    if (size == "normal" && side == "n")
      Assert.Equal(PortAt, portAt);
    var port = new BlockEntityStructureFiller { Principal = Origin };
    port.Behaviors.Add(new PortMember(port, side));
    world.Place(
      portAt,
      TestBlocks.Configure(new Block(), "iiex:breastwheelport", 702),
      port
    );
    BlockFacing face = BlockFacing.FromFirstLetter(side);
    BlockPos shaft = portAt.AddCopy(face);
    var shaftBe = new DrivenShaft();
    shaftBe.Behaviors.Add(new BEBehaviorTurningParts(shaftBe));
    world.Place(shaft, ShaftBlock(side is "n" or "s" ? "ns" : "we"), shaftBe);
    world.Initialize(wheel);
    PlantRcc(wheel, completed);
    world.AddNode(portAt, "mpshaft");
    world.AddNode(shaft, "mpshaft");
    return (world, wheel, shaft);
  }

  // Fails when the port joins the run at placement, before the rim gearing is paid.
  [Fact]
  public void A_wheel_short_of_its_rim_gearing_joins_no_run() {
    var (world, _, shaft) = PortScene(10);
    using (world) {
      Assert.NotSame(world.NetworkAt(PortAt), world.NetworkAt(shaft));
    }
  }

  // Fails when paying the rim gearing stage does not rebuild the run, so the port stays out of it.
  [Fact]
  public void Paying_the_rim_gearing_joins_the_port_to_the_shaft() {
    var (world, wheel, shaft) = PortScene(10);
    using (world) {
      PlantRcc(wheel, 11);
      wheel.MarkDirty(true);

      Assert.Same(world.NetworkAt(PortAt), world.NetworkAt(shaft));
    }
  }

  // Fails when the wheel drives its port forward on every side, so the shaft beside a north or west port turns
  // against the drawn pinion and keyed ring.
  [Theory]
  [InlineData("normal", "n")]
  [InlineData("normal", "e")]
  [InlineData("normal", "s")]
  [InlineData("normal", "w")]
  [InlineData("large", "n")]
  [InlineData("large", "e")]
  [InlineData("large", "s")]
  [InlineData("large", "w")]
  public void The_shaft_at_the_port_turns_with_the_drawn_pinion(
    string size,
    string side
  ) {
    var (world, wheel, shaft) = PortScene(Last(size), size, side);
    using (world) {
      RccFake.Complete(wheel);
      PlantRcc(wheel, Last(size));
      wheel.Streams = 1;
      wheel.Notch = BlockEntityBreastWheel.SluiceNotches;
      world
        .GetBlockEntity(((BlockBreastWheel)wheel.Block).PortCell(Origin))!
        .GetBehavior<BEBehaviorBreastWheelPort>()
        .NetworkSystem = world.Networks;

      world.Tick(2);

      var store = ((MpShaftNetwork)world.NetworkAt(shaft)!).Store;
      int node = store.IndexOf(NodeKey.Centre(shaft));
      var saved = new TreeAttribute();
      world.GetBlockEntity(shaft)!.ToTreeAttributes(saved);
      float r = (
        (ITreeAttribute)((ITreeAttribute)saved["turnRun"])["s0"]
      ).GetFloat("r");
      int run = Math.Sign(store.NodeAngle(node));
      Assert.NotEqual(0, run);
      int shaftSign = run * Math.Sign(store.RatioOf(node)) * Math.Sign(r);

      Vec4f along = new Matrixf()
        .RotateYDeg(side is "n" or "s" ? 0 : 90)
        .TransformVector(new Vec4f(0, 0, 1, 0));
      Vec4f ringAxis = new Matrixf()
        .RotateYDeg(ExOrientation.AngleFromSide(side))
        .TransformVector(new Vec4f(0, 0, 1, 0));
      int ringSign = PinionSign(size);

      float dot =
        shaftSign
        * ringSign
        * (along.X * ringAxis.X + along.Y * ringAxis.Y + along.Z * ringAxis.Z);
      Assert.True(dot > 0f, $"shaft {shaftSign} ring {ringSign} dot {dot}");
    }
  }

  #endregion

  #region Drive law

  private static BlockEntityBreastWheel Driving(
    string size,
    int streams,
    float sluice,
    int? completed = null
  ) {
    var block = TestBlocks.Configure(
      new BlockBreastWheel(),
      Code(size),
      1,
      ("type", "breastwheel"),
      ("size", size),
      ("brick", "cream"),
      ("side", "n")
    );
    DeclaredConstruction.On(block);
    var wheel = new BlockEntityBreastWheel {
      Block = block,
      Streams = streams,
      Notch = (int)(sluice * BlockEntityBreastWheel.SluiceNotches),
    };
    RccFake.Complete(wheel);
    PlantRcc(wheel, completed ?? Last(size));
    return wheel;
  }

  private const float Rated = 2.24f;

  // Fails when the stall is twice the rated torque whatever the buckets hold, 9,842 N*m on this wheel.
  [Theory]
  [InlineData(0f)]
  [InlineData(1.6f)]
  [InlineData(Rated)]
  public void Stall_is_the_torque_of_buckets_two_thirds_full(float speed) {
    var wheel = Driving("normal", 1, 1f);

    Assert.InRange(wheel.DriveTorque(speed), 4921f - 5f, 4921f + 5f);
  }

  // Fails when the stall is the buckets' torque where twice the rated torque is less.
  [Fact]
  public void Stall_is_twice_rated_where_the_water_is_short() {
    var wheel = Driving("normal", 1, 0.25f);

    Assert.InRange(wheel.DriveTorque(0f), 2461f - 3f, 2461f + 3f);
    Assert.InRange(wheel.DriveTorque(Rated), 1230f - 2f, 1230f + 2f);
  }

  // Fails when the torque from the rated speed to one and a half times it is not constant power.
  [Theory]
  [InlineData(2.25f)]
  [InlineData(2.8f)]
  [InlineData(3.3f)]
  public void Constant_power_between_rated_and_one_and_a_half_rated(float speed) {
    var wheel = Driving("normal", 1, 1f);

    Assert.InRange(
      wheel.DriveTorque(speed) * speed,
      11023f - 12f,
      11023f + 12f
    );
  }

  // Fails when the free speed is not twice the rated or the taper to it is not the straight line from the
  // constant-power end.
  [Fact]
  public void Taper_reaches_zero_at_free_speed() {
    var wheel = Driving("normal", 1, 1f);

    Assert.Equal(0f, wheel.DriveTorque(4.48f));
    Assert.InRange(wheel.DriveTorque(4.0f), 1406f - 2f, 1406f + 2f);
  }

  // Fails when the large wheel's rated port speed is not the normal wheel's, its ring ratio standing in for it.
  [Fact]
  public void Free_speed_is_twice_rated() {
    var wheel = Driving("large", 3, 1f);

    Assert.Equal(0f, wheel.DriveTorque(4.48f));
    Assert.InRange(wheel.DriveTorque(3.36f), 16404f - 17f, 16404f + 17f);
  }

  // Fails when the large wheel's stall leaves its own buckets: twice the rated torque on one stream, the buckets'
  // torque on two and three.
  [Theory]
  [InlineData(1, 16404f)]
  [InlineData(2, 24957f)]
  [InlineData(3, 24957f)]
  public void The_large_wheel_stalls_by_the_same_law(int streams, float stall) {
    var wheel = Driving("large", streams, 1f);

    Assert.InRange(wheel.DriveTorque(0f), stall - 25f, stall + 25f);
  }

  // Fails when the inertia is reflected by the ratio once instead of squared, or the standing torque is not the
  // weight on the drawn journal reflected by the ratio.
  [Fact]
  public void Standing_and_inertia_reflect_by_the_ratio() {
    var normal = Driving("normal", 1, 1f);
    var large = Driving("large", 3, 1f);

    Assert.InRange(normal.StandingNm, 432f - 1f, 432f + 1f);
    Assert.InRange(normal.Inertia, 5874f - 6f, 5874f + 6f);
    Assert.InRange(large.StandingNm, 786f - 1f, 786f + 1f);
    Assert.InRange(large.Inertia, 14952f - 15f, 14952f + 15f);
  }

  // Fails when the water scales the rated speed, so the same speeds read different fractions of the torque.
  [Theory]
  [InlineData(2.24f)]
  [InlineData(3.0f)]
  [InlineData(4.0f)]
  public void Torque_scales_with_water(float speed) {
    var full = Driving("normal", 1, 1f);
    var half = Driving("normal", 1, 0.5f);

    Assert.Equal(full.DriveTorque(speed) / 2f, half.DriveTorque(speed), 1);
  }

  // Fails when a half-open sluice stalls under the buckets' torque, or holds it past half the rated speed.
  [Fact]
  public void A_half_open_sluice_stalls_as_the_full_one() {
    var half = Driving("normal", 1, 0.5f);

    Assert.InRange(half.DriveTorque(0f), 4921f - 5f, 4921f + 5f);
    Assert.InRange(half.DriveTorque(1.12f), 4921f - 5f, 4921f + 5f);
    Assert.InRange(half.DriveTorque(1.6f), 3445f - 4f, 3445f + 4f);
  }

  // Fails when the stage check is made at the rim gearing instead of the last stage.
  [Fact]
  public void Incomplete_wheel_drives_nothing() {
    var built = Driving("normal", 1, 1f);
    var shortOfRim = Driving("normal", 1, 1f, completed: 11);

    Assert.True(built.DriveTorque(1f) > 0f);
    Assert.True(shortOfRim.PinionFitted);
    Assert.Equal(0f, shortOfRim.DriveTorque(1f));
    Assert.Equal(0f, shortOfRim.DriveSlope(3f));
    Assert.Equal(0f, shortOfRim.Inertia);
    Assert.Equal(0f, shortOfRim.StandingNm);
  }

  // Fails when a slope is not the derivative of its stretch of the law: zero on the stall, -P/w^2 on constant power,
  // -P/(0.75 w_r^2) on the taper.
  [Fact]
  public void The_slope_follows_the_law() {
    var wheel = Driving("normal", 1, 1f);
    float power = wheel.DrivePower;

    Assert.Equal(0f, wheel.DriveSlope(0.5f));
    Assert.Equal(0f, wheel.DriveSlope(1.6f));
    Assert.Equal(-power / (2.5f * 2.5f), wheel.DriveSlope(2.5f), 1);
    Assert.Equal(-power / (0.75f * Rated * Rated), wheel.DriveSlope(4.0f), 1);
  }

  // Fails when more streams than the breadth holds give more water.
  [Fact]
  public void The_breadth_caps_the_water() {
    var one = Driving("normal", 1, 1f);
    var two = Driving("normal", 2, 1f);

    Assert.Equal(one.DriveTorque(2f), two.DriveTorque(2f), 1);
    Assert.Equal(0f, Driving("normal", 0, 1f).DriveTorque(2f));
  }

  #endregion

  #region Water

  private static Block Fluid(string code, int id, bool liquid = true) {
    var block = TestBlocks.Configure(new BlockForFluidsLayer(), code, id);
    block.LiquidCode = liquid ? "water" : "ice";
    block.LiquidLevel = int.TryParse(
      code[(code.LastIndexOf('-') + 1)..],
      out int level
    )
      ? level
      : 0;
    block.MatterState = liquid ? EnumMatterState.Liquid : EnumMatterState.Solid;
    return block;
  }

  private static readonly Block Spring = Fluid("game:rapidwater-still-7", 301);
  private static readonly Block Rapid = Fluid("game:rapidwater-e-6", 302);
  private static readonly Block Plain = Fluid("game:water-e-3", 303);
  private static readonly Block TailWater = Fluid("game:water-still-7", 304);
  private static readonly Block Ice = Fluid("game:lakeice", 305, liquid: false);

  private static (TestWorld World, BlockEntityBreastWheel Wheel) WaterScene(
    string size = "normal",
    int? completed = null,
    BlockPos? at = null,
    TestWorld? into = null,
    string side = "n"
  ) {
    var world = into ?? new TestWorld();
    var block = TestBlocks.Configure(
      new BlockBreastWheel(),
      $"iiex:mpenergy-breastwheel-{size}-cream-{side}",
      1,
      ("type", "breastwheel"),
      ("size", size),
      ("brick", "cream"),
      ("side", side)
    );
    DeclaredConstruction.On(block);
    var wheel = new BlockEntityBreastWheel();
    BlockPos pos = at ?? Origin;
    world.Place(pos, block, wheel);
    world.Place(new BlockPos(0, 1, 0), TailWater);
    world.Initialize(wheel);
    RccFake.Complete(wheel);
    PlantRcc(wheel, completed ?? Last(size));
    return (world, wheel);
  }

  private static void Lay(TestWorld world, BlockPos pos, Block fluid) =>
    world.Place(pos, fluid);

  // The normal wheel's back intake cell: one past the pentrough's column at its row.
  private static BlockPos NormalBack => Origin.AddCopy(4, 3, 0);

  private static BlockPos LargeBack(int along) => Origin.AddCopy(5, 5, along);

  private static void LeadRapid(TestWorld world, params BlockPos[] cells) {
    foreach (BlockPos cell in cells)
      Lay(world, cell, Rapid);
  }

  // Fails when a plain run is worth another share than the config's tenth of a stream.
  [Fact]
  public void A_plain_run_is_a_tenth_of_a_stream() {
    var (world, wheel) = WaterScene();
    using (world) {
      Lay(world, NormalBack, Plain);
      wheel.TurnSluice(4);

      wheel.CheckWater();

      Assert.Equal(0.1f, wheel.Streams, 4);
      Assert.Equal(IntakeWater.Plain, wheel.Intake);
      Assert.Equal(0.049f, wheel.Flow, 4);
    }
  }

  // Fails when plain water that does not run counts as a run.
  [Fact]
  public void Standing_plain_water_does_not_count() {
    var (world, wheel) = WaterScene();
    using (world) {
      Lay(world, NormalBack, TailWater);

      wheel.CheckWater();

      Assert.Equal(0f, wheel.Streams);
      Assert.Equal(IntakeWater.Standing, wheel.Intake);
    }
  }

  // Fails when another water mod's flowing cell is not read as plain water, or its still cell counts as a run.
  [Theory]
  [InlineData("game:realisticwater-e-3-20", IntakeWater.Plain, 0.1f)]
  [InlineData("game:realisticwater-d-6-20", IntakeWater.Plain, 0.1f)]
  [InlineData("game:realisticwater-still-6-20", IntakeWater.Standing, 0f)]
  public void Realistic_water_reads_as_plain_water(
    string code,
    IntakeWater intake,
    float streams
  ) {
    var (world, wheel) = WaterScene();
    using (world) {
      Lay(world, NormalBack, Fluid(code, 310));

      wheel.CheckWater();

      Assert.Equal(intake, wheel.Intake);
      Assert.Equal(streams, wheel.Streams, 4);
    }
  }

  // Fails when another water mod's cell beside a rapid one is not counted with it.
  [Fact]
  public void Realistic_water_runs_beside_rapid() {
    var (world, wheel) = WaterScene("large");
    using (world) {
      LeadRapid(world, LargeBack(-1));
      Lay(world, LargeBack(-1).EastCopy(), Spring);
      Lay(world, LargeBack(1), Fluid("game:realisticwater-e-3-20", 310));

      wheel.CheckWater();

      Assert.Equal(1.1f, wheel.Streams, 4);
      Assert.Equal(IntakeWater.Mixed, wheel.Intake);
    }
  }

  // Fails when the runs are counted by cell instead of by block of breadth.
  [Fact]
  public void One_run_a_block_of_breadth() {
    var (world, wheel) = WaterScene("large");
    using (world) {
      Lay(world, LargeBack(-1), Plain);
      Lay(world, LargeBack(0), Plain);
      Lay(world, LargeBack(0).AddCopy(-1, 1, 0), Plain);

      wheel.CheckWater();

      Assert.Equal(0.2f, wheel.Streams, 4);
    }
  }

  // Fails when plain runs are counted only where no rapid stream is found.
  [Fact]
  public void Plain_runs_add_to_rapid() {
    var (world, wheel) = WaterScene("large");
    using (world) {
      LeadRapid(world, LargeBack(-1));
      Lay(world, LargeBack(-1).EastCopy(), Spring);
      Lay(world, LargeBack(1), Plain);
      wheel.TurnSluice(4);

      wheel.CheckWater();

      Assert.Equal(1.1f, wheel.Streams, 4);
      Assert.Equal(IntakeWater.Mixed, wheel.Intake);
      Assert.Equal(1.1f * 0.49f, wheel.Flow, 4);
    }
  }

  // Fails when a block of breadth holding rapid water on one cell and plain on the other counts the plain run too.
  [Fact]
  public void Rapid_and_plain_at_one_block_of_breadth_count_the_rapid() {
    var (world, wheel) = WaterScene();
    using (world) {
      LeadRapid(world, NormalBack);
      Lay(world, NormalBack.EastCopy(), Spring);
      Lay(world, NormalBack.AddCopy(-1, 1, 0), Plain);

      wheel.CheckWater();

      Assert.Equal(1f, wheel.Streams, 4);
      Assert.Equal(IntakeWater.Rapid, wheel.Intake);
    }
  }

  // Fails when a plain run is divided among the wheels that read it.
  [Fact]
  public void A_plain_run_is_not_shared() {
    var (world, first) = WaterScene();
    using (world) {
      var (_, second) = WaterScene(at: Origin.AddCopy(1, -1, 1), into: world);
      Lay(world, NormalBack, Plain);
      Lay(world, NormalBack.SouthCopy(), Plain);

      first.CheckWater();
      second.CheckWater();
      first.CheckWater();

      Assert.Equal(0.1f, first.Streams, 4);
      Assert.Equal(0.1f, second.Streams, 4);
    }
  }

  // Fails when rapid water with no spring behind it is not a stream.
  [Fact]
  public void Rapid_water_without_a_spring_is_one_stream() {
    var (world, wheel) = WaterScene();
    using (world) {
      LeadRapid(
        world,
        NormalBack,
        NormalBack.EastCopy(),
        NormalBack.EastCopy(2)
      );

      wheel.CheckWater();

      Assert.Equal(1f, wheel.Streams);
    }
  }

  // Fails when each rapid cell, not each spring, is a stream.
  [Fact]
  public void Rapid_water_with_its_spring_is_one_stream() {
    var (world, wheel) = WaterScene();
    using (world) {
      LeadRapid(world, NormalBack, NormalBack.EastCopy());
      Lay(world, NormalBack.EastCopy(2), Spring);

      wheel.CheckWater();

      Assert.Equal(1f, wheel.Streams);
    }
  }

  // Fails when two intake cells that trace to one spring count it twice.
  [Fact]
  public void Two_branches_of_one_spring_count_once() {
    var (world, wheel) = WaterScene();
    using (world) {
      BlockPos top = Origin.AddCopy(3, 4, 0);
      LeadRapid(world, NormalBack, top, NormalBack.UpCopy());
      Lay(world, NormalBack.UpCopy(2), Spring);

      wheel.CheckWater();

      Assert.Equal(1f, wheel.Streams);
    }
  }

  // Fails when the trace reaches past 256 cells: the spring at 257 is seen by the first wheel, which then shares it
  // with the second.
  [Fact]
  public void Trace_stops_at_256() {
    var (world, first) = WaterScene();
    using (world) {
      var (_, second) = WaterScene(at: Origin.AddCopy(256, 0, 0), into: world);
      for (int i = 0; i < 256; i++)
        Lay(world, NormalBack.EastCopy(i), Rapid);
      Lay(world, NormalBack.EastCopy(256), Spring);

      first.CheckWater();
      second.CheckWater();
      first.CheckWater();

      Assert.Equal(1f, first.Streams);
      Assert.Equal(1f, second.Streams);
    }
  }

  // Fails when a pentrough takes the whole of a spring another pentrough also draws.
  [Fact]
  public void Shared_spring_gives_each_wheel_a_share() {
    var (world, first) = WaterScene();
    using (world) {
      var (_, second) = WaterScene(at: Origin.AddCopy(1, -1, 1), into: world);
      Lay(world, NormalBack, Spring);
      BlockPos beside = NormalBack.SouthCopy();
      Lay(world, beside, Rapid);
      first.TurnSluice(4);
      second.TurnSluice(4);

      first.CheckWater();
      second.CheckWater();
      first.CheckWater();

      Assert.Equal(0.5f, first.Streams);
      Assert.Equal(0.5f, second.Streams);
      Assert.Equal(0.245f, first.Flow, 4);
      Assert.Equal(0.245f, second.Flow, 4);
    }
  }

  // Fails when two springless bodies at the back and top cells of one block of breadth count two.
  [Fact]
  public void Two_springless_bodies_at_one_block_of_breadth_are_one_stream() {
    var (world, wheel) = WaterScene();
    using (world) {
      LeadRapid(world, NormalBack, Origin.AddCopy(3, 4, 0));

      wheel.CheckWater();

      Assert.Equal(1f, wheel.Streams);
    }
  }

  // Fails when a flowing level-7 cell is not a spring: the chain then counts as springless and is not shared.
  [Fact]
  public void A_flowing_source_is_a_spring() {
    var (world, first) = WaterScene();
    using (world) {
      var (_, second) = WaterScene(at: Origin.AddCopy(1, -1, 1), into: world);
      Lay(world, NormalBack, Fluid("game:rapidwater-w-7", 306));
      LeadRapid(world, NormalBack.SouthCopy());
      first.TurnSluice(4);
      second.TurnSluice(4);

      first.CheckWater();
      second.CheckWater();
      first.CheckWater();

      Assert.Equal(0.5f, first.Streams);
      Assert.Equal(0.5f, second.Streams);
    }
  }

  // The large wheel's back intake row on a facing, in order along the axle, and the step out from the breast.
  private static (BlockPos[] Back, Vec3i Out) LargeIntake(
    BlockEntityBreastWheel wheel
  ) {
    IReadOnlyList<BlockPos> cells = ((BlockBreastWheel)wheel.Block).IntakeCells(
      wheel.Pos
    );
    BlockPos back = cells[0];
    BlockPos top = cells[3];
    return (
      [cells[0], cells[1], cells[2]],
      new Vec3i(back.X - top.X, 0, back.Z - top.Z)
    );
  }

  private static BlockPos Step(BlockPos cell, Vec3i by, int times = 1) =>
    cell.AddCopy(by.X * times, by.Y * times, by.Z * times);

  // Fails when the large wheel's north back row is not the three cells one past its pentrough, along -1 to 1.
  [Fact]
  public void The_large_wheels_back_intake_row_is_three_cells_past_the_pentrough() {
    var (world, wheel) = WaterScene("large");
    using (world) {
      var (back, outward) = LargeIntake(wheel);

      Assert.Equal([LargeBack(-1), LargeBack(0), LargeBack(1)], back);
      Assert.Equal(new Vec3i(1, 0, 0), outward);
    }
  }

  // Fails when touching source cells are counted as one, or a source count passes the blocks of breadth holding
  // rapid water.
  [Theory]
  [InlineData("n", 1, 3)]
  [InlineData("e", 1, 3)]
  [InlineData("s", 1, 3)]
  [InlineData("w", 1, 3)]
  [InlineData("n", 3, 3)]
  [InlineData("e", 3, 3)]
  [InlineData("s", 3, 3)]
  [InlineData("w", 3, 3)]
  public void A_basin_of_sources_at_the_large_intake_is_a_stream_for_each_block_of_breadth(
    string side,
    int depth,
    int streams
  ) {
    var (world, wheel) = WaterScene("large", side: side);
    using (world) {
      var (back, outward) = LargeIntake(wheel);
      foreach (BlockPos cell in back)
        for (int o = 0; o < depth; o++)
          Lay(world, Step(cell, outward, o), Spring);

      wheel.CheckWater();

      Assert.Equal((float)streams, wheel.Streams);
    }
  }

  // Fails when a source at level 7 with a flowing code is not a source, or a source below level 7 is one.
  [Theory]
  [InlineData("game:rapidwater-w-7", 3f)]
  [InlineData("game:rapidwater-s-7", 3f)]
  [InlineData("game:rapidwater-w-6", 1f)]
  public void Sources_are_rapid_water_at_level_seven_in_any_flow(
    string code,
    float streams
  ) {
    var (world, wheel) = WaterScene("large");
    using (world) {
      Block fluid = Fluid(code, 310);
      foreach (int along in new[] { -1, 0, 1 })
        Lay(world, LargeBack(along), fluid);

      wheel.CheckWater();

      Assert.Equal(streams, wheel.Streams);
    }
  }

  // Fails when one source led across the breadth by a fan of rapid cells counts one stream for each block of breadth.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void One_source_fanned_across_the_large_intake_is_one_stream(
    string side
  ) {
    var (world, wheel) = WaterScene("large", side: side);
    using (world) {
      var (back, outward) = LargeIntake(wheel);
      foreach (BlockPos cell in back) {
        LeadRapid(world, cell);
        LeadRapid(world, Step(cell, outward));
      }
      Lay(world, Step(back[1], outward, 2), Spring);

      wheel.CheckWater();

      Assert.Equal(1f, wheel.Streams);
    }
  }

  // Fails when two sources across a breadth of two rapid blocks do not read two.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void Two_sources_across_two_rapid_blocks_are_two_streams(string side) {
    var (world, wheel) = WaterScene("large", side: side);
    using (world) {
      var (back, outward) = LargeIntake(wheel);
      Lay(world, back[0], Spring);
      Lay(world, back[2], Spring);

      wheel.CheckWater();

      Assert.Equal(2f, wheel.Streams);
    }
  }

  // Fails when the count passes the blocks of breadth holding rapid water: three sources, rapid at two blocks.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void Three_sources_over_two_rapid_blocks_are_two_streams(string side) {
    var (world, wheel) = WaterScene("large", side: side);
    using (world) {
      var (back, outward) = LargeIntake(wheel);
      Lay(world, back[0], Spring);
      Lay(world, Step(back[0], outward), Spring);
      Lay(world, back[2], Spring);

      wheel.CheckWater();

      Assert.Equal(2f, wheel.Streams);
    }
  }

  // Fails when the normal wheel counts a basin of sources as more than its one block of breadth.
  [Fact]
  public void A_basin_of_sources_at_the_normal_intake_is_one_stream() {
    var (world, wheel) = WaterScene();
    using (world) {
      Lay(world, NormalBack, Spring);
      Lay(world, NormalBack.EastCopy(), Spring);
      Lay(world, NormalBack.EastCopy(2), Spring);
      Lay(world, NormalBack.UpCopy(), Spring);

      wheel.CheckWater();

      Assert.Equal(1f, wheel.Streams);
    }
  }

  // Fails when a source cell reached by two wheels is not shared per cell: the large wheel on three sources, one of
  // them also the normal wheel's, takes 2.5 and the normal wheel 0.5.
  [Fact]
  public void Each_source_cell_is_shared_on_its_own() {
    var (world, large) = WaterScene("large");
    using (world) {
      var (_, normal) = WaterScene(at: Origin.AddCopy(1, -1, 1), into: world);
      Lay(world, LargeBack(-1), Spring);
      Lay(world, LargeBack(0), Rapid);
      Lay(world, LargeBack(1), Spring);
      Lay(world, Origin.AddCopy(5, 4, 0), Rapid);
      Lay(world, Origin.AddCopy(5, 3, 0), Rapid);
      Lay(world, NormalBack, Spring);
      Lay(world, NormalBack.SouthCopy(), Rapid);

      large.CheckWater();
      normal.CheckWater();
      large.CheckWater();

      Assert.Equal(2.5f, large.Streams);
      Assert.Equal(0.5f, normal.Streams);
    }
  }

  private static void Basin(TestWorld world) {
    foreach (int along in new[] { -1, 0, 1 })
      Lay(world, LargeBack(along), Spring);
  }

  private static void Springs(TestWorld world, BlockPos cell) {
    LeadRapid(world, cell);
    Lay(world, cell.EastCopy(), Spring);
    Lay(world, cell.UpCopy(), Spring);
    Lay(world, cell.DownCopy(), Spring);
  }

  // Fails when a wheel takes more water than its breadth holds.
  [Theory]
  [InlineData("normal", 1f, 0.49f)]
  [InlineData("large", 3f, 1.47f)]
  public void Capacity_is_the_breadth(string size, float streams, float flow) {
    var (world, wheel) = WaterScene(size);
    using (world) {
      if (size == "large")
        Basin(world);
      else
        Springs(world, NormalBack);
      wheel.TurnSluice(4);

      wheel.CheckWater();

      Assert.Equal(streams, wheel.Streams);
      Assert.Equal(flow, wheel.Flow, 4);
    }
  }

  // Fails when the sluice has fewer or more than four steps from shut to full.
  [Theory]
  [InlineData(0, 0f)]
  [InlineData(1, 367.5f)]
  [InlineData(2, 735f)]
  [InlineData(3, 1102.5f)]
  [InlineData(4, 1470f)]
  public void Sluice_notches_scale_the_water(int notch, float litres) {
    var (world, wheel) = WaterScene("large");
    using (world) {
      Basin(world);
      wheel.TurnSluice(notch);

      wheel.CheckWater();

      Assert.Equal(litres, wheel.Flow * 1000f, 1);
    }
  }

  // Fails when the sluice turns past shut or past full open.
  [Fact]
  public void The_sluice_stops_at_shut_and_at_full_open() {
    var (world, wheel) = WaterScene();
    using (world) {
      Assert.Equal(0, wheel.Notch);
      wheel.TurnSluice(-1);
      Assert.Equal(0, wheel.Notch);
      wheel.TurnSluice(9);
      Assert.Equal(4, wheel.Notch);
    }
  }

  // Fails when the sluice's notch is not kept across a save.
  [Fact]
  public void The_sluice_notch_is_saved() {
    var (world, wheel) = WaterScene();
    using (world) {
      wheel.TurnSluice(3);
      var tree = new TreeAttribute();
      wheel.ToTreeAttributes(tree);
      wheel.Notch = 0;

      wheel.FromTreeAttributes(tree, world.World);

      Assert.Equal(3, wheel.Notch);
    }
  }

  // Fails when OnLoaded leaves LoadColorMapAnyway false, so the chunk tesselator gives the wheel's cell no
  // temperature or rainfall for its water's tint.
  [Fact]
  public void Loaded_wheel_block_takes_the_cells_climate_for_its_water() {
    var (world, _, block) = Clicked();
    block.LoadColorMapAnyway = false;
    block.OnLoaded(world.Api);

    Assert.True(block.LoadColorMapAnyway);
  }

  private static (
    TestWorld World,
    BlockEntityBreastWheel Wheel,
    BlockBreastWheel Block
  ) Clicked(int completed = 12) {
    var (world, wheel) = WaterScene(completed: completed);
    return (world, wheel, (BlockBreastWheel)wheel.Block);
  }

  private static bool Click(TestWorld world, BlockBreastWheel block, bool sneak) {
    TestPlayer player = world.Player();
    player.Entity.Controls.ShiftKey = sneak;
    return block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection {
        Position = Origin.Copy(),
        Face = BlockFacing.UP,
        SelectionBoxId = BlockBreastWheel.SluiceControl,
      }
    );
  }

  // Fails when a click does not open a quarter, or a sneak click does not close one.
  [Fact]
  public void A_click_opens_a_quarter_and_a_sneak_click_closes_one() {
    var (world, wheel, block) = Clicked();
    using (world) {
      Assert.True(Click(world, block, sneak: false));
      Assert.True(Click(world, block, sneak: false));
      Assert.Equal(2, wheel.Notch);

      Assert.True(Click(world, block, sneak: true));
      Assert.Equal(1, wheel.Notch);
    }
  }

  // Fails when the sluice answers a click before the wheel is built.
  [Fact]
  public void A_click_on_an_unbuilt_wheel_does_not_work_the_sluice() {
    var (world, wheel, block) = Clicked(completed: 5);
    using (world) {
      Click(world, block, sneak: false);

      Assert.Equal(0, wheel.Notch);
    }
  }

  // Fails when every mouth cell solid still lets water on.
  [Fact]
  public void Blocked_tail_race_takes_no_water() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      BlockPos mouth = Origin.AddCopy(-3, 0, 0);
      world.Place(
        mouth,
        TestBlocks.Configure(new Block(), "game:rock-granite", 200)
      );

      wheel.CheckWater();

      Assert.True(wheel.TailRaceBlocked);
      Assert.Equal(0f, wheel.Streams);
      Assert.Equal(0f, wheel.Flow);
    }
  }

  // Fails when one solid mouth cell of three blocks the race, or the water lands on the solid cell.
  [Fact]
  public void Mouth_water_placed_only_into_air_or_water() {
    var (world, wheel) = WaterScene("large");
    using (world) {
      Springs(world, LargeBack(0));
      wheel.TurnSluice(4);
      BlockPos middle = Origin.AddCopy(-4, 0, 0);
      world.Place(
        middle,
        TestBlocks.Configure(new Block(), "game:rock-granite", 200)
      );

      wheel.CheckWater();

      Assert.False(wheel.TailRaceBlocked);
      Assert.Equal(0, world.GetBlock(middle, BlockLayersAccess.Fluid).Id);
    }
  }

  // Fails when ice in the middle cell is replaced with water.
  [Fact]
  public void Mouth_ice_is_left_alone() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      BlockPos middle = Origin.AddCopy(-3, 0, 0);
      Lay(world, middle, Ice);

      wheel.CheckWater();

      Assert.Equal(Ice.Id, world.GetBlock(middle, BlockLayersAccess.Fluid).Id);
    }
  }

  // Fails when the tail water is not laid in an open mouth, is laid over water of another kind in its place, or is
  // laid without the neighbour update that makes it spread.
  [Fact]
  public void Water_let_on_lays_a_spreading_tail() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      BlockPos middle = Origin.AddCopy(-3, 0, 0);
      Lay(world, middle, Plain);

      wheel.CheckWater();

      Assert.Equal(
        TailWater.Id,
        world.GetBlock(middle, BlockLayersAccess.Fluid).Id
      );
      world.Accessor.Received().TriggerNeighbourBlockUpdate(middle);
    }
  }

  // Fails when shutting the sluice leaves the tail standing, or takes it without the update that drains it.
  [Fact]
  public void Shutting_the_sluice_takes_the_tail_away() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      BlockPos middle = Origin.AddCopy(-3, 0, 0);
      wheel.CheckWater();
      world.Accessor.ClearReceivedCalls();

      wheel.TurnSluice(-4);
      wheel.CheckWater();

      Assert.Equal(0, world.GetBlock(middle, BlockLayersAccess.Fluid).Id);
      world.Accessor.Received().TriggerNeighbourBlockUpdate(middle);
    }
  }

  // Fails when the wheel tells its tail by the full code, so a tail the spread recoded is left standing.
  [Fact]
  public void A_tail_recoded_by_its_spread_is_still_the_wheels() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      BlockPos middle = Origin.AddCopy(-3, 0, 0);
      wheel.CheckWater();
      Lay(world, middle, Fluid("game:water-d-7", 306));

      wheel.TurnSluice(-4);
      wheel.CheckWater();

      Assert.Equal(0, world.GetBlock(middle, BlockLayersAccess.Fluid).Id);
    }
  }

  // Fails when the wheel lays over a source of level 7 and takes it away when it is let off.
  [Fact]
  public void A_source_at_the_mouth_is_never_taken() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      BlockPos middle = Origin.AddCopy(-3, 0, 0);
      Lay(world, middle, TailWater);

      wheel.TurnSluice(4);
      wheel.CheckWater();
      wheel.TurnSluice(-4);
      wheel.CheckWater();

      Assert.Equal(
        TailWater.Id,
        world.GetBlock(middle, BlockLayersAccess.Fluid).Id
      );
    }
  }

  // Fails when a mouth in an unloaded chunk is laid, or a tail is recorded that was never laid.
  [Fact]
  public void No_tail_in_an_unloaded_chunk() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      BlockPos middle = Origin.AddCopy(-3, 0, 0);
      world.UnloadChunkAt(middle);

      wheel.CheckWater();

      var tree = new TreeAttribute();
      wheel.ToTreeAttributes(tree);
      Assert.Equal("", tree.GetString("tailWater"));

      world.LoadChunkAt(middle);
      wheel.CheckWater();

      Assert.Equal(
        TailWater.Id,
        world.GetBlock(middle, BlockLayersAccess.Fluid).Id
      );
    }
  }

  // Fails when taking the wheel away leaves its tail standing.
  [Fact]
  public void Removing_the_wheel_takes_its_tail() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      BlockPos middle = Origin.AddCopy(-3, 0, 0);
      wheel.CheckWater();

      wheel.OnBlockRemoved();

      Assert.Equal(0, world.GetBlock(middle, BlockLayersAccess.Fluid).Id);
    }
  }

  // Fails when a shut sluice still lays tail water.
  [Fact]
  public void A_shut_sluice_lays_no_tail_water() {
    var (world, wheel) = WaterScene();
    using (world) {
      Springs(world, NormalBack);

      wheel.CheckWater();

      Assert.Equal(
        0,
        world.GetBlock(Origin.AddCopy(-3, 0, 0), BlockLayersAccess.Fluid).Id
      );
    }
  }

  // Fails when water is read before the wheel's stages are checked.
  [Fact]
  public void Incomplete_wheel_takes_no_water() {
    var (world, wheel) = WaterScene(completed: 5);
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);

      wheel.CheckWater();

      Assert.Equal(0f, wheel.Streams);
      Assert.Equal(0f, wheel.Flow);
    }
  }

  #endregion

  #region Controls

  private static (
    TestWorld World,
    BlockEntityBreastWheel Wheel,
    TestPlayer Player
  ) Built(string size = "normal") {
    TestLang.Init();
    TestWorld world = Stand();
    world.Place(new BlockPos(0, 1, 0), TailWater);
    Assert.True(TryPlace(world, size, out string failure), failure);
    var wheel = (BlockEntityBreastWheel)world.GetBlockEntity(Origin)!;
    RccFake.Complete(wheel);
    PlantRcc(wheel, Last(size));
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    return (world, wheel, player);
  }

  private static readonly BlockPos HandwheelCell = Origin.AddCopy(3, 3, 0);
  private static readonly BlockPos PentroughCell = Origin.AddCopy(3, 3, 0);
  private static readonly BlockPos WheelCell = Origin.AddCopy(-2, 1, 0);

  private static string Info(
    TestPlayer player,
    BlockEntityBreastWheel wheel,
    BlockPos cell,
    string control
  ) {
    player.LookAt(cell, control);
    var text = new StringBuilder();
    wheel.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  // Fails when the sluice answers a box other than the handwheel's, or the handwheel's box does not work it.
  [Fact]
  public void Handwheel_box_works_the_sluice() {
    var (world, wheel, player) = Built();
    using (world) {
      Assert.False(player.UseControl(PentroughCell, "pentrough"));
      Assert.False(player.UseControl(WheelCell, "wheel"));
      Assert.Equal(0, wheel.Notch);

      Assert.True(player.UseControl(HandwheelCell, "sluice"));
      Assert.True(player.UseControl(HandwheelCell, "sluice"));
      Assert.Equal(2, wheel.Notch);

      Assert.True(player.UseControl(HandwheelCell, "sluice", sneak: true));
      Assert.Equal(1, wheel.Notch);
    }
  }

  // Fails when a blocked tail race reads as the generic no-water line on the pentrough or on the wheel.
  [Fact]
  public void Hud_reads_blocked_tail_race() {
    var (world, wheel, player) = Built();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      world.Place(
        Origin.AddCopy(-3, 0, 0),
        TestBlocks.Configure(new Block(), "game:rock-granite", 200)
      );
      wheel.CheckWater();

      string pentrough = Info(player, wheel, PentroughCell, "pentrough");
      string drawn = Info(player, wheel, WheelCell, "wheel");

      Assert.Contains("breastwheel-tailblocked", pentrough);
      Assert.DoesNotContain("breastwheel-nowater", pentrough);
      Assert.Contains("breastwheel-tailblocked", drawn);
      Assert.DoesNotContain("breastwheel-speed", drawn);
    }
  }

  // Fails when a wheel whose tail race is blocked loses the pool standing at its intake.
  [Fact]
  public void A_blocked_tail_race_keeps_the_pool() {
    var (world, wheel, _) = Built();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      world.Place(
        Origin.AddCopy(-3, 0, 0),
        TestBlocks.Configure(new Block(), "game:rock-granite", 200)
      );

      wheel.CheckWater();

      Assert.True(wheel.TailRaceBlocked);
      Assert.True(wheel.IntakeSurface > 0f);
      Assert.Equal(0f, wheel.Streams);
    }
  }

  // Fails when the pentrough reads water that is not led on, or prints an overflow beside the water let on.
  [Fact]
  public void Hud_reads_the_water_let_on_and_no_overflow() {
    var (world, wheel, player) = Built();
    using (world) {
      Assert.Contains(
        "breastwheel-nowater",
        Info(player, wheel, PentroughCell, "pentrough")
      );
      LeadRapid(world, NormalBack);
      wheel.TurnSluice(1);
      wheel.CheckWater();

      string text = Info(player, wheel, PentroughCell, "pentrough");

      Assert.Contains("breastwheel-water", text);
      TestLang
        .Service.Received()
        .Get(
          "iiex:breastwheel-water",
          Arg.Is<object[]>(a =>
            a.Length == 1 && (string)a[0] == ExMeasure.FlowRate(122.5f)
          )
        );
    }
  }

  // Fails when the pentrough's first line names another water than the one at the intake.
  [Theory]
  [InlineData(IntakeWater.None, "breastwheel-nowater")]
  [InlineData(IntakeWater.Standing, "breastwheel-intake-standing")]
  [InlineData(IntakeWater.Plain, "breastwheel-intake-plain")]
  [InlineData(IntakeWater.Rapid, "breastwheel-intake-rapid")]
  [InlineData(IntakeWater.Mixed, "breastwheel-intake-mixed")]
  public void The_hud_names_the_water_at_the_intake(
    IntakeWater water,
    string key
  ) {
    var (world, wheel, player) = Built();
    using (world) {
      switch (water) {
        case IntakeWater.Standing:
          Lay(world, NormalBack, TailWater);
          break;
        case IntakeWater.Plain:
          Lay(world, NormalBack, Plain);
          break;
        case IntakeWater.Rapid:
          LeadRapid(world, NormalBack);
          break;
      }
      wheel.CheckWater();
      if (water == IntakeWater.Mixed) {
        var tree = new TreeAttribute();
        wheel.ToTreeAttributes(tree);
        tree.SetInt("intakeWater", (int)IntakeWater.Mixed);
        tree.SetFloat("streams", 1.1f);
        wheel.FromTreeAttributes(tree, world.World);
      }

      string text = Info(player, wheel, PentroughCell, "pentrough");

      Assert.Equal(water, wheel.Intake);
      Assert.Contains(key, text);
      Assert.DoesNotContain("breastwheel-streams", text);
      if (water is IntakeWater.Plain or IntakeWater.Rapid or IntakeWater.Mixed)
        TestLang
          .Service.Received()
          .Get(
            "iiex:" + key,
            Arg.Is<object[]>(a =>
              (float)a[0] == wheel.Streams && (float)a[1] == wheel.Capacity
            )
          );
    }
  }

  // Fails when the handwheel does not read the notch it stands at.
  [Fact]
  public void Hud_reads_the_sluice_notch() {
    var (world, wheel, player) = Built();
    using (world) {
      wheel.TurnSluice(3);

      Info(player, wheel, HandwheelCell, "sluice");

      TestLang
        .Service.Received()
        .Get(
          "iiex:breastwheel-sluice",
          Arg.Is<object[]>(a => (int)a[0] == 3 && (int)a[1] == 4)
        );
    }
  }

  // Fails when the handwheel's box offers the open line at full open, the close line when shut, lacks either between, or
  // another box shows them.
  [Fact]
  public void Handwheel_box_shows_the_sluice_help() {
    var (world, wheel, player) = Built();
    using (world) {
      string[] Codes(BlockPos cell, string control) {
        player.LookAt(cell, control);
        Block filler = world.World.BlockAccessor.GetBlock(cell);
        return filler
          .GetPlacedBlockInteractionHelp(
            world.World,
            player.Player.CurrentBlockSelection,
            player.Player
          )
          .Select(h => h.ActionLangCode)
          .ToArray();
      }

      wheel.Notch = 0;
      string[] shut = Codes(HandwheelCell, "sluice");
      Assert.Contains("iiex:blockhelp-breastwheel-open", shut);
      Assert.DoesNotContain("iiex:blockhelp-breastwheel-close", shut);

      wheel.Notch = BlockEntityBreastWheel.SluiceNotches;
      string[] full = Codes(HandwheelCell, "sluice");
      Assert.DoesNotContain("iiex:blockhelp-breastwheel-open", full);
      Assert.Contains("iiex:blockhelp-breastwheel-close", full);

      wheel.Notch = 2;
      string[] handwheel = Codes(HandwheelCell, "sluice");
      Assert.Contains("iiex:blockhelp-breastwheel-open", handwheel);
      Assert.Contains("iiex:blockhelp-breastwheel-close", handwheel);
      Assert.DoesNotContain(
        "iiex:blockhelp-breastwheel-open",
        Codes(WheelCell, "wheel")
      );
    }
  }

  // Fails when a box other than the handwheel's, read through its filler, leaves out the sluice line or puts it after
  // the water lines.
  [Fact]
  public void Every_box_reads_the_sluice_before_the_water() {
    var (world, wheel, player) = Built();
    using (world) {
      wheel.TurnSluice(3);
      player.LookAt(WheelCell, "wheel");
      Block filler = world.World.BlockAccessor.GetBlock(WheelCell);

      string text = filler.GetPlacedBlockInfo(
        world.World,
        WheelCell,
        player.Player
      );

      int sluice = text.IndexOf("breastwheel-sluice", StringComparison.Ordinal);
      Assert.True(sluice >= 0, text);
      Assert.True(
        sluice < text.IndexOf("breastwheel-nowater", StringComparison.Ordinal),
        text
      );
      TestLang
        .Service.Received()
        .Get(
          "iiex:breastwheel-sluice",
          Arg.Is<object[]>(a => (int)a[0] == 3 && (int)a[1] == 4)
        );
    }
  }

  // Fails when the wheel's HUD line reads its speed, power and torque from anything but the revs it was told and the
  // port speed over the ratio, or the bucket fill passes two-thirds.
  [Fact]
  public void Hud_reads_the_wheel_speed_drive_and_bucket_fill() {
    var (world, wheel, player) = Built();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      wheel.CheckWater();
      var tree = new TreeAttribute();
      wheel.ToTreeAttributes(tree);
      tree.SetFloat(BreastWheelClips.WheelRevsKey, 0.5f);
      tree.SetFloat("portLoad", 1234f);
      tree.SetFloat("lineLoad", 1234f);
      wheel.FromTreeAttributes(tree, world.World);
      float revs = wheel.WheelRevs;
      float port = revs * MathF.Tau * 4f;

      Info(player, wheel, WheelCell, "wheel");

      Assert.Equal(0.5f, revs);
      TestLang
        .Service.Received()
        .Get(
          "iiex:breastwheel-speed",
          Arg.Is<object[]>(a =>
            (string)a[0] == ExMeasure.Speed(revs * MathF.Tau)
            && (string)a[1] == ExMeasure.Speed(port)
          )
        );
      TestLang
        .Service.Received()
        .Get(
          "iiex:breastwheel-drive",
          Arg.Is<object[]>(a =>
            (string)a[0] == ExMeasure.Power(wheel.DriveTorque(port) * port)
            && (float)a[1] == 1234f
            && (float)a[2] == 4921f
          )
        );
      TestLang
        .Service.Received()
        .Get(
          "iiex:breastwheel-fill",
          Arg.Is<object[]>(a =>
            a.Length == 1
            && (float)a[0] == MathF.Round(wheel.BucketsFull * 100f)
          )
        );
    }
  }

  // Fails when a load over the most the wheel gives at its water still reads as the plain drive line, or the line
  // names the wheel's own figures (mutant: the overload test turned to a constant false).
  [Theory]
  [InlineData(0.9f, false)]
  [InlineData(1.2f, true)]
  public void The_drive_line_says_overloaded_when_the_load_passes_the_most_the_water_gives(
    float loadOverMost,
    bool overloaded
  ) {
    var (world, wheel, player) = Built();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      wheel.CheckWater();
      float most = 4921f;
      var tree = new TreeAttribute();
      wheel.ToTreeAttributes(tree);
      tree.SetFloat("portLoad", loadOverMost * most);
      tree.SetFloat("lineLoad", loadOverMost * most);
      wheel.FromTreeAttributes(tree, world.World);

      Info(player, wheel, WheelCell, "wheel");

      float load = MathF.Round(loadOverMost * most);
      var over = TestLang.Service;
      if (overloaded)
        over.Received()
          .Get(
            "iiex:breastwheel-drive-overloaded",
            Arg.Is<object[]>(a =>
              (float)a[0] == load && (float)a[1] == MathF.Round(most)
            )
          );
      else
        over.Received()
          .Get(
            "iiex:breastwheel-drive",
            Arg.Is<object[]>(a =>
              (float)a[1] == load && (float)a[2] == MathF.Round(most)
            )
          );
      over.DidNotReceive()
        .Get(
          overloaded
            ? "iiex:breastwheel-drive"
            : "iiex:breastwheel-drive-overloaded",
          Arg.Is<object[]>(a => (float)a[overloaded ? 1 : 0] == load)
        );
    }
  }

  // Fails when buckets below two-thirds read anything but their fill, a wheel settling faster than it turns (at rest too)
  // does not read gathering speed, or one within 2 rpm at the port, slowing or overloaded does.
  [Theory]
  [InlineData(0f, 0.6f, 0.5f, "breastwheel-fill-gathering")]
  [InlineData(0.05f, 0.6f, 0.5f, "breastwheel-fill-gathering")]
  [InlineData(0f, 0f, 0.5f, "breastwheel-fill-spills")]
  [InlineData(0f, float.NaN, 0.5f, "breastwheel-fill-spills")]
  [InlineData(0.05f, 0.055f, 0.5f, "breastwheel-fill-spills")]
  [InlineData(0.08f, 0.01f, 0.5f, "breastwheel-fill-spills")]
  [InlineData(0f, 0.6f, 1.2f, "breastwheel-fill-spills")]
  [InlineData(0.6f, 0.9f, 0.5f, "breastwheel-fill")]
  public void The_fill_line_says_why_the_buckets_stand_at_two_thirds(
    float revs,
    float settle,
    float loadOverMost,
    string said
  ) {
    var (world, wheel, player) = Built();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      wheel.CheckWater();
      var tree = new TreeAttribute();
      wheel.ToTreeAttributes(tree);
      tree.SetFloat(BreastWheelClips.WheelRevsKey, revs);
      tree.SetFloat("settleRevs", settle);
      tree.SetFloat("portLoad", loadOverMost * 4921f);
      tree.SetFloat("lineLoad", loadOverMost * 4921f);
      wheel.FromTreeAttributes(tree, world.World);

      string text = Info(player, wheel, WheelCell, "wheel");

      Assert.Equal(
        "iiex:" + said,
        Assert
          .Single(
            text.Split('\n', StringSplitOptions.RemoveEmptyEntries),
            l => l.Contains("breastwheel-fill")
          )
          .Trim()
      );
    }
  }

  private static BlockPos PortCellOf(BlockEntityBreastWheel wheel) =>
    ((BlockBreastWheel)wheel.Block).PortCell(wheel.Pos);

  // Fails when the port's lines read a rating other than the reading's (the pinion's, say), the strain line is
  // dropped, a percent-of-rating line returns, or the reading is lost on the way to a client.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void Port_hud_reads_torque_rating_strain(string size) {
    var (world, wheel, player) = Built(size);
    using (world) {
      var reading = new MpSegmentReading(
        12750f,
        IiexValues.ShaftRatingNm,
        0.3f,
        2f,
        MpShaftSize.Main
      );
      wheel.StoreReading(reading);
      var tree = new TreeAttribute();
      wheel.ToTreeAttributes(tree);
      wheel.FromTreeAttributes(tree, world.World);

      string text = Info(player, wheel, PortCellOf(wheel), "port");

      TestLang
        .Service.Received()
        .Get(
          "iiex:shaft-torque",
          Arg.Is<object[]>(a =>
            (float)a[0] == 12750f && (float)a[1] == IiexValues.ShaftRatingNm
          )
        );
      Assert.DoesNotContain("shaft-load", text);
      TestLang
        .Service.Received()
        .Get("iiex:shaft-strain", Arg.Is<object[]>(a => (float)a[0] == 30f));
      Assert.Contains("shaft-strain", text);
    }
  }

  // Fails when the port prints a reading it was never given, offers a box before the rim gearing is paid, or a box
  // other than the port prints it.
  [Fact]
  public void Port_hud_is_blank_off_the_run() {
    var (world, wheel, player) = Built();
    using (world) {
      string unread = Info(player, wheel, PortCellOf(wheel), "port");
      wheel.StoreReading(
        new MpSegmentReading(5000f, 17000f, 0f, 1f, MpShaftSize.Main)
      );
      string elsewhere = Info(player, wheel, WheelCell, "wheel");
      PlantRcc(wheel, 3);

      Assert.DoesNotContain("shaft-", unread);
      Assert.DoesNotContain("shaft-", elsewhere);
      Assert.Throws<ArgumentException>(() =>
        Info(player, wheel, PortCellOf(wheel), "port")
      );
    }
  }

  // Fails when the buckets at rest with water let on read full, not two-thirds full.
  [Fact]
  public void Buckets_at_rest_fill_to_two_thirds_at_most() {
    var (world, wheel, _) = Built();
    using (world) {
      Springs(world, NormalBack);
      wheel.TurnSluice(4);
      wheel.CheckWater();

      Assert.Equal(BlockEntityBreastWheel.BucketFillLimit, wheel.BucketsFull);
      Assert.Equal(2f / 3f, wheel.BucketsFull, 4);

      wheel.TurnSluice(-4);

      Assert.Equal(0f, wheel.BucketsFull);
    }
  }

  // Fails when the sample of the run at the port is not the revs the port speed gives over the ratio.
  [Fact]
  public void The_wheel_samples_the_run_at_its_port() {
    var (world, wheel, _) = PortScene(12);
    using (world) {
      RccFake.Complete(wheel);
      PlantRcc(wheel, 12);
      world
        .GetBlockEntity(PortAt)!
        .GetBehavior<BEBehaviorBreastWheelPort>()
        .NetworkSystem = world.Networks;
      MpRunSeed.Turn(world, PortAt, 8f);

      wheel.CheckWater();

      Assert.Equal(8f / 4f / MathF.Tau, wheel.WheelRevs, 4);
      Assert.Equal(wheel.WheelRevsAt(8f), wheel.WheelRevs);
    }
  }

  // Fails when the revs are compared with the previous sample instead of the value last sent, so a run that
  // speeds up by 1 % a second never reaches the client.
  [Fact]
  public void A_slow_rise_in_revs_reaches_the_client() {
    var (world, wheel, _) = PortScene(12);
    using (world) {
      RccFake.Complete(wheel);
      PlantRcc(wheel, 12);
      world
        .GetBlockEntity(PortAt)!
        .GetBehavior<BEBehaviorBreastWheelPort>()
        .NetworkSystem = world.Networks;
      float speed = 8f;
      MpRunSeed.Turn(world, PortAt, speed);
      wheel.CheckWater();
      float sent = wheel.WheelRevs;
      int marks = 0;

      for (int i = 0; i < 10; i++) {
        speed *= 1.01f;
        MpRunSeed.Turn(world, PortAt, speed);
        world.Accessor.ClearReceivedCalls();
        wheel.CheckWater();
        if (
          world
            .Accessor.ReceivedCalls()
            .Any(c =>
              c.GetMethodInfo().Name == "MarkBlockEntityDirty"
              && Equals(c.GetArguments()[0], wheel.Pos)
            )
        ) {
          sent = wheel.WheelRevs;
          marks++;
        }
      }

      Assert.True(marks > 0, "no send in ten 1 % steps");
      Assert.InRange(sent, wheel.WheelRevs * 0.98f, wheel.WheelRevs * 1.02f);
    }
  }

  // Fails when a synced value is not written to the tree or not read back from it.
  [Fact]
  public void The_water_and_revs_round_trip_through_the_tree() {
    var (world, wheel, _) = Built();
    using (world) {
      var written = new TreeAttribute();
      written.SetFloat("streams", 2.5f);
      written.SetBool("tailBlocked", true);
      written.SetInt("sharedWith", 2);
      written.SetFloat(BreastWheelClips.WheelRevsKey, 0.75f);

      wheel.FromTreeAttributes(written, world.World);

      Assert.Equal(2.5f, wheel.Streams);
      Assert.True(wheel.TailRaceBlocked);
      Assert.Equal(2, wheel.SharedWith);
      Assert.Equal(0.75f, wheel.WheelRevs);

      var read = new TreeAttribute();
      wheel.ToTreeAttributes(read);

      Assert.Equal(2.5f, read.GetFloat("streams"));
      Assert.True(read.GetBool("tailBlocked"));
      Assert.Equal(2, read.GetInt("sharedWith"));
      Assert.Equal(0.75f, read.GetFloat(BreastWheelClips.WheelRevsKey));
    }
  }

  // Fails when a wheel reads the spring it shares as shared with no one, or a spring of its own as shared.
  [Fact]
  public void A_shared_spring_is_read_as_the_other_wheels_on_it() {
    var (world, first) = WaterScene();
    using (world) {
      var (_, second) = WaterScene(at: Origin.AddCopy(1, -1, 1), into: world);
      Lay(world, NormalBack, Spring);
      Lay(world, NormalBack.SouthCopy(), Rapid);

      first.CheckWater();
      second.CheckWater();
      first.CheckWater();

      Assert.Equal(1, first.SharedWith);
      Assert.Equal(1, second.SharedWith);

      var (alone, single) = WaterScene();
      using (alone) {
        Lay(alone, NormalBack, Spring);

        single.CheckWater();

        Assert.Equal(0, single.SharedWith);
      }
    }
  }

  private static int PinionSign(string size) {
    JToken turn = (
      (JArray)JObject.Parse(File.ReadAllText(ShapeFile(size)))["animations"]!
    ).Single(a => (string?)a["code"] == "turn");
    return Math.Sign(
      (double)turn["keyframes"]!.Last!["elements"]!["PinionGear"]!["rotationZ"]!
    );
  }

  private static (int Frames, double WheelDegrees, double PinionDegrees) Turn(
    string size
  ) {
    JToken turn = (
      (JArray)JObject.Parse(File.ReadAllText(ShapeFile(size)))["animations"]!
    ).Single(a => (string?)a["code"] == "turn");
    JToken last = turn["keyframes"]!.Last!["elements"]!;
    int frames = (int)turn["quantityframes"]!;
    double toCycle = frames / (frames - 1.0);
    return (
      frames,
      Math.Abs((double)last["Shaft1"]!["rotationZ"]!) * toCycle,
      Math.Abs((double)last["PinionGear"]!["rotationZ"]!) * toCycle
    );
  }

  // Fails when one clip cycle does not turn the wheel its cycle's turns, or its pinion the ratio times as many: the clip angle
  // is divided by the ratio and the cycle's turns, so a shape off them leaves the pinion out of step with the port.
  [Theory]
  [InlineData("normal", 4f, 1)]
  [InlineData("large", 5.6f, 5)]
  public void A_clip_cycle_turns_the_wheel_its_turns_and_the_pinion_the_ratio_over(
    string size,
    float ratio,
    int turns
  ) {
    var (world, _, _) = Built(size);
    using (world) {
      var (_, wheelDegrees, pinionDegrees) = Turn(size);

      Assert.Equal(360d * turns, wheelDegrees, 1);
      Assert.Equal(360d * turns * ratio, pinionDegrees, 1);
    }
  }

  // Fails when the sluice's frames are not the sluice clip's keyframes in both shapes, or a notch syncs a frame other
  // than its own.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void Sluice_notches_stand_on_the_clip_keyframes(string size) {
    var (world, wheel, _) = Built(size);
    using (world) {
      JToken sluice = (
        (JArray)JObject.Parse(File.ReadAllText(ShapeFile(size)))["animations"]!
      ).Single(a => (string?)a["code"] == BreastWheelClips.SluiceClip);
      int[] keyframes =
      [
        .. sluice["keyframes"]!.Select(k => (int)k["frame"]!).Order(),
      ];
      Assert.Equal(keyframes, BreastWheelClips.SluiceFrames);

      var synced = new List<int>();
      for (
        int notch = 0;
        notch <= BlockEntityBreastWheel.SluiceNotches;
        notch++
      ) {
        var tree = new TreeAttribute();
        wheel.ToTreeAttributes(tree);
        synced.Add(tree.GetInt(BreastWheelClips.SluiceKey));
        wheel.TurnSluice(1);
      }

      Assert.Equal(keyframes, synced);

      var written = new TreeAttribute();
      written.SetInt(BreastWheelClips.SluiceKey, keyframes[2]);
      wheel.FromTreeAttributes(written, world.World);
      Assert.Equal(2, wheel.Notch);
    }
  }

  #endregion

  #region Client twin

  private const float Dt = 1f / 60f;

  // Fails when the wheel's clip runs on a clock of its own or turns the wrong way for its side, or when the port's
  // angle is not divided by the ratio and the turns in one cycle of the clip: the pinion then leaves the shaft's lip.
  [Theory]
  [InlineData("normal", "n")]
  [InlineData("normal", "e")]
  [InlineData("large", "w")]
  [InlineData("large", "s")]
  [InlineData("normal", "n", true)]
  [InlineData("large", "s", true)]
  public void The_turn_clip_follows_the_run_angle_at_the_port(
    string size,
    string side,
    bool mirrored = false
  ) {
    using var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    ExBlockDef filler = ExDefinitions
      .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
      .Single();
    foreach (var variant in DefinitionCodes.Expand(filler))
      world.DefineBlock(filler, variant);
    ExBlockDef def = mirrored ? MirrorDef(size) : Def(size);
    Block block = world.DefineBlock(
      def,
      DefinitionCodes
        .Expand(def)
        .First(c => c.Code.EndsWith($"-{size}-cream-{side}"))
    );
    world.Accessor.SetBlock(block.Id, Origin);
    block.OnBlockPlaced(world.World, Origin);
    var wheel = (BlockEntityBreastWheel)world.GetBlockEntity(Origin)!;
    RccFake.Complete(wheel);
    PlantRcc(wheel, Last(size));
    BlockPos portAt = ((BlockBreastWheel)wheel.Block).PortCell(Origin);
    BlockFacing gear = BlockFacing.FromFirstLetter(side);
    BlockPos shaft = portAt.AddCopy(mirrored ? gear.Opposite : gear);
    var shaftBe = new LippedShaft();
    world.Place(shaft, ShaftBlock(side is "n" or "s" ? "ns" : "we"), shaftBe);
    world.Initialize(shaftBe);
    world.AddNode(portAt, "mpshaft");
    world.AddNode(shaft, "mpshaft");
    world
      .GetBlockEntity(portAt)!
      .GetBehavior<BEBehaviorBreastWheelPort>()
      .NetworkSystem = world.Networks;
    wheel.MarkDirty();
    world.Tick(2);

    ClientTwin[] twins = ClientTwin.Stand(world, wheel, shaftBe);
    var shown = (BlockEntityBreastWheel)twins[0].Twin;
    var lip = twins[1].Twin.GetBehavior<BEBehaviorTurningParts>();
    MpRunAngles.SetServerSend(p =>
      MpRunAngles.For(world.ClientApi).Receive(p, 0)
    );
    try {
      float ratio = size == "large" ? 5.6f : 4f;
      int turns = size == "large" ? 5 : 1;
      int frames = (int)
        JObject.Parse(File.ReadAllText(ShapeFile(size)))["animations"]!.Single(
          a => (string?)a["code"] == BreastWheelClips.TurnClip
        )["quantityframes"]!;
      double clip = double.NaN;
      foreach (float drive in new[] { 1000f, 3000f, 1500f, 2500f }) {
        shaftBe.Drive = drive;
        for (int round = 0; round < 6; round++) {
          world.Tick(12);
          foreach (ClientTwin twin in twins)
            twin.Sync();
          twins[0].Frames(Dt, 1);

          float expected =
            shown.DriveSense * lip!.AngleRad(0) / (ratio * turns);
          float shownAngle = shown.ClipAngleRad();
          double cycle = 2 * Math.PI / (ratio * turns);
          double apart = Math.IEEERemainder(shownAngle - expected, cycle);
          Assert.True(
            Math.Abs(apart) < 0.05 * cycle,
            $"clip {shownAngle} lip {expected} drive {drive}"
          );
          Assert.NotEqual(clip, shownAngle);
          clip = shownAngle;
          MotionClip drawn = Clip(shown, BreastWheelClips.TurnClip);
          double turn = shownAngle / (2 * Math.PI);
          Assert.Equal(
            (turn - Math.Floor(turn)) * frames,
            (double)drawn.Frame,
            0.01
          );
        }
      }
    } finally {
      MpRunAngles.SetServerSend(null);
    }
  }

  private static MotionClip Clip(BlockEntity wheel, string clip) =>
    wheel
      .GetBehavior<BEBehaviorMotion>()!
      .Motion!.Clips.Single(c => c.Clip == clip);

  // Fails when a second drawer of the wheel is on the block, when the motion layer leaves the shuttle or draws the
  // water, when the sluice clip jumps to its notch or stays off it, or when a box lookup is handed the drawn clips.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void The_sluice_travels_to_its_notch_in_the_motion_layer(string size) {
    var (world, wheel, twin) = WaterTwin(size: size);
    using (world) {
      DrawnCell.Of(twin);
      // The parts reach the renderer the frame after the chunk takes the body.
      MotionRenderer
        .For((ICoreClientAPI)twin.Twin.Api)
        .OnRenderFrame(Dt, EnumRenderStage.Before);
      BlockEntity shown = twin.Twin;
      Assert.Null(shown.GetBehavior<BEBehaviorAnimatable>());
      string[] parts =
      [
        .. shown
          .GetBehavior<BEBehaviorMotion>()!
          .Shown!.Parts.Select(p => p.Element),
      ];
      Assert.Empty(((IMotionSource)shown).Motion!.Clips);
      Assert.Contains("Shuttle", parts);
      Assert.Contains("Sluice", parts);
      Assert.DoesNotContain("WaterSheet", parts);
      Assert.Equal(0f, Clip(shown, BreastWheelClips.SluiceClip).Frame);

      wheel.TurnSluice(BlockEntityBreastWheel.SluiceNotches);
      wheel.MarkDirty();
      Assert.True(twin.Sync());
      Assert.Equal(0f, Clip(shown, BreastWheelClips.SluiceClip).Frame);

      world.FireBlockEntityTicks(0.5f);
      Assert.Equal(15f, Clip(shown, BreastWheelClips.SluiceClip).Frame, 0.01f);

      world.FireBlockEntityTicks(1f);
      Assert.Equal(29f, Clip(shown, BreastWheelClips.SluiceClip).Frame);

      wheel.TurnSluice(-BlockEntityBreastWheel.SluiceNotches);
      wheel.MarkDirty();
      Assert.True(twin.Sync());
      world.FireBlockEntityTicks(0.2f);
      Assert.Equal(23f, Clip(shown, BreastWheelClips.SluiceClip).Frame, 0.01f);
    }
  }

  // Fails when a keyed element of either hand leaves the game's animator: turn frame, sense, sluice pace or restart,
  // or a part left in the still body.
  [Theory]
  [InlineData("normal", "n", false, 1)]
  [InlineData("normal", "e", false, -1)]
  [InlineData("normal", "n", true, 1)]
  [InlineData("normal", "s", true, -1)]
  [InlineData("large", "w", false, 1)]
  [InlineData("large", "s", true, -1)]
  public void The_drawn_poses_are_the_animators(
    string size,
    string side,
    bool mirrored,
    int turning
  ) {
    var (world, wheel, twin) = WaterTwin(side, size, mirrored);
    using var scope = world;
    DrawnCell.Of(twin);
    MotionRenderer
      .For((ICoreClientAPI)twin.Twin.Api)
      .OnRenderFrame(Dt, EnumRenderStage.Before);
    var shown = (BlockEntityBreastWheel)twin.Twin;
    BEBehaviorMotion motion = shown.GetBehavior<BEBehaviorMotion>()!;
    var lip = shown.GetBehavior<BEBehaviorTurningParts>()!;
    MpRunAngles angles = MpRunAngles.For(world.ClientApi);
    float ratio = size == "large" ? 5.6f : 4f;
    int turns = size == "large" ? 5 : 1;

    string file = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "mpenergy",
      $"breastwheel{(size == "large" ? "large" : "")}{(mirrored ? "-mirror" : "")}.json"
    );
    Shape Read() => JsonUtil.ToObject<Shape>(File.ReadAllText(file), "iiex");
    ShapeMotion ours = ShapeMotion.From(Read());
    Shape shape = Read();
    Dictionary<string, ShapeElement> elements =
      shape.CollectAndResolveReferences(null, file);
    shape.CacheInvTransforms();
    shape.ResolveAndFindJoints(null, file, elements);
    var animator = new ClientAnimator(
      () => 1,
      shape.Animations,
      shape.Elements,
      shape.JointsById
    );
    // Speed 0 leaves the frames where they are set here.
    var held = new Dictionary<string, AnimationMetaData>();
    foreach (
      string code in (string[])
        [BreastWheelClips.TurnClip, BreastWheelClips.SluiceClip]
    )
      held[code] = new AnimationMetaData {
        Code = code,
        Animation = code,
        AnimationSpeed = 0,
        BlendMode = EnumAnimationBlendMode.Add,
      }.Init();
    animator.OnFrame(held, 0f);
    RunningAnimation turn = animator.GetAnimationState(
      BreastWheelClips.TurnClip
    );
    RunningAnimation sluice = animator.GetAnimationState(
      BreastWheelClips.SluiceClip
    );
    Dictionary<ShapeElement, ElementPose> poses = MotionPoseLaw
      .All(animator.RootPoses)
      .ToDictionary(p => p.ForElement);
    string[] keyed =
    [
      .. shape
        .Animations.SelectMany(a => a.KeyFrames)
        .SelectMany(k => k.Elements.Keys)
        .Distinct(),
    ];
    Assert.Equal(
      keyed.Where(e => e != "WaterSheet").Order(),
      motion.Shown!.Parts.Select(p => p.Element).Order()
    );

    float shut = 0f;
    var findings = new List<string>();
    for (int step = 0; step < 200; step++) {
      // Full open, back to the first notch while still on the way, then full open again.
      int? notches = step switch {
        0 => BlockEntityBreastWheel.SluiceNotches,
        60 => 1 - BlockEntityBreastWheel.SluiceNotches,
        120 => BlockEntityBreastWheel.SluiceNotches - 1,
        _ => null,
      };
      if (notches is { } moved) {
        wheel.TurnSluice(moved);
        wheel.MarkDirty();
        Assert.True(twin.Sync());
        // A sync takes the server's runs, which are none here.
        lip.SetRun(0, NodeKey.Centre(shown.Pos), 1f);
      }
      // Some two and a third cycles of the turn clip.
      float angle = turning * step * 2.3f * GameMath.TWOPI / 200f;
      angles.Receive(
        new MpRunAnglePacket {
          X = [shown.Pos.X],
          Y = [shown.Pos.Y],
          Z = [shown.Pos.Z],
          Slot = [0],
          Angle = [angle * ratio * turns],
          Speed = [0f],
        },
        0
      );
      angles.Advance(10f, 0);
      world.FireBlockEntityTicks(0.01f);
      float target = BreastWheelClips.SluiceFrames[wheel.Notch];
      shut += Math.Clamp(target - shut, -0.3f, 0.3f);

      turn.CurrentFrame = MPAnim.FrameFromAngle(
        shown.DriveSense * angle,
        turn.Animation.QuantityFrames
      );
      sluice.CurrentFrame = shut;
      turn.BlendedWeight = 1f;
      sluice.BlendedWeight = 1f;
      animator.OnFrame(held, 0f);
      MotionState state = motion.Motion!;

      foreach (string name in keyed) {
        ShapeElement element = elements[name];
        Matrix4x4 inverse = MotionPoseLaw.Matrix(
          element.inverseModelTransform!
        );
        Assert.True(Matrix4x4.Invert(inverse, out Matrix4x4 rest));
        Vector3 corner = Vector3.Transform(
          MotionPoseLaw.FarCorner(element),
          rest
        );
        Vector3 expected =
          Vector3.Transform(
            corner,
            inverse * MotionPoseLaw.Matrix(poses[element].AnimModelMatrix)
          ) * 16f;
        Vector3 drawn = Vector3.Transform(corner * 16f, ours.Pose(state, name));
        if (Vector3.Distance(expected, drawn) > 0.01f)
          findings.Add($"step {step}: {name}: the game {expected}, we {drawn}");
      }
    }
    Assert.Empty(findings.Take(10));
  }

  // Fails when a wheel at rest is posed again or its drawn state is made anew, or when reading a turning wheel's
  // state allocates.
  [Fact]
  public void A_wheel_at_rest_computes_no_pose_and_a_turning_one_allocates_nothing() {
    var (world, _, twin) = WaterTwin();
    using var scope = world;
    DrawnCell.Of(twin);
    MotionRenderer renderer = MotionRenderer.For(world.ClientApi);
    var shown = (BlockEntityBreastWheel)twin.Twin;
    BEBehaviorMotion motion = shown.GetBehavior<BEBehaviorMotion>()!;
    void Step() {
      renderer.OnRenderFrame(Dt, EnumRenderStage.Before);
      foreach (MotionPart part in motion.Parts)
        part.Moved();
    }
    Step();
    Step();
    MotionState drawn = motion.Motion!;
    long poses = PoseCounter.Count;

    for (int i = 0; i < 10; i++)
      Step();

    Assert.NotEmpty(motion.Parts);
    Assert.Equal(0, PoseCounter.Count - poses);
    Assert.Same(drawn, motion.Motion);

    var turning = shown.GetBehavior<BEBehaviorTurningParts>()!;
    turning.SetRun(0, NodeKey.Centre(shown.Pos), 1f);
    MpRunAngles
      .For(world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [shown.Pos.X],
          Y = [shown.Pos.Y],
          Z = [shown.Pos.Z],
          Slot = [0],
          Angle = [3f],
          Speed = [2f],
        },
        0
      );
    // Substitutes allocate on every call.
    shown.Api = new Quiet<ICoreClientAPI>()
      .Answer("Side", EnumAppSide.Client)
      .Answer("ObjectCache", world.ClientApi.ObjectCache)
      .Answer("World", new Quiet<IClientWorldAccessor>().Object)
      .Object;
    turning.Api = shown.Api;
    long Allocated() {
      for (int i = 0; i < 4; i++)
        _ = motion.Motion;
      long before = GC.GetAllocatedBytesForCurrentThread();
      for (int i = 0; i < 60; i++)
        _ = motion.Motion;
      return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    Assert.NotEqual(0f, turning.SpeedRadS(0));
    Assert.Equal(0, Allocated());
  }

  #endregion
  #region Water drawn

  private static (
    TestWorld World,
    BlockEntityBreastWheel Wheel,
    ClientTwin Twin
  ) WaterTwin(string side = "n", string size = "normal", bool mirrored = false) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    world.ClientTesselates = true;
    var (def, code) = BlockBreastWheel
      .Definitions("iiex")
      .SelectMany(d => DefinitionCodes.Expand(d).Select(c => (d, c)))
      .First(p =>
        p.c.Code.EndsWith($"-{size}-cream-{side}")
        && p.c.Code.Contains("breastwheelmirror") == mirrored
      );
    Block block = world.DefineBlock(def, code);
    Block still = Fluid("game:water-still-7", 306);
    still.ClimateColorMapResolved = new ColorMap { RectIndex = 6 };
    world.Register(still);
    Block rapid = Fluid("game:rapidwater-still-7", 307);
    rapid.ClimateColorMapResolved = new ColorMap { RectIndex = 6 };
    world.Register(rapid);
    Block plainMoving = Fluid("game:water-e-7", 308);
    plainMoving.PushSpeed = 0.0015f;
    world.Register(plainMoving);
    Block rapidMoving = Fluid("game:rapidwater-e-7", 309);
    rapidMoving.PushSpeed = 0.004f;
    world.Register(rapidMoving);
    world.Accessor.SetBlock(block.Id, Origin);
    var wheel = (BlockEntityBreastWheel)world.GetBlockEntity(Origin)!;
    RccFake.Complete(wheel);
    ClientTwin twin = ClientTwin.Stand(world, wheel)[0];
    var atlas = ((ICoreClientAPI)twin.Twin.Api).BlockTextureAtlas;
    atlas[new AssetLocation("game:block/liquid/water")].Returns(PlainRect);
    atlas[new AssetLocation("game:block/liquid/rapidwater")].Returns(RapidRect);
    return (world, wheel, twin);
  }

  private const float PlainPace = 0.0015f / 0.00075f;

  private const float RapidPace = 0.004f / 0.00075f;

  private static readonly TextureAtlasPosition PlainRect = new() {
    x1 = 0.1f,
    x2 = 0.2f,
    y1 = 0.1f,
    y2 = 0.2f,
  };

  private static readonly TextureAtlasPosition RapidRect = new() {
    x1 = 0.6f,
    x2 = 0.7f,
    y1 = 0.6f,
    y2 = 0.7f,
  };

  private static bool InRect(
    MeshData mesh,
    int face,
    TextureAtlasPosition rect
  ) =>
    mesh.Uv[face * 8] >= rect.x1 - 1e-4f
    && mesh.Uv[face * 8] <= rect.x2 + 1e-4f
    && mesh.Uv[face * 8 + 1] >= rect.y1 - 1e-4f
    && mesh.Uv[face * 8 + 1] <= rect.y2 + 1e-4f;

  // The flow speeds of the faces whose uv lie in the rectangle.
  private static List<float> Paces(MeshData mesh, TextureAtlasPosition rect) =>
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount / 4)
        .Where(f => InRect(mesh, f, rect))
        .Select(f =>
          MathF.Sqrt(
            MathF.Pow(mesh.CustomFloats.Values[f * 8], 2)
              + MathF.Pow(mesh.CustomFloats.Values[f * 8 + 1], 2)
          )
        ),
    ];

  private static MeshData Drawn(
    BlockEntityBreastWheel wheel,
    ClientTwin twin,
    IntakeWater intake
  ) {
    ReflectionHelpers.SetProperty(wheel, nameof(wheel.Intake), intake);
    ReflectionHelpers.SetProperty(wheel, nameof(wheel.IntakeSurface), 13f);
    wheel.Streams = 2f;
    wheel.TurnSluice(2);
    wheel.MarkDirty();
    Assert.True(twin.Sync());
    return Assert.Single(Tesselated(twin));
  }

  // Fails when a pool that is not fed by water let on flows: a shut sluice and a standing intake draw every face at
  // flow 0.
  [Theory]
  [InlineData(IntakeWater.Rapid, 0, 2f)]
  [InlineData(IntakeWater.Plain, 0, 2f)]
  [InlineData(IntakeWater.Standing, 2, 0f)]
  public void A_pool_with_no_water_let_on_draws_every_face_at_flow_0(
    IntakeWater intake,
    int notch,
    float streams
  ) {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      ReflectionHelpers.SetProperty(wheel, nameof(wheel.Intake), intake);
      ReflectionHelpers.SetProperty(wheel, nameof(wheel.IntakeSurface), 13f);
      wheel.Streams = streams;
      wheel.TurnSluice(notch);
      wheel.MarkDirty();
      Assert.True(twin.Sync());

      MeshData water = Assert.Single(Tesselated(twin));
      Assert.All(
        Enumerable.Range(0, water.VerticesCount / 4),
        f => Assert.Equal(0f, FlowLength(water, f), 3)
      );
    }
  }

  // Fails when the incoming water is not drawn by the intake's kind: the pool and the sheet take its texture and its
  // moving block's pace; the plain tail and spill run at the plain moving block's pace.
  [Theory]
  [InlineData(IntakeWater.Plain)]
  [InlineData(IntakeWater.Rapid)]
  [InlineData(IntakeWater.Mixed)]
  public void Plain_water_takes_the_plain_texture_and_pace(IntakeWater intake) {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      MeshData water = Drawn(wheel, twin, intake);

      List<float> plain = Paces(water, PlainRect);
      List<float> rapid = Paces(water, RapidRect);
      if (intake == IntakeWater.Plain) {
        Assert.Equal(PlainPace, plain.Max(), 3);
        Assert.Empty(rapid);
      } else {
        Assert.Equal(PlainPace, plain.Max(), 3);
        Assert.NotEmpty(rapid);
        Assert.Equal(RapidPace, rapid.Max(), 3);
      }
    }
  }

  // Fails when the tail water or the spill follow the intake's kind or lose their pace: under a rapid intake they
  // keep the plain texture and run at the plain moving block's pace.
  [Fact]
  public void The_tail_runs_at_plain_pace_under_a_rapid_intake() {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      MeshData water = Drawn(wheel, twin, IntakeWater.Rapid);

      List<float> plain = Paces(water, PlainRect);
      Assert.NotEmpty(plain);
      Assert.Equal(PlainPace, plain.Max(), 3);
      Assert.Equal(
        water.VerticesCount / 4,
        plain.Count + Paces(water, RapidRect).Count
      );
    }
  }

  private static Vec3f Normal(MeshData mesh, int face) {
    var normal = new float[3];
    VertexFlags.UnpackNormal(mesh.Flags[face * 4], normal);
    return new Vec3f(normal[0], normal[1], normal[2]);
  }

  // The world directions the flow floats of a face move the pattern in: the foam layer reads them as world x and z,
  // the texture reads them in uv, which the face's own corners turn into world space.
  private static (Vec3f Foam, Vec3f Texture) FlowDirections(
    MeshData mesh,
    int face
  ) {
    int first = face * 4;
    float fx = mesh.CustomFloats.Values[first * 2];
    float fy = mesh.CustomFloats.Values[first * 2 + 1];
    System.Numerics.Vector3 P(int k) =>
      new(
        mesh.xyz[(first + k) * 3],
        mesh.xyz[(first + k) * 3 + 1],
        mesh.xyz[(first + k) * 3 + 2]
      );
    System.Numerics.Vector3 e1 = P(1) - P(0);
    System.Numerics.Vector3 e2 = P(3) - P(0);
    float du1 = mesh.Uv[(first + 1) * 2] - mesh.Uv[first * 2];
    float dv1 = mesh.Uv[(first + 1) * 2 + 1] - mesh.Uv[first * 2 + 1];
    float du2 = mesh.Uv[(first + 3) * 2] - mesh.Uv[first * 2];
    float dv2 = mesh.Uv[(first + 3) * 2 + 1] - mesh.Uv[first * 2 + 1];
    float det = du1 * dv2 - du2 * dv1;
    System.Numerics.Vector3 t = (e1 * dv2 - e2 * dv1) / det;
    System.Numerics.Vector3 b = (e2 * du1 - e1 * du2) / det;
    System.Numerics.Vector3 tex = -(fx * t + fy * b);
    if (Normal(mesh, face).Y < 0f)
      tex = -tex;
    return (new Vec3f(fx, 0f, fy), new Vec3f(tex.X, tex.Y, tex.Z));
  }

  private static float Along(Vec3f direction, Vec3f downstream, bool flat) {
    var d = new Vec3f(direction.X, flat ? 0f : direction.Y, direction.Z);
    float length = d.Length();
    return length == 0f ? 0f : d.Dot(downstream) / length;
  }

  private static Vec3f Downstream(string side) {
    float turn = ExOrientation.AngleFromSide(side) * GameMath.DEG2RAD;
    return new Vec3f(-MathF.Cos(turn), 0f, MathF.Sin(turn));
  }

  // Fails when a down face (world normal.Y < -0.5) stays, or when down faces are dropped by name and the front, the
  // crest pocket and the sheet lose the four sides each that descend.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_water_draws_no_down_face_and_keeps_the_front_and_the_sheet(
    string side
  ) {
    var (world, wheel, twin) = WaterTwin(side);
    using (world) {
      MeshData water = Drawn(wheel, twin, IntakeWater.Rapid);

      int faces = water.VerticesCount / 4;
      Assert.All(
        Enumerable.Range(0, faces),
        f => Assert.True(Normal(water, f).Y >= -0.5f)
      );
      Assert.Equal(
        3 * 4,
        Enumerable
          .Range(0, faces)
          .Count(f =>
            MathF.Abs(Normal(water, f).Y) <= 0.5f
            && !InRect(water, f, PlainRect)
            && FlowLength(water, f) > 0.001f
            && FlowDirections(water, f) is var (_, texture)
            && texture.Y / texture.Length() < -0.5f
          )
      );
    }
  }

  // Fails when a top face's flow is the still block's (0) or the raw push: it is the moving block's push over 0.00075.
  [Theory]
  [InlineData(IntakeWater.Plain, PlainPace)]
  [InlineData(IntakeWater.Rapid, RapidPace)]
  public void The_pool_flows_at_the_moving_blocks_push_in_vanilla_units(
    IntakeWater intake,
    float pace
  ) {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      MeshData water = Drawn(wheel, twin, intake);

      float[] tops =
      [
        .. Enumerable
          .Range(0, water.VerticesCount / 4)
          .Where(f => Normal(water, f).Y > 0.5f)
          .Select(f => FlowLength(water, f)),
      ];
      Assert.Equal(pace, tops.Max(), 1e-3);
    }
  }

  // Fails when a top face's pattern does not run downstream in the texture reader or the foam reader in any facing,
  // a side face's texture climbs, or the tail's and the spill's top faces stand still or run toward the wheel.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_water_runs_downstream_in_both_readers_in_every_facing(
    string side
  ) {
    var (world, wheel, twin) = WaterTwin(side);
    using (world) {
      MeshData water = Drawn(wheel, twin, IntakeWater.Rapid);
      Vec3f downstream = Downstream(side);

      int tops = 0;
      int flatTail = 0;
      int slopedTail = 0;
      for (int f = 0; f < water.VerticesCount / 4; f++) {
        float ny = Normal(water, f).Y;
        if (FlowLength(water, f) <= 0.001f)
          continue;
        bool tail = InRect(water, f, PlainRect);
        (Vec3f foam, Vec3f texture) = FlowDirections(water, f);
        if (ny > 0.5f) {
          tops++;
          if (tail && ny > 0.999f)
            flatTail++;
          else if (tail)
            slopedTail++;
          Assert.True(Along(foam, downstream, true) > 0.99f, $"foam {f}");
          Assert.True(Along(texture, downstream, true) > 0.99f, $"texture {f}");
        } else
          Assert.True(texture.Y / texture.Length() < 0.5f, $"climb {f}");
      }
      Assert.True(tops > 0);
      Assert.True(flatTail > 0, "no tail top face flows");
      Assert.True(slopedTail > 0, "no spill top face flows");
    }
  }

  private static float FlowLength(MeshData mesh, int face) =>
    MathF.Sqrt(
      MathF.Pow(mesh.CustomFloats.Values[face * 8], 2)
        + MathF.Pow(mesh.CustomFloats.Values[face * 8 + 1], 2)
    );

  private static List<MeshData> Tesselated(ClientTwin twin) {
    var meshes = new List<MeshData>();
    var pool = Substitute.For<ITerrainMeshPool>();
    pool.When(p => p.AddMeshData(Arg.Any<MeshData>(), Arg.Any<int>()))
      .Do(call => meshes.Add(call.Arg<MeshData>()));
    var capi = (ICoreClientAPI)twin.Twin.Api;
    twin.Twin.OnTesselation(pool, capi.Tesselator);
    return meshes
      .Where(m =>
        m.RenderPassesAndExtraBits?.Take(m.RenderPassCount)
          .Contains((short)EnumChunkRenderPass.Liquid) == true
      )
      .ToList();
  }

  // Fails when the wheel's water leaves the chunk's liquid pass or its custom parts do not match its vertices: every
  // face must be pass 4, one flag per vertex and two flow floats per vertex.
  [Fact]
  public void Water_let_on_is_tesselated_into_the_liquid_pass() {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      wheel.Streams = 2f;
      wheel.TurnSluice(2);
      wheel.MarkDirty();
      Assert.True(twin.Sync());

      MeshData water = Assert.Single(Tesselated(twin));
      Assert.True(water.VerticesCount > 0);
      Assert.All(
        water.RenderPassesAndExtraBits.Take(water.RenderPassCount),
        pass => Assert.Equal((short)EnumChunkRenderPass.Liquid, pass)
      );
      Assert.Equal(water.VerticesCount / 4, water.RenderPassCount);
      Assert.Equal(water.VerticesCount, water.CustomInts.Count);
      Assert.Equal(water.VerticesCount * 2, water.CustomFloats.Count);
      Assert.Equal(water.VerticesCount / 4, water.ColorMapIdsCount);
      Assert.All(
        water.ClimateColorMapIds.Take(water.ColorMapIdsCount),
        id => Assert.Equal(7, id)
      );
    }
  }

  // Fails when the shut sluice or a blocked tail race still adds water to the chunk, or when the client does not
  // follow the tree back to no water.
  [Fact]
  public void Water_is_drawn_only_while_let_on() {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      Assert.Empty(Tesselated(twin));

      wheel.Streams = 2f;
      wheel.TurnSluice(2);
      wheel.MarkDirty();
      Assert.True(twin.Sync());
      Assert.Single(Tesselated(twin));

      ReflectionHelpers.SetProperty(wheel, nameof(wheel.TailRaceBlocked), true);
      wheel.MarkDirty();
      Assert.True(twin.Sync());
      Assert.Empty(Tesselated(twin));

      ReflectionHelpers.SetProperty(
        wheel,
        nameof(wheel.TailRaceBlocked),
        false
      );
      wheel.TurnSluice(-2);
      wheel.MarkDirty();
      Assert.True(twin.Sync());
      Assert.Empty(Tesselated(twin));
    }
  }

  private static Shape WheelShape(string size) =>
    Newtonsoft.Json.JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          size == "large" ? "breastwheellarge.json" : "breastwheel.json"
        )
      )
    )!;

  private static ShapeElement Leaf(Shape shape, string path) {
    ShapeElement[] level = shape.Elements;
    ShapeElement? found = null;
    foreach (string name in path.Split('/')) {
      found = level.First(e => e.Name == name);
      level = found.Children ?? [];
    }
    return found!;
  }

  private static string[] PoolLeaves(string size) =>
    size == "large"
      ? [.. Enumerable.Range(1, 6).Select(n => $"Water/PoolWater/Pool{n}")]
      : ["Water/PoolWater/Pool1"];

  // Fails when a pool leaf's top is not the row's floor plus the intake liquid's height (a top cell a block
  // higher, two voxels a level, clamped), or the leaf is not 0.2 thick; a source and a level-7 flow stand alike.
  [Theory]
  [InlineData("normal", "game:water-still-7", false, 62f)]
  [InlineData("normal", "game:rapidwater-still-7", false, 62f)]
  [InlineData("normal", "game:water-e-7", false, 62f)]
  [InlineData("normal", "game:water-e-3", true, 65.9f)]
  [InlineData("large", "game:water-e-4", false, 88f)]
  [InlineData("normal", "game:water-e-1", false, 50.1f)]
  public void The_pool_stands_at_the_intakes_level(
    string size,
    string code,
    bool top,
    float expected
  ) {
    var (world, wheel) = WaterScene(size);
    using (world) {
      BlockPos back = size == "large" ? LargeBack(0) : NormalBack;
      Lay(world, top ? back.AddCopy(-1, 1, 0) : back, Fluid(code, 400));

      wheel.CheckWater();
      Shape shape = WheelShape(size);
      BreastWheelWaterMesh.SetPool(
        shape,
        ((BlockBreastWheel)wheel.Block).PentroughRow,
        wheel.IntakeSurface,
        0
      );

      Assert.All(
        PoolLeaves(size),
        path => {
          ShapeElement leaf = Leaf(shape, path);
          Assert.Equal(expected, (float)leaf.To[1], 3);
          Assert.Equal(expected - 0.2f, (float)leaf.From[1], 3);
        }
      );
    }
  }

  // Fails when a pool leaf's height ignores the vertical offset of the groups above it.
  [Fact]
  public void The_pool_is_set_in_the_frame_of_its_parents() {
    ShapeElement Group(string name, double y, params ShapeElement[] kids) =>
      new() {
        Name = name,
        From = [0, y, 0],
        To = [0, y, 0],
        Children = kids,
      };
    var leaf = new ShapeElement {
      Name = "Pool1",
      From = [0, 1, 0],
      To = [1, 2, 1],
    };
    var shape = new Shape {
      Elements = [Group("Water", 5, Group("PoolWater", 3, leaf))],
    };

    BreastWheelWaterMesh.SetPool(shape, 3, 10f, 0);

    Assert.Equal(48 + 10 - 8, leaf.To[1], 3);
    Assert.Equal(48 + 10 - 8 - 0.2, leaf.From[1], 3);
  }

  private static readonly string[] FrontPaths = ["Water/PoolWater/PoolFront1"];

  private static double ShuttleCrest(Shape shape, int notch) =>
    ShuttleEdge(shape, notch).Y;

  // The highest corner of the shuttle's plates in the shape frame, with the shuttle turned to the notch's keyframe.
  private static (double X, double Y) ShuttleEdge(Shape shape, int notch) {
    ShapeElement shuttle = Leaf(shape, "Shuttle");
    double turn = shape
      .Animations.First(a => a.Code == BreastWheelClips.SluiceClip)
      .KeyFrames.First(k => k.Frame == BreastWheelClips.SluiceFrames[notch])
      .Elements["Shuttle"]
      .RotationZ!.Value;
    (double X, double Y) Turned(
      double x,
      double y,
      double[] origin,
      double degrees
    ) {
      double a = degrees * Math.PI / 180;
      return (
        origin[0]
          + (x - origin[0]) * Math.Cos(a)
          - (y - origin[1]) * Math.Sin(a),
        origin[1]
          + (x - origin[0]) * Math.Sin(a)
          + (y - origin[1]) * Math.Cos(a)
      );
    }
    (double X, double Y) best = (0, double.MinValue);
    foreach (
      ShapeElement plate in shuttle.Children.Where(c =>
        c.Name.StartsWith("Plate")
      )
    ) {
      foreach (double x in new[] { plate.From[0], plate.To[0] })
        foreach (double y in new[] { plate.From[1], plate.To[1] }) {
          (double px, double py) = Turned(
            x,
            y,
            plate.RotationOrigin,
            plate.RotationZ
          );
          (double X, double Y) corner = Turned(
            px,
            py,
            shuttle.RotationOrigin,
            turn
          );
          if (corner.Y > best.Y)
            best = corner;
        }
    }
    return best;
  }

  // The lowest and highest corner heights of a front leaf in the shape frame.
  private static (double Low, double High) FrontSpan(ShapeElement leaf) {
    double a = leaf.RotationZ * Math.PI / 180;
    double[] ys =
    [
      .. new[] { leaf.From[0], leaf.To[0] }.SelectMany(x =>
        new[] { leaf.From[1], leaf.To[1] }.Select(y =>
          leaf.RotationOrigin[1]
          + (x - leaf.RotationOrigin[0]) * Math.Sin(a)
          + (y - leaf.RotationOrigin[1]) * Math.Cos(a)
        )
      ),
    ];
    return (ys.Min(), ys.Max());
  }

  private static string[] FrontsOf(string size) =>
    size == "large"
      ? [.. Enumerable.Range(1, 3).Select(n => $"Water/PoolWater/PoolFront{n}")]
      : FrontPaths;

  // Fails when the overfall leaf stays at its authored top (the pool's surface is not its top) or at its authored
  // foot (the sluice's crest is not its bottom).
  [Theory]
  [InlineData("normal", 2)]
  [InlineData("normal", 1)]
  [InlineData("large", 2)]
  [InlineData("large", 1)]
  public void The_overfall_front_runs_from_the_crest_to_the_pool_surface(
    string size,
    int notch
  ) {
    Shape shape = WheelShape(size);
    int row = size == "large" ? 5 : 3;
    double crest = ShuttleCrest(shape, notch);

    string[] dropped = BreastWheelWaterMesh.SetPool(shape, row, 14f, notch);

    Assert.Empty(dropped);
    Assert.All(
      FrontsOf(size),
      path => {
        (double low, double high) = FrontSpan(Leaf(shape, path));
        Assert.Equal(row * 16 + 14, high, 0.01);
        Assert.Equal(crest, low, 0.15);
      }
    );
  }

  // Fails when an overfall leaf with no height (a pool under the crest) is not handed back to be left undrawn.
  [Theory]
  [InlineData("normal")]
  [InlineData("large")]
  public void A_pool_under_the_crest_draws_no_overfall_front(string size) {
    Shape shape = WheelShape(size);

    string[] dropped = BreastWheelWaterMesh.SetPool(
      shape,
      size == "large" ? 5 : 3,
      4f,
      1
    );

    Assert.Equal(FrontsOf(size).Order(), dropped.Order());
  }

  private static List<int> Faces(MeshData mesh, System.Func<int, bool> of) =>
    [.. Enumerable.Range(0, mesh.VerticesCount / 4).Where(of)];

  // A vertex of the mesh in the shape's voxels, its height over the pentrough row's floor.
  private static (float X, float Y, float Z) Voxel(
    MeshData mesh,
    int vertex,
    int row
  ) =>
    (
      mesh.xyz[vertex * 3] * 16f,
      mesh.xyz[vertex * 3 + 1] * 16f - row * 16f,
      mesh.xyz[vertex * 3 + 2] * 16f
    );

  // The corners of the top faces drawn in the trough: over its floor and on the race's side of the shuttle.
  private static List<(float X, float Y, float Z)> PoolTop(
    MeshData mesh,
    string size
  ) {
    int row = size == "large" ? 5 : 3;
    float west = size == "large" ? 60f : 48f;
    return
    [
      .. Faces(mesh, f => Normal(mesh, f).Y > 0.5f)
        .Select(f =>
          Enumerable.Range(f * 4, 4).Select(v => Voxel(mesh, v, row)).ToArray()
        )
        .Where(corners =>
          corners.All(c => c.X > west && c.Y > 0f)
          && corners.Max(c => c.X) - corners.Min(c => c.X) > 5f
        )
        .SelectMany(corners => corners),
    ];
  }

  private static MeshData TroughWater(
    string size,
    int notch,
    float surface,
    bool letOn = true
  ) {
    var (world, wheel, twin) = WaterTwin(size: size);
    using (world) {
      ReflectionHelpers.SetProperty(
        wheel,
        nameof(wheel.IntakeSurface),
        surface
      );
      wheel.Streams = letOn ? 2f : 0f;
      wheel.TurnSluice(notch);
      wheel.MarkDirty();
      Assert.True(twin.Sync());
      return Assert.Single(Tesselated(twin));
    }
  }

  public static TheoryData<string, int, int, bool> Openings() {
    var data = new TheoryData<string, int, int, bool>();
    foreach (string size in new[] { "normal", "large" })
      for (int level = 1; level <= 7; level++) {
        foreach (int notch in new[] { 0, 1, 3, 4 })
          data.Add(size, notch, level, true);
        data.Add(size, 4, level, false);
      }
    return data;
  }

  // Fails when a corner of the pool's top leaves the race's surface (two voxels a level, never under the trough's
  // plates), at its edge at the intake or at the shuttle, whether or not the shuttle's edge stands higher.
  [Theory]
  [MemberData(nameof(Openings))]
  public void The_pool_lies_level_at_the_races_surface(
    string size,
    int notch,
    int level,
    bool letOn
  ) {
    float surface = Math.Max(2f * level, 2.1f);
    List<(float X, float Y, float Z)> top = PoolTop(
      TroughWater(size, notch, surface, letOn),
      size
    );

    Assert.Equal(size == "large" ? 6 * 4 : 4, top.Count);
    Assert.Equal(size == "large" ? 80f : 64f, top.Max(c => c.X), 0.01f);
    Assert.All(top, c => Assert.Equal(surface, c.Y, 0.01f));
  }

  public static TheoryData<string, int> Notches() {
    var data = new TheoryData<string, int>();
    foreach (string size in new[] { "normal", "large" })
      for (
        int notch = 0;
        notch <= BlockEntityBreastWheel.SluiceNotches;
        notch++
      )
        data.Add(size, notch);
    return data;
  }

  private static readonly float[] Surfaces =
  [
    2.1f,
    4f,
    6f,
    8f,
    10f,
    12f,
    14f,
    16f,
    17.9f,
  ];

  // Fails when water stands over a race under the shuttle's edge (film or crest sheet), or when the sheet passes the
  // shuttle's face, stops short of it or of the wheel, does not run down, or breaks between its stretches.
  [Theory]
  [MemberData(nameof(Notches))]
  public void Under_the_shuttles_edge_the_sheet_lies_at_the_races_surface(
    string size,
    int notch
  ) {
    int row = size == "large" ? 5 : 3;
    Shape shape = WheelShape(size);
    double[] pivot = Leaf(shape, "Shuttle").RotationOrigin;
    double face = pivot[1] - Leaf(shape, "Shuttle").Children![0].To![1];
    double wheel = size == "large" ? 47.2 : 30.2;
    double edge = ShuttleCrest(shape, notch) - row * 16;
    float[] under = [.. Surfaces.Where(s => s < edge)];
    Assert.NotEmpty(under);

    foreach (float surface in under) {
      MeshData water = TroughWater(size, notch, surface);
      double Out((float X, float Y, float Z) p) =>
        Math.Sqrt(
          Math.Pow(p.X - pivot[0], 2) + Math.Pow(p.Y + row * 16 - pivot[1], 2)
        );

      Assert.All(
        Enumerable.Range(0, water.VerticesCount),
        v => Assert.True(Voxel(water, v, row).Y <= surface + 0.01f)
      );

      static List<(float X, float Y, float Z)[]> Quads(MeshData m, int row) =>
        [
          .. Enumerable
            .Range(0, m.VerticesCount / 4)
            .Select(f =>
              Enumerable.Range(f * 4, 4).Select(v => Voxel(m, v, row)).ToArray()
            ),
        ];
      var shut = Quads(TroughWater(size, notch, surface, false), row);
      var sheet = Quads(water, row)
        .Where(c => c.All(p => p.X > pivot[0] + 20))
        .Where(c => !shut.Any(s => s.SequenceEqual(c)))
        .ToList();
      if (notch == 0) {
        Assert.Empty(sheet);
        continue;
      }
      var points = sheet.SelectMany(c => c).ToList();

      double rise = surface + row * 16 - pivot[1];
      double end = Math.Min(
        pivot[0] + Math.Sqrt(face * face - rise * rise),
        size == "large" ? 60.6 : 48.25
      );
      Assert.InRange(points.Max(p => p.X), end - 0.3, end + 0.02);
      Assert.True(points.Max(Out) <= face + 0.02);
      Assert.InRange(points.Min(Out), wheel - 0.3, wheel + 0.3);
      Assert.Equal(surface, points.Max(p => p.Y), 0.01f);
      Assert.True(points.Min(p => p.Y) < surface - 1f);
      var runs = sheet
        .Select(c => (Low: c.Min(p => p.X), High: c.Max(p => p.X)))
        .Where(r => r.High - r.Low > 1f)
        .OrderBy(r => r.Low)
        .ToList();
      float reach = runs[0].High;
      foreach ((float low, float high) in runs) {
        Assert.True(low <= reach + 0.25f);
        reach = MathF.Max(reach, high);
      }
    }
  }

  // Fails when a race at the shuttle's edge or over it loses the film or the sheet's drawn place at the notch.
  [Theory]
  [InlineData("normal", 1)]
  [InlineData("normal", 2)]
  [InlineData("normal", 3)]
  [InlineData("normal", 4)]
  [InlineData("large", 1)]
  [InlineData("large", 2)]
  [InlineData("large", 3)]
  [InlineData("large", 4)]
  public void Over_the_shuttles_edge_the_sheet_keeps_its_drawn_place(
    string size,
    int notch
  ) {
    int row = size == "large" ? 5 : 3;
    Shape shape = WheelShape(size);
    double edge = ShuttleCrest(shape, notch) - row * 16;
    float[] over = [.. Surfaces.Where(s => s >= edge)];
    Assert.NotEmpty(over);
    ShapeElement group = Leaf(shape, "Water/WaterSheet");
    double turn = BreastWheelWaterMesh.SheetAngle(shape, notch);
    (double X, double Y) Turned(
      double x,
      double y,
      double[] origin,
      double degrees
    ) {
      double a = degrees * Math.PI / 180;
      return (
        origin[0]
          + (x - origin[0]) * Math.Cos(a)
          - (y - origin[1]) * Math.Sin(a),
        origin[1]
          + (x - origin[0]) * Math.Sin(a)
          + (y - origin[1]) * Math.Cos(a)
      );
    }
    ShapeElement plate = Leaf(shape, "Shuttle").Children![0];

    foreach (float surface in over) {
      // With no overfall above it the film stops at the shuttle's face on the pool's side.
      bool overfall =
        BreastWheelWaterMesh
          .SetPool(WheelShape(size), row, surface, notch)
          .Length == 0;
      var corners = new List<(double X, double Y)>();
      foreach (ShapeElement leaf in group.Children!) {
        // The corners of the face each leaf draws towards the race: the film's lower Y, the pocket's upper.
        double y =
          !leaf.Name.StartsWith("SheetFilm") ? leaf.To![1]
          : overfall ? leaf.From![1]
          : plate.From![1];
        foreach (double x in new[] { leaf.From![0], leaf.To![0] }) {
          (double px, double py) = Turned(
            x,
            y,
            leaf.RotationOrigin!,
            leaf.RotationZ
          );
          corners.Add(Turned(px, py, group.RotationOrigin!, turn));
        }
      }
      MeshData water = TroughWater(size, notch, surface);
      List<(float X, float Y, float Z)> points =
      [
        .. Enumerable
          .Range(0, water.VerticesCount)
          .Select(v => Voxel(water, v, row)),
      ];

      Assert.All(
        corners,
        c =>
          Assert.Contains(
            points,
            p =>
              Math.Abs(p.X - c.X) < 0.02
              && Math.Abs(p.Y + row * 16 - c.Y) < 0.02
          )
      );
    }
  }

  // Fails when a pool that may stand over an intake cell's own water has no face from its edge down to the trough's
  // floor, across the trough's breadth, or when that face lies in the race's own side face.
  [Theory]
  [InlineData("normal", 17.9f, 0)]
  [InlineData("normal", 17.9f, 4)]
  [InlineData("large", 10f, 0)]
  [InlineData("large", 4f, 1)]
  public void The_pools_end_is_closed_down_to_the_floor(
    string size,
    float surface,
    int notch
  ) {
    MeshData water = TroughWater(size, notch, surface);
    int row = size == "large" ? 5 : 3;
    float edge = size == "large" ? 80f : 64f;

    var ends = Faces(water, f => MathF.Abs(Normal(water, f).X) > 0.99f)
      .Select(f =>
        Enumerable.Range(f * 4, 4).Select(v => Voxel(water, v, row)).ToArray()
      )
      .Where(c => c.All(p => p.X > edge - 1f) && c.Min(p => p.Y) < 2.01f)
      .ToList();

    Assert.Equal(size == "large" ? 3 : 1, ends.Count);
    Assert.All(
      ends.SelectMany(c => c),
      p => Assert.InRange(p.X, edge - 0.2f, edge - 0.05f)
    );
    Assert.All(ends, c => Assert.Equal(2f, c.Min(p => p.Y), 0.01f));
    Assert.All(ends, c => Assert.Equal(surface, c.Max(p => p.Y), 0.01f));
    Assert.Equal(
      size == "large" ? 47.96f : 15.96f,
      ends.Sum(c => c.Max(p => p.Z) - c.Min(p => p.Z)),
      0.05f
    );
  }

  // Fails when the normal wheel's pool, which stands at its one back cell's surface, draws an end face over the
  // race's own.
  [Fact]
  public void A_pool_level_with_its_one_race_has_no_end_face() {
    Shape shape = WheelShape("normal");

    BreastWheelWaterMesh.SetPool(shape, 3, 14f, 0);

    Assert.DoesNotContain(
      Leaf(shape, "Water/PoolWater").Children,
      e => e.Name.StartsWith("PoolEnd")
    );
  }

  // Fails when the pool is drawn only with the sluice open, or the sheet and the tail are drawn with it shut.
  [Fact]
  public void A_shut_sluice_draws_the_pool_only() {
    var shape = WheelShape("normal");

    string[] shut = BreastWheelWaterMesh.Elements(
      shape,
      pool: true,
      letOn: false
    );

    Assert.Equal(["Water/PoolWater/Pool1"], shut);
    string[] open = BreastWheelWaterMesh.Elements(
      shape,
      pool: true,
      letOn: true
    );
    Assert.Contains("Water/WaterSheet/SheetFilm1", open);
    Assert.Contains("Water/TailWater/Spill1", open);
    Assert.Contains("Water/PoolWater/PoolFront1", open);
    string[] rest = BreastWheelWaterMesh.Elements(
      shape,
      pool: false,
      letOn: true
    );
    Assert.DoesNotContain("Water/PoolWater/Pool1", rest);
  }

  // Fails when the pool of a shut sluice does not reach the chunk, or stands at another height than the synced
  // surface.
  [Fact]
  public void A_shut_sluice_tesselates_the_pool_at_the_surface() {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      ReflectionHelpers.SetProperty(wheel, nameof(wheel.IntakeSurface), 14f);
      wheel.MarkDirty();
      Assert.True(twin.Sync());

      MeshData water = Assert.Single(Tesselated(twin));
      float top = Enumerable
        .Range(0, water.VerticesCount)
        .Max(v => water.xyz[v * 3 + 1]);
      Assert.Equal((48 + 14) / 16f, top, 3);
    }
  }

  // Fails when a dry intake with the sluice shut still adds a pool.
  [Fact]
  public void No_water_at_the_intake_draws_nothing() {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      wheel.MarkDirty();
      Assert.True(twin.Sync());

      Assert.Empty(Tesselated(twin));
    }
  }

  // Fails when a change of the synced surface does not mark the block for redraw.
  [Fact]
  public void A_level_change_redraws() {
    var (world, wheel, twin) = WaterTwin();
    using (world) {
      IBlockAccessor accessor = twin.Twin.Api.World.BlockAccessor;
      accessor.ClearReceivedCalls();
      wheel.MarkDirty();
      Assert.True(twin.Sync());
      accessor.DidNotReceive().MarkBlockDirty(wheel.Pos);

      ReflectionHelpers.SetProperty(wheel, nameof(wheel.IntakeSurface), 6f);
      wheel.MarkDirty();
      Assert.True(twin.Sync());

      accessor.Received(1).MarkBlockDirty(wheel.Pos);
    }
  }

  #endregion
}
