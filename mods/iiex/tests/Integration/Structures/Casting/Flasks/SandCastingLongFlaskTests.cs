using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The 2x5 long flask: where its fillers land at each facing, and that its pattern-size guard is the
/// mirror of the small flask's.
/// </summary>
public class SandCastingLongFlaskTests {
  private static readonly BlockPos At = new(48, 12, 48, 0);

  private static BlockSandCastingLongFlask Block(string side) {
    var block = TestBlocks.Configure(
      new BlockSandCastingLongFlask(),
      $"iiex:casting-longflask-fire-{side}",
      210,
      ("brick", "fire"),
      ("side", side)
    );
    // The footprint the code-first def emits; the golden covers that the def really carries it.
    block.Attributes = new JsonObject(
      new JObject {
        ["structureTurn"] = ShippedAttributes.LongFlaskTurn,
        ["fillerOffsets"] = new JArray(
          LongFlaskCells.Drag.Select(c => new JObject {
            ["x"] = c.X,
            ["y"] = c.Y,
            ["z"] = c.Z,
          })
        ),
      }
    );
    return block;
  }

  #region Footprint

  [Fact]
  // Fails when a filler is dropped from the layout, or Rows falls back to the 2x4's 4.
  public void The_layout_declares_nine_fillers_in_the_course_and_ten_sunk_below_it() {
    Assert.Equal(9, LongFlaskCells.Drag.Count(c => c.Y == 0));
    Assert.Equal(10, LongFlaskCells.Drag.Count(c => c.Y == -1));
    Assert.Equal(LongFlaskLayout.DragFillerCount, LongFlaskCells.Drag.Count());
    Assert.Equal(
      LongFlaskCells.Drag.Count(c => c.Y == 0) + 1,
      LongFlaskLayout.CellCount
    );
    Assert.Equal(10, LongFlaskLayout.CellCount);
    Assert.Equal(
      [0, 1, 2, 3, 4],
      LongFlaskCells.Drag.Select(c => c.Z).Distinct().Order()
    );
    Assert.Equal(70, LongFlaskLayout.MaxLaneLength);
  }

  [Fact]
  // Fails when PitCells drifts from the layout's sunk course, or a cell of the layout falls outside both the drag and the cope's 15.
  public void The_pit_form_holds_the_sunk_course_of_the_layout_and_the_cope_the_rest() {
    Assert.Equal(
      LongFlaskCells
        .Drag.Where(c => c.Y == -1)
        .Select(c => (c.X, c.Y, c.Z))
        .Order(),
      LongFlaskLayout.PitCells.Select(c => (c.X, c.Y, c.Z)).Order()
    );
    Assert.Equal(15, LongFlaskCells.All.Count - LongFlaskCells.Drag.Count);
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  // Fails when a filler is dropped, or the fillers are not turned with the facing (StructureAngle left at the side angle alone).
  public void The_fillers_stand_under_the_body_the_shell_draws_at_each_side(
    string side
  ) {
    var block = Block(side);

    // The shell covers the principal's cell and the nine beside it at x 0..32, z -64..16.
    (int, int)[] drawn = new[]
    {
      (1, 0),
      (0, -1),
      (1, -1),
      (0, -2),
      (1, -2),
      (0, -3),
      (1, -3),
      (0, -4),
      (1, -4),
    }
      .Select(c => {
        (double rx, double rz) = ExOrientation.RotateXZ(
          c.Item1 * 16,
          c.Item2 * 16,
          ExOrientation.AngleFromSide(side)
        );
        return (
          (int)System.Math.Round(rx / 16),
          (int)System.Math.Round(rz / 16)
        );
      })
      .OrderBy(c => c)
      .ToArray();

    (int, int)[] standing = StructureFillers
      .FootprintCells(block, At, block.StructureAngle)
      .Where(f => f.Pos.Y == At.Y)
      .Select(f => (f.Pos.X - At.X, f.Pos.Z - At.Z))
      .OrderBy(c => c)
      .ToArray();

    Assert.Equal(drawn, standing);
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  // Fails when the sunk course is dropped from the footprint, or does not lie under every cell of the course above it.
  public void The_sunk_course_lies_under_each_cell_of_the_flask(string side) {
    var block = Block(side);
    var cells = StructureFillers
      .FootprintCells(block, At, block.StructureAngle)
      .Select(f => (f.Pos.X - At.X, f.Pos.Y - At.Y, f.Pos.Z - At.Z))
      .ToList();

    var course = cells.Where(c => c.Item2 == 0).Select(c => (c.Item1, c.Item3));
    var sunk = cells.Where(c => c.Item2 == -1).Select(c => (c.Item1, c.Item3));
    Assert.Equal(course.Append((0, 0)).Order(), sunk.Order());
  }

  // The filler furthest along the side the flask faces, in line with the principal.
  private static BlockPos FarFiller(string side) {
    var block = Block(side);
    BlockFacing facing = ExOrientation.FacingFromSide(side)!;
    return StructureFillers
      .FootprintCells(block, At, block.StructureAngle)
      .Select(f => f.Pos)
      .Where(p => p.Y == At.Y)
      .MaxBy(p => {
        int along =
          (p.X - At.X) * facing.Normali.X + (p.Z - At.Z) * facing.Normali.Z;
        int across =
          System.Math.Abs((p.X - At.X) * facing.Normali.Z)
          + System.Math.Abs((p.Z - At.Z) * facing.Normali.X);
        return along * 10 - across;
      })!;
  }

  [Fact]
  public void The_four_facings_put_the_far_filler_on_four_different_sides() {
    var positions = new[] { "n", "e", "s", "w" }
      .Select(s => FarFiller(s).ToString())
      .ToList();

    Assert.Equal(4, positions.Distinct().Count());
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_far_filler_stands_four_cells_along_the_side_the_flask_faces(
    string side
  ) {
    BlockFacing facing = ExOrientation.FacingFromSide(side)!;

    BlockPos far = FarFiller(side);

    Assert.Equal(
      (At.X + 4 * facing.Normali.X, At.Z + 4 * facing.Normali.Z),
      (far.X, far.Z)
    );
  }

  [Fact]
  public void The_structure_angle_is_the_side_angle_plus_the_half_turn() {
    // The shape spins by the side angle alone; the +180 here reconciles the footprint's declared cells
    // with the body the shape draws on the opposite side of them.
    foreach (string side in new[] { "n", "e", "s", "w" })
      Assert.Equal(
        (ExOrientation.AngleFromSide(side) + 180) % 360,
        Block(side).StructureAngle
      );
  }

  #endregion

  #region Pattern size

  [Fact]
  // Fails when the filler interaction is handed to the clicked filler's own block, which holds no impression.
  public void A_click_on_the_far_filler_reaches_the_principal() {
    var rig = CastingCellScenes.RammedFullLongFlask();

    bool handled = rig.InteractFiller(
      rig.PatternStack("castslab", size: "longflask", capacity: 3000),
      rig.Cell.Pos.AddCopy(0, 0, -3)
    );

    Assert.True(handled);
    Assert.True(rig.Cell.HasImpression);
    Assert.Null(rig.LastError);
  }

  [Fact]
  public void A_longflask_pattern_is_accepted_by_the_long_flask() {
    var rig = CastingCellScenes.RammedFullLongFlask();

    bool handled = rig.Interact(
      rig.PatternStack("castslab", size: "longflask", capacity: 3000)
    );

    Assert.True(handled);
    Assert.True(rig.Cell.HasImpression);
    Assert.Null(rig.LastError);
  }

  [Fact]
  public void A_floor_flask_pattern_is_refused_with_the_long_flasks_own_error() {
    // Fails when the refusal sends a code shared between stations.
    var rig = CastingCellScenes.RammedFullLongFlask();

    bool handled = rig.Interact(
      rig.PatternStack("castchequerplates", size: "floorflask")
    );

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  public void A_small_flask_sized_pattern_is_refused_by_the_long_flask() {
    // The mirror of the 1x1 cell's guard, with its own error code.
    var rig = CastingCellScenes.RammedFullLongFlask();

    bool handled = rig.Interact(rig.PatternStack("heavyplate"));

    Assert.True(handled);
    Assert.False(rig.Cell.HasImpression);
    Assert.Equal("iiex-flask-wrongflask", rig.LastError);
  }

  [Fact]
  public void The_impressed_capacity_is_the_whole_impression_not_one_lane() {
    // Capacity is the whole impression: 1800 u, not 600, for a three-lane billet pattern.
    var rig = CastingCellScenes.RammedFullLongFlask();

    rig.Interact(
      rig.PatternStack("castbillet", size: "longflask", capacity: 1800)
    );

    Assert.Equal(
      1800,
      rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.MaxUnitCapacity
    );
  }

  [Fact]
  public void The_long_flask_hands_its_size_to_the_filling_shape() {
    var rig = CastingCellScenes.RammedFullLongFlask();

    Assert.Equal(
      "iiex:casting/longflask-filling-base",
      rig.Cell.FillingShapeRef
    );
  }

  #endregion

  #region Yield

  [Fact]
  public void A_full_billet_pour_harvests_all_three_lanes() {
    // The output carries the lane count: the harvest is three 600 u billets, not one.
    var rig = CastingCellScenes.RammedFullLongFlask();
    for (int press = 0; press < 3; press++)
      rig.Interact(
        rig.PatternStack(
          "castbillet",
          size: "longflask",
          capacity: 1800,
          outputQuantity: 3
        )
      );
    rig.PourUntilFull(1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack part = Assert.Single(rig.Harvested);
    Assert.Equal(3, part.StackSize);
    Assert.Equal(1800, part.StackSize * CastStockItemDefinitions.BilletUnits);
  }

  #endregion

  [Fact]
  // Fails when the entity reads the pattern's first station entry whatever its own size.
  public void A_two_station_chequer_pattern_yields_nine_plates_at_the_long_flask() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    for (int press = 0; press < 9; press++)
      rig.Interact(
        rig.StationsPatternStack(
          "castchequerplates",
          StructuralCastItemDefinitions.ChequerPlateUnits,
          [("floorflask", 3), ("longflask", 9)],
          outputCode: "iiex:castplate-chequer"
        )
      );

    Assert.Equal(
      9 * StructuralCastItemDefinitions.ChequerPlateUnits,
      rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.MaxUnitCapacity
    );
    Assert.Equal(9, rig.Cell.Spec!.Pieces);
    rig.PourUntilFull(1500f).CoolToHardened();
    rig.InteractEmptyHanded();

    ItemStack plates = Assert.Single(rig.Harvested);
    Assert.Equal(9, plates.StackSize);
    Assert.Equal("iiex:castplate-chequer", plates.Collectible.Code.ToString());
  }

  #region Intake

  [Fact]
  public void The_long_flask_pulls_metal_fed_at_its_launder_face() {
    // The launder face is the block entity's own reckoning, not a literal offset.
    var rig = CastingCellScenes.RammedFullLongFlask();
    rig.Interact(
      rig.PatternStack("castbillet", size: "longflask", capacity: 1800)
    );

    rig.PourUntilFull(1500f);

    Assert.Equal(
      1800,
      rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount
    );
  }

  #endregion

  #region Cope state

  private static BlockEntitySandCastingLongFlask Flask(CastingCellScenes rig) =>
    (BlockEntitySandCastingLongFlask)rig.Cell;

  [Theory]
  [InlineData("_copeFitted", "cc_copefitted", true)]
  [InlineData("_copeOpen", "cc_copeopen", true)]
  [InlineData("_wedged1", "cc_wedged1", true)]
  [InlineData("_wedged2", "cc_wedged2", true)]
  [InlineData("_runOut", "cc_runout", true)]
  [InlineData("_copeSand", "cc_copesand", SandLevel.Full)]
  // Fails when a cope key is left out of the saved state: the loaded flask comes back with the default.
  public void Each_cope_key_is_saved_and_read_back(
    string field,
    string key,
    object value
  ) {
    var saved = CastingCellScenes.RammedFullLongFlask();
    ReflectionHelpers.SetField(saved.Cell, field, value);
    var tree = new TreeAttribute();
    saved.Cell.ToTreeAttributes(tree);
    Assert.True(tree.HasAttribute(key));

    var loaded = CastingCellScenes.RammedFullLongFlask();
    loaded.Cell.FromTreeAttributes(tree, loaded.World.World);

    var flask = Flask(loaded);
    Assert.Equal(
      value,
      key switch {
        "cc_copefitted" => flask.CopeFitted,
        "cc_copeopen" => flask.CopeOpen,
        "cc_wedged1" => flask.CrampDriven(1),
        "cc_wedged2" => flask.CrampDriven(2),
        "cc_runout" => flask.RunOut,
        _ => (object)flask.CopeSand,
      }
    );
  }

  [Fact]
  public void A_new_long_flask_has_its_cope_closed_unsanded_and_unwedged() {
    var flask = Flask(CastingCellScenes.RammedFullLongFlask());

    Assert.False(flask.CopeOpen);
    Assert.Equal(SandLevel.Empty, flask.CopeSand);
    Assert.False(flask.Wedged);
    Assert.False(flask.RunOut);
  }

  // Fails when the cope's open state is left out of the flask's drawn state, so opening it redraws nothing (mutant:
  // _copeOpen dropped from DrawnState), or when a sync that changes nothing drawn redraws.
  [Fact]
  public void A_sync_that_only_opens_the_cope_redraws_once() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    rig.Cell.Api = rig.World.ClientApi;
    var tree = new TreeAttribute();
    rig.Cell.ToTreeAttributes(tree);
    rig.Cell.FromTreeAttributes(tree, rig.World.World);
    var accessor = rig.World.ClientApi.World.BlockAccessor;
    accessor.ClearReceivedCalls();

    rig.Cell.FromTreeAttributes(tree, rig.World.World);
    Assert.Equal(0, Redraws(accessor));

    tree.SetBool("cc_copeopen", true);
    rig.Cell.FromTreeAttributes(tree, rig.World.World);
    rig.Cell.FromTreeAttributes(tree, rig.World.World);

    Assert.True(Flask(rig).CopeOpen);
    Assert.Equal(1, Redraws(accessor));
  }

  private static int Redraws(IBlockAccessor accessor) =>
    accessor
      .ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "MarkBlockDirty");

  [Theory]
  [InlineData(false, 0, false)]
  [InlineData(true, 0, true)]
  [InlineData(true, 1800, false)]
  // Fails when the default IntakeAllowed ignores the impression or the full cavity and answers true.
  public void The_default_intake_equals_the_shared_rule(
    bool impressed,
    int poured,
    bool expected
  ) {
    var rig = CastingCellScenes.RammedFull();
    if (impressed)
      rig.Interact(rig.PatternStack("plate", capacity: 1800));
    if (poured > 0)
      rig.Pour(poured, 1500f);
    var behavior = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;

    bool allowed = rig.Cell.IntakeAllowed();

    Assert.Equal(expected, allowed);
    Assert.Equal(
      SandStationLogic.CanIntake(
        rig.Cell.HasImpression,
        behavior.CellAmount >= behavior.MaxUnitCapacity,
        behavior.Solidified
      ),
      allowed
    );
  }

  #endregion

  #region The struck drag

  private static CastingCellScenes FittedRig() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    Cope(rig, fitted: true, open: true, SandLevel.Empty);
    return rig;
  }

  private static ItemStack ClosedStack(CastingCellScenes rig, int share = 0) =>
    rig.PatternStack(
      "castbellyhelvehelve",
      size: "longflask",
      capacity: 1200,
      outputQuantity: 2,
      mould: "closed",
      share: share
    );

  [Fact]
  // Fails when the closed press leaves the drag Full, or the struck drag keeps drawing the half sand.
  public void The_first_closed_press_strikes_the_drag_to_half_and_draws_the_closed_filling() {
    var rig = FittedRig();

    rig.Interact(ClosedStack(rig));

    Assert.Equal(SandStationLevel.Half, rig.Cell.Sand);
    Assert.Equal(
      "iiex:casting/longflask-filling-castbellyhelvehelve-typed2",
      rig.Cell.FillingShapeRef
    );
  }

  [Fact]
  // Fails when a press on the struck drag needs Full sand, so the second piece cannot be bedded.
  public void A_second_closed_press_beds_another_piece_at_half() {
    var rig = FittedRig();
    rig.Interact(ClosedStack(rig));

    rig.Interact(ClosedStack(rig));

    Assert.Equal(2, rig.Cell.Pressed);
    Assert.Equal(SandStationLevel.Half, rig.Cell.Sand);
  }

  [Fact]
  // Fails when sand is rammed into a drag that holds a closed piece.
  public void Ramming_a_struck_drag_is_refused_and_keeps_the_sand() {
    var rig = FittedRig();
    rig.Interact(ClosedStack(rig));
    ItemStack sand = rig.SandStack();

    rig.Interact(sand);

    Assert.Equal("exlib-sandstation-bedded", rig.LastError);
    Assert.Equal(SandStationLevel.Half, rig.Cell.Sand);
  }

  [Fact]
  // Fails when an open press strikes the drag too.
  public void An_open_press_leaves_the_drag_full() {
    var rig = CastingCellScenes.RammedFullLongFlask();

    rig.Interact(
      rig.PatternStack("castbillet", size: "longflask", capacity: 1800)
    );

    Assert.Equal(SandStationLevel.Full, rig.Cell.Sand);
  }

  #endregion

  #region The closed pour

  private static void Cope(
    CastingCellScenes rig,
    bool fitted,
    bool open,
    SandLevel copeSand = SandLevel.Full,
    bool wedged = false
  ) {
    ReflectionHelpers.SetField(rig.Cell, "_copeFitted", fitted);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", open);
    ReflectionHelpers.SetField(rig.Cell, "_copeSand", copeSand);
    ReflectionHelpers.SetField(rig.Cell, "_wedged1", wedged);
    ReflectionHelpers.SetField(rig.Cell, "_wedged2", wedged);
  }

  private static CastingCellScenes ClosedRig(int share = 0) {
    var rig = FittedRig();
    rig.Interact(ClosedStack(rig, share));
    rig.Interact(ClosedStack(rig, share));
    return rig;
  }

  private static CastingCellScenes OpenRig() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    rig.Interact(
      rig.PatternStack("castbillet", size: "longflask", capacity: 1800)
    );
    return rig;
  }

  private static int Poured(CastingCellScenes rig) =>
    rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount;

  [Theory]
  [InlineData(true, false, SandLevel.Full, true)]
  [InlineData(true, true, SandLevel.Full, false)]
  [InlineData(true, false, SandLevel.Empty, false)]
  [InlineData(false, false, SandLevel.Full, false)]
  // Fails when a closed pour draws under an open cope, an unrammed cope or an unfitted one.
  public void A_closed_pattern_draws_only_under_a_closed_rammed_cope(
    bool fitted,
    bool open,
    SandLevel copeSand,
    bool draws
  ) {
    var rig = ClosedRig();
    Cope(rig, fitted, open, copeSand, wedged: true);

    rig.PourThroughLaunder(300, 1500f);

    Assert.Equal(draws, Poured(rig) > 0);
  }

  [Theory]
  [InlineData(false, false, true)]
  [InlineData(true, true, true)]
  [InlineData(true, false, false)]
  // Fails when an open pattern draws under a closed cope.
  public void An_open_pattern_draws_unless_the_cope_is_closed(
    bool fitted,
    bool open,
    bool draws
  ) {
    var rig = OpenRig();
    Cope(rig, fitted, open);

    rig.PourThroughLaunder(300, 1500f);

    Assert.Equal(draws, Poured(rig) > 0);
  }

  [Theory]
  [InlineData(false, true)]
  [InlineData(true, false)]
  // Fails when the run-out flag is never set, or is set for a wedged cope.
  public void A_closed_pour_runs_out_only_when_unwedged(
    bool wedged,
    bool runsOut
  ) {
    var rig = ClosedRig();
    Cope(rig, fitted: true, open: false, wedged: wedged);

    rig.PourThroughLaunder(300, 1500f);

    Assert.True(Poured(rig) > 0);
    Assert.Equal(runsOut, Flask(rig).RunOut);
  }

  [Fact]
  // Fails when an open pour sets the run-out flag too.
  public void An_open_pour_never_runs_out() {
    var rig = OpenRig();
    Cope(rig, fitted: false, open: false);

    rig.PourThroughLaunder(300, 1500f);

    Assert.True(Poured(rig) > 0);
    Assert.False(Flask(rig).RunOut);
  }

  #endregion

  #region The closed shake-out

  private const int ScrapBit = 5;
  private const int PieceUnits = 600;

  private static int PartUnits(CastingCellScenes rig) =>
    rig
      .Harvested.Where(s =>
        s.Collectible.Code.ToString() == "iiex:cast-castbellyhelvehelve"
      )
      .Sum(s => s.StackSize * PieceUnits);

  private static int ScrapUnits(CastingCellScenes rig) =>
    rig
      .Harvested.Where(s => s.Collectible.Code.ToString() == rig.ScrapCode)
      .Sum(s => s.StackSize * ScrapBit);

  private static CastingCellScenes Hardened(int poured, int share, bool wedged) {
    var rig = ClosedRig(share);
    Cope(rig, fitted: true, open: false, wedged: wedged);
    rig.PourThroughLaunder(poured, 1500f).CoolToHardened();
    return rig;
  }

  [Theory]
  [InlineData(1300, 100, 2, 100)]
  [InlineData(700, 100, 1, 100)]
  [InlineData(1150, 100, 1, 550)]
  // Fails when the share is dropped from the cavity or from the scrap, so mass in differs from mass out.
  public void A_wedged_closed_pour_yields_the_full_pieces_and_returns_the_rest_as_scrap(
    int poured,
    int share,
    int parts,
    int scrap
  ) {
    var rig = Hardened(poured, share, wedged: true);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);

    rig.InteractEmptyHanded();

    Assert.Equal(parts * PieceUnits, PartUnits(rig));
    Assert.Equal(scrap, ScrapUnits(rig));
    Assert.Equal(poured, PartUnits(rig) + ScrapUnits(rig));
  }

  [Fact]
  // Fails when the cavity leaves the share out, so a full pour stops at the pieces.
  public void The_cavity_holds_the_pieces_and_the_share() {
    var rig = ClosedRig(share: 100);
    Cope(rig, fitted: true, open: false, wedged: true);

    rig.PourUntilFull(1500f);

    Assert.Equal(1300, Poured(rig));
  }

  [Fact]
  // Fails when a run-out pour still yields its pieces.
  public void A_run_out_pour_is_all_scrap() {
    var rig = Hardened(1300, 100, wedged: false);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);

    rig.InteractEmptyHanded();

    Assert.Equal(0, PartUnits(rig));
    Assert.Equal(1300, ScrapUnits(rig));
  }

  [Fact]
  // Fails when the shake-out runs under a closed cope.
  public void Shaking_out_under_a_closed_cope_is_refused() {
    var rig = Hardened(1300, 100, wedged: true);

    rig.InteractEmptyHanded();

    Assert.Equal("iiex-longflask-liftfirst", rig.LastError);
    Assert.Empty(rig.Harvested);
    Assert.Equal(1300, Poured(rig));
  }

  [Fact]
  // Fails when the cope's sand is kept, or the drag is left struck.
  public void Shake_out_empties_the_cope_sand_and_rams_the_drag_full() {
    var rig = Hardened(1300, 100, wedged: true);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);
    Assert.Equal(SandStationLevel.Half, rig.Cell.Sand);

    rig.InteractEmptyHanded();

    Assert.Equal(SandLevel.Empty, Flask(rig).CopeSand);
    Assert.Equal(SandStationLevel.Full, rig.Cell.Sand);
  }

  [Fact]
  // Fails when the run-out flag outlives the shake-out.
  public void Shake_out_clears_the_run_out() {
    var rig = Hardened(1300, 100, wedged: false);
    Assert.True(Flask(rig).RunOut);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);

    rig.InteractEmptyHanded();

    Assert.False(Flask(rig).RunOut);
  }

  #endregion

  #region Block info and help

  [Theory]
  [InlineData(false, false, SandLevel.Empty, false, false, null)]
  [InlineData(
    true,
    true,
    SandLevel.Empty,
    false,
    false,
    "longflask-cope-fitted"
  )]
  [InlineData(
    true,
    false,
    SandLevel.Empty,
    false,
    false,
    "longflask-cope-unrammed"
  )]
  [InlineData(
    true,
    false,
    SandLevel.Full,
    false,
    false,
    "longflask-cope-wedge"
  )]
  [InlineData(true, false, SandLevel.Full, true, false, "longflask-cope-ready")]
  [InlineData(true, false, SandLevel.Full, true, true, "longflask-cope-runout")]
  // Fails when a state reads another state's line: the wedge and ready lines swapped, the run-out left off, or a flask with no cope showing one.
  public void The_block_info_names_the_cope_state(
    bool fitted,
    bool open,
    SandLevel copeSand,
    bool wedged,
    bool runOut,
    string? line
  ) {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ReflectionHelpers.SetField(rig.Cell, "_copeFitted", fitted);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", open);
    ReflectionHelpers.SetField(rig.Cell, "_copeSand", copeSand);
    ReflectionHelpers.SetField(rig.Cell, "_wedged1", wedged);
    ReflectionHelpers.SetField(rig.Cell, "_wedged2", wedged);
    ReflectionHelpers.SetField(rig.Cell, "_runOut", runOut);

    var info = new StringBuilder();
    rig.Cell.GetBlockInfo(rig.Player, info);

    string[] lines =
    [
      "longflask-cope-fitted",
      "longflask-cope-unrammed",
      "longflask-cope-wedge",
      "longflask-cope-ready",
      "longflask-cope-runout",
    ];
    Assert.Equal(
      lines.Where(l => l == line),
      lines.Where(l => info.ToString().Contains(l))
    );
  }

  #endregion
}
