using System.Linq;
using System.Text;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the furnace HUD split into the pool lines, the tunnel door and the core, for the cold blast furnace and the cupola.</summary>
// Shares the furnace-config collection: it drives real furnaces and must not run alongside a moved BfCombustionBaseTemp or BfCokeSensitivity.
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceHudDistributionTests {
  private const string MetalKey = "iiex:bf-info-hearth";
  private const string SlagKey = "iiex:bf-info-moltenslag";
  private const string CastIronKey = "iiex:bf-info-hearth";

  private const string MixKey = "iiex:bf-info-shaftfull";
  private const string WrongBurdenKey = "iiex:bf-info-wrongburden";
  private const string NoFuelKey = "game:ingameerror-iiex-tapnocoke";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    HearthRig.Register(world, "iiex:hearthmetal-pigiron", 70);
    HearthRig.Register(world, "iiex:hearthmetal-castiron", 71);
    world.RegisterItem("game:ingot-iron", 1500f);
    world.RegisterItem("iiex:slag");
    foreach (string metal in new[] { "pigiron", "castiron", "slag" })
      world.RegisterItem(MetalRegistry.MoltenItemOf(metal).ToString(), 1500f);
    return world;
  }

  #region Furnace + component standup

  /// <summary>Builds a complete, north-facing furnace core at <paramref name="pos"/> carrying its real multiblock layout.</summary>
  private static T Furnace<T>(
    TestWorld world,
    BlockPos pos,
    string code,
    JObject attributes
  )
    where T : BlockEntityFurnaceCore, new() {
    var block = TestBlocks.Configure(new Block(), code, 1, ("side", "north"));
    block.Attributes = new JsonObject(attributes);

    var be = new T();
    world.Place(pos, block, be);
    world.Attach(be);
    be.ApplyStructureRotation();
    ReflectionHelpers.Invoke(be, "CacheAttributes");
    ReflectionHelpers.SetProperty(be, nameof(be.StructureComplete), true);
    return be;
  }

  private static BlockEntityBlastFurnaceCold ColdFurnace(TestWorld world) =>
    Furnace<BlockEntityBlastFurnaceCold>(
      world,
      new BlockPos(0, 16, 0),
      "iiex:furnace-coldblasthearth-n",
      (JObject)
        BlockColdBlastHearth.Definitions("iiex").Single().ToJson()[
          "attributes"
        ]!
    );

  private static BlockEntityCupolaFurnace CupolaFurnace(TestWorld world) =>
    Furnace<BlockEntityCupolaFurnace>(
      world,
      new BlockPos(0, 16, 0),
      "iiex:furnace-cupolahearth-n",
      (JObject)
        BlockCupolaHearth.Definitions("iiex").Single().ToJson()["attributes"]!
    );

  private static BlockEntityTunnelDoor Hopper(TestWorld world, BlockPos pos) {
    var be = new BlockEntityTunnelDoor();
    world.Place(
      pos,
      TestBlocks.Configure(new Block(), "iiex:furnace-coldblasttop-n", 3),
      be
    );
    world.Attach(be);
    be.Toggle();
    return be;
  }

  private static BlockPos Global(BlockEntity be, int x, int y, int z) =>
    (BlockPos)ReflectionHelpers.Invoke(be, "GetGlobalPos", x, y, z)!;

  private static string Info(BlockEntity be) {
    var sb = new StringBuilder();
    be.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  #endregion

  /// <summary>Stands metal on the crucible floor the way a melt would, so the HUD has a pool to read.</summary>
  private static void Pool(BlockEntity furnace, int iron, int slag) =>
    ReflectionHelpers.Invoke(furnace, "PoolIntoHearth", iron, slag);

  private static string MetalInfo(BlockEntityFurnaceCore furnace) {
    var sb = new StringBuilder();
    furnace.AppendMoltenMetalInfo(sb);
    return sb.ToString();
  }

  private static string SlagInfo(BlockEntityFurnaceCore furnace) {
    var sb = new StringBuilder();
    furnace.AppendMoltenSlagInfo(sb);
    return sb.ToString();
  }

  #region Pool lines

  [Fact]
  public void The_metal_line_surfaces_the_molten_metal_pool() {
    var world = NewWorld();
    var furnace = ColdFurnace(world);
    Pool(furnace, 80, 40);

    string info = MetalInfo(furnace);

    Assert.Contains(MetalKey, info);
    Assert.DoesNotContain(SlagKey, info);
  }

  [Fact]
  public void An_empty_furnace_shows_no_metal_line() {
    var world = NewWorld();

    Assert.DoesNotContain(MetalKey, MetalInfo(ColdFurnace(world)));
  }

  [Fact]
  public void The_slag_line_surfaces_the_molten_slag_pool() {
    var world = NewWorld();
    var furnace = ColdFurnace(world);
    Pool(furnace, 80, 40);

    string info = SlagInfo(furnace);

    Assert.Contains(SlagKey, info);
    Assert.DoesNotContain(MetalKey, info);
  }

  #endregion

  #region Tunnel door

  [Fact]
  public void The_hopper_surfaces_the_shaft_charge_and_the_wrong_burden_warning() {
    var world = NewWorld();
    var furnace = ColdFurnace(world);
    ReflectionHelpers.SetField(furnace, "_cachedMixCount", 220);
    ReflectionHelpers.SetField(furnace, "_cachedRejectedCount", 50);

    var hopper = Hopper(world, Global(furnace, -1, 10, 0));
    var player = Substitute.For<IPlayer>();
    player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = hopper.Pos.Copy(),
        Face = BlockFacing.NORTH,
        SelectionBoxId = TunnelDoorVerbs.TallyControl,
      }
    );
    var sb = new StringBuilder();
    hopper.GetBlockInfo(player, sb);
    string info = sb.ToString();

    Assert.Contains(MixKey, info);
    Assert.Contains(WrongBurdenKey, info);
  }

  #endregion

  #region Core keeps only its slice

  [Fact]
  public void The_core_reads_the_hearth_and_drops_the_lines_that_moved_to_the_board() {
    var world = NewWorld();
    // GetBlockInfo is throttled on world-elapsed ms; past the interval it rebuilds.
    world.World.ElapsedMilliseconds.Returns(10000L);
    var furnace = ColdFurnace(world);
    Pool(furnace, 80, 0);
    ReflectionHelpers.SetField(furnace, "_cachedMixCount", 100);
    Assert.Equal(FurnaceState.Idle, furnace.State);

    string info = Info(furnace);

    Assert.Contains(MetalKey, info);
    Assert.DoesNotContain(MixKey, info);
    Assert.DoesNotContain(WrongBurdenKey, info);
    Assert.Contains(NoFuelKey, info);
  }

  #endregion

  #region Cupola

  [Fact]
  public void The_cupola_metal_line_shows_cast_iron_not_pig_iron() {
    var world = NewWorld();
    var furnace = CupolaFurnace(world);
    Pool(furnace, 60, 0);

    string info = MetalInfo(furnace);

    Assert.Contains(CastIronKey, info);
  }

  #endregion
}
