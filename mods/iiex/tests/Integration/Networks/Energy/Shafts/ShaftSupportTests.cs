using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Which support a main shaft cell draws against which solid neighbour, which cells of a run draw one, and
/// what the chunk tesselator keeps of them.</summary>
[Collection(ItemViewsCollection.Name)]
public class ShaftSupportTests : IClassFixture<AxleWallWorld> {
  public ShaftSupportTests(AxleWallWorld shared) {
    this.shared = shared;
    shared.World.ClientTesselates = true;
    ReflectionHelpers.SetStaticField(
      typeof(RoomRegistry),
      "blockAccessor",
      null
    );
    foreach (
      Block block in World.World.Blocks.Where(b =>
        b?.Code?.ToString().StartsWith("iiex:mpenergy-bevel") == true
      )
    )
      block.OnLoadedNative(World.Api);
  }

  private readonly AxleWallWorld shared;

  private TestWorld World => shared.World;

  private static int _row;

  /// <summary>A cell origin no other test in this class has used, far enough apart that no two builds touch.</summary>
  private static BlockPos Origin() {
    int row = System.Threading.Interlocked.Increment(ref _row);
    return new BlockPos(100 + row * 12, 100, 300);
  }

  private Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private BlockPos Set(string code, BlockPos pos) {
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  private BlockEntityCastIronShaft Shaft(BlockPos pos) =>
    (BlockEntityCastIronShaft)World.GetBlockEntity(pos)!;

  private static string ShaftCode(string orientation) =>
    $"iiex:mpenergy-shaft-main-{orientation}";

  private sealed class HubMember : BEBehaviorFlywheelHub {
    public HubMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.NORTH, BlockFacing.SOUTH];
    }
  }

  private static int _memberId = 9800;

  private void Hub(BlockPos pos) {
    int id = System.Threading.Interlocked.Increment(ref _memberId);
    var cell = new BlockEntityStructureFiller { Principal = pos.UpCopy() };
    cell.Behaviors.Add(new HubMember(cell));
    World.Place(
      pos,
      TestBlocks.Configure(new Block(), $"iiex:shaftsupportmember{id}", id),
      cell
    );
  }

  private void Stone(BlockPos pos) => Set("game:rock-granite", pos);

  /// <summary>A line of <paramref name="count"/> shaft cells from <paramref name="start"/> toward +z, each on a floor when <paramref name="floors"/> is set.</summary>
  private BlockPos[] Line(
    BlockPos start,
    int count,
    bool floors,
    string code = "iiex:mpenergy-shaft-main-ns"
  ) {
    var cells = new BlockPos[count];
    for (int i = 0; i < count; i++) {
      cells[i] = start.AddCopy(0, 0, i);
      Set(code, cells[i]);
      if (floors)
        Stone(cells[i].DownCopy());
    }
    return cells;
  }

  private void Decide(BlockPos pos) => ShaftSupports.Decide(World.World, pos);

  private string?[] Shapes(BlockPos[] cells) =>
    [.. cells.Select(c => ShaftSupports.Drawn(World.Accessor, c)?.Shape)];

  private static int[] DrawnIndices(string?[] shapes) =>
    [.. Enumerable.Range(0, shapes.Length).Where(i => shapes[i] != null)];

  private ShaftSupport? PickOf(BlockPos pos) {
    Decide(pos);
    return ShaftSupports.Drawn(World.Accessor, pos);
  }

  private void Remove(BlockPos pos) {
    World.Accessor.SetBlock(0, pos);
    World.NotifyNeighbours(pos);
  }

  private BlockPos[] BuiltTowardTheLowEnd(BlockPos start, int count) {
    var cells = new BlockPos[count];
    for (int i = count - 1; i >= 0; i--) {
      cells[i] = start.AddCopy(0, 0, i);
      Set(ShaftCode("ns"), cells[i]);
      Stone(cells[i].DownCopy());
      Decide(cells[i]);
    }
    return cells;
  }

  #region Bevel

  private static bool DrawsNestPart(IReadOnlyList<BevelPart> parts) =>
    parts.Any(p => p.Keep[0].StartsWith("Junction"));

  private IReadOnlyList<BevelPart> PartsOf(BlockPos bevel) {
    var be = (BlockEntityCastIronBevel)World.GetBlockEntity(bevel)!;
    return BevelJunction.Parts(
      be.Plan()!,
      "ns",
      ShaftSupports.DrawsNest(World.Accessor, bevel, "ns")
    );
  }

  // Fails when a bevel alone on a floor does not count as drawn, so the cell two from it draws too
  // (mutant: the through bevel left out of CanDraw).
  [Fact]
  public void Bevel_OnAFloorAtTheEnd_HoldsTheShaftsBesideItWithNoSupportOfItsOwn() {
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    Stone(start.DownCopy());
    BlockPos[] cells = new BlockPos[3];
    for (int i = 0; i < 3; i++) {
      cells[i] = Set(ShaftCode("ns"), start.AddCopy(0, 0, i + 1));
      Stone(cells[i].DownCopy());
      Decide(cells[i]);
    }

    Assert.Equal([null, null, "shaftsupportpedestal"], Shapes(cells));
    Assert.True(DrawsNestPart(PartsOf(start)));
  }

  // Fails when a bevel fit takes a drawn support from the cell beside it
  // (mutant: the cause-face check in BlockCastIronShaft.KeepSupport dropped).
  [Fact]
  public void Bevel_FittedBesideADrawnSupport_LeavesItsNestOutAndTheSupportDrawn() {
    BlockPos[] cells = Line(Origin(), 5, true);
    Decide(cells[0]);
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", cells[4]);
    Stone(bevel.UpCopy());
    World.NotifyNeighbours(bevel);

    Assert.Equal(
      "shaftsupportpedestal",
      ShaftSupports.Drawn(World.Accessor, cells[3])?.Shape
    );
    Assert.False(DrawsNestPart(PartsOf(bevel)));
    Assert.Contains(PartsOf(bevel), p => p.Keep[0] == "HubS/*");
  }

  // Fails when the nest part is left out where neither shaft cell beside the bevel draws a support
  // (mutant: DrawsNest always false).
  [Fact]
  public void Bevel_BesideNoDrawnSupport_DrawsItsNest() {
    BlockPos[] cells = Line(Origin(), 3, true);
    Decide(cells[0]);
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", cells[2].AddCopy(0, 0, 1));
    Stone(bevel.UpCopy());

    Assert.Null(ShaftSupports.Drawn(World.Accessor, cells[2]));
    Assert.True(DrawsNestPart(PartsOf(bevel)));
  }

  // Fails when the bevel beside a cell is not marked for redraw as the cell's state arrives
  // (mutant: the through bevels left out of the marks FromTreeAttributes makes).
  [Fact]
  public void Shaft_WhoseSupportChangesOnTheClient_RedrawsTheBevelBesideIt() {
    BlockPos start = Origin();
    BlockPos bevel = Set("iiex:mpenergy-bevel-ns", start);
    Stone(bevel.UpCopy());
    BlockPos cell = Set(ShaftCode("ns"), start.AddCopy(0, 0, 1));
    Stone(cell.DownCopy());
    ClientTwin bevelTwin = ClientTwin.Stand(
      World,
      World.GetBlockEntity(bevel)!
    )[0];
    ClientTwin cellTwin = ClientTwin.Stand(World, World.GetBlockEntity(cell)!)[
      0
    ];
    DrawnCell.Of(bevelTwin);

    Shaft(cell).SetSupport(BlockFacing.DOWN.Index);
    cellTwin.Sync();

    Assert.True(DrawnCell.Of(bevelTwin).RedrawMarked);
  }

  #endregion

  #region Pick

  // Fails when the pick follows the frame's order, which lists the west box before the east one
  // (mutant: Priority ranks WEST 0, EAST 1, DOWN 2, UP 3).
  [Fact]
  public void Cell_WithWallFloorAndCeiling_PicksTheWallBoxThenPedestalThenHanger() {
    BlockPos both = Set(ShaftCode("ns"), Origin());
    Stone(both.EastCopy());
    Stone(both.WestCopy());
    BlockPos east = Set(ShaftCode("ns"), Origin());
    Stone(east.EastCopy());
    BlockPos floorAndCeiling = Set(ShaftCode("ns"), Origin());
    Stone(floorAndCeiling.DownCopy());
    Stone(floorAndCeiling.UpCopy());
    BlockPos ceiling = Set(ShaftCode("ns"), Origin());
    Stone(ceiling.UpCopy());

    Assert.Equal(
      ("shaftsupportwall", BlockFacing.EAST),
      (PickOf(both)!.Value.Shape, PickOf(both)!.Value.Face)
    );
    Assert.Equal(
      ("shaftsupportwall", BlockFacing.EAST),
      (PickOf(east)!.Value.Shape, PickOf(east)!.Value.Face)
    );
    Assert.Equal(
      ("shaftsupportpedestal", BlockFacing.DOWN),
      (
        PickOf(floorAndCeiling)!.Value.Shape,
        PickOf(floorAndCeiling)!.Value.Face
      )
    );
    Assert.Equal(
      ("shaftsupporthanger", BlockFacing.UP),
      (PickOf(ceiling)!.Value.Shape, PickOf(ceiling)!.Value.Face)
    );
  }

  // Fails when the we cell keeps the ns frame's world faces (mutant: Turn in PickAt replaced by the face unturned).
  [Fact]
  public void WeCell_BesideAWall_DrawsTheWallBoxOnTheWallsFace() {
    BlockPos pos = Set(ShaftCode("we"), Origin());
    Stone(pos.NorthCopy());

    Assert.Equal(BlockFacing.NORTH, PickOf(pos)!.Value.Face);
  }

  // Fails when PickAt reads the filler's static SideSolid (mutant: PickAt back to SideSolid), which is true on every face.
  [Fact]
  public void Cell_BesideAFillerWhoseBoxesLeaveTheFaceOpen_DrawsNoSupportTowardIt() {
    BlockPos pos = Set(ShaftCode("ns"), Origin());
    Filler(pos.EastCopy(), new Cuboidf(0f, 0f, 0f, 1f, 0.25f, 1f));
    BlockPos full = Set(ShaftCode("ns"), Origin());
    Filler(full.EastCopy(), new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f));

    Assert.Null(PickOf(pos));
    Assert.Equal(BlockFacing.EAST, PickOf(full)!.Value.Face);
  }

  private void Filler(BlockPos pos, Cuboidf box) {
    int id = System.Threading.Interlocked.Increment(ref _memberId);
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      $"iiex:shaftsupportfiller{id}",
      id
    );
    filler.SideSolid = new SmallBoolArray(0x3F);
    filler.CollisionBoxes = [box];
    World.Place(pos, filler, new BlockEntityStructureFiller());
  }

  // Fails when a cell with nothing solid beside it draws a support (mutant: the solid test always true).
  [Fact]
  public void Cell_WithNoSolidNeighbour_DrawsNothing() {
    BlockPos pos = Set(ShaftCode("ns"), Origin());

    Assert.Null(PickOf(pos));
  }

  #endregion

  #region Open faces

  private const string WeBox = "iiex:castiron-wallboxmain-red-we";

  private const string NsBox = "iiex:castiron-wallboxmain-red-ns";

  private BlockEntityStructureFiller PortCell(BlockPos pos) {
    Filler(pos, new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f));
    return (BlockEntityStructureFiller)World.GetBlockEntity(pos)!;
  }

  private void OpenNeighbour(BlockPos at, string kind, bool open) {
    switch (kind) {
      case "wallbox":
        Set(open ? WeBox : NsBox, at);
        break;
      case "axlewall":
        Set($"iiex:woodenaxlewall-fire-{(open ? "we" : "ns")}", at);
        break;
      case "passthrough":
        World.Place(
          at,
          CastPipeSupportTests.Oriented(
            Get($"iiex:pipe-cast-passthrough-fire-{(open ? "we" : "ns")}")
          )
        );
        break;
      case "portcell":
        BlockEntityStructureFiller port = PortCell(at);
        port.PortFace = open ? "w" : "n";
        port.PortNetworkType = "pipe";
        break;
      default:
        BlockEntityStructureFiller intake = PortCell(at);
        intake.HostedBehaviors =
        [
          new FillerBehavior(
            "exlib.BEBehaviorMPFillerPort",
            open ? BlockFacing.WEST : BlockFacing.NORTH,
            null
          ),
        ];
        intake.Behaviors.Add(new BEBehaviorMPFillerPort(intake));
        break;
    }
  }

  // Fails when a face something passes through takes a support (mutants in FillerFaces.Passes: CouplesAt dropped,
  // wallbox, passthrough and portcell; the hosted test false, mpport; the IMechanicalPowerBlock test false, axlewall).
  [Theory]
  [InlineData("wallbox")]
  [InlineData("axlewall")]
  [InlineData("passthrough")]
  [InlineData("portcell")]
  [InlineData("mpport")]
  public void UdShaft_BesideAnOpenFace_DrawsNoSupportAndOneBesideAPlainFace(
    string kind
  ) {
    BlockPos open = Set(ShaftCode("ud"), Origin());
    OpenNeighbour(open.EastCopy(), kind, true);
    BlockPos plain = Set(ShaftCode("ud"), Origin());
    OpenNeighbour(plain.EastCopy(), kind, false);

    Assert.Null(PickOf(open));
    Assert.Equal(BlockFacing.EAST, PickOf(plain)!.Value.Face);
  }

  // Fails when the refusal reads a face with a shaft through it as a wall (mutant: Wall returns the solid test alone).
  [Fact]
  public void UdShaft_HeldOnlyByAWallBoxsShaftFace_IsRefused() {
    BlockPos open = Origin();
    Set(WeBox, open.EastCopy());
    BlockPos plain = Origin();
    Set(NsBox, plain.EastCopy());
    Block shaft = Get(ShaftCode("ud"));

    Assert.Equal(
      "iiex-shaft-supports|0|1",
      ShaftSupports.SpanRefusal(World.Accessor, open, shaft)
    );
    Assert.Null(ShaftSupports.SpanRefusal(World.Accessor, plain, shaft));
  }

  // Fails when a filler declaring a connector it hosts no behaviour for counts as open
  // (mutant: the GetBehavior test in FillerFaces.Passes dropped).
  [Fact]
  public void UdShaft_BesideACellThatOnlyDeclaresAConnector_DrawsItsSupport() {
    BlockPos pos = Set(ShaftCode("ud"), Origin());
    PortCell(pos.EastCopy()).HostedBehaviors =
    [
      new FillerBehavior(
        "exlib.BEBehaviorMPFillerPort",
        BlockFacing.WEST,
        null
      ),
    ];

    Assert.Equal(BlockFacing.EAST, PickOf(pos)!.Value.Face);
  }

  // Fails when a drawn support stays as its wall is swapped for a wall box's shaft face
  // (mutant: KeepSupport asks FillerFaces.Solid alone).
  [Fact]
  public void DrawnSupport_WhoseWallBecomesAShaftFace_IsDropped() {
    BlockPos pos = Set(ShaftCode("ns"), Origin());
    Stone(pos.EastCopy());
    Decide(pos);
    Assert.Equal(BlockFacing.EAST.Index, Shaft(pos).Support);

    Set(WeBox, pos.EastCopy());
    World.NotifyNeighbours(pos.EastCopy());

    Assert.Equal(BlockEntityCastIronShaft.DrawsNone, Shaft(pos).Support);
  }

  private void Load(BlockPos pos, int support) {
    var tree = new TreeAttribute();
    Shaft(pos).ToTreeAttributes(tree);
    tree.SetInt("support", support);
    Shaft(pos).FromTreeAttributes(tree, World.World);
  }

  // Fails when a saved support on an open face is kept, or its cell is not moved to the wall it has
  // (mutant: Initialize does not call Reseat).
  [Fact]
  public void Loaded_SupportOnAnOpenFace_MovesToTheOtherWallOrGoesAndTheLineStays() {
    BlockPos alone = Set(ShaftCode("ud"), Origin());
    Set(WeBox, alone.EastCopy());
    Load(alone, BlockFacing.EAST.Index);
    BlockPos walled = Set(ShaftCode("ud"), Origin());
    Set(WeBox, walled.EastCopy());
    Stone(walled.WestCopy());
    Load(walled, BlockFacing.EAST.Index);

    World.FireBlockEntityTicks();

    Assert.Equal(BlockEntityCastIronShaft.DrawsNone, Shaft(alone).Support);
    Assert.Equal(BlockFacing.WEST.Index, Shaft(walled).Support);
    Assert.Equal(ShaftCode("ud"), World.GetBlock(alone).Code.ToString());
  }

  // Fails when the gap the dropped support leaves is not filled again (mutant: Reseat does not call Refill).
  [Fact]
  public void Loaded_SupportThatGoes_LeavesItsNeighbourToDraw() {
    BlockPos[] cells = Line(Origin(), 2, false);
    Set("iiex:castiron-wallboxmain-red-ud", cells[0].DownCopy());
    Stone(cells[1].DownCopy());
    Load(cells[0], BlockFacing.DOWN.Index);
    Load(cells[1], BlockEntityCastIronShaft.DrawsNone);

    World.FireBlockEntityTicks();

    Assert.Equal([null, "shaftsupportpedestal"], Shapes(cells));
  }

  // Fails when a cell that had a support is judged as a new one, and loses it to a neighbour's (mutant: the pick branch
  // of Reseat dropped).
  [Fact]
  public void Loaded_SupportMoves_ThoughItsNeighbourDrawsOneAlready() {
    BlockPos[] cells = Line(Origin(), 2, false);
    Set("iiex:castiron-wallboxmain-red-ud", cells[0].DownCopy());
    Stone(cells[0].EastCopy());
    Stone(cells[1].DownCopy());
    Load(cells[1], BlockFacing.DOWN.Index);
    Load(cells[0], BlockFacing.DOWN.Index);

    World.FireBlockEntityTicks();

    Assert.Equal(["shaftsupportwall", "shaftsupportpedestal"], Shapes(cells));
  }

  // Fails when a cell loading beside a non-solid mechanical block asks it for connectors without a world
  // (mutant: the Solid test in Reseat dropped).
  [Fact]
  public void Loaded_SupportBesideANonSolidMechanicalBlock_DoesNotAskItForConnectors() {
    BlockPos pos = Set(ShaftCode("ud"), Origin());
    var gear = TestBlocks.Configure(
      new BlockLargeGear3m(),
      "iiex:shaftsupportlargegear",
      9799
    );
    gear.SideSolid = new SmallBoolArray(0);
    World.Place(pos.EastCopy(), gear);
    Load(pos, BlockFacing.EAST.Index);

    ShaftSupports.Reseat(World.World, pos);

    Assert.Equal(BlockFacing.EAST.Index, Shaft(pos).Support);
  }

  // Fails when a bevel puts its arm on a face with a port in it (mutant: ArmFace asks FillerFaces.Solid alone).
  [Fact]
  public void Bevel_UnderAPort_PutsNoArmOnIt() {
    BlockPos open = Set("iiex:mpenergy-bevel-ns", Origin());
    BlockEntityStructureFiller port = PortCell(open.UpCopy());
    port.PortFace = "d";
    port.PortNetworkType = "pipe";
    BlockPos plain = Set("iiex:mpenergy-bevel-ns", Origin());
    PortCell(plain.UpCopy());

    BlockFacing? Arm(BlockPos bevel) {
      var be = (BlockEntityCastIronBevel)World.GetBlockEntity(bevel)!;
      be.SetThroughEnd(BlockFacing.NORTH);
      return be.Plan()!.Arm;
    }

    Assert.Null(Arm(open));
    Assert.Equal(BlockFacing.UP, Arm(plain));
  }

  #endregion

  #region Run

  // Fails when every cell with a solid face draws, not only the one the rule lets (mutant: Settle draws every cell that can).
  [Fact]
  public void Run_ThreeOnTheFloor_DrawsOnePedestalOnTheLowEnd() {
    BlockPos[] cells = Line(Origin(), 3, true);
    Decide(cells[1]);

    Assert.Equal(["shaftsupportpedestal", null, null], Shapes(cells));
  }

  // Fails when a flywheel hub at the run's end does not carry the cell beside it (mutant: CarriedByPort always false).
  [Fact]
  public void Run_FromAFlywheelHub_DrawsNoneOnTheCellBesideTheHub() {
    BlockPos start = Origin();
    Hub(start);
    BlockPos[] cells = Line(start.AddCopy(0, 0, 1), 5, true);
    Decide(cells[0]);

    Assert.Equal(
      [null, "shaftsupportpedestal", null, null, "shaftsupportpedestal"],
      Shapes(cells)
    );
  }

  // Fails when a hub at the high end of the run does not carry the cell beside it (mutant: CarriedByPort always false).
  [Fact]
  public void Run_HubAtTheHighEnd_DrawsNoneBesideTheHub() {
    BlockPos[] cells = Line(Origin(), 5, true);
    Hub(cells[4].AddCopy(0, 0, 1));
    Decide(cells[0]);

    Assert.Equal(
      ["shaftsupportpedestal", null, null, "shaftsupportpedestal", null],
      Shapes(cells)
    );
  }

  // Fails when a bevel with no arm is counted as a housing that carries the cell beside it (mutant: the Arm check dropped).
  [Fact]
  public void Run_BesideAnOpenBevel_IsNotCarried() {
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    BlockPos[] cells = Line(start.AddCopy(0, 0, 1), 5, true);
    Decide(cells[0]);

    Assert.Equal(
      ["shaftsupportpedestal", null, null, "shaftsupportpedestal", null],
      Shapes(cells)
    );
  }

  // Fails when a bevel with an arm does not carry the cell beside it or count as drawn
  // (mutant: the through bevel left out of CanDraw).
  [Fact]
  public void Run_BesideABevelWithAnArm_DrawsNoneUntilTheThirdCell() {
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    Stone(start.UpCopy());
    ((BlockEntityCastIronBevel)World.GetBlockEntity(start)!).SetThroughEnd(
      BlockFacing.NORTH
    );
    BlockPos[] cells = Line(start.AddCopy(0, 0, 1), 5, true);
    Decide(cells[0]);

    Assert.Equal(
      [null, null, "shaftsupportpedestal", null, null],
      Shapes(cells)
    );
  }

  // Fails when a junction with its through gear and no solid neighbour does not carry the cell beside it
  // (mutant: the Arm != null condition back in ShaftSupports.BevelCarries).
  [Fact]
  public void Run_BesideAGearedBevelWithNoArm_IsCarried() {
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    ((BlockEntityCastIronBevel)World.GetBlockEntity(start)!).SetThroughEnd(
      BlockFacing.NORTH
    );
    BlockPos[] cells = Line(start.AddCopy(0, 0, 1), 5, true);
    Decide(cells[0]);

    Assert.Equal(
      [null, "shaftsupportpedestal", null, null, "shaftsupportpedestal"],
      Shapes(cells)
    );
  }

  // Fails when a wall box at the end of the run does not carry the cell beside it (mutant: Bare not counted).
  [Fact]
  public void Run_EndingInAWallBox_IsCarriedAtThatEnd() {
    BlockPos start = Origin();
    Set("iiex:castiron-wallboxmain-red-ns", start);
    BlockPos[] cells = Line(start.AddCopy(0, 0, 1), 5, true);
    Decide(cells[0]);

    Assert.Equal(
      [null, "shaftsupportpedestal", null, null, "shaftsupportpedestal"],
      Shapes(cells)
    );
  }

  // Fails when a cell's decision depends on the order the cells went down or on the cell the pass starts from
  // (mutant: the segment ordered from the queried cell outward).
  [Fact]
  public void Run_SixCellsLaidAtOnce_DrawTheSameInEitherPlacingOrder() {
    BlockPos[] lowToHigh = Line(Origin(), 6, true);
    BlockPos high = Origin();
    BlockPos[] highToLow = new BlockPos[6];
    for (int i = 5; i >= 0; i--) {
      highToLow[i] = high.AddCopy(0, 0, i);
      Set(ShaftCode("ns"), highToLow[i]);
      Stone(highToLow[i].DownCopy());
    }
    string?[] expected =
    [
      "shaftsupportpedestal",
      null,
      null,
      "shaftsupportpedestal",
      null,
      null,
    ];

    Decide(lowToHigh[4]);
    Decide(highToLow[1]);

    Assert.Equal(expected, Shapes(lowToHigh));
    Assert.Equal(expected, Shapes(highToLow));
  }

  // Fails when a pulley cell draws or leaves the run (mutant: Joined skips a neighbour that is a pulley shaft).
  [Fact]
  public void Run_ThroughAPulleyCell_DrawsNoneOnThePulleyAndWalksOn() {
    BlockPos[] cells = Line(Origin(), 5, true);
    Set("iiex:mpenergy-shaft-pulley1-ns", cells[2]);
    Decide(cells[0]);

    Assert.Equal(
      ["shaftsupportpedestal", null, null, "shaftsupportpedestal", null],
      Shapes(cells)
    );
  }

  // Fails when Cell answers from the cells that draw (mutant: Stands read from Drawn).
  [Fact]
  public void Cell_ReportsStandingAndCarriedApartFromTheDecision() {
    BlockPos[] cells = Line(Origin(), 3, true);
    BlockPos start = Origin();
    Hub(start);
    BlockPos[] beside = Line(start.AddCopy(0, 0, 1), 3, true);
    Decide(cells[0]);

    Assert.Equal(["shaftsupportpedestal", null, null], Shapes(cells));
    Assert.All(
      cells,
      c => Assert.True(ShaftSupports.Cell(World.Accessor, c).Stands)
    );
    Assert.False(ShaftSupports.Cell(World.Accessor, cells[0]).Carried);
    Assert.True(ShaftSupports.Cell(World.Accessor, beside[0]).Carried);
    Assert.False(ShaftSupports.Cell(World.Accessor, beside[1]).Carried);
    Assert.Equal(
      (false, false),
      ShaftSupports.Cell(World.Accessor, start.AddCopy(5, 0, 0))
    );
  }

  // Fails when Supported answers true for a floating cell, a non-member or a wall box (mutant: Supported's body is true).
  [Fact]
  public void Supported_IsTrueForAStandingOrCarriedCellAndFalseOtherwise() {
    BlockPos[] floor = Line(Origin(), 1, true);
    BlockPos[] floating = Line(Origin(), 1, false);
    BlockPos start = Origin();
    Hub(start);
    BlockPos[] beside = Line(start.AddCopy(0, 0, 1), 2, false);

    Assert.True(ShaftSupports.Supported(World.Accessor, floor[0]));
    Assert.True(ShaftSupports.Supported(World.Accessor, beside[0]));
    Assert.False(ShaftSupports.Supported(World.Accessor, beside[1]));
    Assert.False(ShaftSupports.Supported(World.Accessor, floating[0]));
    Assert.False(ShaftSupports.Supported(World.Accessor, start));
    Assert.False(
      ShaftSupports.Supported(World.Accessor, start.AddCopy(5, 0, 0))
    );
  }

  // Fails when a pulley cell stands (mutant: PickAt does not return null for a pulley shaft).
  [Fact]
  public void Cell_OnAPulleyShaft_NeverStands() {
    BlockPos[] cells = Line(
      Origin(),
      3,
      true,
      "iiex:mpenergy-shaft-pulley1-ns"
    );

    Assert.False(ShaftSupports.Cell(World.Accessor, cells[1]).Stands);
  }

  #endregion

  #region Drawn

  private (BlockPos Pos, Cuboidd? Bounds) UdBesideAWall(BlockFacing wall) {
    BlockPos pos = Set(ShaftCode("ud"), Origin());
    Stone(pos.AddCopy(wall));
    Decide(pos);
    return (pos, DrawnCell.Of(World, pos).Bounds);
  }

  // Fails when the vertical shaft's wall box does not reach the wall it stands against or does not stand along the shaft
  // (mutant: the ud north rotation swapped for the west one; and the ud frame emptied).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void UdShaftBesideAWall_DrawsAWallBoxReachingTheWall(string side) {
    BlockFacing wall = BlockFacing.FromCode(side);
    var (_, bounds) = UdBesideAWall(wall);

    Assert.NotNull(bounds);
    double onWall =
      wall == BlockFacing.NORTH ? bounds!.MinZ
      : wall == BlockFacing.SOUTH ? 1 - bounds!.MaxZ
      : wall == BlockFacing.WEST ? bounds!.MinX
      : 1 - bounds!.MaxX;
    Assert.True(onWall <= 0.02, $"{side}: {onWall}");
    Assert.True(
      bounds.MaxY - bounds.MinY >= 6.0 / 16,
      $"{side}: {bounds.MaxY - bounds.MinY}"
    );
    Assert.True(
      bounds.MaxY - bounds.MinY < 0.7,
      $"{side}: the box lies flat, height {bounds.MaxY - bounds.MinY}"
    );
  }

  // Fails when the support is added on the turning path only (mutant: the support mesh added only while not sheared).
  [Fact]
  public void ShearedCellOnTheFloor_StillDrawsItsPedestal() {
    BlockPos bare = Set(ShaftCode("ns"), Origin());
    Decide(bare);
    Shaft(bare).Part();
    BlockPos floor = Set(ShaftCode("ns"), Origin());
    Stone(floor.DownCopy());
    Decide(floor);
    Shaft(floor).Part();

    int without = DrawnCell.Of(World, bare).Meshes.Count;
    int with = DrawnCell.Of(World, floor).Meshes.Count;

    Assert.Equal(without + 1, with);
  }

  #endregion

  #region Kept

  // Fails when a shaft placed beside a support takes it from the cell that drew it
  // (mutant: the segment takes the decided cells too).
  [Fact]
  public void Run_BuiltTowardTheLowEnd_KeepsEveryDrawnSupport() {
    BlockPos start = Origin();
    var cells = new BlockPos[12];
    var drawn = new List<int>();
    for (int i = 11; i >= 0; i--) {
      cells[i] = start.AddCopy(0, 0, i);
      Set(ShaftCode("ns"), cells[i]);
      Stone(cells[i].DownCopy());
      Decide(cells[i]);
      foreach (int kept in drawn) {
        Assert.NotNull(ShaftSupports.Drawn(World.Accessor, cells[kept]));
        Assert.Equal(BlockFacing.DOWN.Index, Shaft(cells[kept]).Support);
      }
      if (ShaftSupports.Drawn(World.Accessor, cells[i]) != null) {
        drawn.Add(i);
        Stone(cells[i].EastCopy());
      }
    }

    Assert.Equal([2, 5, 8, 11], DrawnIndices(Shapes(cells)));
  }

  // Fails when the gap beside a support is wider or narrower than two cells
  // (mutant: Gap 3; and Gap 1).
  [Fact]
  public void Shaft_ThirdFromASupport_DrawsAndTheTwoBetweenDoNot() {
    BlockPos start = Origin();
    var cells = new BlockPos[4];
    for (int i = 0; i < 4; i++) {
      cells[i] = Set(ShaftCode("ns"), start.AddCopy(0, 0, i));
      Stone(cells[i].DownCopy());
      Decide(cells[i]);
    }

    Assert.Equal(
      ["shaftsupportpedestal", null, null, "shaftsupportpedestal"],
      Shapes(cells)
    );
  }

  // Fails when a refill reaches past the gap into the supports around it (mutant: Segment takes drawn cells in Refill).
  [Fact]
  public void Run_WithASupportedShaftTakenOut_RefillsItsGapAndMovesNothingOutside() {
    BlockPos[] cells = BuiltTowardTheLowEnd(Origin(), 12);
    Stone(cells[5].AddCopy(1, 0, 0));
    int[] before = [.. new[] { 5, 8, 11 }.Select(i => Shaft(cells[i]).Support)];

    Remove(cells[2]);

    Assert.Equal([0, 5, 8, 11], DrawnIndices(Shapes(cells)));
    Assert.Equal(
      before,
      new[] { 5, 8, 11 }.Select(i => Shaft(cells[i]).Support)
    );
  }

  // Fails when a support whose floor is gone stays drawn (mutant: the SideSolid test in OnNeighbourBlockChange dropped).
  [Fact]
  public void Run_WithTheFloorUnderASupportRemoved_RefillsItsGapAndKeepsTheRest() {
    BlockPos[] cells = BuiltTowardTheLowEnd(Origin(), 12);

    Remove(cells[2].DownCopy());

    Assert.Equal([0, 5, 8, 11], DrawnIndices(Shapes(cells)));
  }

  // Fails when the segment is ordered from the queried cell outward instead of by position
  // (mutant: Segment ordered by distance from pos).
  [Fact]
  public void Run_LaidInAShuffledOrder_DrawsEveryThirdFromTheLowEnd() {
    BlockPos start = Origin();
    var cells = new BlockPos[10];
    foreach (int i in new[] { 7, 2, 9, 0, 5, 3, 8, 1, 6, 4 }) {
      cells[i] = Set(ShaftCode("ns"), start.AddCopy(0, 0, i));
      Stone(cells[i].DownCopy());
    }

    Decide(cells[5]);

    Assert.Equal([0, 3, 6, 9], DrawnIndices(Shapes(cells)));
  }

  // Fails when a face laid beside an undecided-by-floor cell does not give it a support
  // (mutant: the -1 branch of OnNeighbourBlockChange removed).
  [Fact]
  public void Run_WithAFloorLaidUnderItsMiddle_DrawsThereAndKeepsTheEnds() {
    BlockPos start = Origin();
    var cells = new BlockPos[9];
    for (int i = 0; i < 9; i++) {
      cells[i] = Set(ShaftCode("ns"), start.AddCopy(0, 0, i));
      if (i < 3 || i > 6)
        Stone(cells[i].DownCopy());
    }
    Decide(cells[0]);
    Assert.Equal([0, 7], DrawnIndices(Shapes(cells)));

    Stone(cells[4].DownCopy());
    World.NotifyNeighbours(cells[4].DownCopy());

    Assert.Equal([0, 4, 7], DrawnIndices(Shapes(cells)));
  }

  // Fails when a cell placed in a fill never decides (mutant: Initialize registers no callback).
  [Fact]
  public void Run_LaidInOneTick_DecidesWhenTheTickRuns() {
    BlockPos[] cells = Line(Origin(), 4, true);
    Assert.Equal([], DrawnIndices(Shapes(cells)));

    World.FireBlockEntityTicks();

    Assert.Equal([0, 3], DrawnIndices(Shapes(cells)));
  }

  // Fails when the state is written for an undecided cell or not written for a decided one
  // (mutant: ToTreeAttributes always writes the key).
  [Fact]
  public void Support_IsSavedOnlyOnceDecided() {
    BlockPos[] cells = Line(Origin(), 1, true);
    var undecided = new TreeAttribute();
    Shaft(cells[0]).ToTreeAttributes(undecided);
    Decide(cells[0]);
    var decided = new TreeAttribute();
    Shaft(cells[0]).ToTreeAttributes(decided);

    Assert.False(undecided.HasAttribute("support"));
    Assert.Equal(BlockFacing.DOWN.Index, decided.GetInt("support"));
  }

  // Fails when a saved cell loads with a state it was not saved with, or an absent key reads as a face
  // (mutant: the HasAttribute guard in FromTreeAttributes dropped).
  [Fact]
  public void Support_LoadedFromTheTree_KeepsDecidedStatesAndLeavesAnUndecidedCellToDecide() {
    BlockPos source = Line(Origin(), 1, true)[0];
    var undecided = new TreeAttribute();
    Shaft(source).ToTreeAttributes(undecided);
    var drawn = new TreeAttribute();
    drawn.SetInt("support", BlockFacing.NORTH.Index);
    var none = new TreeAttribute();
    none.SetInt("support", BlockEntityCastIronShaft.DrawsNone);
    BlockPos[] loaded =
    [
      .. Enumerable.Range(0, 3).Select(_ => Line(Origin(), 1, true)[0]),
    ];
    TreeAttribute[] trees = [undecided, drawn, none];
    for (int i = 0; i < 3; i++)
      Shaft(loaded[i]).FromTreeAttributes(trees[i], World.World);
    foreach (BlockPos cell in loaded)
      Decide(cell);

    Assert.Equal(
      [
        BlockFacing.DOWN.Index,
        BlockFacing.NORTH.Index,
        BlockEntityCastIronShaft.DrawsNone,
      ],
      loaded.Select(c => Shaft(c).Support).ToArray()
    );
  }

  #endregion

  #region Span

  private BlockPos Row(int[] placed, int[] floors) {
    BlockPos start = Origin();
    foreach (int i in placed)
      Set(ShaftCode("ns"), start.AddCopy(0, 0, i));
    foreach (int i in floors)
      Stone(start.AddCopy(0, -1, i));
    return start;
  }

  private string? PlaceRefusal(BlockPos pos) {
    Block block = Get(ShaftCode("ns"));
    return ((IHandAssemblyPart)block).Allows(
      World.World,
      pos,
      block,
      out string? failure
    )
      ? null
      : failure;
  }

  private string? FitPulley(BlockPos cell, int size = 1) {
    var pulley = World.GetBlockEntity(cell)!.GetBehavior<BEBehaviorPulley>()!;
    var held = new DummySlot(
      new ItemStack(
        World.World.GetItem(new AssetLocation($"iiex:pulley-{size}-main"))
      )
    );
    return pulley.FitRefusal(size) is { } refusal ? refusal
      : pulley.Fit(held, false, out string? _) ? null
      : "not fitted";
  }

  private string CodeAt(BlockPos pos) =>
    World.Accessor.GetBlock(pos).Code.ToString();

  private void FitBevel(BlockPos cell) {
    TestPlayer player = World.Player();
    player.GameMode = EnumGameMode.Creative;
    var gear = new ItemStack(
      World.World.GetItem(new AssetLocation(BlockCastIronBevel.GearItemCode))
    );
    player.Hold(gear);
    string code = "";
    ((IHandFitCellTarget)World.Accessor.GetBlock(cell)).Fit(
      World.World,
      cell,
      new HandFitPoint(cell, new Vec3d(0.5, 0.5, 0.9)),
      player.Player,
      player.ActiveSlot,
      ref code
    );
  }

  // Fails when the gap a shaft is placed in is judged by a span other than four cells between supports
  // (mutant: MaxSpan 5).
  [Fact]
  public void Shaft_PlacedInAGapOfFourBetweenSupports_FitsAndOfFiveIsRefused() {
    BlockPos four = Row([0, 1, 2, 4, 5], [0, 5]);
    BlockPos five = Row([0, 1, 2, 4, 5, 6], [0, 6]);

    Assert.Null(PlaceRefusal(four.AddCopy(0, 0, 3)));
    Assert.Equal("iiex-shaft-span|5|4", PlaceRefusal(five.AddCopy(0, 0, 3)));
  }

  // Fails when the overhang past a support is longer or shorter than two cells
  // (mutant: MaxOverhang 3).
  [Fact]
  public void Shaft_PlacedTwoPastTheLastSupport_FitsAndThreePastIsRefused() {
    BlockPos two = Row([0, 1, 2], [0, 1]);
    BlockPos three = Row([0, 1, 2, 3], [0, 1]);

    Assert.Null(PlaceRefusal(two.AddCopy(0, 0, 3)));
    Assert.Equal(
      "iiex-shaft-overhang|3|2",
      PlaceRefusal(three.AddCopy(0, 0, 4))
    );
  }

  // Fails when a line with one bearing refuses a free cell within the overhang (mutant: ShaftSupports.MinPoints 2).
  [Fact]
  public void Shaft_PlacedOnALineOfOneBearing_FitsAndOfNoneIsRefused() {
    BlockPos one = Row([0], [0]);
    BlockPos none = Row([0], []);

    Assert.Null(PlaceRefusal(one.AddCopy(0, 0, 1)));
    Assert.Equal(
      "iiex-shaft-supports|0|1",
      PlaceRefusal(none.AddCopy(0, 0, 1))
    );
  }

  // Fails when a machine port does not count as two carrying points (mutant: Points answers 1 for a carried cell).
  [Fact]
  public void Shaft_BesideAPortWithNoBearing_StandsAndOverhangsTwoPastIt() {
    BlockPos start = Origin();
    Hub(start);
    Set(ShaftCode("ns"), start.AddCopy(0, 0, 1));

    Assert.Null(PlaceRefusal(start.AddCopy(0, 0, 2)));
    Set(ShaftCode("ns"), start.AddCopy(0, 0, 2));
    Assert.Null(PlaceRefusal(start.AddCopy(0, 0, 3)));
    Set(ShaftCode("ns"), start.AddCopy(0, 0, 3));
    Assert.Equal(
      "iiex-shaft-overhang|3|2",
      PlaceRefusal(start.AddCopy(0, 0, 4))
    );
  }

  // Fails when Overspan drops a line of one bearing, or leaves a bare line standing (mutant: Overspan's carrying
  // points test reads MinPoints 2).
  [Fact]
  public void Overspan_OfALineOfOneBearing_IsNoneAndOfABareLineEveryCell() {
    BlockPos one = Row([0, 1], [0]);
    BlockPos[] bearing = [one, one.AddCopy(0, 0, 1)];
    BlockPos bare = Row([0, 1], []);
    BlockPos[] floating = [bare, bare.AddCopy(0, 0, 1)];

    Assert.Empty(ShaftSupports.Overspan(World.Accessor, bearing));
    Assert.Equal(2, ShaftSupports.Overspan(World.Accessor, floating).Count);
  }

  // Fails when a gap with no support on either side fits (mutant: SpanFits answers true for no supported side).
  [Fact]
  public void Shaft_PlacedWithNoSupportAnywhere_IsRefusedUnlessItStandsItself() {
    BlockPos lone = Origin();
    BlockPos floor = Origin();
    Stone(floor.DownCopy());

    Assert.Equal("iiex-shaft-supports|0|1", PlaceRefusal(lone));
    Assert.Null(PlaceRefusal(floor));
  }

  // Fails when a line that ends at a bevel with no through gear is told it lacks supports without the junction
  // being named (mutant: CarriesNothing answers false).
  [Fact]
  public void Shaft_BesideABevelWithNoThroughGear_IsToldTheJunctionCarriesNothing() {
    BlockPos start = Origin();
    Set("iiex:mpenergy-bevel-ns", start);
    BlockPos plain = Origin().AddCopy(8, 0, 0);

    Assert.Equal(
      "iiex-shaft-supports-junction|0|1",
      PlaceRefusal(start.AddCopy(0, 0, 1))
    );
    Assert.Equal("iiex-shaft-supports|0|1", PlaceRefusal(plain));
  }

  // Fails when a pulley is refused a line that stands on one bearing (mutant: FitRefusal refuses a line of fewer than two points).
  [Fact]
  public void Pulley_OnTheOnlyBearingOfALine_Fits() {
    BlockPos one = Row([0, 1], [0]);

    Assert.Null(FitPulley(one.AddCopy(0, 0, 1)));
  }

  // Fails when a pulley fits a cell that draws a support (mutant: the iiex-pulley-on-support check removed from
  // BEBehaviorPulley.FitRefusal).
  [Fact]
  public void Pulley_OnALoneShaftOnAFloor_IsRefusedForTheSupportItDraws() {
    BlockPos[] cell = Line(Origin(), 1, true);
    Decide(cell[0]);
    Assert.NotNull(ShaftSupports.Drawn(World.Accessor, cell[0]));

    Assert.Equal("iiex-pulley-on-support", FitPulley(cell[0]));
    Assert.Equal(ShaftCode("ns"), CodeAt(cell[0]));
  }

  // Fails when a pulley on a free cell of a run is refused or takes the supports' state with it
  // (mutant: the on-support check of FitRefusal refuses every cell).
  [Fact]
  public void Pulley_OnAFreeCellOfARun_FitsAndTheSupportsKeepTheirStates() {
    BlockPos[] cells = Line(Origin(), 5, true);
    Decide(cells[0]);
    Assert.Equal([0, 3], DrawnIndices(Shapes(cells)));

    Assert.Equal("iiex-pulley-on-support", FitPulley(cells[3]));
    Assert.Null(FitPulley(cells[1]));

    Assert.Equal("iiex:mpenergy-shaft-pulley1-ns", CodeAt(cells[1]));
    Assert.Equal([0, 3], DrawnIndices(Shapes(cells)));
    Assert.Equal(BlockFacing.DOWN.Index, Shaft(cells[0]).Support);
    Assert.Equal(BlockFacing.DOWN.Index, Shaft(cells[3]).Support);
  }

  // Fails when a pulley is fitted past the overhang (mutant: SpanRefusal of FitRefusal left out).
  [Fact]
  public void Pulley_OnTheSecondOverhangCell_FitsAndOnTheThirdIsRefused() {
    BlockPos two = Row([0, 1, 2, 3], [0, 1]);
    BlockPos three = Row([0, 1, 2, 3, 4], [0, 1]);

    Assert.Null(FitPulley(two.AddCopy(0, 0, 3)));
    Assert.Equal("iiex-pulley-overhang|3|2", FitPulley(three.AddCopy(0, 0, 4)));
    Assert.Equal(ShaftCode("ns"), CodeAt(three.AddCopy(0, 0, 4)));
  }

  // Fails when a cell its pulley was taken off stays undecided (mutant: the Refill after the take-off removed from
  // BEBehaviorPulley.TakeOff).
  [Fact]
  public void Pulley_TakenOffAGapCell_LetsTheCellDecideAgain() {
    BlockPos[] cells = Line(Origin(), 5, true);
    Decide(cells[0]);
    Assert.Null(FitPulley(cells[1]));

    Assert.True(
      World.GetBlockEntity(cells[1])!.GetBehavior<BEBehaviorPulley>()!.TakeOff()
    );

    Assert.Equal(ShaftCode("ns"), CodeAt(cells[1]));
    Assert.Equal(BlockEntityCastIronShaft.DrawsNone, Shaft(cells[1]).Support);
    Assert.Equal([0, 3], DrawnIndices(Shapes(cells)));
  }

  // Fails when a bevel fitted on a cell that draws a support loses the state (mutant: the support carried over in
  // BlockCastIronShaft's IHandFitCellTarget.Fit left out).
  [Fact]
  public void Bevel_FittedOnADrawnCell_KeepsItsSupportAndDrawsItsNest() {
    BlockPos[] cells = Line(Origin(), 5, true);
    Decide(cells[0]);

    FitBevel(cells[3]);

    var bevel = Assert.IsType<BlockEntityCastIronBevel>(
      World.GetBlockEntity(cells[3])
    );
    Assert.Equal(BlockFacing.DOWN.Index, bevel.Support);
    Assert.True(DrawsNestPart(PartsOf(cells[3])));
  }

  // Fails when a stripped bevel is swapped for a shaft that has forgotten its support (mutant: Strip swaps the cell to the plain shaft).
  [Fact]
  public void Bevel_Stripped_StaysABevelThatKeepsItsSupport() {
    BlockPos[] cells = Line(Origin(), 5, true);
    Decide(cells[0]);
    FitBevel(cells[3]);
    var bevel = (BlockEntityCastIronBevel)World.GetBlockEntity(cells[3])!;
    bevel.SetBranchGear(BlockFacing.EAST, true);

    bevel.Strip(BlockFacing.EAST);

    Assert.IsType<BlockCastIronBevel>(World.Accessor.GetBlock(cells[3]));
    Assert.Same(bevel, World.GetBlockEntity(cells[3]));
    Assert.Equal(BlockFacing.DOWN.Index, bevel.Support);
    Assert.True(DrawsNestPart(PartsOf(cells[3])));
  }

  #endregion
}
