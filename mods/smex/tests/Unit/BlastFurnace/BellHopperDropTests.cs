using System.Linq;
using ExpandedLib.Testing;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>The bell hopper at a chunk's edge: burden leaves its store only into a pile that takes it.</summary>
public class BellHopperDropTests {
  private const int Stock = 24;
  private const int Rock = 95;

  // Rock stands two under the bell, so it looks at y = 15 only; the chunk border is at z = 32.
  private static readonly BlockPos BellPos = new(5, 16, 31);
  private static readonly BlockPos Free = new(4, 15, 30);

  private readonly TestWorld _world = new();
  private readonly BlockEntityHopperBell _bell;

  public BellHopperDropTests() {
    _bell = new BlockEntityHopperBell {
      Pos = BellPos.Copy(),
      Block = TestBlocks.Configure(new Block(), "smex:hopperbell", 90),
    };
    _world.Place(BellPos, _bell.Block, _bell);
    _world.Attach(_bell);
    var hopper = new BlockEntityHopperReinforced {
      Block = TestBlocks.Configure(new Block(), "smex:hopperreinforced", 91),
    };
    _world.Place(BellPos.UpCopy(), hopper.Block, hopper);
    _world.Attach(hopper);
    ReflectionHelpers.SetField(_bell, "_burdenMagazine", Stock);
    ReflectionHelpers.SetField(
      _bell,
      "_burdenItem",
      new Item { Code = new AssetLocation("smex", "burden"), ItemId = 4242 }
    );

    for (int y = 12; y <= 15; y++)
      for (int x = 4; x <= 6; x++)
        for (int z = 30; z <= 31; z++)
          _world.Place(
            new BlockPos(x, y, z),
            TestBlocks.Configure(new Block(), "game:rock", Rock)
          );
    _world.UnloadChunkAt(new BlockPos(5, 13, 32));
  }

  private void RegisterPile(bool withEntity) {
    var pile = new Block();
    if (withEntity)
      pile.EntityClass = "CoalPile";
    _world.Register(TestBlocks.Configure(pile, "game:coalpile", 96));
    _world.RegisterBlockEntityFactory(
      "CoalPile",
      () => new BlockEntityCoalPile()
    );
  }

  private void Tick() => ReflectionHelpers.Invoke(_bell, "OnServerTick", 1f);

  private int Piled(BlockPos pos) =>
    (_world.Accessor.GetBlockEntity(pos) as BlockEntityItemPile)?.inventory.Sum(
      s => s.StackSize
    ) ?? 0;

  // Fails when a cell of an unloaded chunk, which reads as air, is a place for a pile.
  [Fact]
  public void It_passes_the_unloaded_cell_by_for_a_free_one() {
    RegisterPile(withEntity: true);
    _world.Place(Free, new Block { Replaceable = 9999, Code = new("air") });

    Tick();

    Assert.Equal(SmexValues.HopperDropAmount, Piled(Free));
    Assert.Equal(Stock - SmexValues.HopperDropAmount, _bell.BurdenMagazine);
  }

  [Fact]
  public void It_keeps_its_burden_when_only_unloaded_cells_are_free() {
    RegisterPile(withEntity: true);

    Tick();

    Assert.Equal(Stock, _bell.BurdenMagazine);
  }

  // Fails when the store pays for a drop no pile took.
  [Fact]
  public void It_keeps_its_burden_when_the_pile_does_not_stand() {
    RegisterPile(withEntity: false);
    _world.Place(Free, new Block { Replaceable = 9999, Code = new("air") });

    Tick();

    Assert.Equal(Stock, _bell.BurdenMagazine);
  }
}
