using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The canal plate: a face latch on a level cell that closes one joint through the position-aware
/// connector test, fitted by hand with a hammer and drawn out with tongs, on blocks stood up from the shipped
/// definitions.</summary>
[Collection(HarmonyCollection.Name)]
public class MoltenPlateTests {
  private const int X = 64;
  private const int Y = 16;
  private const int Z = 70;
  private const string Iron = "game:ingot-iron";

  private static readonly BlockPos North = new(X, Y, Z - 1);
  private static readonly BlockPos Mid = new(X, Y, Z);
  private static readonly BlockPos South = new(X, Y, Z + 1);

  private sealed record Rig(
    TestWorld World,
    TestPlayer Player,
    ItemStack Plate
  );

  private static BlockEntityMoltenCanal Cell(Rig rig, BlockPos pos) =>
    (BlockEntityMoltenCanal)rig.World.GetBlockEntity(pos)!;

  private static ItemStack Tool(string code, EnumTool tool) =>
    new(
      new Item {
        Code = new AssetLocation(code),
        Tool = tool,
        Durability = 100,
        StorageFlags =
          EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand,
      }
    );

  /// <summary>Three straight cells in a line, north to south, joined into one network; the player holds two plates with a hammer in the off hand.</summary>
  private static Rig Stand(int cells = 3, string plateCode = "iiex:canalplate") {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterItem(Iron, 1500f);
    Item cast = world.RegisterItem("iiex:canalplate");
    Item forged = world.RegisterItem("iiex:canalplateforged");
    Item plate = plateCode == "iiex:canalplate" ? cast : forged;
    foreach (ExBlockDef def in BlockMoltenCanal.Definitions("iiex"))
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (variant.Code.Contains("-red-", StringComparison.Ordinal))
          world.DefineBlock(def, variant);

    foreach (BlockPos pos in new[] { North, Mid, South }.Take(cells)) {
      var be = new BlockEntityMoltenCanal();
      world.Place(
        pos,
        world.World.GetBlock(
          new AssetLocation("iiex:molten-canal-straight-red-ns")
        ),
        be
      );
      world.Initialize(be);
    }

    TestPlayer player = world.Player("plater");
    player.GameMode = EnumGameMode.Survival;
    player.HoldOffHand(Tool("game:hammer-iron", EnumTool.Hammer));
    var held = new ItemStack(plate) { StackSize = 2 };
    player.Hold(held);
    return new Rig(world, player, held);
  }

  private static void Solidify(BlockEntityMoltenCanal cell, TestWorld world) {
    var tree = new TreeAttribute();
    tree.SetInt("cellAmount", 10);
    tree.SetString("cellMetalType", Iron);
    tree.SetFloat("cellTemperature", 300f);
    tree.SetBool("solidified", true);
    tree.SetString("plate", cell.PlateFace);
    cell.FromTreeAttributes(tree, world.World);
  }

  private static bool Interact(
    Rig rig,
    BlockPos pos,
    double hitZ,
    int boxIndex = 0
  ) =>
    rig
      .World.GetBlock(pos)
      .OnBlockInteractStart(
        rig.World.World,
        rig.Player.ServerPlayer!,
        new BlockSelection {
          Position = pos.Copy(),
          HitPosition = new Vec3d(0.5, 0.5, hitZ),
          SelectionBoxIndex = boxIndex,
        }
      );

  // The sneak click's fit packet through the server; the refusal's code, null when the fit was made.
  private static string? FitAt(Rig rig, BlockPos pos, double x, double z) {
    rig.Player.Entity.Pos.SetPos(pos.X + 0.5, pos.Y, pos.Z + 2.5);
    rig.Player.Sneaking = true;
    string? code = HandAssemblyServer
      .Fit(
        rig.World.World,
        rig.Player.Player,
        new AssemblyFit {
          X = pos.X,
          Y = pos.Y,
          Z = pos.Z,
          Dimension = pos.dimension,
          Slot = rig.Player.ActiveNumber,
          ItemCode =
            rig.Player.ActiveSlot.Itemstack?.Collectible.Code.ToString() ?? "",
          HitX = x,
          HitY = 0.5,
          HitZ = z,
        }
      )
      ?.Code;
    rig.Player.Sneaking = false;
    return code;
  }

  private static string? Drive(Rig rig, BlockPos pos, BlockFacing face) =>
    FitAt(rig, pos, 0.5 + 0.4 * face.Normali.X, 0.5 + 0.4 * face.Normali.Z);

  private static bool Draw(Rig rig, BlockPos pos, int plate = -1) {
    rig.Player.Hold(Tool("game:tongs", EnumTool.Tongs));
    int boxes = rig
      .World.GetBlock(pos)
      .GetSelectionBoxes(rig.World.Accessor, pos)
      .Length;
    int plates = Cell(rig, pos).PlateFacings.Length;
    int index = plate < 0 ? boxes - 1 : boxes - plates + plate;
    return Interact(rig, pos, 0.5, index);
  }

  private static int PlatesHeld(Rig rig) =>
    rig
      .Player.Hotbar.Where(s =>
        s.Itemstack?.Collectible.Code.Path == "canalplate"
      )
      .Sum(s => s.StackSize);

  private static void AssertRefused(Rig rig, string code) =>
    rig
      .Player.ServerPlayer!.Received(1)
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  #region Launder faces

  private static BlockPos Flask => new(X, Y, Z - 2);

  /// <summary>The one canal cell north of the plate rig with a floor flask principal beyond it, its launder faces looking south onto the cell when <paramref name="launderSouth"/> and away from it otherwise.</summary>
  private static Rig StandBesideFlask(bool launderSouth) {
    Rig rig = Stand(1);
    rig.World.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    rig.World.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      DefinitionCodes.Registered variant in DefinitionCodes.Expand(
        BlockSandCastingFloorFlask.Definitions("iiex").Single()
      )
    )
      if (variant.Code.Contains("-floor-", StringComparison.Ordinal))
        rig.World.DefineBlock(
          BlockSandCastingFloorFlask.Definitions("iiex").Single(),
          variant
        );
    foreach (string side in new[] { "n", "e", "s", "w" }) {
      Block flask = rig.World.World.GetBlock(
        new AssetLocation($"iiex:casting-floorflask-floor-{side}")
      );
      bool looksSouth = BlockEntitySandStation
        .LaunderFacesOf(flask)
        .Any(f =>
          f.Offset.Equals(new Vec3i(0, 0, 0)) && f.Facing == BlockFacing.SOUTH
        );
      if (looksSouth == launderSouth) {
        rig.World.Place(Flask, flask);
        return rig;
      }
    }
    throw new InvalidOperationException("no side of the floor flask matches");
  }

  // Fails when a plate is refused at a canal arm that ends on a flask's launder face, or when the plate it stands is
  // not read as closing that joint.
  [Fact]
  public void A_plate_is_driven_at_a_canal_arm_into_a_launder_face() {
    Rig rig = StandBesideFlask(launderSouth: true);

    Assert.Null(Drive(rig, North, BlockFacing.NORTH));

    Assert.True(Cell(rig, North).HasPlateAt(BlockFacing.NORTH));
    Assert.True(Cell(rig, North).IsPlatedAt(BlockFacing.NORTH));
    Assert.False(Cell(rig, North).IsPlatedAt(BlockFacing.SOUTH));
    Assert.Equal(1, rig.Plate.StackSize);
  }

  // Fails when every flask side counts as a joint for a plate: an arm ending on a wall of the flask that is no
  // launder face takes one.
  [Fact]
  public void A_plate_is_refused_at_a_canal_arm_into_a_flask_wall_off_its_launder_faces() {
    Rig rig = StandBesideFlask(launderSouth: false);

    Assert.Equal(
      "iiex-canalplatenojoint",
      Drive(rig, North, BlockFacing.NORTH)
    );

    Assert.False(Cell(rig, North).HasPlate);
  }

  #endregion

  #region Graph

  // Fails when HasConnectorAt ignores the plate face: the middle cell then still joins its plated neighbour.
  [Fact]
  public void A_plate_splits_the_graph_at_its_face_only() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);

    BlockNetwork? mid = rig.World.NetworkAt(Mid);
    Assert.Same(mid, rig.World.NetworkAt(South));
    Assert.NotSame(mid, rig.World.NetworkAt(North));
  }

  // Fails when drawing the plate skips the node resync: the two sides then stay split.
  [Fact]
  public void Drawing_the_plate_merges_the_two_networks_again() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    Assert.NotSame(rig.World.NetworkAt(Mid), rig.World.NetworkAt(North));

    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, false);

    Assert.Same(rig.World.NetworkAt(Mid), rig.World.NetworkAt(North));
    Assert.Same(rig.World.NetworkAt(Mid), rig.World.NetworkAt(South));
  }

  #endregion

  #region Open faces

  // Fails when the connector override is gone: a plate left against a broken neighbour then reads as an open end and is capped.
  [Fact]
  public void The_plated_cell_has_no_open_face_at_its_plate() {
    Rig rig = Stand(cells: 2);
    Cell(rig, North).SetPlate(BlockFacing.NORTH, true);
    Cell(rig, North).Initialize(rig.World.Api);

    Assert.Null(Cell(rig, North).OpenConnectorFaces);
  }

  // Fails when RefreshOpenConnectorFaces keeps a face whose neighbour holds its plate across the joint: both sides are then capped.
  [Fact]
  public void The_neighbour_has_no_open_face_toward_the_plate() {
    Rig rig = Stand(cells: 2);
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);

    Cell(rig, North).Initialize(rig.World.Api);

    Assert.Equal([BlockFacing.NORTH], Cell(rig, North).OpenConnectorFaces);
  }

  // Fails when set metal in either piece leaves their joint an open face: a clay stop is then drawn across it.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_joint_with_set_metal_has_no_open_face(bool own) {
    Rig rig = Stand(cells: 2);
    ReflectionHelpers.SetProperty(
      Cell(rig, own ? North : Mid),
      nameof(BlockEntityMoltenCanal.Solidified),
      true
    );

    Cell(rig, North).Initialize(rig.World.Api);

    Assert.Equal([BlockFacing.NORTH], Cell(rig, North).OpenConnectorFaces);
  }

  #endregion

  #region Driving in

  // Fails when the drive clears or moves the cell's charge, or leaves the plate in hand.
  [Fact]
  public void Driving_into_a_charged_cell_moves_no_metal_and_takes_one_plate() {
    Rig rig = Stand();
    Cell(rig, Mid).PushMetalRaw(30, Iron, 1500f, rig.World.World);
    Cell(rig, North).PushMetalRaw(12, Iron, 1500f, rig.World.World);

    Assert.Null(Drive(rig, Mid, BlockFacing.NORTH));

    Assert.Equal([BlockFacing.NORTH], Cell(rig, Mid).PlateFacings);
    Assert.Equal(30f, Cell(rig, Mid).CellAmount);
    Assert.Equal(12f, Cell(rig, North).CellAmount);
    Assert.Equal(1, rig.Plate.StackSize);
  }

  // Fails when IsPlate names only the cast plate: the forged plate in hand is then not driven in.
  [Fact]
  public void The_forged_plate_is_driven_in_like_the_cast_one() {
    Rig rig = Stand(plateCode: "iiex:canalplateforged");

    Assert.Null(Drive(rig, Mid, BlockFacing.NORTH));

    Assert.Equal([BlockFacing.NORTH], Cell(rig, Mid).PlateFacings);
    Assert.Equal(1, rig.Plate.StackSize);
  }

  // Fails when the give-back is always the cast plate: a drawn-out forged plate then returns as cast.
  [Fact]
  public void A_forged_plate_is_drawn_out_as_the_forged_plate() {
    Rig rig = Stand(plateCode: "iiex:canalplateforged");
    Assert.Null(Drive(rig, Mid, BlockFacing.NORTH));
    rig.Player.Hotbar.ToList().ForEach(s => s.Itemstack = null);

    Assert.True(Draw(rig, Mid));

    Assert.Equal(
      ["canalplateforged"],
      rig.Player.Hotbar.Where(s =>
          s.Itemstack != null
          && s.Itemstack.Collectible.Code.Path.StartsWith("canalplate")
        )
        .Select(s => s.Itemstack.Collectible.Code.Path)
    );
  }

  // Fails when the break drops are always cast plates, or the forged mark is not persisted.
  [Fact]
  public void A_cast_and_a_forged_plate_drop_as_themselves_and_survive_a_save() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true, forged: true);
    Cell(rig, Mid).SetPlate(BlockFacing.SOUTH, true);
    var tree = new TreeAttribute();
    Cell(rig, Mid).ToTreeAttributes(tree);
    BlockEntityMoltenCanal loaded = Cell(rig, South);
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.True(loaded.IsForgedPlateAt(BlockFacing.NORTH));
    Assert.False(loaded.IsForgedPlateAt(BlockFacing.SOUTH));
    Assert.Equal(
      ["canalplateforged", "canalplate"],
      rig.World.GetBlock(Mid)
        .GetDrops(rig.World.World, Mid, null)
        .Select(d => d.Collectible.Code.Path)
        .Where(p => p.StartsWith("canalplate"))
    );
  }

  // Fails when a save without the forged key reads as forged: old plates would change item.
  [Fact]
  public void A_plate_saved_without_the_forged_key_reads_as_cast() {
    Rig rig = Stand();
    var tree = new TreeAttribute();
    tree.SetString("plate", "n");

    Cell(rig, Mid).FromTreeAttributes(tree, rig.World.World);

    Assert.True(Cell(rig, Mid).HasPlateAt(BlockFacing.NORTH));
    Assert.False(Cell(rig, Mid).IsForgedPlateAt(BlockFacing.NORTH));
  }

  // Fails when the solid guard is removed: a plate is then driven into a plug.
  [Fact]
  public void Drive_is_refused_on_a_solidified_cell() {
    Rig rig = Stand();
    Solidify(Cell(rig, Mid), rig.World);

    Assert.Equal("iiex-canalplatesolid", Drive(rig, Mid, BlockFacing.NORTH));

    Assert.False(Cell(rig, Mid).HasPlate);
  }

  // Fails when the own-plate guard is removed: a second plate then stands in the same cell.
  [Fact]
  public void Drive_is_refused_when_the_cell_already_holds_a_plate_at_that_face() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);

    Assert.Equal("iiex-canalplatetaken", Drive(rig, Mid, BlockFacing.NORTH));

    Assert.Equal([BlockFacing.NORTH], Cell(rig, Mid).PlateFacings);
  }

  // Fails when the neighbour-plate guard is removed: two plates then stand in one joint.
  [Fact]
  public void Drive_is_refused_when_only_the_neighbour_holds_a_plate_at_the_joint() {
    Rig rig = Stand();
    Cell(rig, North).SetPlate(BlockFacing.SOUTH, true);

    Assert.Equal("iiex-canalplatetaken", Drive(rig, Mid, BlockFacing.NORTH));

    Assert.False(Cell(rig, Mid).HasPlate);
  }

  // Fails when the joint guard is removed: a plate is then driven at an open end.
  [Fact]
  public void Drive_is_refused_at_an_open_end() {
    Rig rig = Stand();

    Assert.Equal(
      "iiex-canalplatenojoint",
      Drive(rig, North, BlockFacing.NORTH)
    );

    Assert.False(Cell(rig, North).HasPlate);
  }

  // Fails when the plan leaves the tool to the def: the trowel is then asked (mutant: HandFitPlan with no Tool).
  [Fact]
  public void Drive_needs_the_hammer_in_the_off_hand() {
    Rig rig = Stand();
    rig.Player.HoldOffHand(null);

    Assert.Equal(
      HandAssemblyServer.NeedsTool,
      Drive(rig, Mid, BlockFacing.NORTH)
    );

    Assert.False(Cell(rig, Mid).HasPlate);
    Assert.Equal(2, rig.Plate.StackSize);
  }

  #endregion

  #region Fit by hand

  public static TheoryData<string> LevelCells =>
    new(
      BlockMoltenCanal
        .Definitions("iiex")
        .SelectMany(d => DefinitionCodes.Expand(d))
        .Select(v => v.Code)
        .Where(c => c.Contains("-red-", StringComparison.Ordinal))
    );

  private static void Place(
    Rig rig,
    BlockPos pos,
    string code,
    BlockEntityMoltenCanal? entity = null
  ) {
    var be = entity ?? new BlockEntityMoltenCanal();
    rig.World.Place(pos, rig.World.World.GetBlock(new AssetLocation(code)), be);
    rig.World.Initialize(be);
  }

  private static IHandFitCellTarget Target(Rig rig, BlockPos pos) =>
    (IHandFitCellTarget)rig.World.GetBlock(pos);

  private static HandFitPoint Point(BlockPos pos, double x, double z) =>
    new(pos, new Vec3d(x, 0.5, z));

  private static bool FitDirect(Rig rig, BlockPos pos, ref string failure) =>
    Target(rig, pos)
      .Fit(
        rig.World.World,
        pos,
        Point(pos, 0.5, 0.1),
        rig.Player.Player,
        rig.Player.ActiveSlot,
        ref failure
      );

  // The plate shape meshes as one vertex on the south face, where the shape is authored.
  private static ICoreClientAPI MeshingClient() {
    var capi = Substitute.For<ICoreClientAPI>();
    capi.ObjectCache.Returns(new Dictionary<string, object>());
    capi.Assets.Get<Shape>(Arg.Any<AssetLocation>()).Returns(new Shape());
    capi.Tesselator.When(t =>
        t.TesselateShape(
          Arg.Any<CollectibleObject>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(call =>
        call[2] = new MeshData(1, 0) {
          xyz = [0.5f, 0.5f, 1f],
          VerticesCount = 1,
        }
      );
    return capi;
  }

  // Fails when the face is not the connector nearest the hit (mutant: PlateFaceAt ordering ascending), or the ghost is
  // turned to another face than the server plates (mutant: the ghost takes face.Opposite).
  [Theory]
  [MemberData(nameof(LevelCells))]
  public void Ghost_and_fit_take_the_joint_nearest_the_hit(string code) {
    Rig rig = Stand(cells: 0);
    Place(rig, Mid, code);
    foreach (BlockFacing side in BlockFacing.HORIZONTALS)
      Place(
        rig,
        Mid.AddCopy(side),
        "iiex:molten-canal-straight-red-"
          + (side.Axis == EnumAxis.Z ? "ns" : "we")
      );
    BlockFacing[] joints =
    [
      .. code.Split('-')[^1].Select(c => BlockFacing.FromFirstLetter(c)),
    ];
    ICoreClientAPI capi = MeshingClient();
    // No pair lies on a diagonal, where two joints are equally near.
    double[] across = [0.1, 0.45, 0.55, 0.9];
    double[] along = [0.2, 0.42, 0.58, 0.8];
    var plated = new HashSet<BlockFacing>();

    foreach (double x in across)
      foreach (double z in along) {
        BlockFacing expected = joints.MinBy(f =>
          Math.Pow(x - 0.5 - 0.5 * f.Normali.X, 2)
          + Math.Pow(z - 0.5 - 0.5 * f.Normali.Z, 2)
        )!;
        rig.Plate.StackSize = 2;
        rig.Player.Hold(rig.Plate);
        HandFitPlan plan = Target(rig, Mid)
          .Plan(
            rig.World.Accessor,
            Mid,
            Point(Mid, x, z),
            rig.Plate,
            out string? why
          )!;
        Assert.Null(why);

        float[] ghost = Assert
          .Single(
            Target(rig, Mid).Ghost(capi, Mid, Point(Mid, x, z), rig.Plate, plan)!
          )
          .Mesh.xyz;
        Assert.Null(FitAt(rig, Mid, x, z));

        Assert.Equal(0.5 + 0.5 * expected.Normali.X, ghost[0], 3);
        Assert.Equal(0.5 + 0.5 * expected.Normali.Z, ghost[2], 3);
        Assert.Equal([expected], Cell(rig, Mid).PlateFacings);
        Assert.Equal(1, rig.Plate.StackSize);
        Cell(rig, Mid).SetPlate(expected, false);
        plated.Add(expected);
      }

    Assert.Equal(joints.ToHashSet(), plated);
  }

  // Fails when the ghost frame is left null (the block's own turn then applies to a turned mesh), or the forged plate
  // shares the cast one's cached mesh (mutant: forged left out of the key).
  [Fact]
  public void The_ghost_is_the_held_plates_own_mesh_in_world_axes() {
    Rig rig = Stand();
    ICoreClientAPI capi = MeshingClient();
    var plan = new HandFitPlan([], 0);
    var forged = new ItemStack(
      rig.World.World.GetItem(new AssetLocation("iiex:canalplateforged"))
    );
    HandFitPoint at = Point(Mid, 0.5, 0.1);

    HandFitMesh cast = Assert.Single(
      Target(rig, Mid).Ghost(capi, Mid, at, rig.Plate, plan)!
    );
    Target(rig, Mid).Ghost(capi, Mid, at, forged, plan);

    Assert.Equal(Mat4f.Create(), cast.Frame);
    capi.Assets.Received(1)
      .Get<Shape>(new AssetLocation("iiex:shapes/molten/canal/plate.json"));
    capi.Assets.Received(1)
      .Get<Shape>(
        new AssetLocation("iiex:shapes/molten/canal/plate-forged.json")
      );
    Assert.Null(
      ((IHandFitCellTarget)new BlockMoltenCanal()).Ghost(
        capi,
        Mid,
        at,
        rig.Plate,
        plan
      )
    );
  }

  // Fails when a drive at any of the four faces stands the plate elsewhere, or its box off that edge.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_plate_is_driven_at_each_face(string code) {
    BlockFacing face = BlockFacing.FromCode(code);
    Rig rig = Stand(cells: 0);
    Place(rig, Mid, "iiex:molten-canal-xjunction-red-nswe");
    Place(rig, Mid.AddCopy(face), "iiex:molten-canal-xjunction-red-nswe");

    Assert.Null(Drive(rig, Mid, face));

    Assert.Equal([face], Cell(rig, Mid).PlateFacings);
    Cuboidf box = rig
      .World.GetBlock(Mid)
      .GetSelectionBoxes(rig.World.Accessor, Mid)
      .Last();
    Assert.Equal(
      face == BlockFacing.NORTH || face == BlockFacing.WEST ? 0 : 1,
      face == BlockFacing.NORTH ? box.Z1
        : face == BlockFacing.SOUTH ? box.Z2
        : face == BlockFacing.WEST ? box.X1
        : box.X2,
      3
    );
  }

  // Fails when a refusal spends the plate, wears the hammer or stands a plate (mutant: Fit's own refusal check
  // removed, which the direct call reaches).
  [Theory]
  [InlineData("solid", "iiex-canalplatesolid")]
  [InlineData("nojoint", "iiex-canalplatenojoint")]
  [InlineData("own", "iiex-canalplatetaken")]
  [InlineData("far", "iiex-canalplatetaken")]
  public void A_refused_plate_costs_nothing(string why, string expected) {
    Rig rig = Stand();
    BlockPos at = why == "nojoint" ? North : Mid;
    if (why == "solid")
      Solidify(Cell(rig, Mid), rig.World);
    else if (why == "own")
      Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    else if (why == "far")
      Cell(rig, North).SetPlate(BlockFacing.SOUTH, true);
    BlockFacing[] before = Cell(rig, at).PlateFacings;
    ItemStack hammer = rig.Player.OffHandSlot.Itemstack!;
    int durability = hammer.Collectible.GetRemainingDurability(hammer);

    Assert.Equal(expected, Drive(rig, at, BlockFacing.NORTH));
    string failure = "";
    Assert.False(FitDirect(rig, at, ref failure));

    Assert.Equal(expected, failure);
    Assert.Equal(before, Cell(rig, at).PlateFacings);
    Assert.Equal(2, rig.Plate.StackSize);
    Assert.Equal(durability, hammer.Collectible.GetRemainingDurability(hammer));
  }

  private static (bool Taken, object?[] Sent, List<string> Refusals) Press(
    Rig rig,
    BlockPos pos,
    bool sneak
  ) {
    var channel = Substitute.For<IClientNetworkChannel>();
    var refusals = new List<string>();
    var control = new HandAssemblyControl(
      channel,
      (code, _) => refusals.Add(code)
    );
    bool taken = control.Press(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection {
        Position = pos.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.1),
      },
      sneak
    );
    return (
      taken,
      [.. channel.ReceivedCalls().SelectMany(c => c.GetArguments())],
      refusals
    );
  }

  // Fails when the plan asks the def's trowel: the plain click with the hammer is then refused, or a refused joint is
  // sent or left to the game.
  [Fact]
  public void The_click_is_the_games_until_sneak_and_a_bad_joint_says_why() {
    Rig rig = Stand();

    var plain = Press(rig, Mid, sneak: false);
    var sneaking = Press(rig, Mid, sneak: true);
    var bad = Press(rig, North, sneak: false);

    Assert.False(plain.Taken);
    Assert.Empty(plain.Sent);
    Assert.True(sneaking.Taken);
    Assert.IsType<AssemblyFit>(Assert.Single(sneaking.Sent));
    Assert.True(bad.Taken);
    Assert.Empty(bad.Sent);
    Assert.Equal(["iiex-canalplatenojoint"], bad.Refusals);
  }

  // Fails when the plan claims whatever is held: the sneak click with these then sends a fit (mutant: IsPlate dropped
  // from Plan and Fit).
  [Theory]
  [InlineData("iiex:molten-canal-straight")]
  [InlineData("iiex:tool-paddle")]
  [InlineData("game:crowbar")]
  [InlineData("game:tongs")]
  [InlineData("game:chisel-iron")]
  public void Other_things_in_hand_keep_their_click(string code) {
    Rig rig = Stand();
    rig.Player.Hold(Tool(code, EnumTool.Knife));
    ItemStack held = rig.Player.ActiveSlot.Itemstack!;

    Assert.Null(
      Target(rig, Mid)
        .Plan(
          rig.World.Accessor,
          Mid,
          Point(Mid, 0.5, 0.1),
          held,
          out string? why
        )
    );
    Assert.Null(why);
    foreach (bool sneak in new[] { false, true }) {
      var press = Press(rig, Mid, sneak);
      Assert.Empty(press.Sent.OfType<AssemblyFit>());
      Assert.Empty(press.Refusals);
    }
    string failure = "";
    Assert.False(FitDirect(rig, Mid, ref failure));
    Assert.False(Cell(rig, Mid).HasPlate);
  }

  // Fails when a piece that is no level cell answers a plan or takes the plate (mutant: IsLevelTransport dropped from
  // Plan and Fit).
  [Theory]
  [InlineData("start")]
  [InlineData("tap")]
  public void A_piece_that_takes_no_plate_says_nothing(string type) {
    Rig rig = Stand();
    foreach (
      ExBlockDef def in BlockMoltenCanalStart
        .Definitions("iiex")
        .Concat(BlockMoltenCanalTap.Definitions("iiex"))
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (variant.Code.Contains("-red-", StringComparison.Ordinal))
          rig.World.DefineBlock(def, variant);
    Block piece = rig.World.World.Blocks.First(b =>
      b.Code?.Path.StartsWith($"molten-canal-{type}-red-") == true
    );
    Place(
      rig,
      Mid,
      piece.Code.ToString(),
      type switch {
        "start" => new BlockEntityMoltenCanalStart(),
        _ => new BlockEntityMoltenCanalTap(),
      }
    );

    var press = Press(rig, Mid, sneak: true);
    string failure = "";
    bool fitted = FitDirect(rig, Mid, ref failure);

    Assert.Empty(press.Sent.OfType<AssemblyFit>());
    Assert.Empty(press.Refusals);
    Assert.False(fitted);
    Assert.Equal(2, rig.Plate.StackSize);
  }

  // Fails when a cell with no canal entity answers a plan.
  [Fact]
  public void A_canal_with_no_entity_answers_no_plan() {
    Rig rig = Stand();
    var bare = new BlockPos(X + 4, Y, Z);
    rig.World.Place(bare, rig.World.GetBlock(Mid));

    Assert.Null(
      Target(rig, Mid)
        .Plan(rig.World.Accessor, bare, Point(bare, 0.5, 0.1), rig.Plate, out _)
    );
  }

  // Fails when a driven plate is offered to the sneak take-off.
  [Fact]
  public void A_driven_plate_is_not_taken_off_by_hand() {
    Rig rig = Stand();
    Assert.Null(Drive(rig, Mid, BlockFacing.NORTH));
    var target = (IHandFitTakeOff)rig.World.GetBlock(Mid);
    HandFitPoint at = Point(Mid, 0.5, 0.1);

    Assert.Null(target.FittedAt(rig.World.Accessor, Mid, at));
    Assert.False(target.TakeOff(rig.World.World, Mid, at, rig.Player.Player));
    Assert.True(Cell(rig, Mid).HasPlate);
  }

  // Fails when the drive row is offered without sneak.
  [Fact]
  public void The_drive_help_asks_sneak() {
    Rig rig = Stand();

    WorldInteraction drive = rig
      .World.GetBlock(Mid)
      .GetPlacedBlockInteractionHelp(
        rig.World.World,
        new BlockSelection { Position = Mid.Copy() },
        rig.Player.Player
      )
      .Single(i => i.ActionLangCode == "iiex:blockhelp-canal-driveplate");

    Assert.Equal("shift", drive.HotKeyCode);
  }

  #endregion

  #region Drawing out


  // Fails when the draw leaves the plate in the cell or loses it instead of giving it to the player.
  [Fact]
  public void Tongs_on_the_plate_draw_it_out_into_the_inventory() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);

    Assert.True(Draw(rig, Mid));

    Assert.False(Cell(rig, Mid).HasPlate);
    Assert.Equal(
      1,
      rig.Player.Hotbar.Where(s =>
          s.Itemstack?.Collectible.Code.Path == "canalplate"
        )
        .Sum(s => s.StackSize)
    );
    Assert.Same(rig.World.NetworkAt(Mid), rig.World.NetworkAt(North));
  }

  // Fails when the draw resolves the clicked box to a neighbouring plate, so tongs on one plate pull another.
  [Fact]
  public void Tongs_on_a_plate_box_draw_that_faces_plate_only() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    Cell(rig, Mid).SetPlate(BlockFacing.SOUTH, true);

    Assert.True(
      rig.Player.UseControl(Mid, "plate-n", Tool("game:tongs", EnumTool.Tongs))
    );

    Assert.Equal([BlockFacing.SOUTH], Cell(rig, Mid).PlateFacings);
    Assert.Equal(1, PlatesHeld(rig));
  }

  // Fails when a plate box loses its id or the plate boxes move, change count or leave their order after the block's own.
  [Fact]
  public void Plate_boxes_follow_the_block_boxes_with_one_id_per_face() {
    Rig rig = Stand();
    Block block = rig.World.GetBlock(Mid);
    int own = block.GetSelectionBoxes(rig.World.Accessor, Mid).Length;
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    Cell(rig, Mid).SetPlate(BlockFacing.SOUTH, true);

    Cuboidf[] boxes = block.GetSelectionBoxes(rig.World.Accessor, Mid);

    Assert.Equal(own + 2, boxes.Length);
    Assert.All(boxes.Take(own), b => Assert.IsNotType<CuboidfWithId>(b));
    Assert.Equal(
      ["plate-n", "plate-s"],
      boxes.Skip(own).Select(b => ((CuboidfWithId)b).Id)
    );
  }

  /// <summary>Compiles the game's ray walk again. A walk that ran hot before the patches went in keeps the
  /// unpatched cell test inlined, so it never reaches them; a patch of its own replaces that code.</summary>
  private static void RecompileWalk(HarmonyFixture fixture) {
    var empty = new HarmonyMethod(typeof(MoltenPlateTests), nameof(Empty));
    foreach (
      MethodInfo walk in typeof(AABBIntersectionTest)
        .GetMethods()
        .Where(m => m.Name == nameof(AABBIntersectionTest.GetSelectedBlock))
    )
      fixture.Harmony.Patch(walk, prefix: empty);
  }

  private static void Empty() { }

  // Fails when the plate's head, which stands above the cell, is hit only where the ray crosses its own cell:
  // a look along the cell above, at the head's height, selects the plate and answers as the canal cell.
  [Fact]
  public void The_plate_head_is_hit_in_the_cell_above_its_cell() {
    using var fixture = new HarmonyFixture(
      "iiex.platehead",
      typeof(FreeCellReach).Assembly
    );
    RecompileWalk(fixture);
    Rig rig = Stand();
    rig.World.Air.SideSolid = new SmallBoolArray(0);
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    var supplier = Substitute.For<IWorldIntersectionSupplier>();
    supplier.blockAccessor.Returns(rig.World.Accessor);
    supplier
      .GetBlock(Arg.Any<BlockPos>())
      .Returns(call => rig.World.Accessor.GetBlock(call.Arg<BlockPos>()));
    supplier
      .GetBlockIntersectionBoxes(Arg.Any<BlockPos>())
      .Returns(call =>
        rig.World.Accessor.GetBlock(call.Arg<BlockPos>())
          .GetSelectionBoxes(rig.World.Accessor, call.Arg<BlockPos>())
      );
    var from = new Vec3d(Mid.X + 3.5, Mid.Y + 1.1, Mid.Z + 0.1);

    BlockSelection? sel = new AABBIntersectionTest(supplier).GetSelectedBlock(
      from,
      from.AddCopy(-6, 0, 0)
    );

    Assert.Equal(Mid, sel?.Position);
    Assert.Equal("plate-n", sel?.SelectionBoxId);
    Assert.True(sel!.HitPosition.Y > 1.0);
  }

  // Fails when the across-cell frozen guard is removed.
  [Fact]
  public void Draw_is_refused_when_only_the_cell_across_is_solidified() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    Solidify(Cell(rig, North), rig.World);

    Assert.True(Draw(rig, Mid));

    Assert.True(Cell(rig, Mid).HasPlate);
    AssertRefused(rig, "iiex-canalplatefrozen");
  }

  // Fails when the own-cell frozen guard is removed.
  [Fact]
  public void Draw_is_refused_when_only_this_cell_is_solidified() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    Solidify(Cell(rig, Mid), rig.World);

    Assert.True(Draw(rig, Mid));

    Assert.True(Cell(rig, Mid).HasPlate);
    AssertRefused(rig, "iiex-canalplatefrozen");
  }

  // Fails when the draw fires on a box other than the plate's: tongs on the trough would then pull the plate.
  [Fact]
  public void Tongs_aimed_at_the_trough_leave_the_plate() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    rig.Player.Hold(Tool("game:tongs", EnumTool.Tongs));

    Assert.Throws<NullReferenceException>(() =>
      Interact(rig, Mid, 0.5, boxIndex: 0)
    );

    Assert.True(Cell(rig, Mid).HasPlate);
  }

  #endregion

  #region Breaking and wrench

  // Fails when GetDrops leaves the plate out.
  [Fact]
  public void Breaking_a_plated_canal_drops_one_plate() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);

    ItemStack[] drops = rig
      .World.GetBlock(Mid)
      .GetDrops(rig.World.World, Mid, null);

    Assert.Equal(1, drops.Count(d => d.Collectible.Code.Path == "canalplate"));
  }

  // Fails when the def calls HandAssembly and not HandLaid: the wrench help is then listed on the empty cell.
  [Fact]
  public void The_wrench_is_not_offered_on_a_canal() {
    Rig rig = Stand(cells: 1);

    WorldInteraction[] help = rig
      .World.GetBlock(North)
      .GetPlacedBlockInteractionHelp(
        rig.World.World,
        new BlockSelection { Position = North.Copy() },
        rig.Player.Player
      );

    Assert.DoesNotContain(
      help,
      i => i.ActionLangCode == "exlib:blockhelp-rotate"
    );
  }

  // Fails when GetBlockInfo prints a plate line.
  [Fact]
  public void Block_info_leaves_the_plated_joint_to_the_drawing() {
    Rig rig = Stand(cells: 1);
    Cell(rig, North).SetPlate(BlockFacing.NORTH, true);
    var plated = new System.Text.StringBuilder();

    Cell(rig, North).GetBlockInfo(rig.Player.Player, plated);

    Assert.DoesNotContain("canal-plated", plated.ToString());
    Assert.DoesNotContain("canal-face", plated.ToString());
  }

  // Fails when the orientation pass reads the joint latch of a canal neighbour: the cell across the plate then has 's' forbidden and 'n' required, and breaks.
  [Fact]
  public void A_neighbour_change_keeps_the_cell_across_the_plate() {
    Rig rig = Stand();
    Cell(rig, North).SetPlate(BlockFacing.SOUTH, true);

    rig.World.GetBlock(Mid)
      .OnNeighbourBlockChange(
        rig.World.World,
        Mid,
        Mid.AddCopy(BlockFacing.WEST)
      );

    Assert.Equal(
      "iiex:molten-canal-straight-red-ns",
      rig.World.GetBlock(Mid).Code.ToString()
    );
  }

  // Fails when the plate key is not persisted: a reloaded cell forgets its plate.
  [Fact]
  public void A_plate_survives_a_save_and_load() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.EAST, true);
    var tree = new TreeAttribute();
    Cell(rig, Mid).ToTreeAttributes(tree);

    BlockEntityMoltenCanal loaded = Cell(rig, South);
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal([BlockFacing.EAST], loaded.PlateFacings);
  }

  // Fails when a missing plate key is left null: HasConnectorAt then throws on every canal saved before plates.
  [Fact]
  public void A_save_without_a_plate_key_loads_as_unplated() {
    Rig rig = Stand();
    BlockEntityMoltenCanal loaded = Cell(rig, South);

    loaded.FromTreeAttributes(new TreeAttribute(), rig.World.World);

    Assert.False(loaded.HasPlate);
    Assert.Empty(loaded.PlateFacings);
  }

  // Fails when the one-plate precondition is restored: the second plate on the other open side is then refused.
  [Fact]
  public void Plates_on_two_open_sides_of_a_cell_both_seat() {
    Rig rig = Stand();

    Assert.Null(Drive(rig, Mid, BlockFacing.NORTH));
    Assert.Null(Drive(rig, Mid, BlockFacing.SOUTH));

    Assert.Equal(
      [BlockFacing.NORTH, BlockFacing.SOUTH],
      Cell(rig, Mid).PlateFacings
    );
    Assert.Equal(0, rig.Plate.StackSize);
    Assert.NotSame(rig.World.NetworkAt(Mid), rig.World.NetworkAt(North));
    Assert.NotSame(rig.World.NetworkAt(Mid), rig.World.NetworkAt(South));
  }

  // Fails when the draw takes the first set side, or the last box, instead of the side the box belongs to.
  [Theory]
  [InlineData(0, "south")]
  [InlineData(1, "north")]
  public void The_draw_takes_the_plate_on_the_looked_at_side_only(
    int plate,
    string left
  ) {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    Cell(rig, Mid).SetPlate(BlockFacing.SOUTH, true);

    Assert.True(Draw(rig, Mid, plate: plate));

    Assert.Equal([BlockFacing.FromCode(left)], Cell(rig, Mid).PlateFacings);
    Assert.Equal(1, PlatesHeld(rig));
  }

  // Fails when GetDrops drops one plate whatever the count.
  [Fact]
  public void Breaking_a_cell_with_two_plates_drops_two() {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.NORTH, true);
    Cell(rig, Mid).SetPlate(BlockFacing.SOUTH, true);

    ItemStack[] drops = rig
      .World.GetBlock(Mid)
      .GetDrops(rig.World.World, Mid, null);

    Assert.Equal(2, drops.Count(d => d.Collectible.Code.Path == "canalplate"));
  }

  // Fails when the legacy one-letter read is dropped: a tree saved with the old single plate loads unplated.
  [Fact]
  public void A_tree_saved_with_the_old_single_letter_loads_as_that_plate() {
    Rig rig = Stand();
    var tree = new TreeAttribute();
    tree.SetString("plate", "e");

    BlockEntityMoltenCanal loaded = Cell(rig, South);
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal([BlockFacing.EAST], loaded.PlateFacings);
  }

  // Fails when the fit takes a creative player's plate.
  [Fact]
  public void A_creative_lay_leaves_the_plate_in_the_slot() {
    Rig rig = Stand();
    rig.Player.GameMode = EnumGameMode.Creative;

    Assert.Null(Drive(rig, Mid, BlockFacing.NORTH));

    Assert.Equal([BlockFacing.NORTH], Cell(rig, Mid).PlateFacings);
    Assert.Equal(2, rig.Plate.StackSize);
  }

  #endregion

  #region Boxes

  // Fails when the plate boxes are not turned to the plate's face.
  [Theory]
  [InlineData("east", 1.0, true)]
  [InlineData("north", 0.125, false)]
  public void The_plate_boxes_are_turned_to_the_face(
    string face,
    double edge,
    bool alongX
  ) {
    Rig rig = Stand();
    Cell(rig, Mid).SetPlate(BlockFacing.FromCode(face), true);
    Block block = rig.World.GetBlock(Mid);

    Cuboidf selection = block.GetSelectionBoxes(rig.World.Accessor, Mid).Last();
    Cuboidf collision = block.GetCollisionBoxes(rig.World.Accessor, Mid).Last();

    Assert.Equal(edge, alongX ? selection.X2 : selection.Z2, 3);
    Assert.Equal(1.1875, selection.Y2, 3);
    Assert.Equal(1.1875, collision.Y2, 3);
    Assert.Equal(0.1875, collision.Y2 - collision.Y1, 3);
  }

  #endregion
}
