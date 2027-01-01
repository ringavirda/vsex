using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Patches;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Casting.CastMold;
using IronIndustryExpanded.Structures.CastIron;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Floor spills (<see cref="MoltenSpill"/>): liquid metal that leaves its holder puddles on any solid floor and is lost over
/// air or water; the puddle spreads over neighbouring floor cells, burns while hot and chisels into bits.
/// </summary>
public class MoltenSpillTests {
  private const string Iron = "game:ingot-iron";
  private const string Steel = "game:ingot-steel";
  private static readonly BlockPos Spot = new(16, 16, 16, 0);

  #region Rig

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem(Steel, 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    world.RegisterItem("game:metalbit-iron");
    SpillRig.Register(world);
    return world;
  }

  private static Block Floor(int id) => SpillRig.CastFloor(id);

  /// <summary>An iron floor under <paramref name="cells"/> offsets (x, z) from <see cref="Spot"/>.</summary>
  private static TestWorld WorldWithFloor(params (int X, int Z)[] cells) =>
    WorldWithFloorAt(1, Floor(961), cells);

  private static TestWorld WorldWithFloorAt(
    int depth,
    Block floor,
    params (int X, int Z)[] cells
  ) {
    TestWorld world = NewWorld();
    foreach ((int x, int z) in cells)
      world.Place(
        new BlockPos(Spot.X + x, Spot.Y - depth, Spot.Z + z, 0),
        floor
      );
    return world;
  }

  private static BEBehaviorMoltenCell? CellAt(TestWorld world, int x, int z) =>
    world
      .Accessor.GetBlockEntity(new BlockPos(Spot.X + x, Spot.Y, Spot.Z + z, 0))
      ?.GetBehavior<BEBehaviorMoltenCell>();

  private static int Pooled(TestWorld world, params (int X, int Z)[] cells) =>
    cells.Sum(c => CellAt(world, c.X, c.Z)?.CellAmount ?? 0);

  #endregion

  #region Puddle shape

  private static int MaskOf(TestWorld world, int x, int z) =>
    (
      (BlockEntityMoltenPuddle)
        world.Accessor.GetBlockEntity(
          new BlockPos(Spot.X + x, Spot.Y, Spot.Z + z, 0)
        )!
    ).Mask;

  [Fact]
  // Fails when a mask bit is swapped (east read as south), or Land leaves a filled cell's mask unread.
  public void A_placed_spread_gives_each_cell_the_mask_of_its_puddle_neighbours() {
    TestWorld world = WorldWithFloor((0, 0), (1, 0), (0, 1));

    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 230);

    Assert.Equal(2 | 4, MaskOf(world, 0, 0));
    Assert.Equal(8, MaskOf(world, 1, 0));
    Assert.Equal(1, MaskOf(world, 0, 1));
  }

  [Fact]
  // Fails when BlockMoltenPuddle.OnNeighbourBlockChange does not re-read the mask.
  public void A_neighbour_leaving_clears_its_bit() {
    TestWorld world = WorldWithFloor((0, 0), (1, 0), (0, 1));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 230);
    var block = (BlockMoltenPuddle)
      world.World.GetBlock(BlockMoltenPuddle.PuddleCode);
    var east = new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0);

    world.Accessor.SetBlock(0, east);
    block.OnNeighbourBlockChange(world.World, Spot, east);

    Assert.Equal(4, MaskOf(world, 0, 0));
  }

  [Theory]
  [InlineData(0, "none")]
  [InlineData(1, "n")]
  [InlineData(2, "e")]
  [InlineData(4, "s")]
  [InlineData(8, "w")]
  [InlineData(3, "ne")]
  [InlineData(6, "es")]
  [InlineData(12, "sw")]
  [InlineData(9, "nw")]
  [InlineData(5, "ns")]
  [InlineData(10, "ew")]
  [InlineData(7, "nes")]
  [InlineData(11, "new")]
  [InlineData(13, "nsw")]
  [InlineData(14, "esw")]
  [InlineData(15, "nesw")]
  // Fails when the bits map to letters in another order or a code is misspelt.
  public void A_mask_names_its_shape_file(int mask, string code) {
    Assert.Equal(code, PuddleShapes.CodeOf(mask));
  }

  // Fails when a read that found no file is held for the mask.
  [Fact]
  public void A_missing_mask_file_is_read_again() {
    const int mask = 10;
    Shape shipped = ShippedShape(mask)!.Shape;
    var api = Substitute.For<ICoreAPI>();
    var asset = Substitute.For<IAsset>();
    asset.ToObject<Shape>().ReturnsForAnyArgs(shipped);
    api.Assets.TryGet(PuddleShapes.PathOf(mask)).Returns((IAsset?)null, asset);

    Assert.Null(PuddleShapes.Get(api, mask));
    Assert.Same(shipped, PuddleShapes.Get(api, mask)!.Shape);
  }

  private static PuddleShapes.Entry? ShippedShape(int mask) {
    string file = System.IO.Path.Combine(
      System.AppContext.BaseDirectory,
      "assets",
      "iiex",
      "shapes",
      "molten",
      "puddle",
      $"puddle-{PuddleShapes.CodeOf(mask)}.json"
    );
    Assert.True(System.IO.File.Exists(file), $"shape asset not found: {file}");
    return PuddleShapes.Parse(
      Newtonsoft.Json.JsonConvert.DeserializeObject<Shape>(
        System.IO.File.ReadAllText(file)
      )!
    );
  }

  [Fact]
  // Fails when a mask's file is missing, lacks a level, or a level has no boxes.
  public void Every_mask_file_loads_with_six_levels() {
    for (int mask = 0; mask < 16; mask++) {
      PuddleShapes.Entry? entry = ShippedShape(mask);
      Assert.NotNull(entry);
      Assert.Equal(6, entry.Levels.Length);
      Assert.All(entry.Levels, boxes => Assert.NotEmpty(boxes));
    }
  }

  [Fact]
  // Fails when the bounds read the wrong level or axis: none L1 is x and z 5..11 and 1 px high, nesw fills the cell.
  public void The_drawn_box_bounds_the_level() {
    Cuboidf small = PuddleShapes.Bounds(ShippedShape(0)!.Levels[0]);
    Assert.Equal(5f / 16f, small.X1, 4);
    Assert.Equal(11f / 16f, small.X2, 4);
    Assert.Equal(5f / 16f, small.Z1, 4);
    Assert.Equal(11f / 16f, small.Z2, 4);
    Assert.Equal(0.0625f, small.Y2, 4);

    Cuboidf whole = PuddleShapes.Bounds(ShippedShape(15)!.Levels[5]);
    Assert.Equal(0f, whole.X1, 4);
    Assert.Equal(1f, whole.X2, 4);
    Assert.Equal(0f, whole.Z1, 4);
    Assert.Equal(1f, whole.Z2, 4);
  }

  [Fact]
  // Fails when a side flag is dropped or read from the wrong face: nesw fills the cell and closes all four sides.
  public void A_box_carries_the_side_faces_its_file_enables() {
    PuddleShapes.Entry whole = ShippedShape(15)!;
    Assert.Equal([15], whole.Sides[5]);
    for (int mask = 0; mask < 16; mask++) {
      PuddleShapes.Entry entry = ShippedShape(mask)!;
      for (int level = 0; level < 6; level++)
        Assert.Equal(entry.Levels[level].Length, entry.Sides[level].Length);
    }
  }

  [Fact]
  // Fails when the top sits off the 1 px surface, a bottom quad is added, or a side quad is skipped: a lone L1 is
  // one top and the file's side quads, all at y 0 or 1/16.
  public void A_level_mesh_is_a_flat_top_and_its_sides() {
    PuddleShapes.Entry entry = ShippedShape(0)!;
    MeshData mesh = PuddleMesh.Build(entry.Levels[0], entry.Sides[0], 0, 0);

    int quads = entry.Levels[0].Length;
    foreach (int sides in entry.Sides[0])
      quads += System.Numerics.BitOperations.PopCount((uint)sides);
    Assert.Equal(quads * 4, mesh.VerticesCount);
    Assert.Equal(quads * 6, mesh.IndicesCount);
    for (int i = 0; i < mesh.VerticesCount; i++)
      Assert.Contains(mesh.xyz[i * 3 + 1], new[] { 0f, 0.0625f });
  }

  [Fact]
  // Fails when a cell's uv turns or mirrors by anything but its world column: the top uv of two cells that share an
  // edge must meet at the same texture point on that edge, and a cell two columns on must map as the first.
  public void Neighbouring_cells_run_one_texture_over_their_shared_edge() {
    PuddleShapes.Entry entry = ShippedShape(15)!;
    float[] Top(int x, int z) =>
      PuddleMesh.Build(entry.Levels[5], entry.Sides[5], x, z).Uv[..8];

    foreach ((int x, int z) in new[] { (0, 0), (-1, 0), (7, 3), (-12, -9) }) {
      float[] cell = Top(x, z);
      float[] east = Top(x + 1, z);
      float[] south = Top(x, z + 1);
      // Corners 1 and 2 of the top quad lie on the east edge; corners 2 and 3 on the south edge.
      Assert.Equal(cell[2], east[0], 4);
      Assert.Equal(cell[4], east[6], 4);
      Assert.Equal(cell[5], south[3], 4);
      Assert.Equal(cell[7], south[1], 4);
      Assert.Equal(cell, Top(x + 2, z + 2));
    }
  }

  [Theory]
  [InlineData(0.25f, 0, 0.25f)]
  [InlineData(0.25f, 1, 0.75f)]
  [InlineData(0.25f, -1, 0.75f)]
  [InlineData(0.25f, 2, 0.25f)]
  // Fails when an odd cell does not run the texture backwards.
  public void An_odd_cell_folds_the_texture_coordinate(
    float local,
    int cell,
    float expected
  ) {
    Assert.Equal(expected, PuddleMesh.Fold(local, cell), 4);
  }

  [Theory]
  [InlineData(0f, 1)]
  [InlineData(0.16f, 1)]
  [InlineData(0.17f, 2)]
  [InlineData(0.5f, 4)]
  [InlineData(0.99f, 6)]
  [InlineData(1f, 6)]
  // Fails when level 6 is not also taken at a full cell, or a boundary moves.
  public void A_fill_ratio_picks_its_level(float ratio, int level) {
    Assert.Equal(level, PuddleShapes.LevelOf(ratio));
  }

  #endregion

  #region Floors

  private static Block Of(
    string code,
    EnumBlockMaterial material,
    int id,
    string? floor = null
  ) {
    Block block = TestBlocks.Configure(
      new Block { BlockMaterial = material },
      code,
      id
    );
    if (floor != null)
      block.Attributes = new JsonObject(
        new JObject { [MoltenSpill.FloorAttribute] = floor }
      );
    return block;
  }

  [Theory]
  [InlineData("test:floor", EnumBlockMaterial.Metal, SpillFloor.Cast, "cast")]
  [InlineData("test:floor", EnumBlockMaterial.Metal, SpillFloor.Cast, "Cast")]
  [InlineData("test:floor", EnumBlockMaterial.Wood, SpillFloor.Brick, "brick")]
  [InlineData("test:floor", EnumBlockMaterial.Metal, SpillFloor.Sand, "sand")]
  [InlineData("test:floor", EnumBlockMaterial.Metal, SpillFloor.Brick, "tin")]
  [InlineData("iiex:castiron-floor", EnumBlockMaterial.Metal, SpillFloor.Brick)]
  [InlineData(
    "iiex:mpenergy-breastwheel-free",
    EnumBlockMaterial.Metal,
    SpillFloor.Brick
  )]
  [InlineData("game:sand-granite", EnumBlockMaterial.Sand, SpillFloor.Sand)]
  [InlineData(
    "game:gravel-granite",
    EnumBlockMaterial.Gravel,
    SpillFloor.Gravel
  )]
  [InlineData("game:rock-granite", EnumBlockMaterial.Stone, SpillFloor.Stone)]
  [InlineData("game:ore-iron", EnumBlockMaterial.Ore, SpillFloor.Stone)]
  [InlineData(
    "game:claybricks-red",
    EnumBlockMaterial.Ceramic,
    SpillFloor.Brick
  )]
  [InlineData("game:planks-oak", EnumBlockMaterial.Wood, SpillFloor.Burnt)]
  [InlineData("game:cloth-linen", EnumBlockMaterial.Cloth, SpillFloor.Burnt)]
  [InlineData("game:soil-medium", EnumBlockMaterial.Soil, SpillFloor.Soil)]
  // Fails when a material maps to another kind (mutant: Metal dropped from the brick floor, an iron block then lands as soil), or
  // the attribute is not read, is read by its case, or names no kind and is still taken.
  public void A_block_is_the_floor_its_attribute_or_material_makes(
    string code,
    EnumBlockMaterial material,
    SpillFloor floor,
    string? named = null
  ) {
    Block block = Of(code, material, 970, named);

    Assert.Equal(floor, MoltenSpill.FloorOf(block));
    Assert.True(MoltenSpill.IsCatchingFloor(block));
  }

  [Theory]
  [InlineData("castiron-floor", SpillFloor.Cast)]
  [InlineData("furnace", SpillFloor.Brick)]
  // Fails when a shipped definition loses its spillFloor attribute, either hand of the blower included.
  public void A_shipped_block_names_its_floor(string code, SpillFloor floor) {
    ExBlockDef[] defs =
    [
      .. StructuralDefinitions
        .Definitions("iiex")
        .Concat(BlockTwinTubMPBlower.Definitions("iiex"))
        .Where(d => (string?)d.ToJson()["code"] == code),
    ];

    Assert.NotEmpty(defs);
    Assert.All(
      defs,
      def => {
        Block block = Of("test:floor", EnumBlockMaterial.Soil, 970);
        block.Attributes = new JsonObject(def.ToJson()["attributes"]!);

        Assert.Equal(floor, MoltenSpill.FloorOf(block));
      }
    );
  }

  [Fact]
  // Fails when air, water, a replaceable block or a block with no solid top counts as a floor.
  public void Air_water_replaceable_and_non_solid_blocks_are_no_floor() {
    Block water = Of("game:water-still-7", EnumBlockMaterial.Water, 971);
    water.MatterState = EnumMatterState.Liquid;
    Block grass = Of("game:tallgrass-short", EnumBlockMaterial.Plant, 972);
    grass.Replaceable = 6500;
    Block carpet = Of("game:carpet-red", EnumBlockMaterial.Cloth, 973);
    carpet.SideSolid = new SmallBoolArray(0);

    Assert.Equal(SpillFloor.None, MoltenSpill.FloorOf(null));
    Assert.Equal(
      SpillFloor.None,
      MoltenSpill.FloorOf(Of("game:air", EnumBlockMaterial.Air, 0))
    );
    Assert.Equal(SpillFloor.None, MoltenSpill.FloorOf(water));
    Assert.Equal(SpillFloor.None, MoltenSpill.FloorOf(grass));
    Assert.Equal(SpillFloor.None, MoltenSpill.FloorOf(carpet));
    Assert.False(MoltenSpill.IsCatchingFloor(null));
  }

  // Fails when a spill on a block of iron yields less than one on brick (mutant: Metal dropped from the brick floor).
  [Fact]
  public void A_spill_on_iron_yields_what_one_on_brick_does() {
    Block iron = Of(
      "iiex:mpenergy-breastwheel-free",
      EnumBlockMaterial.Metal,
      971
    );
    Block brick = Of("game:claybricks-red", EnumBlockMaterial.Ceramic, 972);

    Assert.Equal(
      MoltenSpill.YieldOf(MoltenSpill.FloorOf(brick)),
      MoltenSpill.YieldOf(MoltenSpill.FloorOf(iron))
    );
  }

  [Theory]
  [InlineData(SpillFloor.Cast, 1f)]
  [InlineData(SpillFloor.Sand, 1f)]
  [InlineData(SpillFloor.Stone, 0.75f)]
  [InlineData(SpillFloor.Brick, 0.75f)]
  [InlineData(SpillFloor.Gravel, 0.25f)]
  [InlineData(SpillFloor.Soil, 0.25f)]
  [InlineData(SpillFloor.Burnt, 0.25f)]
  [InlineData(SpillFloor.None, 0f)]
  // Fails when a kind reads another kind's config value.
  public void Each_floor_gives_back_its_share(SpillFloor floor, float share) {
    Assert.Equal(share, MoltenSpill.YieldOf(floor));
  }

  [Theory]
  [InlineData("test:floor", EnumBlockMaterial.Metal, 20, "cast")]
  [InlineData("game:sand-granite", EnumBlockMaterial.Sand, 20)]
  [InlineData("game:rock-granite", EnumBlockMaterial.Stone, 15)]
  [InlineData("game:claybricks-red", EnumBlockMaterial.Ceramic, 15)]
  [InlineData("game:gravel-granite", EnumBlockMaterial.Gravel, 5)]
  [InlineData("game:soil-medium", EnumBlockMaterial.Soil, 5)]
  [InlineData("game:planks-oak", EnumBlockMaterial.Wood, 5)]
  // Fails when a spill keeps the stone share whatever the floor, or the share is read from the floor at the break and not at the landing.
  public void A_puddle_breaks_into_the_share_of_the_floor_it_landed_on(
    string code,
    EnumBlockMaterial material,
    int bits,
    string? named = null
  ) {
    TestWorld world = WorldWithFloorAt(
      1,
      Of(code, material, 970, named),
      (0, 0)
    );
    MoltenSpill.Land(world.World, Spot, Iron, 300f, 100);
    BlockEntityMoltenPuddle puddle = Puddle(world);
    puddle.Cell!.UpdateThermal(world.World);
    world.Accessor.SetBlock(0, new BlockPos(Spot.X, Spot.Y - 1, Spot.Z, 0));

    ItemStack? drop = ((IChiselableMolten)puddle).ChiselOut();

    Assert.Equal(bits, drop!.StackSize);
  }

  [Fact]
  // Fails when a floor that burns loses the spill, or the puddle is placed without the fire.
  public void A_spill_over_wood_puddles_and_sets_the_next_floor_cell_alight() {
    Block planks = Of("game:planks-oak", EnumBlockMaterial.Wood, 970);
    TestWorld world = WorldWithFloorAt(1, planks, (0, 0), (1, 0));

    int landed = MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);

    Assert.Equal(60, landed);
    Assert.Equal(60, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(
      SpillRig.FireId,
      world.GetBlock(new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0)).Id
    );
  }

  [Fact]
  // Fails when a full puddle over a floor that burns, taking nothing, sets a fire again.
  public void A_full_puddle_that_takes_nothing_is_not_lit_again() {
    Block planks = Of("game:planks-oak", EnumBlockMaterial.Wood, 970);
    TestWorld world = WorldWithFloorAt(1, planks, (0, 0), (1, 0), (-1, 0));
    var east = new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0);
    var west = new BlockPos(Spot.X - 1, Spot.Y, Spot.Z, 0);
    MoltenSpill.Land(
      world.World,
      Spot,
      Iron,
      1450f,
      BlockMoltenPuddle.CellCapacity
    );
    Assert.Equal(SpillRig.FireId, world.GetBlock(east).Id);
    world.Accessor.SetBlock(0, east);

    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 10);

    Assert.Equal(10, CellAt(world, 1, 0)!.CellAmount);
    Assert.Equal(0, world.GetBlock(west).Id);
  }

  [Fact]
  // Fails when the fire is set beside a spill on stone, or beside a wooden floor cell only because the spill was on wood.
  public void A_spill_over_stone_sets_nothing_alight() {
    Block stone = Of("game:rock-granite", EnumBlockMaterial.Stone, 970);
    TestWorld world = WorldWithFloorAt(1, stone, (0, 0), (1, 0));

    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);

    Assert.Equal(
      0,
      world.GetBlock(new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0)).Id
    );
  }

  [Fact]
  // Fails when the timber twin tub blower is read as a wooden floor: a spill on it then sets a fire or yields less than on brick.
  public void A_spill_beside_the_twin_tub_blower_lights_nothing_and_yields_as_on_brick() {
    Block blower = Of(
      "iiex:furnace-twintubblower-n",
      EnumBlockMaterial.Wood,
      970,
      "brick"
    );
    TestWorld world = WorldWithFloorAt(1, blower, (0, 0), (1, 0));

    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);

    Assert.Equal(
      0,
      world.GetBlock(new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0)).Id
    );
    Assert.Equal(SpillFloor.Brick, MoltenSpill.FloorOf(blower));
    Assert.Equal(
      MoltenSpill.YieldOf(SpillFloor.Brick),
      MoltenSpill.YieldOf(MoltenSpill.FloorOf(blower))
    );
  }

  [Fact]
  // Fails when the fire is set in a cell whose own floor does not burn.
  public void A_fire_is_set_only_over_a_floor_that_burns() {
    TestWorld world = WorldWithFloor();
    world.Place(
      new BlockPos(Spot.X, Spot.Y - 1, Spot.Z, 0),
      Of("game:planks-oak", EnumBlockMaterial.Wood, 970)
    );
    world.Place(
      new BlockPos(Spot.X + 1, Spot.Y - 1, Spot.Z, 0),
      Of("game:rock-granite", EnumBlockMaterial.Stone, 971)
    );

    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);

    Assert.Equal(
      0,
      world.GetBlock(new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0)).Id
    );
  }

  [Fact]
  // Fails when a spill over soil or any other solid floor is lost.
  public void A_spill_over_soil_is_kept() {
    TestWorld world = WorldWithFloorAt(
      1,
      Of("game:soil-medium", EnumBlockMaterial.Soil, 970),
      (0, 0)
    );

    Assert.Equal(60, MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60));
  }

  [Fact]
  // Fails when a spill over water, or over nothing, lands.
  public void A_spill_over_air_or_water_is_lost() {
    TestWorld world = NewWorld();
    Assert.Equal(0, MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60));

    Block water = Of("game:water-still-7", EnumBlockMaterial.Water, 971);
    water.MatterState = EnumMatterState.Liquid;
    world.Place(new BlockPos(Spot.X, Spot.Y - 1, Spot.Z, 0), water);
    Assert.Equal(0, MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60));
    Assert.Equal(0, world.GetBlock(Spot).Id);
  }

  [Fact]
  // Fails when slag lands as the metal puddle, or metal as the slag heap.
  public void Slag_lands_as_a_heap_and_metal_as_a_puddle() {
    TestWorld world = WorldWithFloor((0, 0), (1, 0));

    MoltenSpill.Land(world.World, Spot, "game:ingot-slag", 1300f, 60);
    MoltenSpill.Land(
      world.World,
      new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0),
      Iron,
      1450f,
      60
    );

    Assert.Equal(SpillRig.HeapId, world.GetBlock(Spot).Id);
    Assert.Equal(60, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(
      SpillRig.PuddleId,
      world.GetBlock(new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0)).Id
    );
  }

  [Fact]
  // Fails when slag spills into a puddle of metal, or a heap takes metal.
  public void A_heap_and_a_puddle_take_none_of_each_other() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 30);

    Assert.Equal(
      0,
      MoltenSpill.Land(world.World, Spot, "game:ingot-slag", 1300f, 30)
    );
    Assert.Equal(30, CellAt(world, 0, 0)!.CellAmount);
  }

  [Fact]
  // Fails when a spill stops at a puddle that takes none of it and the cells round it are never queued.
  public void Slag_on_an_iron_puddle_lands_in_the_cells_round_it() {
    TestWorld world = WorldWithFloor((0, 0), (1, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 30);

    int landed = MoltenSpill.Land(
      world.World,
      Spot,
      "game:ingot-slag",
      1300f,
      30
    );

    Assert.Equal(30, landed);
    Assert.Equal(30, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal("game:ingot-iron", CellAt(world, 0, 0)!.CellMetalType);
    Assert.Equal(30, CellAt(world, 1, 0)!.CellAmount);
    Assert.Equal("game:ingot-slag", CellAt(world, 1, 0)!.CellMetalType);
  }

  [Fact]
  // Fails when a holder of iron with slag over it gives only its iron to the floor: the slag charge is dropped.
  public void Breaking_a_holder_of_liquid_iron_under_slag_spills_both() {
    TestWorld world = NewWorld();
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      70
    );
    var be = new BlockEntityStructureFiller();
    world.Place(Spot, filler, be);
    world.Attach(be);
    var cell = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(cell);
    cell.ConfigureFromFiller(
      null,
      null,
      new JsonObject(JToken.Parse("{ \"capacity\": 100 }"))
    );
    cell.RunIn(60, Iron, 1500f, world.World);
    cell.RunIn(40, "game:ingot-slag", 1500f, world.World);

    var charges = MoltenSpill.LiquidAt(world.World, [Spot]);

    Assert.Equal(
      [("game:ingot-iron", 60), ("game:ingot-slag", 40)],
      charges
        .Select(c => (c.Charge.Metal, c.Charge.Units))
        .OrderBy(c => c.Metal)
    );
  }

  [Fact]
  // Fails when a heap joins the shape of a puddle beside it, or a puddle of a heap.
  public void A_heap_does_not_join_a_puddle() {
    TestWorld world = WorldWithFloor((0, 0), (1, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 30);
    MoltenSpill.Land(
      world.World,
      new BlockPos(Spot.X + 1, Spot.Y, Spot.Z, 0),
      "game:ingot-slag",
      1300f,
      30
    );

    Assert.Equal(0, MaskOf(world, 0, 0));
    Assert.Equal(0, MaskOf(world, 1, 0));
  }

  [Fact]
  // Fails when the fall stops short of the floor.
  public void A_stream_falls_through_open_cells_to_the_floor() {
    TestWorld world = WorldWithFloorAt(3, Floor(961), (0, 0));

    BlockPos? cell = MoltenSpill.FallCell(world.Accessor, Spot);

    Assert.Equal(Spot.Y - 2, cell!.Y);
  }

  [Fact]
  // Fails when the fall has no limit.
  public void A_stream_falls_at_most_the_fall_limit() {
    TestWorld world = WorldWithFloorAt(30, Floor(961), (0, 0));

    BlockPos? cell = MoltenSpill.FallCell(world.Accessor, Spot);

    Assert.Equal(Spot.Y - MoltenSpill.MaxFall, cell!.Y);
  }

  [Fact]
  // Fails when a stream entering a solid block lands in it.
  public void A_stream_entering_a_solid_block_lands_nowhere() {
    TestWorld world = WorldWithFloor((0, 0));
    world.Place(Spot, Floor(962));

    Assert.Null(MoltenSpill.FallCell(world.Accessor, Spot));
  }

  [Fact]
  // Fails when a stream falls past a puddle into the floor's own cell.
  public void A_stream_stops_on_a_puddle_it_meets() {
    TestWorld world = WorldWithFloorAt(3, Floor(961), (0, 0));
    var puddleAt = new BlockPos(Spot.X, Spot.Y - 2, Spot.Z, 0);
    MoltenSpill.Land(world.World, puddleAt, Iron, 1450f, 30);

    BlockPos? cell = MoltenSpill.FallCell(world.Accessor, Spot);

    Assert.Equal(puddleAt.Y, cell!.Y);
  }

  [Fact]
  // Fails when a stream falls on through a puddle whose floor has gone, into the open cell under it.
  public void A_stream_stops_on_a_puddle_with_open_air_under_it() {
    TestWorld world = WorldWithFloorAt(3, Floor(961), (0, 0));
    var puddleAt = new BlockPos(Spot.X, Spot.Y - 2, Spot.Z, 0);
    MoltenSpill.Land(world.World, puddleAt, Iron, 1450f, 30);
    world.Accessor.SetBlock(0, puddleAt.DownCopy());

    BlockPos? cell = MoltenSpill.FallCell(world.Accessor, Spot);

    Assert.Equal(puddleAt.Y, cell!.Y);
  }

  #endregion

  #region Land

  [Fact]
  // Fails when Land puddles without an iron floor under the spill point, or ignores the metal.
  public void A_spill_over_an_iron_floor_puddles_with_its_metal_and_heat() {
    TestWorld world = WorldWithFloor((0, 0));

    int landed = MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);

    BEBehaviorMoltenCell cell = CellAt(world, 0, 0)!;
    Assert.Equal(60, landed);
    Assert.Equal(60, cell.CellAmount);
    Assert.Equal(Iron, cell.CellMetalType);
    Assert.Equal(1450f, cell.CellTemperature, 1);
  }

  [Fact]
  // Fails when the floor check is skipped or reads the spill cell itself instead of the one under it.
  public void A_spill_over_a_floor_beside_the_spill_cell_is_lost() {
    TestWorld world = WorldWithFloor((2, 0));

    int landed = MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);

    Assert.Equal(0, landed);
    Assert.Equal(0, world.GetBlock(Spot).Id);
  }

  [Fact]
  // Fails when a spill replaces a solid block instead of being lost.
  public void A_spill_into_a_solid_block_is_lost() {
    TestWorld world = WorldWithFloor((0, 0));
    Block stone = TestBlocks.Configure(new Block(), "game:rock-granite", 971);
    world.Place(Spot, stone);

    Assert.Equal(0, MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60));
    Assert.Equal(971, world.GetBlock(Spot).Id);
  }

  [Fact]
  // Fails when the cell is not capped at its capacity, or the overflow does not spread to floor neighbours.
  public void A_charge_over_one_cell_spreads_over_neighbouring_floor_cells() {
    TestWorld world = WorldWithFloor((0, 0), (1, 0), (0, 1), (5, 5));

    int landed = MoltenSpill.Land(world.World, Spot, Iron, 1450f, 230);

    Assert.Equal(230, landed);
    Assert.Equal(
      BlockMoltenPuddle.CellCapacity,
      CellAt(world, 0, 0)!.CellAmount
    );
    Assert.Equal(230, Pooled(world, (0, 0), (1, 0), (0, 1)));
    Assert.Null(CellAt(world, 5, 5));
  }

  [Fact]
  // Fails when the spread crosses a cell with no iron floor under it.
  public void The_spread_stops_at_a_cell_with_no_floor() {
    TestWorld world = WorldWithFloor((0, 0), (2, 0));

    int landed = MoltenSpill.Land(world.World, Spot, Iron, 1450f, 250);

    Assert.Equal(BlockMoltenPuddle.CellCapacity, landed);
    Assert.Null(CellAt(world, 1, 0));
    Assert.Null(CellAt(world, 2, 0));
  }

  [Fact]
  // Fails when the cap on visited cells is removed: a large charge then covers the whole floor.
  public void A_spill_covers_at_most_the_cell_cap() {
    var cells = new List<(int, int)>();
    for (int x = 0; x < 8; x++)
      for (int z = 0; z < 8; z++)
        cells.Add((x, z));
    TestWorld world = WorldWithFloor([.. cells]);

    int landed = MoltenSpill.Land(world.World, Spot, Iron, 1450f, 100_000);

    Assert.Equal(MoltenSpill.MaxCells * BlockMoltenPuddle.CellCapacity, landed);
  }

  [Fact]
  // Fails when the walls of a pit count against the cell cap: the spill then stops with open cells left.
  public void A_spill_in_a_walled_pit_fills_every_cell() {
    var ground = new List<(int X, int Z)>();
    for (int x = -1; x <= 2; x++)
      for (int z = -5; z <= 1; z++)
        ground.Add((x, z));
    List<(int X, int Z)> pit = ground.FindAll(c =>
      c is { X: 0 or 1, Z: <= 0 and >= -4 }
    );
    TestWorld world = WorldWithFloor([.. ground]);
    Block wall = TestBlocks.Configure(new Block(), "game:rock-granite", 971);
    foreach ((int x, int z) in ground.Except(pit))
      world.Place(new BlockPos(Spot.X + x, Spot.Y, Spot.Z + z, 0), wall);

    int landed = MoltenSpill.Land(world.World, Spot, Iron, 1450f, 1366);

    Assert.All(
      pit,
      c =>
        Assert.Equal(
          BlockMoltenPuddle.CellCapacity,
          CellAt(world, c.X, c.Z)?.CellAmount
        )
    );
    Assert.Equal(pit.Count * BlockMoltenPuddle.CellCapacity, landed);
  }

  [Fact]
  // Fails when a puddle of another metal accepts the spill.
  public void A_puddle_of_another_metal_takes_none() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 40);

    int landed = MoltenSpill.Land(world.World, Spot, Steel, 1450f, 40);

    Assert.Equal(0, landed);
    Assert.Equal(40, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(Iron, CellAt(world, 0, 0)!.CellMetalType);
  }

  [Fact]
  // Fails when a second spill of the same metal replaces the puddle instead of adding to it.
  public void A_second_spill_adds_to_the_puddle() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 40);

    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 30);

    Assert.Equal(70, CellAt(world, 0, 0)!.CellAmount);
  }

  [Fact]
  // Fails when FeetCell reads the floor cell as the feet cell.
  public void Feet_that_round_into_the_floor_stand_one_cell_up() {
    TestWorld world = WorldWithFloor((0, 0));
    var pos = new EntityPos(Spot.X + 0.5, Spot.Y - 0.0001, Spot.Z + 0.5);

    BlockPos feet = MoltenSpill.FeetCell(world.World, pos);

    Assert.Equal(Spot.Y, feet.Y);
  }

  #endregion

  #region Hand spill

  private static ItemStack LiquidMold(TestWorld world, int units, int id) {
    var block = TestBlocks.Configure(
      new BlockCastMold(),
      "iiex:casting-mold-ingot",
      id,
      ("tooltype", "plate")
    );
    world.Register(block);
    var stack = new ItemStack(block);
    MoltenContents.Write(
      stack,
      MoltenContents.MoldUnitsKey,
      MoltenMetal.CreateStack(world.World, Iron, 1550f)!,
      units
    );
    return stack;
  }

  [Fact]
  // Fails when SpillIfMolten drops the metal instead of landing it at the feet it is given.
  public void A_hand_spill_over_an_iron_floor_puddles_at_the_feet() {
    TestWorld world = WorldWithFloor((0, 0));
    ItemStack mold = LiquidMold(world, 20, 3130);

    bool spilled = MoltenMoldSpill.SpillIfMolten(
      new DummySlot(mold),
      world.World,
      null,
      Spot
    );

    Assert.True(spilled);
    Assert.Equal(20, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(1550f, CellAt(world, 0, 0)!.CellTemperature, 1);
  }

  [Fact]
  // Fails when a spill with no feet cell (or a floor-less one) still makes a puddle.
  public void A_hand_spill_beside_the_floor_is_lost() {
    TestWorld world = WorldWithFloor((0, 0));
    ItemStack mold = LiquidMold(world, 20, 3131);

    MoltenMoldSpill.SpillIfMolten(
      new DummySlot(mold),
      world.World,
      null,
      new BlockPos(Spot.X + 3, Spot.Y, Spot.Z, 0)
    );

    Assert.Null(CellAt(world, 3, 0));
    Assert.Null(CellAt(world, 0, 0));
  }

  private static void MoldTick(TestWorld world, TestPlayer player) {
    player.Entity.Alive.Returns(true);
    world.Api.World.AllOnlinePlayers.Returns([player.ServerPlayer!]);
    typeof(IronIndustryExpandedModSystem)
      .GetMethod(
        "OnMoldServerTick",
        System.Reflection.BindingFlags.NonPublic
          | System.Reflection.BindingFlags.Static
      )!
      .Invoke(null, [world.Api]);
  }

  private static TestPlayer PlayerAt(TestWorld world, double x, double z) {
    TestPlayer player = world.Player("walker");
    player.Entity.Pos.SetPos(Spot.X + x, Spot.Y, Spot.Z + z);
    return player;
  }

  [Fact]
  // Fails when OnAfterActiveSlotChanged passes no feet cell: the mould left in the slot then spills nowhere.
  public void A_mould_left_by_a_slot_change_puddles_under_the_players_feet() {
    TestWorld world = WorldWithFloor((0, 0));
    IronIndustryExpandedModSystem.RegisterSlotSpill(world.Api);
    TestPlayer player = PlayerAt(world, 0.5, 0.5);
    player.Hold(LiquidMold(world, 20, 3132));

    player.Select(1);

    Assert.Equal(20, CellAt(world, 0, 0)!.CellAmount);
  }

  [Fact]
  // Fails when the hotbar tick passes no feet cell: a mould in an inactive slot then spills nowhere.
  public void A_mould_in_an_inactive_slot_puddles_under_the_players_feet_on_the_tick() {
    TestWorld world = WorldWithFloor((0, 0));
    TestPlayer player = PlayerAt(world, 0.5, 0.5);
    player.Hotbar[1].Itemstack = LiquidMold(world, 20, 3133);
    player.ServerPlayer!.InventoryManager.InventoriesOrdered.Returns(
      new List<InventoryBase> { player.Hotbar }
    );

    MoldTick(world, player);

    Assert.Equal(20, CellAt(world, 0, 0)!.CellAmount);
  }

  [Fact]
  // Fails when MoldRackSpillPatch passes no feet cell: a mould set on the rack then spills nowhere.
  public void A_mould_set_on_a_rack_puddles_under_the_players_feet() {
    TestWorld world = WorldWithFloor((0, 0));
    TestPlayer player = PlayerAt(world, 0.5, 0.5);

    SetMouldOnRack(world, player);

    Assert.Equal(20, CellAt(world, 0, 0)!.CellAmount);
  }

  #endregion

  #region Breaking a holder

  private static BEBehaviorMoltenCell PlaceCastingCell(
    TestWorld world,
    Block block
  ) {
    ReflectionHelpers.SetField(block, "api", world.Api);
    block.OnLoaded(world.Api);
    var be = new BlockEntitySandCastingCell();
    world.Place(Spot, block, be);
    world.Attach(be);
    var cell = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(cell);
    cell.ConfigureFromFiller(null, null, new JsonObject(JToken.Parse("{}")));
    return cell;
  }

  [Fact]
  // Fails when BlockSandCastingSmallFlask.OnBlockBroken does not land the liquid it held.
  public void A_casting_cell_broken_with_liquid_puddles_on_the_floor() {
    TestWorld world = WorldWithFloor((0, 0));
    var block = TestBlocks.Configure(
      new BlockSandCastingSmallFlask(),
      "iiex:casting-smallflask-n",
      140,
      ("side", "n")
    );
    PlaceCastingCell(world, block).PushMetalRaw(50, Iron, 1450f, world.World);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    block.OnBlockBroken(world.World, Spot, player.Player);

    Assert.Equal(50, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(
      BlockMoltenPuddle.PuddleCode.ToString(),
      world.GetBlock(Spot).Code.ToString()
    );
  }

  [Fact]
  // Fails when a refused break lands the liquid a second time or sizzles (mutant: the BlockBreak.Stands line of
  // BlockMoltenPuddle out, or its sizzle ahead of the base call).
  public void A_refused_break_leaves_a_liquid_puddle_as_it_was() {
    TestWorld world = WorldWithFloor((0, 0), (1, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 50);
    Assert.False(CellAt(world, 0, 0)!.Solidified);
    Block puddle = world.GetBlock(Spot);
    var refusal = new BreakRefusal(puddle);
    puddle.BlockBehaviors = [refusal];
    puddle.CollectibleBehaviors = [.. puddle.BlockBehaviors];
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    int Sounds() =>
      world
        .World.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "PlaySoundAt");
    int before = Sounds();

    puddle.OnBlockBroken(world.World, Spot, player.Player);

    Assert.Equal(1, refusal.Asked);
    Assert.Equal(before, Sounds());
    Assert.Empty(world.Drops);
    Assert.Equal(50, Pooled(world, (0, 0), (1, 0)));

    puddle.BlockBehaviors = [];
    puddle.CollectibleBehaviors = [.. puddle.BlockBehaviors];
    puddle.OnBlockBroken(world.World, Spot, player.Player);

    Assert.True(Sounds() > before);
    Assert.Equal(50, Pooled(world, (0, 0), (1, 0)));
  }

  [Fact]
  // Fails when a solidified cell spills when broken.
  public void A_casting_cell_broken_with_solid_metal_leaves_no_puddle() {
    TestWorld world = WorldWithFloor((0, 0));
    var block = TestBlocks.Configure(
      new BlockSandCastingSmallFlask(),
      "iiex:casting-smallflask-n",
      140,
      ("side", "n")
    );
    BEBehaviorMoltenCell cell = PlaceCastingCell(world, block);
    cell.PushMetalRaw(50, Iron, 300f, world.World);
    cell.UpdateThermal(world.World);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    block.OnBlockBroken(world.World, Spot, player.Player);

    Assert.Null(CellAt(world, 0, 0));
  }

  private static BEBehaviorMoltenCell AddCell(BlockEntity be) {
    var cell = new BEBehaviorMoltenCell(be);
    be.Behaviors.Add(cell);
    cell.ConfigureFromFiller(null, null, new JsonObject(JToken.Parse("{}")));
    return cell;
  }

  private static BlockMoltenCanal PlaceFilledCanal(TestWorld world) {
    world.RegisterNetwork("molten", sys => new MoltenNetwork(sys));
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:moltencanal-straight-ns",
      141,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    var be = new BlockEntityMoltenCanal { Pos = Spot, Block = block };
    world.Place(Spot, block, be);
    world.Attach(be);
    world.AddNode(Spot, "molten");
    be.PushMetal(
      30,
      new ItemStack(world.World.GetItem(new AssetLocation(Iron)), 1),
      world.World
    );
    return block;
  }

  private static BlockSandCastingBed Bed() {
    var block = TestBlocks.Configure(
      new BlockSandCastingBed(),
      "iiex:casting-sandbed-cream-n",
      143,
      ("brick", "cream"),
      ("side", "north")
    );
    block.Attributes = new JsonObject(
      (JObject)
        DefinitionLayouts.Resolved(
          BlockSandCastingBed.Definitions("iiex").Single()
        )["attributes"]!
    );
    return block;
  }

  private static void SetMouldOnRack(TestWorld world, TestPlayer player) {
    var rackPos = new BlockPos(Spot.X + 3, Spot.Y, Spot.Z, 0);
    var rack = new BlockEntityMoldRack();
    rack.Inventory.LateInitialize("moldrack-0", world.Api);
    rack.Inventory[0].Itemstack = LiquidMold(world, 20, 3134);
    world.Place(
      rackPos,
      TestBlocks.Configure(new Block(), "game:moldrack-n", 3135),
      rack
    );
    world.Attach(rack);

    MoldRackSpillPatch.Postfix(
      world.World,
      player.Player,
      new BlockSelection { Position = rackPos }
    );
  }

  private static void BreakAtSpot(TestWorld world, Block block) =>
    BreakAt(world, block, Spot);

  private static void BreakAt(TestWorld world, Block block, BlockPos at) {
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    ReflectionHelpers.SetField(block, "api", world.Api);
    block.OnBlockBroken(world.World, at, player.Player);
  }

  private static void AssertSizzle(TestWorld world, bool played) {
    var calls = world
      .World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt)
        && Equals(c.GetArguments()[0], ExSounds.Sizzle)
      );
    Assert.Equal(played ? 1 : 0, calls);
  }

  private static void RegisterFiller(TestWorld world) {
    var filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      81
    );
    ReflectionHelpers.SetField(filler, "api", world.Api);
    world.Register(filler);
  }

  [Fact]
  // Fails when BlockMoltenCanal.OnBlockBroken does not land the liquid it held, or stops sizzling over it.
  public void A_canal_broken_with_liquid_puddles_on_the_floor() {
    TestWorld world = WorldWithFloor((0, 0));
    BlockMoltenCanal block = PlaceFilledCanal(world);

    BreakAtSpot(world, block);

    Assert.Equal(30, CellAt(world, 0, 0)!.CellAmount);
    AssertSizzle(world, true);
  }

  // A holder of liquid iron over a wooden floor: its cell, and the cell its metal lands in.
  private static (TestWorld World, BlockPos At, BlockPos Lands) HolderOverWood(
    string holder
  ) {
    TestWorld world;
    switch (holder) {
      case "bed": {
        BlockSandCastingBed bed = Bed();
        world = MegastructureWorld(bed, out _);
        SpillRig.LayPlanks(world, Spot);
        world.Place(Spot.DownCopy(), SpillRig.Planks(970));
        var be = new BlockEntitySandCastingBed();
        world.Place(Spot, bed, be);
        world.Attach(be);
        AddCell(be).PushMetalRaw(50, Iron, 1450f, world.World);
        return (world, Spot, Spot);
      }
      case "long flask": {
        BlockSandCastingLongFlask flask = LongFlask();
        BlockPos pit = Spot.DownCopy();
        world = MegastructureWorld(flask, out _, 2);
        SpillRig.LayPlanks(world, pit);
        world.Place(pit.DownCopy(), SpillRig.Planks(970));
        var be = new BlockEntitySandCastingLongFlask();
        world.Place(Spot, flask, be);
        world.Attach(be);
        AddCell(be).PushMetalRaw(50, Iron, 1450f, world.World);
        return (world, Spot, pit);
      }
      case "sand station": {
        world = NewWorld();
        RegisterFiller(world);
        SpillRig.LayPlanks(world, Spot);
        var station = TestBlocks.Configure(
          new BlockSandStation(),
          "test:station-n",
          144,
          ("side", "n")
        );
        station.Attributes = new JsonObject(
          JToken.Parse("""{ "sandStation": { "station": "test:boxflask" } }""")
        );
        var be = new BlockEntitySandStation();
        world.Place(Spot, station, be);
        world.Attach(be);
        AddCell(be).PushMetalRaw(50, Iron, 1450f, world.World);
        return (world, Spot, Spot);
      }
      case "slope runner": {
        world = SlopeRunnerTests.Stand();
        BlockPos at = SlopeRunnerTests
          .PlaceRunner(world, out _, out _)
          .Pos.Copy();
        SpillRig.LayPlanks(world, at);
        world
          .GetBlockEntity(at)!
          .GetBehavior<BEBehaviorMoltenCell>()!
          .PushMetalRaw(50, Iron, 1450f, world.World);
        return (world, at, at);
      }
      case "ladle support": {
        world = LadleSupportTests.Stand();
        LadleSupportTests.Attach(world, BlockFacing.WEST);
        BlockPos foot = LadleSupportTests.Column(BlockFacing.WEST, 2);
        SpillRig.LayPlanks(world, foot);
        world.Place(foot.DownCopy(), SpillRig.Planks(970));
        LadleSupportTests
          .Support(world, BlockFacing.WEST)
          .Launder!.PushMetalRaw(50, Iron, 1600f, world.World);
        return (world, LadleSupportTests.Column(BlockFacing.WEST), foot);
      }
      case "shank ladle": {
        world = ShankLadleTests.SlagWorld();
        BlockEntityShankLadle ladle = ShankLadleTests.Placed(world).Be;
        SpillRig.LayPlanks(world, ladle.Pos);
        ShankLadleTests.Offer(world, ladle, Iron, 50, 1550f);
        ShankLadleTests.Offer(world, ladle, ShankLadleTests.Slag, 50, 1550f);
        Assert.Equal(50, ladle.SlagUnits);
        return (world, ladle.Pos, ladle.Pos);
      }
      case "tap": {
        world = MoltenCanalTapTests.SlagWorld();
        BlockEntityMoltenCanalTap tap = MoltenCanalTapTests.PlacedTap(world).Be;
        SpillRig.LayPlanks(world, tap.Pos);
        tap.AddMold(MoltenCanalTapTests.ToolMold(world, "anvil"));
        MoltenCanalTapTests.Run(world, tap, Iron, 20, 1550f);
        MoltenCanalTapTests.Run(
          world,
          tap,
          MoltenCanalTapTests.Slag,
          10,
          1550f
        );
        Assert.True(tap.IsRuined);
        return (world, tap.Pos, tap.Pos);
      }
      case "hearth": {
        (world, var furnace) = HearthWindowTests.Rig(false);
        // Under a puddle's fill for each cell, so the one broken leaves the floor beside it bare.
        furnace.Pool.AddLiquid(
          PoolMaterial.Iron,
          furnace.PoolCells.Count * (BlockMoltenPuddle.CellCapacity - 10),
          1600f
        );
        furnace.SyncPool();
        // A window with a free cell beside it, where the fire can stand.
        BlockPos window = furnace.PoolCells.First(cell =>
          BlockFacing.HORIZONTALS.Any(face =>
            world.GetBlock(cell.AddCopy(face)).Id == 0
          )
        );
        SpillRig.LayPlanks(world, window);
        world.Place(window.DownCopy(), SpillRig.Planks(970));
        return (world, window, window);
      }
    }
    world = NewWorld();
    SpillRig.LayPlanks(world, Spot);
    if (holder == "flask")
      PlaceCastingCell(
          world,
          TestBlocks.Configure(
            new BlockSandCastingSmallFlask(),
            "iiex:casting-smallflask-n",
            140,
            ("side", "n")
          )
        )
        .PushMetalRaw(50, Iron, 1450f, world.World);
    else if (holder == "canal")
      PlaceFilledCanal(world);
    else {
      world.Accessor.SetBlock(SpillRig.PuddleId, Spot);
      Puddle(world).Cell!.PushMetalRaw(50, Iron, 1450f, world.World);
    }
    return (world, Spot, Spot);
  }

  // Fails when a broken holder's fire is not laid to who broke it (mutant: OnBlockBroken of the named block lands for
  // nobody).
  [Theory]
  [InlineData("flask")]
  [InlineData("canal")]
  [InlineData("bed")]
  [InlineData("puddle")]
  [InlineData("long flask")]
  [InlineData("sand station")]
  [InlineData("slope runner")]
  [InlineData("ladle support")]
  [InlineData("shank ladle")]
  [InlineData("tap")]
  [InlineData("hearth")]
  public void A_holder_broken_over_wood_burns_in_the_breakers_name(
    string holder
  ) {
    var (world, at, lands) = HolderOverWood(holder);

    BreakAt(world, world.GetBlock(at), at);

    Assert.Equal(["breaker"], SpillRig.FireStarters(world, lands).Distinct());
  }

  // Fails when a mould spilled out of the hand's slot burns for nobody (mutants: OnAfterActiveSlotChanged or
  // SpillMoltenMolds of IronIndustryExpandedModSystem passes no uid).
  [Theory]
  [InlineData("slot change")]
  [InlineData("own inventory")]
  [InlineData("opened inventory")]
  public void A_mould_let_go_over_wood_burns_in_the_players_name(string by) {
    TestWorld world = NewWorld();
    SpillRig.LayPlanks(world, Spot);
    TestPlayer player = PlayerAt(world, 0.5, 0.5);
    player.Player.PlayerUID.Returns("carrier");
    ItemStack mold = LiquidMold(world, 20, 3136);

    if (by == "slot change") {
      IronIndustryExpandedModSystem.RegisterSlotSpill(world.Api);
      player.Hold(mold);
      player.Select(1);
    } else {
      bool opened = by == "opened inventory";
      InventoryGeneric chest = TestInventory.Of(world, 1, "chest-1");
      (opened ? chest[0] : player.Hotbar[1]).Itemstack = mold;
      IPlayerInventoryManager bags = player.ServerPlayer!.InventoryManager;
      bags.OpenInventory(chest);
      List<InventoryBase> own = opened ? [] : [player.Hotbar];
      bags.InventoriesOrdered.Returns(own);
      MoldTick(world, player);
    }

    Assert.Equal("carrier", SpillRig.FireStarter(world, Spot));
  }

  // Fails when MoldRackSpillPatch lands a mould's metal for nobody.
  [Fact]
  public void A_mould_set_on_a_rack_over_wood_burns_in_the_players_name() {
    TestWorld world = NewWorld();
    SpillRig.LayPlanks(world, Spot);
    TestPlayer player = PlayerAt(world, 0.5, 0.5);
    player.Player.PlayerUID.Returns("racker");

    SetMouldOnRack(world, player);

    Assert.Equal("racker", SpillRig.FireStarter(world, Spot));
  }

  [Fact]
  // Fails when BlockMoltenCanal.OnBlockBroken sizzles over an empty canal.
  public void A_canal_broken_empty_leaves_no_puddle() {
    TestWorld world = WorldWithFloor((0, 0));
    world.RegisterNetwork("molten", sys => new MoltenNetwork(sys));
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:moltencanal-straight-ns",
      141,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    var be = new BlockEntityMoltenCanal { Pos = Spot, Block = block };
    world.Place(Spot, block, be);
    world.Attach(be);
    world.AddNode(Spot, "molten");

    BreakAtSpot(world, block);

    Assert.Null(CellAt(world, 0, 0));
    AssertSizzle(world, false);
  }

  private static void PutFillerCell(TestWorld world, BlockPos pos, int units) {
    var be = new BlockEntityStructureFiller();
    world.Place(
      pos,
      world.World.GetBlock(new AssetLocation("exlib:structurefiller")),
      be
    );
    world.Attach(be);
    AddCell(be).PushMetalRaw(units, Iron, 1450f, world.World);
  }

  private static TestWorld MegastructureWorld(
    BlockFilledMegastructure block,
    out (int X, int Z) filler,
    int floorDepth = 1,
    Block? floor = null
  ) {
    FillerCell first = StructureFillers
      .FootprintCells(block, Spot, block.StructureAngle)
      .First();
    filler = (first.Pos.X - Spot.X, first.Pos.Z - Spot.Z);
    TestWorld world = WorldWithFloorAt(
      floorDepth,
      floor ?? Floor(961),
      (0, 0),
      filler
    );
    RegisterFiller(world);
    ReflectionHelpers.SetField(block, "api", world.Api);
    PutFillerCell(world, first.Pos, 40);
    return world;
  }

  private static BlockSandCastingLongFlask LongFlask() {
    var block = TestBlocks.Configure(
      new BlockSandCastingLongFlask(),
      "iiex:casting-longflask-fire-n",
      142,
      ("brick", "fire"),
      ("side", "n")
    );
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

  private static BlockPos LongFlaskFarCell(BlockSandCastingLongFlask block) =>
    StructureFillers
      .FootprintCells(block, Spot, block.StructureAngle)
      .Select(f => f.Pos)
      .Where(p => p.Y == Spot.Y)
      .MaxBy(p =>
        System.Math.Abs(p.X - Spot.X) + System.Math.Abs(p.Z - Spot.Z)
      )!;

  private static BEBehaviorMoltenCell? PitCellAt(
    TestWorld world,
    int x,
    int z
  ) =>
    world
      .Accessor.GetBlockEntity(
        new BlockPos(Spot.X + x, Spot.Y - 1, Spot.Z + z, 0)
      )
      ?.GetBehavior<BEBehaviorMoltenCell>();

  private static TestWorld BrokenLongFlask(Block floor, out BlockPos far) {
    BlockSandCastingLongFlask block = LongFlask();
    TestWorld world = MegastructureWorld(block, out _, 2, floor);
    far = LongFlaskFarCell(block);
    world.Place(far.AddCopy(0, -2, 0), floor);
    PutFillerCell(world, far, 30);
    var be = new BlockEntitySandCastingLongFlask();
    world.Place(Spot, block, be);
    world.Attach(be);
    AddCell(be).PushMetalRaw(50, Iron, 1450f, world.World);

    BreakAtSpot(world, block);
    return world;
  }

  [Fact]
  // Fails when BlockSandCastingLongFlask.OnBlockBroken lands the liquid of its cells from their own course instead of the lowest one, so none reaches the floor under the pit.
  public void A_long_flask_broken_over_iron_puddles_its_units_under_the_pit() {
    TestWorld world = BrokenLongFlask(Floor(962), out BlockPos far);

    Assert.Equal(50, PitCellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(
      30,
      PitCellAt(world, far.X - Spot.X, far.Z - Spot.Z)!.CellAmount
    );
    Assert.Null(CellAt(world, 0, 0));
  }

  [Fact]
  // Fails when BlockSandCastingLongFlask.OnBlockBroken puddles the liquid only over an iron floor.
  public void A_long_flask_broken_over_granite_puddles_its_units_under_the_pit() {
    Block granite = Of("game:rock-granite", EnumBlockMaterial.Stone, 963);
    TestWorld world = BrokenLongFlask(granite, out BlockPos far);

    Assert.Equal(50, PitCellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(
      30,
      PitCellAt(world, far.X - Spot.X, far.Z - Spot.Z)!.CellAmount
    );
  }

  [Fact]
  // Fails when BlockSandCastingBed.OnBlockBroken does not land the liquid of its own cell or of its filler's.
  public void A_bed_broken_with_liquid_puddles_both_cells_on_the_floor() {
    BlockSandCastingBed block = Bed();
    TestWorld world = MegastructureWorld(block, out var filler);
    var be = new BlockEntitySandCastingBed();
    world.Place(Spot, block, be);
    world.Attach(be);
    AddCell(be).PushMetalRaw(50, Iron, 1450f, world.World);

    BreakAtSpot(world, block);

    Assert.Equal(50, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(40, CellAt(world, filler.X, filler.Z)!.CellAmount);
  }

  #endregion

  #region The puddle

  private static BlockEntityMoltenPuddle Puddle(TestWorld world) =>
    world.Accessor.GetBlockEntity<BlockEntityMoltenPuddle>(Spot);

  private static Entity Standing(
    TestWorld world,
    double x,
    double y,
    double z,
    bool alive = true
  ) {
    var entity = Substitute.For<Entity>();
    entity.Alive.Returns(alive);
    entity.OnGround = true;
    entity.World = world.World;
    entity.Pos.SetPos(x, y, z);
    return entity;
  }

  [Fact]
  // Fails when a hot puddle does not burn the player standing in it, or burns a dead or distant one.
  public void A_hot_puddle_burns_only_the_living_who_stand_in_it() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 40);
    Entity inside = Standing(world, Spot.X + 0.5, Spot.Y, Spot.Z + 0.5);
    Entity dead = Standing(
      world,
      Spot.X + 0.5,
      Spot.Y,
      Spot.Z + 0.5,
      alive: false
    );
    Entity beside = Standing(world, Spot.X + 1.5, Spot.Y, Spot.Z + 0.5);

    int burned = Puddle(world).Burn([inside, dead, beside]);

    Assert.Equal(1, burned);
    inside.Received(1).ReceiveDamage(Arg.Any<DamageSource>(), 1f);
    dead.DidNotReceive()
      .ReceiveDamage(Arg.Any<DamageSource>(), Arg.Any<float>());
    beside
      .DidNotReceive()
      .ReceiveDamage(Arg.Any<DamageSource>(), Arg.Any<float>());
  }

  [Fact]
  // Fails when the burn ignores the temperature threshold.
  public void A_cool_puddle_does_not_burn() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 150f, 40);
    Entity inside = Standing(world, Spot.X + 0.5, Spot.Y, Spot.Z + 0.5);

    Assert.Equal(0, Puddle(world).Burn([inside]));
  }

  [Fact]
  // Fails when the puddle deals its damage itself and not through MoltenBurn: a second burn 200 ms later also hits.
  public void A_puddle_burns_a_standing_player_once_a_second() {
    TestWorld world = WorldWithFloor((0, 0));
    long ms = 0;
    world.World.ElapsedMilliseconds.Returns(_ => ms);
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 40);
    Entity inside = Standing(world, Spot.X + 0.5, Spot.Y, Spot.Z + 0.5);

    Assert.Equal(1, Puddle(world).Burn([inside]));
    ms = 200;
    Assert.Equal(0, Puddle(world).Burn([inside]));
    ms = 1200;
    Assert.Equal(1, Puddle(world).Burn([inside]));
  }

  [Fact]
  // Fails when the chisel returns less than the cast floor's whole share, or leaves the block.
  public void A_hard_puddle_chisels_into_the_yield_share_in_bits() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 300f, 80);
    BlockEntityMoltenPuddle puddle = Puddle(world);
    puddle.Cell!.UpdateThermal(world.World);
    var chisel = (IChiselableMolten)puddle;
    Assert.True(chisel.HasChiselableContent);
    Assert.True(chisel.CanChiselOut);

    ItemStack? drop = chisel.ChiselOut();

    Assert.Equal("game:metalbit-iron", drop!.Collectible.Code.ToString());
    Assert.Equal(16, drop.StackSize);
    Assert.Equal(0, world.GetBlock(Spot).Id);
  }

  [Fact]
  // Fails when a solid but hot puddle can be chiselled.
  public void A_hot_solid_puddle_cannot_be_chiselled_yet() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1000f, 80);
    BlockEntityMoltenPuddle puddle = Puddle(world);
    puddle.Cell!.UpdateThermal(world.World);
    var chisel = (IChiselableMolten)puddle;

    Assert.True(chisel.HasChiselableContent);
    Assert.False(chisel.CanChiselOut);
  }

  private static ItemStack Tool(string code, EnumTool tool) =>
    new(
      new Item {
        Code = new AssetLocation(code),
        Tool = tool,
        StorageFlags =
          EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand,
      }
    );

  private static TestPlayer ChiselPlayer(TestWorld world) {
    TestPlayer player = world.Player("chiseller");
    player.GameMode = EnumGameMode.Creative;
    player.Hold(Tool("game:chisel-iron", EnumTool.Chisel));
    player.HoldOffHand(Tool("game:hammer-iron", EnumTool.Hammer));
    return player;
  }

  private static void Interact(TestWorld world, IPlayer player) =>
    world
      .GetBlock(Spot)
      .OnBlockInteractStart(
        world.World,
        player,
        new BlockSelection { Position = Spot.Copy() }
      );

  [Fact]
  // Fails when OnBlockInteractStart skips MoltenChisel.TryChisel or hands it a target other than the puddle.
  public void Chisel_and_hammer_on_a_hard_puddle_give_bits_and_clear_the_cell() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 300f, 80);
    Puddle(world).Cell!.UpdateThermal(world.World);
    TestPlayer player = ChiselPlayer(world);

    Interact(world, player.Player);

    ItemStack bits = Assert.Single(
      player
        .Hotbar.Select(s => s.Itemstack)
        .Where(s => s?.Collectible.Code.Path == "metalbit-iron")
    )!;
    Assert.Equal(16, bits.StackSize);
    Assert.Equal(0, world.GetBlock(Spot).Id);
  }

  [Fact]
  // Fails when a hot puddle is chiselled, or the blocked chisel stops reporting iiex-canaltoohot.
  public void Chisel_and_hammer_on_a_hot_puddle_refuse_with_canaltoohot() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1000f, 80);
    Puddle(world).Cell!.UpdateThermal(world.World);
    TestPlayer player = ChiselPlayer(world);

    Interact(world, player.ServerPlayer!);

    player
      .ServerPlayer!.Received(1)
      .SendIngameError(
        "iiex-canaltoohot",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
    Assert.Equal(
      BlockMoltenPuddle.PuddleCode.ToString(),
      world.GetBlock(Spot).Code.ToString()
    );
  }

  [Fact]
  // Fails when breaking a hardened puddle drops nothing.
  public void A_hard_puddle_broken_by_hand_drops_its_bits() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 300f, 80);
    Puddle(world).Cell!.UpdateThermal(world.World);

    ItemStack[] drops = world.GetBlock(Spot).GetDrops(world.World, Spot, null);

    Assert.Equal(16, Assert.Single(drops).StackSize);
  }

  [Fact]
  // Fails when a liquid puddle broken by hand loses its metal instead of puddling again.
  public void A_liquid_puddle_broken_by_hand_puddles_again() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);

    BreakAtSpot(world, world.GetBlock(Spot));

    Assert.Equal(60, CellAt(world, 0, 0)!.CellAmount);
    Assert.Empty(world.GetBlock(Spot).GetDrops(world.World, Spot, null));
  }

  [Fact]
  // Fails when the puddle's CanBreakOut reads the hardened threshold: the hot set puddle is claimed by neither hook.
  public void A_crowbar_breaks_a_hot_set_puddle_out_in_bits() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1000f, 80);
    Puddle(world).Cell!.UpdateThermal(world.World);
    var chisel = (IChiselableMolten)Puddle(world);
    Assert.True(chisel.CanBreakOut);
    Assert.False(chisel.CanChiselOut);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    ItemStack crowbar = CrowbarTool.In(world);

    Assert.True(player.Interact(Spot, crowbar, seconds: 1f));

    (ItemStack drop, _) = Assert.Single(world.Spawns);
    Assert.Equal("game:metalbit-iron", drop.Collectible.Code.ToString());
    Assert.Equal(16, drop.StackSize);
    Assert.Equal(0, world.GetBlock(Spot).Id);
    Assert.Equal(CrowbarTool.Durability - 1, CrowbarTool.Remaining(crowbar));
  }

  [Fact]
  // Fails when the puddle's CanBreakOut claims liquid content: no refusal is sent and the hold breaks the liquid puddle out in bits.
  public void A_crowbar_hold_on_a_liquid_puddle_breaks_nothing() {
    TestWorld world = WorldWithFloor((0, 0));
    MoltenSpill.Land(world.World, Spot, Iron, 1450f, 60);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    ItemStack crowbar = CrowbarTool.In(world);

    player.Interact(Spot, crowbar, seconds: 1f);

    Assert.Equal(1, CrowbarTool.Refusals(player));
    Assert.Empty(world.Spawns);
    Assert.Equal(60, CellAt(world, 0, 0)!.CellAmount);
    Assert.Equal(CrowbarTool.Durability, CrowbarTool.Remaining(crowbar));
  }

  private BlockEntityMoltenCanal HotSetCanal(
    TestWorld world,
    float temperature = 1000f,
    bool solidified = true
  ) {
    world.RegisterNetwork("molten", sys => new MoltenNetwork(sys));
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:moltencanal-straight-ns",
      141,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    var be = new BlockEntityMoltenCanal { Pos = Spot, Block = block };
    world.Place(Spot, block, be);
    world.Attach(be);
    world.AddNode(Spot, "molten");
    var tree = new TreeAttribute();
    tree.SetInt("cellAmount", 30);
    tree.SetString("cellMetalType", Iron);
    tree.SetFloat("cellTemperature", temperature);
    tree.SetBool("solidified", solidified);
    be.FromTreeAttributes(tree, world.World);
    return be;
  }

  [Fact]
  // Fails when the canal's CanBreakOut or ChiselOut keeps the hardened gate, or the block drops its Step or Stop override.
  public void A_crowbar_breaks_a_hot_set_canal_out() {
    TestWorld world = WorldWithFloor((0, 0));
    BlockEntityMoltenCanal be = HotSetCanal(world);
    var chisel = (IChiselableMolten)be;
    Assert.True(chisel.CanBreakOut);
    Assert.False(chisel.CanChiselOut);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    ItemStack crowbar = CrowbarTool.In(world);

    Assert.True(player.Interact(Spot, crowbar, seconds: 1f));

    (ItemStack drop, _) = Assert.Single(world.Spawns);
    Assert.Equal("game:metalbit-iron", drop.Collectible.Code.ToString());
    Assert.Equal(0, be.CellAmount);
    Assert.False(be.Solidified);
  }

  [Fact]
  // Fails when the skull line is gated on the server-only metal stack: a cell rebuilt from its tree shows the chisel-ready line.
  public void A_hot_set_canal_reads_as_a_skull_without_the_server_metal_stack() {
    TestWorld world = WorldWithFloor((0, 0));
    BlockEntityMoltenCanal be = HotSetCanal(world);
    var info = new System.Text.StringBuilder();

    be.GetBlockInfo(world.Player("looker").Player, info);

    Assert.Contains("canal-skull", info.ToString());
    Assert.DoesNotContain("canal-solidified", info.ToString());
  }

  [Fact]
  // Fails when a hardened canal prints a second line after the solid reading.
  public void A_hardened_canal_prints_the_solid_reading_alone() {
    TestWorld world = WorldWithFloor((0, 0));
    BlockEntityMoltenCanal be = HotSetCanal(world, temperature: 20f);
    var info = new System.Text.StringBuilder();

    be.GetBlockInfo(world.Player("looker").Player, info);

    string line = Assert.Single(
      info.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
    );
    Assert.Contains("canal-solidified", line);
  }

  // Fails when a cold canal prints a figure (mutant: that line's temperature back to ExMeasure).
  [Theory]
  [InlineData(false, "iiex:canal-content2", 4)]
  [InlineData(true, "iiex:canal-solidified", 3)]
  public void A_cold_canal_reads_cold_and_no_figure(
    bool set,
    string key,
    int at
  ) {
    TestLang.Init();
    TestWorld world = WorldWithFloor((0, 0));
    BlockEntityMoltenCanal be = HotSetCanal(world, 15f, set);
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(
      world.Player("looker").Player,
      new System.Text.StringBuilder()
    );

    TestLang
      .Service.Received()
      .Get(
        key,
        Arg.Is<object[]>(a => (string)a[at] == "exlib:metalstate-cold")
      );
  }

  // Fails when a cold puddle prints a figure (mutant: the temperature back to ExMeasure).
  [Fact]
  public void A_cold_puddle_reads_cold_and_no_figure() {
    TestLang.Init();
    TestWorld world = WorldWithFloor((0, 0));
    world.World.BlockAccessor.SetBlock(SpillRig.PuddleId, Spot);
    var be = (BlockEntityMoltenPuddle)world.GetBlockEntity(Spot)!;
    be.GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(10, Iron, 15f, world.World);
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(
      world.Player("looker").Player,
      new System.Text.StringBuilder()
    );

    TestLang
      .Service.Received()
      .Get(
        "iiex:canal-content2",
        Arg.Is<object[]>(a => (string)a[4] == "exlib:metalstate-cold")
      );
  }

  #endregion
}
