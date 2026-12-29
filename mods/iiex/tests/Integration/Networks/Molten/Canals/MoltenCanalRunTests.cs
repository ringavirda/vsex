using System;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a level canal run carries: the metal behind a start, and the cells it leaves.</summary>
public class MoltenCanalRunTests {
  private const int X = 64;
  private const int Y = 16;
  private const int Z = 70;
  private const string Iron = "game:ingot-iron";

  internal static TestWorld Stand() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterItem(Iron, 1500f);
    foreach (
      ExBlockDef def in BlockMoltenCanal
        .Definitions("iiex")
        .Concat(BlockMoltenCanalStart.Definitions("iiex"))
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (
          variant.Code.Contains("-red-", StringComparison.Ordinal)
          || variant.Code.Contains("-start-", StringComparison.Ordinal)
        )
          world.DefineBlock(def, variant);
    return world;
  }

  internal static BlockPos At(int z, int y = Y) => new(X, y, z);

  private static Block Code(TestWorld world, string code) =>
    world.World.GetBlock(new AssetLocation(code));

  internal static void PlaceLevel(TestWorld world, int z, int y = Y) {
    var be = new BlockEntityMoltenCanal();
    world.Place(At(z, y), Code(world, "iiex:molten-canal-straight-red-ns"), be);
    world.Attach(be);
  }

  internal static BlockEntityMoltenCanalStart PlaceStart(
    TestWorld world,
    int z,
    int y = Y - 1
  ) {
    var be = new BlockEntityMoltenCanalStart();
    world.Place(At(z, y), Code(world, "iiex:molten-canal-start-fire-n"), be);
    world.Attach(be);
    return be;
  }

  #region The run

  // Fails when CanalDefaultUnitCapacity is 50: the run behind the start carries about 40 u/s and the cells settle at the skin out of a 50.
  [Fact]
  public void A_level_run_behind_a_start_carries_a_hundred_units_a_second_and_leaves_the_skin() {
    TestWorld world = Stand();
    BlockEntityMoltenCanalStart start = PlaceStart(world, Z, Y);
    world.AddNode(At(Z), "molten");
    for (int z = Z - 1; z >= Z - 4; z--) {
      PlaceLevel(world, z);
      world.AddNode(At(z), "molten");
    }
    BlockEntityMoltenCanal[] cells =
    [
      .. Enumerable
        .Range(Z - 4, 4)
        .Select(z => (BlockEntityMoltenCanal)world.GetBlockEntity(At(z))!),
    ];
    var drained = new System.Collections.Generic.List<int>();

    for (int i = 0; i < 30; i++) {
      start.PushMetalRaw(100, Iron, 1500f, world.World);
      world.Tick();
      drained.Add(cells[0].DrainMetal(100));
    }
    Assert.All(drained.Skip(10), amount => Assert.Equal(100, amount));

    for (int i = 0; i < 6; i++) {
      world.Tick();
      cells[0].DrainMetal(100);
    }
    Assert.Equal(
      [10, 10, 10, 10],
      cells.Skip(1).Select(c => (int)c.CellAmount).Append((int)start.CellAmount)
    );
  }

  #endregion
}
