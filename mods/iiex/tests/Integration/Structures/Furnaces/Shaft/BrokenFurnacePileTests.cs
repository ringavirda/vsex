using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft furnace broken at its hearth takes its charge piles with it.</summary>
public class BrokenFurnacePileTests {
  // 0 fills either rig to capacity.
  private const int Charge = 0;

  private const string LiningBrick = "game:refractorybrick-fired-tier1";

  // One brick a lined face of the hearth's two courses.
  private const int CupolaLiningBricks = 4 + 4;
  private const int ColdBlastLiningBricks = 11 + 14;

  private static (TestWorld World, BlockEntityFurnaceCore Core) Stand(
    bool cupola
  ) {
    if (cupola) {
      var rig = new CupolaRig(charge: Charge);
      rig.World.RegisterItem(CupolaRig.CokeCode);
      return (rig.World, rig.Furnace);
    }
    var cold = new ColdBlastFurnaceRig(charge: Charge);
    cold.World.RegisterItem(LiningBrick);
    return (cold.World, cold.Core);
  }

  private static bool IsPile(TestWorld world, BlockPos pos) =>
    world.Accessor.GetBlock(pos).Code?.ToShortString()
    == BlockChargePile.PileCode.ToShortString();

  private static IPlayer Player(EnumGameMode mode) {
    var player = Substitute.For<IPlayer>();
    player.WorldData.CurrentGameMode.Returns(mode);
    return player;
  }

  // Stands piles where an adjoining furnace's shaft would be, past this one's footprint.
  private static List<BlockPos> NeighbourPiles(
    TestWorld world,
    BlockEntityFurnaceCore core
  ) {
    Block pile = world.World.GetBlock(BlockChargePile.PileCode)!;
    List<BlockPos> cells =
    [
      .. core.ChargeableCells.Select(c => c.AddCopy(8, 0, 0)),
    ];
    foreach (BlockPos pos in cells)
      world.Accessor.SetBlock(pile.BlockId, pos);
    return cells;
  }

  [Theory]
  [InlineData(false, EnumGameMode.Creative)]
  [InlineData(false, EnumGameMode.Survival)]
  [InlineData(true, EnumGameMode.Creative)]
  [InlineData(true, EnumGameMode.Survival)]
  public void A_broken_furnace_leaves_no_pile_in_its_shaft(
    bool cupola,
    EnumGameMode mode
  ) {
    var (world, core) = Stand(cupola);
    // The engine's break reaches the entity only through a block that names a class, as shipped.
    core.Block.EntityClass = core.GetType().Name;
    core.SyncChargeBlocks();
    List<BlockPos> shaft = [.. core.ChargeableCells];
    Assert.True(
      shaft.Where(p => IsPile(world, p)).Select(p => p.Y).Distinct().Count()
        > 1,
      "the charge should stand several layers high"
    );
    List<BlockPos> neighbour = NeighbourPiles(world, core);
    Dictionary<string, int> charged = ByCode(
      core.ShaftColumns.Values.SelectMany(c =>
        BlockEntityChargePile
          .WholeItems(world.World, core, c.Segments)
          .Select(w => w.Stack)
      )
    );
    Assert.NotEmpty(charged);
    int before = world.Spawns.Count;

    world.Accessor.BreakBlock(core.Pos, Player(mode));

    Assert.Equal(0, world.Accessor.GetBlock(core.Pos).Id);
    Assert.DoesNotContain(shaft, p => IsPile(world, p));
    Assert.All(neighbour, p => Assert.True(IsPile(world, p)));
    Dictionary<string, int> fell = ByCode(
      world.Spawns.Skip(before).Select(s => s.Stack)
    );
    if (mode == EnumGameMode.Creative)
      Assert.Empty(fell);
    else {
      charged.Add(
        LiningBrick,
        cupola ? CupolaLiningBricks : ColdBlastLiningBricks
      );
      Assert.Equal(charged, fell);
    }
  }

  private static Dictionary<string, int> ByCode(
    IEnumerable<ItemStack> stacks
  ) =>
    stacks
      .GroupBy(s => s.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));
}
