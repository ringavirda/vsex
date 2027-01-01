using System.Linq;
using ExpandedLib.Testing;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using SteelmakingExpanded.BlockStructures.BlastFurnace.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>What a furnace that goes out with metal in its hearth leaves behind: the two frozen blocks, and what
/// they give when mined.</summary>
public class FrozenHearthTests {
  private const int Charge = 320;

  private static readonly BlockPos First = new(0, 14, 2);
  private static readonly BlockPos Second = new(1, 14, 2);

  private readonly BlastFurnaceRig _rig = new(burden: Charge, pileSize: 16);

  public FrozenHearthTests() {
    var block = new BlockSolidifiedIron { EntityClass = "SolidifiedIron" };
    _rig.World.Register(
      TestBlocks.Configure(block, "smex:solidifiediron", 170)
    );
    _rig.World.RegisterBlockEntityFactory(
      "SolidifiedIron",
      () => new BlockEntitySolidifiedIron()
    );
    _rig.World.RegisterItem("game:metalbit-iron");
    _rig.World.RegisterItem("smex:burden");
  }

  private void GoOut(float iron, float slag) {
    _rig.SetState(BlastFurnaceState.Melting).SetMoltenIron(iron);
    ReflectionHelpers.SetField(_rig.Furnace, "_moltenSlag", slag);
    _rig.LoseStructure();
  }

  private ItemStack[] Mine(BlockPos pos) =>
    _rig.World.GetBlock(pos) is BlockSolidifiedIron frozen
      ? frozen.GetDrops(_rig.World.World, pos, null!)
      : [];

  private int Mined(string code) =>
    new[] { First, Second }
      .SelectMany(Mine)
      .Where(s => s.Collectible.Code.ToString() == code)
      .Sum(s => s.StackSize);

  // Fails when a frozen block does not take the stack of the pile it replaces.
  [Fact]
  public void The_burden_under_the_frozen_iron_comes_back_when_it_is_mined() {
    GoOut(iron: 600f, slag: 0f);

    Assert.Equal(Charge - 32, _rig.HearthBurden);
    Assert.Equal(32, Mined("smex:burden"));
  }

  // Fails when the slag is dropped on going out.
  [Fact]
  public void The_slag_comes_back_one_item_for_five_units() {
    GoOut(iron: 600f, slag: 104f);

    Assert.Equal(20, Mined("smex:slag"));
    Assert.Equal(120, Mined("game:metalbit-iron"));
  }

  // Fails when the second block is set without a bit in it, and when under one bit still sets the first.
  [Theory]
  [InlineData(4f, 0, 0)]
  [InlineData(7f, 1, 1)]
  [InlineData(12f, 2, 2)]
  public void A_frozen_block_stands_only_where_it_holds_a_bit(
    float iron,
    int blocks,
    int bits
  ) {
    GoOut(iron, slag: 0f);

    Assert.Equal(
      blocks,
      new[] { First, Second }.Count(p =>
        _rig.World.GetBlock(p) is BlockSolidifiedIron
      )
    );
    Assert.Equal(bits, Mined("game:metalbit-iron"));
    Assert.Equal(0, Mined("smex:solidifiediron"));
    Assert.Equal(Charge, _rig.HearthBurden + Mined("smex:burden"));
  }

  // Fails when the slag is lost with an iron too little for a block.
  [Fact]
  public void The_slag_over_too_little_iron_falls_out_one_item_for_five_units() {
    GoOut(iron: 4f, slag: 104f);

    Assert.Equal(
      20,
      _rig.World.Drops.Where(s => s.Collectible.Code.Path == "slag")
        .Sum(s => s.StackSize)
    );
    Assert.Equal(Charge, _rig.HearthBurden);
  }

  // Fails when a pile that holds no burden is overwritten with its stack in it.
  [Fact]
  public void A_pile_of_other_fuel_under_the_frozen_iron_falls_out() {
    var coke = new Item { Code = new AssetLocation("game", "coke") };
    _rig.HearthPiles.First(p => p.Pos.Equals(First)).inventory[0].Itemstack =
      new ItemStack(coke, 9);

    GoOut(iron: 600f, slag: 0f);

    Assert.Equal(
      9,
      _rig.World.Drops.Where(s => s.Collectible.Code.Path == "coke")
        .Sum(s => s.StackSize)
    );
  }

  // Fails when the two counts are not saved, or when an old tree reads as holding any.
  [Fact]
  public void The_burden_and_slag_survive_a_save_and_an_old_block_holds_none() {
    var tree = new TreeAttribute();
    GoOut(iron: 600f, slag: 100f);
    Frozen(First).ToTreeAttributes(tree);

    Frozen(First).FromTreeAttributes(new TreeAttribute(), _rig.World.World);
    Assert.Equal(16, Mined("smex:burden"));
    Assert.Equal(0, Mined("smex:slag"));

    Frozen(First).FromTreeAttributes(tree, _rig.World.World);
    Assert.Equal(32, Mined("smex:burden"));
    Assert.Equal(20, Mined("smex:slag"));
  }

  private BlockEntitySolidifiedIron Frozen(BlockPos pos) =>
    (BlockEntitySolidifiedIron)_rig.World.Accessor.GetBlockEntity(pos)!;
}
