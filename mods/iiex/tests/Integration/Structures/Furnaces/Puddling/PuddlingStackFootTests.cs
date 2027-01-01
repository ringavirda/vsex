using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling furnace's stack foot in common brick: its irons, its lining and what it gives back.</summary>
public class PuddlingStackFootTests {
  private static int _id = 9000;

  private static void Register(TestWorld world, Block block, string code) =>
    world.Register(
      TestBlocks.Configure(
        block,
        code,
        System.Threading.Interlocked.Increment(ref _id)
      )
    );

  // The rig with every foot cell laid in red brick and the lined blocks registered.
  private static CasingRig Red(string side = "north") {
    CasingRig rig = CasingRig.Stand(side);
    foreach (string turn in BandedBrick.Sides)
      foreach (string brick in StackFoot.CommonBricks)
        foreach (string kind in (string[])[BandedBrick.Lined, BandedBrick.LinedTop])
          Register(
            rig.World,
            new BlockBandedBrick(),
            BandedBrick.Code(kind, brick, turn)
          );
    foreach (string kind in StackFoot.LinedKinds)
      foreach (string turn in BandedBrick.Sides)
        foreach (string fit in StackFoot.KindOf(kind).ReachableFits)
          foreach (string brick in StackFoot.CommonBricks)
            if (StackFoot.Turns(kind, brick))
              Register(
                rig.World,
                new BlockStackFoot(),
                StackFoot.CodeFor(kind + StackFoot.LinedSuffix, turn, fit, brick)
              );
    foreach (StackFoot.Row row in StackFoot.Rows)
      Put(rig, row, BandedBrick.PlacedCode("red"));
    return rig;
  }

  private static StackFoot.Row At(int x, int y, int z) =>
    StackFoot.Rows.Single(r => r.Cell.Equals(new Vec3i(x, y, z)));

  private static void Put(CasingRig rig, StackFoot.Row row, string code) =>
    rig.World.Place(
      rig.Furnace.FootCellPos(row),
      rig.World.World.GetBlock(new AssetLocation(code))
        ?? throw new System.InvalidOperationException(code)
    );

  private static string CodeAt(CasingRig rig, StackFoot.Row row) =>
    rig.World.GetBlock(rig.Furnace.FootCellPos(row)).Code.ToString();

  private static string Turned(
    CasingRig rig,
    StackFoot.Row row,
    string kind,
    string fit,
    string brick = "red"
  ) => StackFoot.CodeFor(kind, rig.Furnace.FootSide(row), fit, brick);

  private static string Lined(
    CasingRig rig,
    StackFoot.Row row,
    string brick = "red"
  ) =>
    BandedBrick.Code(
      row.Floor ? BandedBrick.LinedTop : BandedBrick.Lined,
      brick,
      rig.Furnace.FootSide(row)
    );

  private static void Plate(CasingRig rig) {
    foreach (
      Vec3i cell in new Vec3i[] { new(3, 2, -2), new(4, 2, -1), new(3, 2, 0) }
    )
      Assert.True(rig.Click(rig.Plates, 9, cell, out string failure), failure);
  }

  private static void Stay(CasingRig rig) {
    foreach (
      Vec3i cell in new Vec3i[]
      {
        new(2, 0, -2),
        new(4, 0, -2),
        new(2, 0, 0),
        new(4, 0, 0),
      }
    )
      Assert.True(rig.Click(rig.Stay, 4, cell, out string failure), failure);
  }

  private static void LineAll(CasingRig rig, LiningAct.LiningPlan plan) {
    foreach ((BlockPos at, Block lined) in plan.Changes)
      rig.World.Place(at, lined);
  }

  private static LiningAct.LiningPlan PlanAt(
    CasingRig rig,
    StackFoot.Row row
  ) => LiningAct.Plan(rig.World.World, rig.Furnace.FootCellPos(row))!;

  // Fails when the row ignores the hearth's turn, asks only its lined cells, leaves the floor out, or
  // bills the whole course (mutants: PuddlingFoot's side left unturned, asked left null, Lines on Wall, Bill(10)).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_trowel_lines_the_walls_and_the_floor_from_any_foot_cell(
    string side
  ) {
    CasingRig rig = Red(side);
    StackFoot.Row[] lined = [.. StackFoot.Rows.Where(r => r.Wall || r.Floor)];

    LiningAct.LiningPlan plan = PlanAt(rig, At(4, 2, 0));

    Assert.Empty(plan.Gaps);
    Assert.Equal(10, lined.Length);
    Assert.Equal((15, 2), (plan.Bricks, plan.Mortar));
    Assert.Equal(
      lined.Select(r => (rig.Furnace.FootCellPos(r), Lined(rig, r))),
      plan.Changes.Select(c => (c.Pos, c.Lined.Code.ToString()))
    );

    Put(rig, At(4, 1, -1), "game:refractorybricks-good-tier1");
    LiningAct.LiningPlan nine = PlanAt(rig, At(3, 0, -1));
    Assert.Equal((14, 2), (nine.Bricks, nine.Mortar));
  }

  // Fails when a tier 1 floor cell is asked for a lining or refused by the foot (mutant: Read passes a floor
  // cell's refractory brick over).
  [Theory]
  [InlineData("game:refractorybricks-good-tier1")]
  [InlineData("iiex:furnace-stackfoot-n-plates-tier1")]
  public void A_tier1_floor_counts_as_lined(string code) {
    CasingRig rig = Red();
    Put(rig, At(2, 0, -1), code);
    Put(rig, At(3, 0, -1), code);
    Plate(rig);
    Stay(rig);

    LiningAct.LiningPlan plan = PlanAt(rig, At(3, 0, -1));

    Assert.Equal((12, 1), (plan.Bricks, plan.Mortar));
    LineAll(rig, plan);
    Assert.True(rig.Furnace.FootComplete);
    Assert.Equal(code, CodeAt(rig, At(3, 0, -1)));
  }

  // Fails when the furnace is whole over a bare floor (mutant: FootComplete asks Wall alone).
  [Theory]
  [InlineData(2)]
  [InlineData(3)]
  public void The_foot_is_not_whole_over_a_bare_floor(int x) {
    CasingRig rig = Red();
    Plate(rig);
    Stay(rig);
    LineAll(rig, PlanAt(rig, At(3, 0, -1)));
    Assert.True(rig.Furnace.FootComplete);

    Put(rig, At(x, 0, -1), BandedBrick.PlacedCode("red"));

    Assert.False(rig.Furnace.FootComplete);
    Assert.Contains(IiexLang.PuddlingFootunlined, Hud(rig));
  }

  // Fails when a fire brick floor is turned with its wall's plates (mutant: the Floor clause removed from Turns).
  [Fact]
  public void A_fire_brick_floor_is_turned_for_no_iron() {
    CasingRig rig = Red();
    foreach (StackFoot.Row row in StackFoot.Rows)
      Put(rig, row, BandedBrick.PlacedCode("fire"));

    Plate(rig);

    Assert.Equal(BandedBrick.PlacedCode("fire"), CodeAt(rig, At(3, 0, -1)));
  }

  // Fails when the lining leaves a slit under the walls or in the floor, or runs through a brick (mutant: the
  // Lining box taken out of the floor's shape, or stopped a voxel short of its top).
  [Fact]
  public void The_floor_and_the_walls_are_lined_without_a_slit() {
    double[] Box(string shape, string name) {
      JToken box = JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "furnace",
            shape + ".json"
          )
        )
      )["elements"]!.Single(e => (string)e["name"]! == name);
      return [.. box["from"]!.Concat(box["to"]!).Select(v => (double)v)];
    }

    Assert.Equal([0, 10, 0, 16, 16, 16], Box("bandedbricklinedtop", "Lining"));
    Assert.Equal([0, 0, 0, 16, 10, 16], Box("bandedbricklinedtop", "Brick"));
    foreach (string wall in new[] { "bandedbricklined", "stackfootlined" })
      Assert.Equal([0, 0, 10, 16, 16, 16], Box(wall, "Lining"));
  }

  // Fails when the foot's refusals are the courses' own (mutant: Refusals left at iiex-lining) or an empty wall cell
  // is passed over (mutant: Plan adds no gap for air).
  [Fact]
  public void The_trowel_refuses_a_gap_and_a_lined_foot() {
    CasingRig rig = Red();
    var player = rig.World.Player();
    player.GameMode = EnumGameMode.Creative;
    rig.World.Place(rig.Furnace.FootCellPos(At(3, 2, -2)), rig.World.Air);

    LiningAct.LiningPlan gap = PlanAt(rig, At(3, 1, -2));

    Assert.Equal([rig.Furnace.FootCellPos(At(3, 2, -2))], gap.Gaps);
    Assert.Equal(
      "iiex-lining-foot-gap",
      LiningAct.Refusal(rig.World.World, player.Player, gap)
    );

    Put(rig, At(3, 2, -2), BandedBrick.PlacedCode("red"));
    LineAll(rig, PlanAt(rig, At(3, 1, -2)));
    Assert.Equal(
      "iiex-lining-foot-done",
      LiningAct.Refusal(
        rig.World.World,
        player.Player,
        PlanAt(rig, At(3, 1, -2))
      )
    );
  }

  // Fails when a plain cell of a course colour is turned or counted with the frame's plates (mutant: Turns true for
  // every kind).
  [Fact]
  public void Irons_leave_a_plain_cell_of_a_colour_laid() {
    CasingRig rig = Red();

    Plate(rig);

    StackFoot.Row plain = At(3, 1, -2);
    Assert.Equal(BandedBrick.PlacedCode("red"), CodeAt(rig, plain));
    StackFoot.Row frame = At(3, 2, -2);
    Assert.Equal(
      Turned(rig, frame, "stackfootframe", "plates"),
      CodeAt(rig, frame)
    );
  }

  // Fails when a lined cell takes the unlined form under its iron (mutant: Exchange without the suffix) or the
  // trowel passes over a bare ironed cell (mutant: LinedOf's foot case removed).
  [Fact]
  public void The_lining_and_the_irons_go_on_in_either_order() {
    CasingRig rig = Red();
    StackFoot.Row frame = At(3, 2, -2);
    Put(rig, frame, Lined(rig, frame));

    Plate(rig);
    Stay(rig);

    Assert.Equal(
      Turned(rig, frame, "stackfootframelined", "plates"),
      CodeAt(rig, frame)
    );
    StackFoot.Row column = At(2, 1, -2);
    Assert.Equal(
      Turned(rig, column, "stackfootcolumnw", "stay"),
      CodeAt(rig, column)
    );

    LineAll(rig, PlanAt(rig, column));

    Assert.Equal(
      Turned(rig, column, "stackfootcolumnwlined", "stay"),
      CodeAt(rig, column)
    );
    StackFoot.Row east = At(4, 2, -1);
    Assert.Equal(
      Turned(rig, east, "stackfootframelined", "plates"),
      CodeAt(rig, east)
    );
  }

  // Fails when a fire brick foot's lined plain cell takes the unlined block with the frame's plates.
  [Fact]
  public void A_lined_fire_brick_cell_turns_lined() {
    CasingRig rig = Red();
    foreach (StackFoot.Row row in StackFoot.Rows)
      Put(rig, row, BandedBrick.PlacedCode("fire"));
    StackFoot.Row plain = At(3, 1, -2);
    Put(rig, plain, Lined(rig, plain, "fire"));

    Plate(rig);

    Assert.Equal(
      Turned(rig, plain, "stackfootlined", "plates", "fire"),
      CodeAt(rig, plain)
    );
  }

  // Fails when the foot is whole with a wall cell bare (mutant: the Wall clause removed from FootComplete) or in two
  // bricks (mutant: the CommonHeld clause removed).
  [Fact]
  public void The_foot_is_whole_lined_and_in_one_brick() {
    CasingRig rig = Red();
    Plate(rig);
    Stay(rig);
    Assert.False(rig.Furnace.FootComplete);

    LineAll(rig, PlanAt(rig, At(3, 0, -1)));
    Assert.True(rig.Furnace.FootComplete);

    Put(rig, At(3, 0, -2), BandedBrick.PlacedCode("tan"));
    Assert.False(rig.Furnace.FootComplete);
  }

  // Fails when a foot in two bricks takes an iron (mutant: the two brick refusal removed from TryFit).
  [Fact]
  public void A_foot_of_two_bricks_takes_no_iron() {
    CasingRig rig = Red();
    Put(rig, At(3, 0, -2), BandedBrick.PlacedCode("tan"));

    Assert.False(
      rig.Click(rig.Plates, 9, new Vec3i(3, 2, -2), out string failure)
    );

    Assert.Equal(CasingFit.TwoBricksCode, failure);
    Assert.Equal(9, rig.Count(rig.Plates));
  }

  // Fails when the refusal or the furnace's line does not name the brick most of the foot is laid in (mutants:
  // CommonHeld ordered fewest first, the two brick line removed from AppendUnfinished).
  [Fact]
  public void A_foot_of_two_bricks_is_named_by_the_click_and_the_furnace() {
    CasingRig rig = Red();
    Put(rig, At(3, 0, -2), BandedBrick.PlacedCode("tan"));

    rig.Click(rig.Plates, 9, new Vec3i(3, 2, -2), out _, out object[] args);

    Assert.Contains("puddling-footbrick-red", (string)args[0]);
    Assert.Contains(CasingFit.TwoBricksCode, Hud(rig));
  }

  // Fails when a bare foot is told as a count of courses or not at all (mutant: the line removed), or the line
  // stays once lined.
  [Fact]
  public void The_furnace_names_the_bare_lining_of_the_foot() {
    CasingRig rig = Red();

    Assert.Contains(IiexLang.PuddlingFootunlined, Hud(rig));
    LineAll(rig, PlanAt(rig, At(3, 0, -1)));
    Assert.DoesNotContain(IiexLang.PuddlingFootunlined, Hud(rig));
  }

  // Fails when a bare or two brick foot is refused as an unfitted casing (mutants: either answer of CasingRefusal
  // made Casing), or the foot is named while irons are owed (mutant: the FootIroned clause removed).
  [Fact]
  public void A_fitted_furnace_names_what_its_foot_still_wants() {
    CasingRig rig = Red();
    CasingRig.FitParts(rig.Furnace, rig.FirePart);
    Assert.Equal(IgniteRefusals.FootUncased, rig.Furnace.IgniteRefusal);

    Plate(rig);
    Stay(rig);
    Assert.Equal(IgniteRefusals.FootUnlined, rig.Furnace.IgniteRefusal);

    LineAll(rig, PlanAt(rig, At(3, 0, -1)));
    Put(rig, At(3, 0, -2), BandedBrick.PlacedCode("tan"));
    Assert.Equal(IgniteRefusals.FootTwoBricks, rig.Furnace.IgniteRefusal);
  }

  // Fails when a fire brick cell laid again under its wall's plates is left in its brick (mutant: DoneCode answered
  // once the frame is plated) or the second click takes a plate.
  [Fact]
  public void A_fire_brick_cell_laid_again_under_its_plates_turns_free() {
    CasingRig rig = Red();
    foreach (StackFoot.Row row in StackFoot.Rows)
      Put(rig, row, BandedBrick.PlacedCode("fire"));
    StackFoot.Row plain = At(3, 1, -2);
    Plate(rig);
    string plated = Turned(rig, plain, "stackfoot", "plates", "fire");
    Assert.Equal(plated, CodeAt(rig, plain));
    Put(rig, plain, BandedBrick.PlacedCode("fire"));

    Assert.True(
      rig.Click(rig.Plates, 9, new Vec3i(3, 2, -2), out string failure),
      failure
    );

    Assert.Equal(plated, CodeAt(rig, plain));
    Assert.Equal(9, rig.Count(rig.Plates));
    Assert.False(rig.Click(rig.Plates, 9, new Vec3i(3, 2, -2), out failure));
    Assert.Equal(CasingFit.DoneCode, failure);
  }

  // Fails when a locale's line is not the page's (mutant: a locale's value changed).
  [Theory]
  [InlineData("en", "Lining: stack foot to line")]
  [InlineData("ru", "Футеровка: нужно офутеровать подножие трубы")]
  [InlineData("uk", "Футерування: треба зафутерувати підніжжя труби")]
  public void The_bare_lining_line_is_worded(string locale, string line) {
    var lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    );

    Assert.Equal(
      line,
      (string?)lang[IiexLang.PuddlingFootunlined.Split(':')[^1]]
    );
  }

  // Fails when a cell of a foot built before the lining gives a refractory brick it was never paid (mutant:
  // LiningDrop added for every cell).
  [Fact]
  public void A_foot_built_before_the_lining_gives_no_refractory_back() {
    CasingRig rig = CasingRig.Stand();
    CasingRig.SeatFoot(rig.World, rig.Furnace, true);
    foreach (
      string code in new[]
      {
        "game:refractorybrick-fired-tier1",
        "iiex:castplate-casing",
        "iiex:castbuckstay",
        "iiex:bolt",
      }
    )
      if (rig.World.World.GetItem(new AssetLocation(code)) == null)
        rig.World.RegisterItem(code);

    foreach (StackFoot.Row row in StackFoot.Rows) {
      BlockPos pos = rig.Furnace.FootCellPos(row);
      var drops = rig
        .World.GetBlock(pos)
        .GetDrops(rig.World.World, pos, null!)
        .Select(s => s.Collectible.Code.ToString())
        .ToList();
      Assert.Equal(BandedBrick.PlacedCode(CasingRig.Least(row)), drops[0]);
      Assert.DoesNotContain("game:refractorybrick-fired-tier1", drops);
    }
  }

  private static string Hud(CasingRig rig) {
    var hud = new StringBuilder();
    ReflectionHelpers.Invoke(rig.Furnace, "AppendWorkInfo", hud);
    return hud.ToString();
  }

  // Fails when a lined cell keeps its refractory brick (mutant: the LiningDrop line removed from GetDrops).
  [Fact]
  public void A_lined_cell_gives_back_its_brick_refractory_and_irons() {
    CasingRig rig = Red();
    foreach (
      string code in new[]
      {
        "game:refractorybrick-fired-tier1",
        "iiex:castplate-casing",
        "iiex:bolt",
      }
    )
      if (rig.World.World.GetItem(new AssetLocation(code)) == null)
        rig.World.RegisterItem(code);
    StackFoot.Row frame = At(3, 2, -2);
    Put(rig, frame, Lined(rig, frame));
    Plate(rig);
    BlockPos pos = rig.Furnace.FootCellPos(frame);
    var block = (BlockStackFoot)rig.World.GetBlock(pos);

    var drops = block
      .GetDrops(rig.World.World, pos, null!)
      .Select(s => (s.Collectible.Code.ToString(), s.StackSize))
      .ToList();

    Assert.Contains((BandedBrick.PlacedCode("red"), 1), drops);
    Assert.Contains(("game:refractorybrick-fired-tier1", 1), drops);
    Assert.Contains(("iiex:castplate-casing", 1), drops);
    Assert.Contains(("iiex:bolt", BoltBundles.Of(4)), drops);
    Assert.Equal("stackfootframe", block.Kind);
  }

  // Fails when a corner does not stand between two wall cells of its turn, or the row carries none (mutant: Corners
  // left empty).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public void Each_corner_stands_between_two_lined_cells(int turn) {
    LiningFurnace foot = LiningFurnace.PuddlingFeet[turn];
    HashSet<(int, int, int)> walls =
    [
      .. foot.CellsOf(0).Select(c => (c.Pos.X, c.Pos.Y, c.Pos.Z)),
    ];

    Assert.Equal(4, foot.Corners.Count);
    Assert.All(
      foot.Corners,
      c =>
        Assert.All(
          new[] { c.First, c.Second },
          face =>
            Assert.Contains(
              (c.At.X + face.Normali.X, c.At.Y, c.At.Z + face.Normali.Z),
              walls
            )
        )
    );
  }

  // Fails when the hearth does not claim its foot's corners (mutant: the ClaimCorners call removed).
  [Fact]
  public void A_loaded_hearth_claims_the_feet_corners() {
    CasingRig rig = Red();
    rig.Furnace.Initialize(rig.World.Api);

    BlockPos corner = rig.Furnace.FootCellPos(At(4, 1, -2));

    Assert.Equal(
      (BlockFacing.WEST, BlockFacing.SOUTH),
      LiningCourse.CornerAt(rig.World.Api.Side, corner)
    );
    rig.Furnace.OnBlockRemoved();
    Assert.Null(LiningCourse.CornerAt(rig.World.Api.Side, corner));
  }

  [Collection(SharedIiex.Name)]
  public class InTheLoadedGame(SharedIiex shared) {
    // Fails when a variant is skipped or added against the page's count (mutant: the colour skip of the plain kind
    // removed), or the foot's face is not the brick's own (mutant: the common texture by type removed).
    [Fact]
    public void The_foot_has_752_blocks_each_drawn_in_its_brick() {
      Block[] blocks =
      [
        .. shared.World.World.Blocks.Where(b => b is BlockStackFoot),
      ];

      Assert.Equal(752, blocks.Length);
      Assert.All(blocks, b => Assert.True(b.Textures.ContainsKey("common")));
      Block red = blocks.Single(b =>
        b.Code.Path == "furnace-stackfootframelined-n-plates-red"
      );
      Assert.Contains(
        "red",
        red.Textures["common"].BlendedOverlays![0].Base.Path
      );
    }
  }
}
