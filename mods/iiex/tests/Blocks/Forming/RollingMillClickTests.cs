using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill's clicks with a piece between the rolls, the top roll raised or a set
/// being swapped.</summary>
public class RollingMillClickTests {
  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    BlockRollingMill Block,
    BlockPos Pos
  ) Fitted() {
    var (world, mill, block, pos) = RollingMillGapTests.FittedMill(
      "flat",
      "flat"
    );
    return (world, mill, block, pos);
  }

  private static void Rolling(TestWorld world, BlockEntityRollingMill mill) {
    var piece = new ItemStack(world.RegisterItem("iiex:stock-bloom"));
    Assert.True(mill.BeginPass(0.25f, 3f, 40f, 1100f, 3.7f, piece));
    Assert.True(mill.IsRolling);
  }

  private static string[] Told(TestPlayer player) =>
    [
      .. player
        .ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!),
    ];

  private static bool Has(TestPlayer player, string code) =>
    Enumerable
      .Range(0, TestPlayer.HotbarSlots)
      .Any(i => player.StackInSlot(i)?.Collectible.Code.ToString() == code);

  // Fails when a set offered to the rolls of a turning pass replaces the fitted one, or leaves the hand.
  [Fact]
  public void A_set_swapped_under_a_turning_pass_is_refused_and_kept() {
    var (world, mill, block, pos) = Fitted();
    ItemStack fitted = mill.Inventory[
      BlockEntityRollingMill.RollSetSlot
    ].Itemstack;
    Rolling(world, mill);
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.RollSet(world, "grooved"));

    Assert.True(
      RollingMillGapTests.Click(
        block,
        world,
        player,
        pos,
        pos,
        BlockRollingMill.RollsControl
      )
    );

    Assert.Equal(["iiex-rollingmill-busy"], Told(player));
    Assert.Same(
      fitted,
      mill.Inventory[BlockEntityRollingMill.RollSetSlot].Itemstack
    );
    Assert.True(Has(player, "iiex:rollset-grooved"));
  }

  // Fails when a swap at rest does not hand the old set back.
  [Fact]
  public void A_set_swapped_at_rest_gives_the_old_one_back() {
    var (world, mill, block, pos) = Fitted();
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.RollSet(world, "grooved"));

    Assert.True(
      RollingMillGapTests.Click(
        block,
        world,
        player,
        pos,
        pos,
        BlockRollingMill.RollsControl
      )
    );

    Assert.Equal("grooved", mill.RollSet!.Family);
    Assert.True(Has(player, "iiex:rollset-flat"));
    Assert.False(Has(player, "iiex:rollset-grooved"));
  }

  // Fails when stock fed while a piece is between the rolls is taken, or passes without a line.
  [Fact]
  public void Stock_fed_under_a_turning_pass_is_refused_and_kept() {
    var (world, mill, block, pos) = Fitted();
    Rolling(world, mill);
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(RollingMillGapTests.HotPiece(world, Stock.Bloom, 2.0f));

    Assert.True(
      RollingMillGapTests.Click(
        block,
        world,
        player,
        pos,
        mill.InputDeck,
        RollingMillGapTests.FeedBox(mill)
      )
    );

    Assert.Equal(["iiex-rollingmill-busy"], Told(player));
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a raised stand keeps its set from the wrench.
  [Fact]
  public void A_wrench_takes_the_set_off_a_raised_stand() {
    var (world, mill, block, pos) = Fitted();
    Assert.True(mill.TryRaiseToTop(out _));
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(new ItemStack(world.RegisterItem("game:wrench-iron")));

    Assert.True(
      RollingMillGapTests.Click(
        block,
        world,
        player,
        pos,
        pos,
        BlockRollingMill.RollsControl
      )
    );

    Assert.Null(mill.RollSet);
    Assert.Empty(Told(player));
    Assert.True(Has(player, "iiex:rollset-flat"));
  }

  // Fails when a sneaking click with a block on the principal works a control instead of placing.
  [Fact]
  public void Sneaking_with_a_block_on_the_principal_leaves_the_mill_alone() {
    var (world, mill, block, pos) = Fitted();
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:soil", 7))
    );
    player.Player.Entity.Controls.ShiftKey = true;

    Assert.False(
      block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection {
          Position = pos,
          SelectionBoxId = BlockRollingMill.ScrewEastControl,
        }
      )
    );

    Assert.Empty(Told(player));
  }

  // Fails when sneaking with a block on a filler works the screw instead of placing.
  [Fact]
  public void Sneaking_with_a_block_on_a_filler_leaves_the_mill_alone() {
    var (world, mill, block, pos) = Fitted();
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:torch", 7))
    );
    player.Player.Entity.Controls.ShiftKey = true;

    Assert.False(
      RollingMillGapTests.Click(
        block,
        world,
        player,
        pos,
        pos.AddCopy(1, 1, 0),
        BlockRollingMill.ScrewEastControl,
        sneak: true
      )
    );

    Assert.Empty(Told(player));
  }
}
