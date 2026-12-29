using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Which support a cast pipe cell draws against which solid neighbour: a hanger under a solid block above, a
/// roller chair on one below, a wall bracket beside one, turned with the block's shape.</summary>
[Collection(SharedIiex.Name)]
public class CastPipeSupportTests(SharedIiex shared) {
  private Block Pipe(string code) =>
    Oriented(shared.World.World.GetBlock(new AssetLocation(code)));

  // The harness load leaves a pipe block's Orientation unset; the game's OnLoaded reads it from the variant.
  internal static Block Oriented(Block block) {
    if (block is BlockNetworkNode { Orientation: null } node)
      node.ApplyOrientationForTest(block.Variant["orientation"]);
    return block;
  }

  private static string[] Shapes(Block block, params BlockFacing[] solid) =>
    [
      .. CastPipeSupports
        .For(block, face => solid.Contains(face))
        .Select(s => s.Shape),
    ];

  // Fails when the up row of the straight draws something other than the hanger (mutant: its shape set to supportbracket).
  [Fact]
  public void Straight_SolidAbove_DrawsTheHanger() {
    Assert.Equal(
      ["supporthanger"],
      Shapes(Pipe("iiex:pipe-cast-straight-ns"), BlockFacing.UP)
    );
  }

  // Fails when the down row of the straight draws something other than the roller chair (mutant: its shape set to supporthanger).
  [Fact]
  public void Straight_SolidBelow_DrawsTheRollerChair() {
    Assert.Equal(
      ["supportrollers"],
      Shapes(Pipe("iiex:pipe-cast-straight-ns"), BlockFacing.DOWN)
    );
  }

  // Fails when the east bracket is not the west one turned half way (mutant: the east row's ExtraRotateY set to 0).
  [Fact]
  public void Straight_SolidEast_DrawsTheBracketTurnedHalfWay() {
    PipeSupport[] drawn =
    [
      .. CastPipeSupports.For(
        Pipe("iiex:pipe-cast-straight-ns"),
        face => face == BlockFacing.EAST
      ),
    ];

    PipeSupport only = Assert.Single(drawn);
    Assert.Equal(("supportbracket", 180), (only.Shape, only.ExtraRotateY));
  }

  // Fails when the west bracket of the ns straight is drawn turned (mutant: the west row's ExtraRotateY set to 180).
  [Fact]
  public void Straight_SolidWest_DrawsTheBracketAsDrawn() {
    PipeSupport[] drawn =
    [
      .. CastPipeSupports.For(
        Pipe("iiex:pipe-cast-straight-ns"),
        face => face == BlockFacing.WEST
      ),
    ];

    PipeSupport only = Assert.Single(drawn);
    Assert.Equal(("supportbracket", 0), (only.Shape, only.ExtraRotateY));
  }

  // Fails when a neighbour solid on no face of the straight still draws a support (mutant: the solid test always true).
  [Fact]
  public void Straight_NoSolidNeighbour_DrawsNothing() {
    Assert.Empty(Shapes(Pipe("iiex:pipe-cast-straight-ns")));
  }

  // Fails when the we straight keeps the ns frame (mutant: Turn returns the face unturned).
  [Fact]
  public void WeStraight_SolidNorth_DrawsTheBracketTurnedWithTheBlock() {
    PipeSupport[] drawn =
    [
      .. CastPipeSupports.For(
        Pipe("iiex:pipe-cast-straight-we"),
        face => face == BlockFacing.NORTH
      ),
    ];

    PipeSupport only = Assert.Single(drawn);
    Assert.Equal(("supportbracket", 180), (only.Shape, only.ExtraRotateY));
    Assert.Equal(BlockFacing.NORTH, only.Face);
  }

  // Fails when the vertical straight offers no bracket at a wall (mutant: the ud frame emptied).
  [Fact]
  public void UdStraight_AllSidesSolid_OffersABracketAtEachWall() {
    PipeSupport[] drawn =
    [
      .. CastPipeSupports.For(Pipe("iiex:pipe-cast-straight-ud"), _ => true),
    ];

    Assert.Equal(
      [
        BlockFacing.NORTH,
        BlockFacing.EAST,
        BlockFacing.SOUTH,
        BlockFacing.WEST,
      ],
      drawn.Select(s => s.Face)
    );
    Assert.All(drawn, s => Assert.Equal("supportbracket", s.Shape));
  }

  // Fails when the vertical bracket's turn does not put the plate on the wall and the band along the pipe
  // (mutant: the north row's rotation set to (0, 0, 90)).
  [Fact]
  public void UdStraight_BracketTurnMapsWestToTheWallAndNorthToUpOrDown() {
    PipeSupport[] drawn =
    [
      .. CastPipeSupports.For(Pipe("iiex:pipe-cast-straight-ud"), _ => true),
    ];

    Assert.Equal(4, drawn.Length);
    foreach (PipeSupport support in drawn) {
      var (x, y, z) = support.Rotation!.Value;
      Assert.Equal(
        support.Face,
        CastPipeSupports.Turn(BlockFacing.WEST, x, y, z)
      );
      BlockFacing band = CastPipeSupports.Turn(BlockFacing.NORTH, x, y, z);
      Assert.True(
        band == BlockFacing.UP || band == BlockFacing.DOWN,
        $"{support.Face.Code}: {band.Code}"
      );
    }
  }

  // Fails when the pick follows the frame's order (mutant: Pick returns the first entry of For).
  [Fact]
  public void Pick_WallFloorAndCeiling_PicksTheBracket() {
    PipeSupport? pick = CastPipeSupports.Pick(
      Pipe("iiex:pipe-cast-straight-ns"),
      face =>
        face == BlockFacing.UP
        || face == BlockFacing.DOWN
        || face == BlockFacing.WEST
    );

    Assert.Equal(
      ("supportbracket", BlockFacing.WEST),
      (pick!.Value.Shape, pick.Value.Face)
    );
  }

  // Fails when two walls are not told apart by the order north, east, south, west
  // (mutant: Pick returns the first entry of For, which lists the west bracket before the east one).
  [Fact]
  public void Pick_TwoWalls_PicksTheFirstOfNorthEastSouthWest() {
    PipeSupport? ns = CastPipeSupports.Pick(
      Pipe("iiex:pipe-cast-straight-ns"),
      face => face == BlockFacing.EAST || face == BlockFacing.WEST
    );
    PipeSupport? we = CastPipeSupports.Pick(
      Pipe("iiex:pipe-cast-straight-we"),
      face => face == BlockFacing.NORTH || face == BlockFacing.SOUTH
    );

    Assert.Equal(BlockFacing.EAST, ns!.Value.Face);
    Assert.Equal(BlockFacing.NORTH, we!.Value.Face);
  }

  private sealed class Cells(Block air, Block stone) {
    private readonly Dictionary<BlockPos, Block> _map = new();

    public Block At(BlockPos pos) =>
      _map.TryGetValue(pos, out Block? b) ? b : air;

    public void Put(int x, int y, int z, Block block) =>
      _map[new BlockPos(x, y, z)] = block;

    public void Floor(int x, int y, int z) => Put(x, y - 1, z, stone);

    public void Wall(int x, int y, int z) => Put(x, y, z, stone);

    public void Ceiling(int x, int y, int z) => Put(x, y + 1, z, stone);
  }

  private Cells NewCells() =>
    new(
      new Block { SideSolid = new SmallBoolArray(0) },
      new Block { SideSolid = new SmallBoolArray(0x3F) }
    );

  private static string?[] Drawn(Cells cells, int x, int y, int z) =>
    [
      .. CastPipeRuns
        .Picks(cells.At, new BlockPos(x, y, z))!
        .Cells.Select(c => c.Pick?.Shape),
    ];

  private Cells Row(int length, params int[] floors) {
    Cells cells = NewCells();
    for (int z = 0; z < length; z++)
      cells.Put(0, 5, z, Pipe("iiex:pipe-cast-straight-ns"));
    foreach (int z in floors)
      cells.Floor(0, 5, z);
    return cells;
  }

  // Fails when a run past the walk limit takes a wall on an open face (mutant: openAt not passed to the one-cell pick).
  [Fact]
  public void Run_TooLongToWalk_DrawsNoSupportOnAnOpenFace() {
    Cells cells = Row(CastPipeRuns.MaxCells + 1);
    cells.Floor(0, 5, 0);

    PipeRun plain = CastPipeRuns.Picks(cells.At, new BlockPos(0, 5, 0))!;
    PipeRun open = CastPipeRuns.Picks(
      cells.At,
      new BlockPos(0, 5, 0),
      (_, face) => face == BlockFacing.UP
    )!;

    Assert.False(open.Bounded);
    Assert.NotNull(plain.Cells[0].Pick);
    Assert.Null(open.Cells[0].Pick);
  }

  // Fails when each segment with a solid face draws, not only the one the run needs
  // (mutant: the drawn list starts as a copy of the picks).
  [Fact]
  public void Run_ThreeStraightsOnTheGround_DrawOneChairUnderTheMiddle() {
    Cells cells = Row(3, 0, 1, 2);

    Assert.Equal([null, "supportrollers", null], Drawn(cells, 0, 5, 0));
    Assert.Equal([null, "supportrollers", null], Drawn(cells, 0, 5, 2));
  }

  // Fails when a run on the approved sheet (ground, wall pair, ceiling, upright) draws other than one support
  // (mutant: the walk no longer carries the cell after the one it draws).
  [Fact]
  public void Run_ApprovedSheetCases_KeepTheirCounts() {
    Cells ground = Row(3, 0, 1, 2);
    Cells pair = Row(2, 0);
    pair.Wall(-1, 5, 1);
    Cells ceiling = Row(3);
    for (int z = 0; z < 3; z++)
      ceiling.Ceiling(0, 5, z);
    ceiling.Wall(0, 5, -1);
    Cells upright = NewCells();
    upright.Put(0, 5, 0, Pipe("iiex:pipe-cast-straight-ud"));
    upright.Wall(1, 5, 0);

    Assert.Equal(1, Drawn(ground, 0, 5, 0).Count(s => s != null));
    Assert.Equal(1, Drawn(pair, 0, 5, 0).Count(s => s != null));
    Assert.Equal(1, Drawn(ceiling, 0, 5, 0).Count(s => s != null));
    Assert.Equal(1, Drawn(upright, 0, 5, 0).Count(s => s != null));
  }

  // Fails when a port facing a solid block does not carry its segment (mutant: the carried flag from port faces never set).
  [Fact]
  public void Run_EndingInAWall_CarriesTheEndAndLeavesItsNeighbourBare() {
    Cells cells = Row(3, 0, 1, 2);
    cells.Wall(0, 5, -1);

    Assert.Equal([null, null, "supportrollers"], Drawn(cells, 0, 5, 0));
  }

  // Fails when a cell's pick depends on where the run is read from or on the order the pipes went down
  // (mutant: the walk starts at the queried cell, not the lowest end).
  [Fact]
  public void Run_SixCellsWithABend_PicksTheSameFromEveryCellInEitherPlacingOrder() {
    (int, int, int, string)[] parts =
    [
      (-2, 5, 3, "iiex:pipe-cast-straight-we"),
      (-1, 5, 3, "iiex:pipe-cast-straight-we"),
      (0, 5, 3, "iiex:pipe-cast-bend-nw"),
      (0, 5, 2, "iiex:pipe-cast-straight-ns"),
      (0, 5, 1, "iiex:pipe-cast-straight-ns"),
      (0, 5, 0, "iiex:pipe-cast-straight-ns"),
    ];
    string?[] expected =
    [
      null,
      "supportrollers",
      null,
      null,
      "supportrollers",
      null,
    ];
    foreach (var order in new[] { parts, [.. parts.Reverse()] }) {
      Cells cells = NewCells();
      foreach (var (x, y, z, code) in order) {
        cells.Put(x, y, z, Pipe(code));
        cells.Floor(x, y, z);
      }
      foreach (var (x, y, z, _) in order)
        Assert.Equal(expected, Drawn(cells, x, y, z));
    }
  }

  // Fails when the walk stops at a segment that draws nothing and is not carried (mutant: the walk breaks there).
  [Fact]
  public void Run_SegmentWithNoSolidFace_DrawsNothingAndTheWalkGoesOn() {
    Cells cells = Row(5, 0, 4);

    Assert.Equal(
      ["supportrollers", null, null, null, "supportrollers"],
      Drawn(cells, 0, 5, 0)
    );
  }

  // Fails when the tee or the cross borrows the straight's supports (mutant: the type switch maps tjunction to StraightFrame).
  [Theory]
  [InlineData("iiex:pipe-cast-tjunction-wne")]
  [InlineData("iiex:pipe-cast-xjunction-nswe")]
  [InlineData("iiex:pipe-cast-corner-unw")]
  [InlineData("iiex:pipe-cast-junction-nsweud")]
  public void JunctionForms_AllFacesSolid_DrawNothing(string code) {
    Assert.Empty(Shapes(Pipe(code), BlockFacing.ALLFACES));
  }

  // Fails when a riveted straight draws no hanger under a ceiling (mutant: the tier check restored to cast only).
  [Fact]
  public void RivetedStraight_SolidAbove_DrawsTheHanger() {
    Assert.Equal(
      ["supporthanger"],
      Shapes(Pipe("iiex:pipe-riveted-straight-ns"), BlockFacing.UP)
    );
  }

  // Fails when a riveted straight on a floor draws other than the roller chair (mutant: the tier check restored to cast only).
  [Fact]
  public void RivetedStraight_SolidBelow_DrawsTheRollerChair() {
    Assert.Equal(
      ["supportrollers"],
      Shapes(Pipe("iiex:pipe-riveted-straight-we"), BlockFacing.DOWN)
    );
  }

  // Fails when the riveted vertical straight draws no bracket at a wall (mutant: the tier check restored to cast only).
  [Fact]
  public void RivetedUprightStraight_SolidWall_DrawsTheBracket() {
    Assert.Equal(
      ["supportbracket"],
      Shapes(Pipe("iiex:pipe-riveted-straight-ud"), BlockFacing.NORTH)
    );
  }

  // Fails when a riveted bend or fitting borrows the cast bend's frame (mutant: the bend row ignores the tier).
  [Theory]
  [InlineData("iiex:pipe-riveted-bend-nw")]
  [InlineData("iiex:pipe-riveted-tjunction-uns")]
  [InlineData("iiex:pipe-riveted-corner-unw")]
  public void RivetedBendsAndFittings_AllFacesSolid_DrawNothing(string code) {
    Assert.Empty(Shapes(Pipe(code), BlockFacing.ALLFACES));
  }

  // Fails when a riveted straight is joined to a cast one in a run (mutant: the joined test drops the tier match).
  [Fact]
  public void Run_RivetedBesideCast_AreTwoRuns() {
    Cells cells = NewCells();
    cells.Put(0, 5, 0, Pipe("iiex:pipe-riveted-straight-ns"));
    cells.Put(0, 5, 1, Pipe("iiex:pipe-cast-straight-ns"));
    cells.Floor(0, 5, 0);
    cells.Floor(0, 5, 1);

    Assert.Equal(["supportrollers"], Drawn(cells, 0, 5, 0));
    Assert.Equal(["supportrollers"], Drawn(cells, 0, 5, 1));
  }

  // Fails when a riveted run draws a support a cell instead of one under the middle (mutant: IsMember drops the riveted straight).
  [Fact]
  public void Run_ThreeRivetedStraightsOnTheGround_DrawOneChairUnderTheMiddle() {
    Cells cells = NewCells();
    for (int z = 0; z < 3; z++) {
      cells.Put(0, 5, z, Pipe("iiex:pipe-riveted-straight-ns"));
      cells.Floor(0, 5, z);
    }

    Assert.Equal([null, "supportrollers", null], Drawn(cells, 0, 5, 0));
  }

  // Fails when the shape rotation is turned in another order (mutant: Turn applies x, then y, then z).
  [Fact]
  public void Bends_SupportFacesAreTheFourFacesAcrossThePorts() {
    string[] orientations =
    [
      "nw",
      "se",
      "en",
      "ws",
      "un",
      "us",
      "uw",
      "ue",
      "dn",
      "ds",
      "dw",
      "de",
    ];
    foreach (string orientation in orientations) {
      Block bend = Pipe($"iiex:pipe-cast-bend-{orientation}");
      BlockFacing[] ports =
      [
        .. orientation.Select(c => BlockFacing.FromFirstLetter(c.ToString())),
      ];

      BlockFacing[] faces =
      [
        .. CastPipeSupports
          .For(bend, _ => true)
          .Select(s => s.Face)
          .OrderBy(f => f.Index),
      ];

      Assert.True(
        faces.Length == 4
          && faces.Distinct().Count() == 4
          && faces.All(f => !ports.Contains(f)),
        $"{orientation}: {string.Join(",", faces.Select(f => f.Code))}"
      );
    }
  }

  // Fails when the bend's up row draws the hanger of the straight or the east row the south bracket
  // (mutant: the bend frame's UP and EAST shapes swapped).
  [Fact]
  public void NwBend_DrawsItsOwnSupportShapes() {
    Block bend = Pipe("iiex:pipe-cast-bend-nw");

    Assert.Equal(["bendsupporthanger"], Shapes(bend, BlockFacing.UP));
    Assert.Equal(["bendsupportrollers"], Shapes(bend, BlockFacing.DOWN));
    Assert.Equal(["bendsupportbracketeast"], Shapes(bend, BlockFacing.EAST));
    Assert.Equal(["bendsupportbracketsouth"], Shapes(bend, BlockFacing.SOUTH));
    Assert.Empty(Shapes(bend, BlockFacing.NORTH, BlockFacing.WEST));
  }
}

/// <summary>What the chunk tesselator keeps for a cast pipe beside solid blocks: the supports join the pipe's own mesh,
/// follow the neighbour and point their reach at the solid face.</summary>
[Collection(ItemViewsCollection.Name)]
public class CastPipeSupportDrawTests(CastPipeSupportDrawTests.DrawWorld shared)
  : IClassFixture<CastPipeSupportDrawTests.DrawWorld> {
  /// <summary>One loaded game that tesselates, shared by every case; each case builds at an origin of its own.</summary>
  public sealed class DrawWorld : IDisposable {
    public TestWorld World { get; } = Load();

    private static TestWorld Load() {
      var world = new TestWorld { ClientTesselates = true };
      try {
        world.LoadAsGame([RepoPaths.Mod("iiex")]);
      } finally {
        ItemViewsCollection.Reseed();
      }
      return world;
    }

    public void Dispose() => World.Dispose();
  }

  private static int _row;

  /// <summary>A cell origin no other case in this class has used, 16 blocks along x from the last.</summary>
  private static BlockPos Origin() =>
    new(8 + 16 * System.Threading.Interlocked.Increment(ref _row), 8, 8);

  private (TestWorld World, BlockPos Pos) Standing(
    string code,
    BlockPos? at = null
  ) {
    TestWorld world = shared.World;
    BlockPos pos = at ?? Origin();
    Block block = CastPipeSupportTests.Oriented(
      world.World.GetBlock(new AssetLocation(code))
    );
    world.Place(
      pos,
      block,
      new IronIndustryExpanded.BlockNetworkPipe.BlockEntities.BlockEntityPipeSegment {
        Pos = pos,
        Block = block,
      }
    );
    world.Initialize(world.GetBlockEntity(pos)!);
    return (world, pos);
  }

  private static void Wall(TestWorld world, BlockPos pos, BlockFacing face) =>
    world.Place(
      pos.AddCopy(face),
      world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );

  // Fails when the bracket stands over the pipe of a passthrough (mutant: Meshes calls Picks without openAt).
  [Theory]
  [InlineData("we", 0)]
  [InlineData("ns", 1)]
  public void StraightBesideAPassthrough_DrawsABracketOnlyOnItsPlainFace(
    string orientation,
    int added
  ) {
    var (world, pos) = Standing("iiex:pipe-cast-straight-ns");
    int bare = DrawnCell.Of(world, pos).Meshes.Count;

    world.Place(
      pos.EastCopy(),
      CastPipeSupportTests.Oriented(
        world.World.GetBlock(
          new AssetLocation($"iiex:pipe-cast-passthrough-fire-{orientation}")
        )
      )
    );

    Assert.Equal(bare + added, DrawnCell.Of(world, pos).Meshes.Count);
  }

  // Fails when the entity pools no support mesh (mutant: the loop in BlockEntityPipeSegment.OnTesselation removed).
  [Fact]
  public void StraightBelowAStone_DrawsMoreThanItsOwnMesh() {
    var (world, pos) = Standing("iiex:pipe-cast-straight-ns");
    int bare = DrawnCell.Of(world, pos).Meshes.Count;

    Wall(world, pos, BlockFacing.UP);
    DrawnCell drawn = DrawnCell.Of(world, pos);

    Assert.Equal(bare + 1, drawn.Meshes.Count);
  }

  // Fails when a stone beside a we straight draws its bracket on the wrong side (mutant: Turn returns the face unturned).
  [Fact]
  public void WeStraightBesideAStone_ReachesTheStonesFace() {
    var (world, pos) = Standing("iiex:pipe-cast-straight-we");
    double bare = DrawnCell.Of(world, pos).Bounds!.MinZ;

    Wall(world, pos, BlockFacing.NORTH);
    DrawnCell drawn = DrawnCell.Of(world, pos);

    Assert.True(
      drawn.Bounds!.MinZ < bare - 0.1,
      $"{bare} -> {drawn.Bounds.MinZ}"
    );
  }

  // Fails when the solid test reads the neighbour's face away from the pipe (mutant: SideSolid[face.Index] in CastPipeSupports.Meshes).
  [Fact]
  public void StraightAboveAStoneSolidOnlyAway_DrawsNoSupport() {
    var (world, pos) = Standing("iiex:pipe-cast-straight-ns");
    int bare = DrawnCell.Of(world, pos).Meshes.Count;

    Wall(world, pos, BlockFacing.DOWN);
    world.GetBlock(pos.DownCopy()).SideSolid[BlockFacing.UP.Index] = false;

    Assert.Equal(bare, DrawnCell.Of(world, pos).Meshes.Count);
  }

  // Fails when the vertical straight's bracket does not reach the wall it stands against
  // (mutant: the ud frame emptied).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void UdStraightBesideAStone_ReachesTheStonesFace(string side) {
    BlockFacing wall = BlockFacing.FromCode(side);
    var (world, pos) = Standing("iiex:pipe-cast-straight-ud");
    Cuboidd bare = DrawnCell.Of(world, pos).Bounds!;

    Wall(world, pos, wall);
    Cuboidd drawn = DrawnCell.Of(world, pos).Bounds!;

    double reach =
      wall == BlockFacing.NORTH ? bare.MinZ - drawn.MinZ
      : wall == BlockFacing.SOUTH ? drawn.MaxZ - bare.MaxZ
      : wall == BlockFacing.WEST ? bare.MinX - drawn.MinX
      : drawn.MaxX - bare.MaxX;
    Assert.True(reach > 0.1, $"{side}: {reach}");
  }

  // Fails when a run across a chunk edge does not mark the other chunk for redraw once
  // (mutant: Announce returns before it queues the mark).
  [Fact]
  public void RunAcrossTwoChunks_MarksTheOtherChunkOnce() {
    var (world, pos) = Standing(
      "iiex:pipe-cast-straight-we",
      new BlockPos(30, 8, 100)
    );
    Block block = CastPipeSupportTests.Oriented(
      world.World.GetBlock(new AssetLocation("iiex:pipe-cast-straight-we"))
    );
    for (int x = 31; x <= 33; x++)
      world.Place(new BlockPos(x, 8, 100), block);
    int before = world.QueuedMainThreadTasks;

    DrawnCell.Of(world, pos);
    int first = world.QueuedMainThreadTasks;
    DrawnCell.Of(world, pos);

    Assert.Equal(
      (before + 1, before + 1),
      (first, world.QueuedMainThreadTasks)
    );
  }
}
