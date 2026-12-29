using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Casting;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Casting;
using IronIndustryExpanded.Structures.Casting.Beds;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The long flask's cope: the stages that pay it, the 15 fillers it claims, their boxes in each pose
/// and the clicks they route.</summary>
public partial class LongFlaskCopeTests {
  internal static readonly BlockPos Origin = new(64, 64, 64);

  internal sealed record Rig(
    TestWorld World,
    BlockSandCastingLongFlask Block,
    BlockEntitySandCastingLongFlask Flask,
    TestPlayer Player,
    string Side
  );

  private static Rig Stand(
    string side = "n",
    int dx = 0,
    int dz = 4,
    bool lay = true
  ) {
    TestWorld world = LongFlaskBoxesTests.StandPlaced();
    BlockSandCastingLongFlask block = LongFlaskBoxesTests.Place(world, dx, dz);
    Assert.Equal(side, block.Variant["side"]);
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    var flask = (BlockEntitySandCastingLongFlask)world.GetBlockEntity(Origin)!;
    var rig = new Rig(world, block, flask, player, side);
    if (lay)
      LayDrag(rig);
    // The game registers every casting a stage bills; the world here knows only what was held.
    foreach ((string code, _) in CastKinds())
      CastingCellScenes.ShippedItem(world, code);
    return rig;
  }

  private const int DragLaid = 5;

  // What each click pays after the sand the placed flask stands on.
  private static (string Code, int Count)[][] DragStages() {
    string bolt = $"iiex:{FastenerItemDefinitions.BoltCode}";
    return
    [
      DragKinds(DragCastItemDefinitions.BarStage),
      [.. DragKinds(DragCastItemDefinitions.SideStage), (bolt, 1)],
      [.. DragKinds(DragCastItemDefinitions.SideStage), (bolt, 1)],
      [.. DragKinds(DragCastItemDefinitions.EndNorthStage), (bolt, 1)],
      [.. DragKinds(DragCastItemDefinitions.EndSouthStage), (bolt, 1)],
    ];
  }

  // Pays the drag's stages with their castings and bolts, one click a stage.
  private static void LayDrag(Rig rig) {
    foreach ((string Code, int Count)[] stage in DragStages()) {
      Hold(rig, stage);
      ClickBody(rig);
    }
    Assert.Equal(DragLaid, Stage(rig));
    Hold(rig);
  }

  private static (string Code, int Count)[] DragKinds(
    IReadOnlyList<(string Part, int Count)> stage
  ) =>
    [
      .. stage.Select(b =>
        ($"iiex:{DragCastItemDefinitions.CastPath(b.Part)}", b.Count)
      ),
    ];

  private static ItemStack Stack(TestWorld world, string code, int count) =>
    new(CastingCellScenes.ShippedItem(world, code), count);

  internal static void Hold(Rig rig, params (string Code, int Count)[] items) {
    for (int i = 0; i < TestPlayer.HotbarSlots; i++)
      rig.Player.Hotbar[i].Itemstack = null;
    rig.Player.ActiveSlot.Itemstack = null;
    for (int i = 0; i < items.Length; i++)
      Put(rig, i, Stack(rig.World, items[i].Code, items[i].Count));
  }

  // Construction pays from the hotbar inventory while a click reads the active slot; slot 0 is both.
  private static void Put(Rig rig, int index, ItemStack stack) {
    rig.Player.Hotbar[index].Itemstack = stack;
    if (index == 0)
      rig.Player.ActiveSlot.Itemstack = stack.Clone();
  }

  private static ItemSlot Slot(Rig rig, int index) => rig.Player.Hotbar[index];

  private static (string Code, int Count)[] CastKinds() =>
    [
      .. CopeCastItemDefinitions.Bill.Select(b =>
        ($"iiex:{CopeCastItemDefinitions.CastPath(b.Part)}", b.Count)
      ),
    ];

  internal static (string Code, int Count)[] Hardware() =>
    [($"iiex:{FastenerItemDefinitions.BoltCode}", 1), ("game:rod-iron", 4)];

  internal static bool ClickBody(Rig rig) =>
    rig.Block.OnBlockInteractStart(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection { Position = Origin.Copy() }
    );

  private static int Stage(Rig rig) {
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        rig.Flask.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    return rcc.CurrentCompletedStage;
  }

  internal static Rig PayCasts(string side = "n", int dx = 0, int dz = 4) {
    Rig rig = Stand(side, dx, dz);
    Hold(rig, CastKinds());
    ClickBody(rig);
    return rig;
  }

  internal static Rig PayAll(string side = "n", int dx = 0, int dz = 4) {
    Rig rig = PayCasts(side, dx, dz);
    Hold(rig, Hardware());
    ClickBody(rig);
    return rig;
  }

  // The north flask's cope cells by design column, level and row; the other facings turn them by the side.
  private static BlockPos[] CopeCellsAt(string side) =>
    [
      .. from c in new[] { (X: 2, Y: 0), (X: 1, Y: 1), (X: 2, Y: 1) }
      from z in new[] { 0, -1, -2, -3, -4 }
      select Cell(side, c.X, c.Y, z),
    ];

  internal static BlockPos Cell(string side, int x, int y, int z) {
    Vec3i at = ExOrientation.RotateOffset(
      x,
      y,
      z,
      ExOrientation.AngleFromSide(side)
    );
    return Origin.AddCopy(at.X, at.Y, at.Z);
  }

  private static bool IsFiller(Rig rig, BlockPos pos) =>
    rig.World.Accessor.GetBlock(pos).Id
    == rig.World.World.GetBlock(StructureFillers.FillerCode).Id;

  private static Cuboidf[] Collision(Rig rig, BlockPos pos) =>
    rig.World.Accessor.GetBlock(pos).GetCollisionBoxes(rig.World.Accessor, pos)
    ?? [];

  [Fact]
  // Fails when the cope's stage is taken as paid once the cast kinds alone are (CopeStagePaid read at stage 1).
  public void The_cast_kinds_alone_hang_no_cope() {
    Rig rig = PayCasts();

    Assert.Equal(6, Stage(rig));
    Assert.False(rig.Flask.CopeFitted);
    Assert.All(CopeCellsAt("n"), c => Assert.False(IsFiller(rig, c)));
  }

  [Fact]
  // Fails when a stage's bill changes: a cast kind's count, the bolts or the rods.
  public void The_stages_bill_the_castings_then_the_bolts_and_rods() {
    Rig rig = Stand();
    Hold(rig, CastKinds());
    ClickBody(rig);
    Assert.All(Enumerable.Range(0, 8), i => Assert.True(Slot(rig, i).Empty));

    Hold(rig, ("iiex:bolt", 1), ("game:rod-iron", 3));
    ClickBody(rig);
    Assert.Equal(6, Stage(rig));
    Assert.False(rig.Flask.CopeFitted);

    Hold(rig, ("iiex:bolt", 1), ("game:rod-iron", 4));
    ClickBody(rig);
    Assert.Equal(7, Stage(rig));
    Assert.True(rig.Flask.CopeFitted);
    Assert.True(Slot(rig, 0).Empty);
    Assert.True(Slot(rig, 1).Empty);
  }

  [Fact]
  // Fails when the cast kinds are billed short: one fewer of a kind still completes the stage.
  public void One_cast_short_leaves_the_stage_unpaid() {
    Rig rig = Stand();
    (string Code, int Count)[] kinds = CastKinds();
    int bar = System.Array.FindIndex(
      kinds,
      k => k.Code == "iiex:cast-longflask-copebar"
    );
    kinds[bar] = ("iiex:cast-longflask-copebar", kinds[bar].Count - 1);
    Hold(rig, kinds);

    ClickBody(rig);

    Assert.Equal(DragLaid, Stage(rig));
  }

  [Theory]
  [InlineData("n", 0, 4)]
  [InlineData("e", -4, 0)]
  [InlineData("s", 0, -4)]
  [InlineData("w", 4, 0)]
  // Fails when a column of the cope's cells is dropped or a facing leaves them unturned.
  public void The_paid_cope_places_all_15_fillers_at_each_facing(
    string side,
    int dx,
    int dz
  ) {
    Rig rig = PayAll(side, dx, dz);

    BlockPos[] cells = CopeCellsAt(side);
    Assert.Equal(15, cells.Distinct().Count());
    Assert.True(rig.Flask.CopeFitted);
    Assert.All(cells, c => Assert.True(IsFiller(rig, c), c.ToString()));
  }

  [Fact]
  // Fails when the open cope collides, or has other than one box in a cell it stands in.
  public void An_open_cope_is_one_box_a_cell_and_stops_nobody() {
    Rig rig = PayAll();

    Assert.True(rig.Flask.CopeOpen);
    foreach (int z in new[] { 0, -1, -2, -3, -4 }) {
      Assert.False(IsFiller(rig, Cell("n", 0, 1, z)));
      Assert.Empty(Collision(rig, Cell("n", 1, 0, z)));
      Assert.Single(Collision(rig, Cell("n", 1, -1, z)));
      Assert.Equal(["cope"], SelectionIds(rig, Cell("n", 1, 0, z)));
    }
    Assert.All(
      CopeCellsAt("n"),
      c => {
        Assert.Empty(Collision(rig, c));
        Assert.Equal(["cope"], SelectionIds(rig, c));
      }
    );
  }

  [Fact]
  // Fails when a shut cope keeps collision in any of its 15 cells.
  public void A_shut_cope_has_no_collision_in_its_cells() {
    Rig rig = PayAll();
    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);

    Assert.All(CopeCellsAt("n"), c => Assert.Empty(Collision(rig, c)));
  }

  private static bool ClickBox(Rig rig, string box, BlockPos cell) =>
    ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection { Position = Origin.Copy(), SelectionBoxId = box },
      cell
    );

  [Fact]
  // Fails when the cope's box is routed to the cramp verb: an empty hand then lifts nothing.
  public void The_cope_box_lifts_a_shut_cope() {
    Rig rig = PayAll();
    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);
    Hold(rig);

    Assert.True(ClickBox(rig, "cope", Cell("n", 1, 1, -1)));

    Assert.True(rig.Flask.CopeOpen);
  }

  [Theory]
  [InlineData("cramp1")]
  [InlineData("cramp2")]
  // Fails when a cramp's box is routed to the cope verb: a hammer then wedges nothing.
  public void A_cramp_box_wedges_with_a_hammer_and_leaves_the_cope(string box) {
    Rig rig = PayAll();
    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);
    Put(
      rig,
      0,
      new ItemStack(
        new Item {
          Code = new AssetLocation("game:hammer-iron"),
          ItemId = 9100,
          Tool = EnumTool.Hammer,
          Durability = 100,
        }
      )
    );

    Assert.True(ClickBox(rig, box, Cell("n", 0, 0, 0)));

    Assert.True(rig.Flask.CrampDriven(box == "cramp1" ? 1 : 2));
    Assert.False(rig.Flask.CopeOpen);
  }

  private static void Hammer(Rig rig) =>
    Put(
      rig,
      0,
      new ItemStack(
        new Item {
          Code = new AssetLocation("game:hammer-iron"),
          ItemId = 9100,
          Tool = EnumTool.Hammer,
          Durability = 100,
        }
      )
    );

  [Fact]
  // Fails when one flag answers both cramps: the first drive then reads as both, or the second knocks it out.
  public void One_driven_cramp_leaves_the_cope_unwedged() {
    Rig rig = PayAll();
    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);
    Hammer(rig);

    ClickBox(rig, "cramp1", Cell("n", 0, 0, 0));
    Assert.False(rig.Flask.Wedged);
    Assert.True(rig.Flask.CrampDriven(1));
    Assert.False(rig.Flask.CrampDriven(2));

    ClickBox(rig, "cramp2", Cell("n", 0, 0, 0));
    Assert.True(rig.Flask.Wedged);
    Assert.True(rig.Flask.CrampDriven(1));
  }

  [Fact]
  // Fails when a pattern on the shut cope's box falls through unhandled instead of being refused.
  public void A_pattern_on_the_shut_cope_box_is_refused() {
    Rig rig = PayAll();
    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);
    CastingTestJobs.PressUnbuilt("iiex:pattern-castshut", "iiex:longflask");
    Put(
      rig,
      0,
      new ItemStack(
        new Item {
          Code = new AssetLocation("iiex:pattern-castshut"),
          ItemId = 9101,
        }
      )
    );

    Assert.True(ClickBox(rig, "cope", Cell("n", 1, 0, -1)));
    Assert.False(rig.Flask.HasImpression);
  }

  [Fact]
  // Fails when a click nothing handles pays the cope's stage: it hangs the cope with no fitting and no free check.
  public void An_unhandled_click_never_pays_the_cope_stage() {
    Rig rig = PayCasts();
    Hold(rig, [("game:stick", 1), .. Hardware()]);

    ClickBox(rig, "sand", Cell("n", 0, 0, -1));

    Assert.Equal(6, Stage(rig));
    Assert.False(rig.Flask.CopeFitted);
    Assert.False(Slot(rig, 1).Empty);
  }

  [Fact]
  // Fails when an unhandled click pays the stage over a taken cell: the later fitting would overwrite it.
  public void An_unhandled_click_leaves_a_block_in_a_cope_cell() {
    Rig rig = PayCasts();
    BlockPos taken = Cell("n", 2, 1, -2);
    rig.World.Place(
      taken,
      TestBlocks.Configure(new Block(), "game:rock-granite", 200)
    );
    Hold(rig, [("game:stick", 1), .. Hardware()]);

    ClickBox(rig, "sand", Cell("n", 0, 0, -1));
    ClickBody(rig);

    Assert.Equal(6, Stage(rig));
    Assert.Equal(
      "game:rock-granite",
      rig.World.Accessor.GetBlock(taken).Code.ToString()
    );
  }

  private static string[] SelectionIds(Rig rig, BlockPos pos) =>
    [
      .. rig
        .World.Accessor.GetBlock(pos)
        .GetSelectionBoxes(rig.World.Accessor, pos)
        .OfType<CuboidfWithId>()
        .Select(b => b.Id ?? ""),
    ];

  [Fact]
  // Fails when a thrown-back cope keeps its shut leaf over the drag cells, or a shut one loses it.
  public void An_open_cope_leaves_no_cope_box_on_the_drag() {
    Rig rig = PayAll();
    BlockPos[] drag =
    [
      .. from x in new[] { 0, 1 }
      from z in new[] { 0, -1, -2, -3, -4 }
      select Cell("n", x, -1, z),
    ];
    Assert.True(rig.Flask.CopeOpen);
    Assert.All(drag, c => Assert.DoesNotContain("cope", SelectionIds(rig, c)));

    ReflectionHelpers.SetField(rig.Flask, "_copeOpen", false);
    Assert.All(drag, c => Assert.Contains("cope", SelectionIds(rig, c)));
  }

  [Theory]
  [InlineData(false, false, "Cramp1/Loose/*", "Cramp2/Loose/*")]
  [InlineData(true, false, "Cramp1/Driven/*", "Cramp2/Loose/*")]
  [InlineData(false, true, "Cramp1/Loose/*", "Cramp2/Driven/*")]
  [InlineData(true, true, "Cramp1/Driven/*", "Cramp2/Driven/*")]
  // Fails when a cramp draws the other cramp's pose, or the pose of a state it is not in.
  public void The_cope_gear_draws_each_cramp_in_its_own_pose(
    bool one,
    bool two,
    string wantOne,
    string wantTwo
  ) {
    string[]? composed = CastingCellLogic.ComposeCopeGear(
      ["Bed/*", "CopeGear/*", "Cope/*"],
      one,
      two
    );

    Assert.Contains("Bed/*", composed!);
    Assert.Contains("Cope/*", composed!);
    Assert.DoesNotContain("CopeGear/*", composed!);
    Assert.Contains($"CopeGear/{wantOne}", composed!);
    Assert.Contains($"CopeGear/{wantTwo}", composed!);
    Assert.Equal(1, composed!.Count(e => e.StartsWith("CopeGear/Cramp1/")));
    Assert.Equal(1, composed!.Count(e => e.StartsWith("CopeGear/Cramp2/")));
  }

  [Fact]
  // Fails when a set without the gear is given one, or null is turned into a set.
  public void A_set_without_the_gear_is_left_alone() {
    string[] before = ["Bed/*"];

    Assert.Same(before, CastingCellLogic.ComposeCopeGear(before, true, true));
    Assert.Null(CastingCellLogic.ComposeCopeGear(null, true, true));
  }

  [Fact]
  // Fails when the sand box is routed to the cope or a cramp: ramming sand then leaves the drag unrammed.
  public void The_sand_box_rams_the_drag() {
    Rig rig = PayAll();
    Hold(rig, ("iiex:" + GreenSandItemDefinitions.Code, 1));
    Assert.Equal(SandStationLevel.Empty, rig.Flask.Sand);

    Assert.True(ClickBox(rig, "sand", Cell("n", 0, 0, -1)));

    Assert.NotEqual(SandStationLevel.Empty, rig.Flask.Sand);
    Assert.Equal(SandLevel.Empty, rig.Flask.CopeSand);
  }

  [Fact]
  // Fails when the sand's guard on the built drag is dropped: a flask at stage 3 takes the sand.
  public void The_sand_is_refused_until_the_drag_is_built() {
    Rig rig = Stand();
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        rig.Flask.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = 3;
    Hold(rig, ("iiex:" + GreenSandItemDefinitions.Code, 1));

    ClickBox(rig, "sand", Cell("n", 0, 0, -1));
    ClickBody(rig);

    Assert.Equal(SandStationLevel.Empty, rig.Flask.Sand);
    Assert.Equal(1, Slot(rig, 0).StackSize);

    rcc.CurrentCompletedStage = DragLaid;
    Assert.True(ClickBox(rig, "sand", Cell("n", 0, 0, -1)));

    Assert.NotEqual(SandStationLevel.Empty, rig.Flask.Sand);
  }

  [Theory]
  // Fails when the cope's stages hold the click: a built drag then takes the stick for the construction.
  [InlineData(false)]
  [InlineData(true)]
  public void A_built_flask_leaves_a_stick_to_the_hand(bool whole) {
    Rig rig = whole ? PayAll() : Stand();
    int stage = Stage(rig);
    Hold(rig, ("game:stick", 1));

    Assert.False(ClickBody(rig));
    Assert.False(ClickBox(rig, "sand", Cell("n", 0, 0, -1)));
    Assert.Equal(stage, Stage(rig));
  }

  [Fact]
  // Fails when a built drag stops paying the cope's castings for a click with another thing in hand.
  public void A_stick_click_pays_the_castings_from_the_hotbar() {
    Rig rig = Stand();
    Hold(rig, [("game:stick", 1), .. CastKinds()]);

    Assert.True(ClickBody(rig));

    Assert.Equal(DragLaid + 1, Stage(rig));
  }

  [Fact]
  // Fails when a creative Ctrl click with an empty hand no longer builds the cope's castings.
  public void A_creative_ctrl_click_builds_the_castings_with_an_empty_hand() {
    Rig rig = Stand();
    Hold(rig);
    rig.Player.GameMode = EnumGameMode.Creative;
    rig.Player.CtrlHeld = true;

    Assert.True(ClickBody(rig));

    Assert.Equal(DragLaid + 1, Stage(rig));
  }

  [Fact]
  // Fails when a click with another thing in hand also pays the gear that hangs the cope.
  public void A_stick_click_leaves_the_gear_in_the_hotbar() {
    Rig rig = PayCasts();
    Hold(rig, [("game:stick", 1), .. Hardware()]);

    Assert.False(ClickBody(rig));

    Assert.Equal(DragLaid + 1, Stage(rig));
  }

  [Fact]
  // Fails when a finished construction is asked for a stage past its last.
  public void A_whole_flask_has_no_next_stage_to_pay() {
    Rig rig = PayAll();
    rig.Player.GameMode = EnumGameMode.Creative;
    rig.Player.CtrlHeld = true;

    Assert.False(
      rig.Flask.GetBehavior<ExRightClickConstructable>()!
        .HotbarPaysNextStage(rig.Player.Player)
    );
  }

  [Fact]
  // Fails when a cope part is not paid through the construction: the stage then stays at the drag.
  public void The_cope_castings_and_then_the_gear_are_paid_by_clicks() {
    Rig rig = PayCasts();
    Assert.Equal(DragLaid + 1, Stage(rig));

    Hold(rig, Hardware());
    Assert.True(ClickBody(rig));

    Assert.Equal(DragLaid + 2, Stage(rig));
  }

  [Fact]
  // Fails when the free-cell check skips the east column: a block in its cell no longer refuses the fitting.
  public void A_taken_east_cell_refuses_the_fitting_and_pays_nothing() {
    Rig rig = PayCasts();
    BlockPos taken = Cell("n", 2, 1, -2);
    rig.World.Place(
      taken,
      TestBlocks.Configure(new Block(), "game:rock-granite", 200)
    );
    Hold(rig, Hardware());

    ClickBody(rig);

    Assert.False(rig.Flask.CopeFitted);
    Assert.Equal(6, Stage(rig));
    Assert.False(Slot(rig, 0).Empty);
    Assert.Equal(
      "game:rock-granite",
      rig.World.Accessor.GetBlock(taken).Code.ToString()
    );
    Assert.All(
      CopeCellsAt("n").Where(c => !c.Equals(taken)),
      c => Assert.False(IsFiller(rig, c))
    );
  }

  [Fact]
  // Fails when a cope is fitted into another player's claim, paid for, or refused without naming the owner.
  public void A_claimed_cope_cell_refuses_the_fitting_and_pays_nothing() {
    Rig rig = PayCasts();
    BlockPos cell = Cell("n", 2, 1, -2);
    rig.World.World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);
    Hold(rig, Hardware());

    ClickBody(rig);

    Assert.False(rig.Flask.CopeFitted);
    Assert.Equal(6, Stage(rig));
    Assert.False(Slot(rig, 0).Empty);
    Assert.All(CopeCellsAt("n"), c => Assert.False(IsFiller(rig, c)));
    rig.World.World.Claims.Received()
      .TryAccess(
        rig.Player.Player,
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        EnumBlockAccessFlags.BuildOrBreak
      );
  }

  [Fact]
  // Fails when a fitting over a taken cell is refused without a word, or with another refusal's.
  public void A_taken_cope_cell_is_named_in_the_refusal() {
    Rig rig = PayCasts();
    rig.World.Place(
      Cell("n", 2, 1, -2),
      TestBlocks.Configure(new Block(), "game:rock-granite", 200)
    );
    Hold(rig, Hardware());

    LookClick(rig, 0.4, 0, -1.5);

    rig.Player.ServerPlayer!.Received(1)
      .SendIngameError(
        "iiex-longflask-copeblocked",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
    Assert.Equal(6, Stage(rig));
  }

  // Clicks what the player sees at a point in blocks from the principal's corner, standing west of the flask.
  private static BlockSelection LookClick(Rig rig, double x, double y, double z) {
    BlockSelection hit = LongFlaskBoxesTests.Look(
      rig.World,
      new Vec3d(-0.6, 1.7, z + 0.01),
      new Vec3d(x, y, z)
    )!;
    rig.World.Accessor.GetBlock(hit.Position)
      .OnBlockInteractStart(rig.World.World, rig.Player.Player, hit);
    return hit;
  }

  private static void LookClickSunk(Rig rig, double x, double z, string box) {
    BlockSelection hit = LookClick(rig, x, 0, z);
    Assert.Equal(Origin.Y - 1, hit.Position.Y);
    Assert.Equal(box, hit.SelectionBoxId);
  }

  private static ItemStack ClosedPattern(Rig rig) {
    rig.World.RegisterItem("iiex:cast-probe");
    Item pattern = rig.World.RegisterItem("iiex:pattern-castprobe");
    pattern.Durability = 64;
    JToken attributes = JToken.Parse(
      """
      { "mold": { "units": 600, "output": { "type": "item", "code": "iiex:cast-probe" }, "minPourTemp": 1300,
        "stations": [{ "size": "longflask", "shape": "iiex:casting/longflask-filling-castprobe", "pieces": 1,
          "fill": "chain", "mould": "closed", "share": 0,
          "cavity": [{ "x1": 3, "y1": 1, "z1": 3, "x2": 13, "y2": 4, "z2": 13 }] }] } }
      """
    );
    TestFillings.Declare(attributes["mold"]!);
    CastingTestJobs.PressOnce(pattern.Code.ToString(), attributes["mold"]!);
    pattern.Attributes = new JsonObject(attributes);
    return new ItemStack(pattern);
  }

  // A flask paid to its cope with the pattern pressed into a full drag and the cope open: an empty hand closes it.
  internal static Rig PatternBedded() {
    Rig rig = Stand(lay: false);
    int cell = 0;
    foreach ((string Code, int Count)[] stage in DragStages()) {
      Hold(rig, stage);
      LookClickSunk(rig, 0.4 + cell % 2, 0.5 - cell, "sand");
      Assert.Equal(++cell, Stage(rig));
    }
    Hold(rig, CastKinds());
    LookClickSunk(rig, 1.2, -2.5, "sand");
    Hold(rig, Hardware());
    LookClickSunk(rig, 0.4, -1.5, "sand");
    Assert.True(rig.Flask.CopeFitted);

    for (int i = 0; i < 2; i++) {
      Hold(rig, ("iiex:" + GreenSandItemDefinitions.Code, 1));
      LookClickSunk(rig, 0.4, -1.5, "sand");
    }
    Assert.Equal(SandStationLevel.Full, rig.Flask.Sand);
    Put(rig, 0, ClosedPattern(rig));
    LookClickSunk(rig, 0.4, -3.5, "sand");
    Assert.True(rig.Flask.HasImpression);
    return rig;
  }

  [Fact]
  // Fails when a stage of the work has no box where the player looks: the sunk sand, the shut cope's top, the open
  // cope or a cramp on the rim.
  public void Every_stage_is_worked_at_the_box_the_player_looks_at() {
    Rig rig = PatternBedded();

    Hold(rig);
    Assert.Equal("cope", LookClick(rig, 2.2, 1.65, -1.5).SelectionBoxId);
    Assert.False(rig.Flask.CopeOpen);

    Hold(rig, ("iiex:" + GreenSandItemDefinitions.Code, 1));
    LookClickSunk(rig, 0.4, -2.5, "cope");
    Assert.Equal(SandLevel.Full, rig.Flask.CopeSand);

    double[] cramps = [-47.5 / 16, 1.0 / 16];
    Hammer(rig);
    foreach ((double z, int i) in cramps.Select((z, i) => (z, i + 1))) {
      BlockSelection hit = LookClick(rig, 0.1, 0.03, z);
      Assert.Equal(
        (Origin.Y, $"cramp{i}"),
        (hit.Position.Y, hit.SelectionBoxId)
      );
      Assert.True(rig.Flask.CrampDriven(i));
    }
    foreach (double z in cramps)
      LookClick(rig, 0.1, 0.03, z);
    Assert.False(rig.Flask.CrampDriven(1) || rig.Flask.CrampDriven(2));

    Hold(rig);
    LookClickSunk(rig, 1.2, -0.5, "cope");
    Assert.True(rig.Flask.CopeOpen);
  }

  [Theory]
  [InlineData(0, EnumGameMode.Survival, 1)]
  [InlineData(0, EnumGameMode.Creative, 0)]
  [InlineData(300, EnumGameMode.Survival, 0)]
  // Fails when a lifted cope keeps its sand, or the sand is given back after the pour, in creative, or not at all.
  public void A_lifted_cope_drops_its_sand(
    int poured,
    EnumGameMode mode,
    int back
  ) {
    Rig rig = PatternBedded();
    Hold(rig);
    LookClick(rig, 2.2, 1.65, -1.5);
    Hold(rig, ("iiex:" + GreenSandItemDefinitions.Code, 1));
    LookClickSunk(rig, 0.4, -2.5, "cope");
    Assert.Equal(SandLevel.Full, rig.Flask.CopeSand);
    if (poured > 0) {
      Stack(rig.World, "game:ingot-iron", 1).Item.CombustibleProps =
        new CombustibleProperties { MeltingPoint = 1482 };
      var cell = rig.Flask.GetBehavior<BEBehaviorMoltenCell>()!;
      cell.SetCapacity(poured);
      Assert.Equal(
        poured,
        cell.PushMetalRaw(poured, "game:ingot-iron", 20f, rig.World.World)
      );
    }

    Hold(rig);
    rig.Player.Player.WorldData.CurrentGameMode.Returns(mode);
    LookClickSunk(rig, 1.2, -0.5, "cope");

    Assert.True(rig.Flask.CopeOpen);
    Assert.Equal(SandLevel.Empty, rig.Flask.CopeSand);
    Assert.Equal(
      back,
      rig.Player.Hotbar.Where(s =>
          s.Itemstack?.Collectible.Code.Path == GreenSandItemDefinitions.Code
        )
        .Sum(s => s.StackSize)
    );
  }

  [Fact]
  // Fails when removing a fitted flask leaves its cope fillers standing.
  public void Removing_a_fitted_flask_clears_the_30_cells() {
    Rig rig = PayAll();

    rig.Block.OnBlockRemoved(rig.World.World, Origin);

    Assert.All(CopeCellsAt("n"), c => Assert.False(IsFiller(rig, c)));
  }

  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  // Fails when a refusal the cope sends has no text in a shipped language.
  public void Every_cope_refusal_has_text_in_each_language(string lang) {
    var strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{lang}.json")
      )
    );
    string[] codes =
    [
      .. Enum.GetValues<CopeAction>()
        .Select(CopeLogic.RefusalCode)
        .OfType<string>()
        .Where(c => c.StartsWith("iiex-longflask-")),
    ];
    Assert.NotEmpty(codes);
    foreach (string code in codes)
      Assert.False(
        string.IsNullOrWhiteSpace((string?)strings[$"game:ingameerror-{code}"]),
        $"{lang} {code}"
      );
  }
}
