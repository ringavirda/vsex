using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Digs the pit the sand bed stands in, in a world of solid stone.</summary>
internal static class SandBedPit {
  internal static string SideOf(int dx, int dz) =>
    (dx, dz) switch {
      (0, 3) => "n",
      (-3, 0) => "e",
      (0, -3) => "s",
      _ => "w",
    };

  internal static Block Solid(TestWorld world, string code, int id) {
    Block block = TestBlocks.Configure(new Block(), code, id);
    block.SideSolid = new SmallBoolArray(0x3F);
    world.Register(block);
    return block;
  }

  internal static List<BlockPos> Cells(
    TestWorld world,
    string side,
    BlockPos origin
  ) {
    var block = (BlockSandCastingBed)
      world.World.GetBlock(new AssetLocation($"iiex:casting-sandbed-{side}"));
    return
    [
      .. block.PitCells.Select(c =>
      {
        Vec3i r = ExOrientation.RotateOffset(c, block.StructureAngle);
        return origin.AddCopy(r.X, r.Y, r.Z);
      }),
    ];
  }

  /// <summary>Stone over a 17 by 17 square, the footprint's cells left air.</summary>
  internal static List<BlockPos> Dig(
    TestWorld world,
    string side,
    BlockPos origin
  ) {
    Block stone = Solid(world, "game:rock-granite", 9090);
    for (int x = -8; x <= 8; x++)
      for (int z = -8; z <= 8; z++) {
        world.Place(origin.AddCopy(x, -1, z), stone);
        world.Place(origin.AddCopy(x, 0, z), stone);
      }
    List<BlockPos> cells = Cells(world, side, origin);
    foreach (BlockPos cell in cells)
      world.Place(cell, world.Air);
    return cells;
  }

  /// <summary>The blocks beside the footprint at its level that are not in it: the 20 wall cells.</summary>
  internal static List<BlockPos> Walls(List<BlockPos> cells) =>
    [
      .. cells
        .SelectMany(c => BlockFacing.HORIZONTALS.Select(f => c.AddCopy(f)))
        .Where(p => !cells.Contains(p))
        .Distinct(),
    ];
}

/// <summary>The sand casting bed's pit: where it places, what it refuses, and when a stood bed breaks.</summary>
[Collection("RccSettings")]
public class SandBedPitTests {
  private static readonly BlockPos Origin = SandBedBoxesTests.Origin;

  private static int Gap(BlockPos at) =>
    System.Math.Abs(at.X - Origin.X) + System.Math.Abs(at.Z - Origin.Z);

  private static (TestWorld World, TestPlayer Player, string Side) Stand(
    int dx,
    int dz
  ) {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Origin.X + 0.5 + dx,
      Origin.Y + 0.5,
      Origin.Z + 0.5 + dz
    );
    return (world, player, SandBedPit.SideOf(dx, dz));
  }

  private static bool TryPlace(
    TestWorld world,
    TestPlayer player,
    out string failure
  ) {
    var block = (BlockSandCastingBed)
      world.World.GetBlock(new AssetLocation("iiex:casting-sandbed-n"));
    failure = "";
    return block.TryPlaceBlock(
      world.World,
      player.Player,
      new ItemStack(block),
      new BlockSelection {
        Position = Origin.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      ref failure
    );
  }

  private static void AssertRefused(TestWorld world, TestPlayer player) {
    Assert.False(TryPlace(world, player, out string failure));
    Assert.Equal("iiex-castingbed-needpit", failure);
    Assert.Equal(0, world.GetBlock(Origin).Id);
    Assert.Null(world.GetBlockEntity(Origin));
  }

  // Fails when the pit form's cells in code drift from the cells of the layout file the block stands on.
  [Fact]
  public void The_pit_form_holds_the_cells_of_the_layout() {
    TestWorld world = SandBedBoxesTests.StandPlaced();
    var block = (BlockSandCastingBed)
      world.World.GetBlock(new AssetLocation("iiex:casting-sandbed-n"));

    Assert.Equal(
      block.PitCells.OrderBy(c => (c.X, c.Y, c.Z)),
      SandBedLayout.PitCells.OrderBy(c => (c.X, c.Y, c.Z))
    );
  }

  // Fails when the pit check ignores the placing side's turn, or refuses a pit that matches the footprint.
  [Theory]
  [InlineData(0, 3)]
  [InlineData(-3, 0)]
  [InlineData(0, -3)]
  [InlineData(3, 0)]
  public void A_bed_places_into_a_matching_pit(int dx, int dz) {
    var (world, player, side) = Stand(dx, dz);
    SandBedPit.Dig(world, side, Origin);

    Assert.True(TryPlace(world, player, out string failure), failure);
    Assert.Equal(side, world.GetBlock(Origin).Variant["side"]);
  }

  // Fails when the floor check is dropped: a pit with a hole under one cell still takes the bed.
  [Fact]
  public void A_missing_floor_cell_refuses_the_place() {
    var (world, player, side) = Stand(0, 3);
    List<BlockPos> cells = SandBedPit.Dig(world, side, Origin);
    world.Place(cells[7].DownCopy(), world.Air);

    AssertRefused(world, player);
  }

  // Fails when the wall check is dropped: a pit open at one side cell still takes the bed.
  [Fact]
  public void An_open_side_cell_refuses_the_place() {
    var (world, player, side) = Stand(0, 3);
    List<BlockPos> cells = SandBedPit.Dig(world, side, Origin);
    world.Place(SandBedPit.Walls(cells)[3], world.Air);

    AssertRefused(world, player);
  }

  // Fails when the clear-cell check is dropped: the bed's own refusal then answers notenoughspace.
  [Fact]
  public void A_filled_pit_cell_refuses_the_place_as_a_missing_pit() {
    var (world, player, side) = Stand(0, 3);
    List<BlockPos> cells = SandBedPit.Dig(world, side, Origin);
    world.Place(cells[^1], SandBedPit.Solid(world, "game:rock-granite", 9090));

    AssertRefused(world, player);
  }

  // Fails when the check reads the corner cells: the four blocks diagonal to the footprint are left open.
  [Fact]
  public void The_corner_cells_are_not_checked() {
    var (world, player, side) = Stand(0, 3);
    List<BlockPos> cells = SandBedPit.Dig(world, side, Origin);
    List<BlockPos> walls = SandBedPit.Walls(cells);
    int minX = cells.Min(c => c.X) - 1,
      maxX = cells.Max(c => c.X) + 1;
    int minZ = cells.Min(c => c.Z) - 1,
      maxZ = cells.Max(c => c.Z) + 1;
    BlockPos[] corners =
    [
      new(minX, Origin.Y, minZ),
      new(minX, Origin.Y, maxZ),
      new(maxX, Origin.Y, minZ),
      new(maxX, Origin.Y, maxZ),
    ];
    Assert.DoesNotContain(corners[0], walls);
    foreach (BlockPos corner in corners)
      world.Place(corner, world.Air);

    Assert.True(TryPlace(world, player, out string failure), failure);
  }

  // Fails when a molten canal in a wall cell is not counted as wall: the bed fed through a trench is refused.
  [Fact]
  public void A_canal_in_a_wall_cell_counts_as_wall() {
    var (world, player, side) = Stand(0, 3);
    List<BlockPos> cells = SandBedPit.Dig(world, side, Origin);
    Block canal = TestBlocks.Configure(
      new Block(),
      "iiex:molten-canal-straight-red-ns",
      9092
    );
    canal.SideSolid = new SmallBoolArray(0);
    BlockPos beside = SandBedPit.Walls(cells).First(w => Gap(w) == 1);
    world.Place(beside, canal);

    Assert.True(TryPlace(world, player, out string failure), failure);
  }

  // Fails when the bill changes: one stage paying all 24 sand, a block for each cell of the pit.
  [Fact]
  public void The_one_stage_pays_twenty_four_sand() {
    JToken properties = BlockSandCastingBed
      .Definitions("iiex")
      .Single()
      .ToJson()["entityBehaviors"]!.Single(b =>
      (string?)b["name"] == "ExRightClickConstructable"
    )["properties"]!;
    int[] paid =
    [
      .. ((JArray)properties["stages"]!).Select(s =>
        ((JArray)s["requireStacks"]!).Sum(r => (int)r["quantity"]!)
      ),
    ];

    Assert.Equal([24], paid);
    Assert.Equal(BlockSandCastingBed.SandPaid, paid[0]);
  }

  // Fails when the salvage ratio a loaded config registered for the process is not pinned to the full bill:
  // the broken bed then returns 19 of the 24 sand.
  private static TestWorld StandBuilt(out List<BlockPos> cells) {
    (
      (Dictionary<string, System.Func<float>>)
        typeof(ExRccSettings)
          .GetField(
            "_brokenDropsRatios",
            System.Reflection.BindingFlags.NonPublic
              | System.Reflection.BindingFlags.Static
          )!
          .GetValue(null)!
    ).Clear();
    ExRccSettings.ReplaceBrokenDropsRatio("iiex", () => 1f);
    var (world, _, side) = Stand(0, 3);
    world.RegisterItem(BlockEntitySandCastingBed.PigIronCode, 1500f);
    world.Register(
      TestBlocks.Configure(
        new Block(),
        "game:sand-andesite",
        9091,
        ("rock", "andesite")
      )
    );
    SandBedBoxesTests.PlaceBed(world, 0, 3);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        world.GetBlockEntity(Origin)!.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.StoredWildCards["rock"] = "andesite";
    cells = SandBedPit.Cells(world, side, Origin);
    return world;
  }

  private static void AssertBroken(TestWorld world) {
    Assert.Equal(0, world.GetBlock(Origin).Id);
    Assert.All(
      world.Drops,
      d => Assert.Equal("game:sand-andesite", d.Collectible.Code.ToString())
    );
    Assert.Equal(24, world.Drops.Sum(d => d.StackSize));
  }

  private static void Charge(TestWorld world) {
    BEBehaviorMoltenCell basin = world
      .GetBlockEntity(Origin)!
      .GetBehavior<BEBehaviorMoltenCell>()!;
    basin.PushMetalRaw(
      100,
      BlockEntitySandCastingBed.PigIronCode,
      1700f,
      world.World
    );
    basin.UpdateThermal(world.World);
    Assert.False(basin.Solidified);
  }

  // Fails when a wall cell beside a filler is not forwarded to the principal, or the principal does not break
  // the bed: the bed stays, or its sand and metal come out.
  [Fact]
  public void A_wall_cell_broken_beside_a_filler_breaks_the_bed_with_its_sand() {
    TestWorld world = StandBuilt(out List<BlockPos> cells);
    Charge(world);
    BlockPos wall = SandBedPit.Walls(cells).First(w => Gap(w) > 1);

    world.Place(wall, world.Air);
    world.NotifyNeighbours(wall);

    AssertBroken(world);
  }

  // Fails when the principal's own neighbour change does not check the pit.
  [Fact]
  public void A_wall_cell_broken_beside_the_principal_breaks_the_bed() {
    TestWorld world = StandBuilt(out List<BlockPos> cells);
    Charge(world);
    BlockPos wall = SandBedPit.Walls(cells).First(w => Gap(w) == 1);

    world.Place(wall, world.Air);
    world.NotifyNeighbours(wall);

    AssertBroken(world);
  }

  // Fails when the floor cells are not rechecked after the bed stands.
  [Fact]
  public void A_floor_cell_broken_under_the_bed_breaks_it() {
    TestWorld world = StandBuilt(out List<BlockPos> cells);
    Charge(world);
    BlockPos floor = cells[9].DownCopy();

    world.Place(floor, world.Air);
    world.NotifyNeighbours(floor);

    AssertBroken(world);
  }

  // Fails when a neighbour change breaks the bed whatever the pit holds.
  [Fact]
  public void A_neighbour_change_with_the_pit_whole_leaves_the_bed() {
    TestWorld world = StandBuilt(out List<BlockPos> cells);
    BlockPos wall = SandBedPit.Walls(cells)[0];

    world.NotifyNeighbours(wall);

    Assert.NotEqual(0, world.GetBlock(Origin).Id);
    Assert.Empty(world.Drops);
  }
}
