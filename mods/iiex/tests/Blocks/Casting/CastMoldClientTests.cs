using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Taking a cast out of a mold: by a click on the server, and answered without effect on the
/// client.</summary>
public class CastMoldClientTests {
  // Fails when TryTakeOut's side check is dropped and the client empties the mold itself.
  [Fact]
  public void A_client_take_out_leaves_the_cast_in_the_mold() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Attach(mold);
    mold.MetalContent = MoltenMetal.CreateStack(
      world.World,
      "game:ingot-iron",
      20f
    );
    mold.CurrentUnitAmount = 100;
    mold.Api = world.ClientApi;

    Assert.True(mold.TryTakeOut(Substitute.For<IPlayer>()));
    Assert.Equal(100, mold.CurrentUnitAmount);
    Assert.NotNull(mold.MetalContent);
  }

  private static (BlockCastMold, BlockEntityCastMold, TestPlayer) Filled(
    TestWorld world,
    float celsius
  ) {
    world.RegisterItem("game:ingot-iron", 1500f);
    BlockCastMold block = TestBlocks.Configure(
      new BlockCastMold(),
      "iiex:casting-mold-ingot",
      920
    );
    block.Attributes = ShippedAttributes.IngotMold;
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = block,
    };
    world.Place(mold.Pos, block, mold);
    world.Attach(mold);
    mold.MetalContent = MoltenMetal.CreateStack(
      world.World,
      "game:ingot-iron",
      celsius
    );
    mold.CurrentUnitAmount = 100;
    return (block, mold, world.Player());
  }

  private static bool Click(
    TestWorld world,
    BlockCastMold block,
    TestPlayer player
  ) =>
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = new BlockPos(0, 0, 0) }
    );

  // Fails when the block's click no longer takes a hardened cast out.
  [Fact]
  public void A_click_takes_the_hardened_cast_out() {
    var world = new TestWorld();
    var (block, mold, player) = Filled(world, 20f);

    Assert.True(Click(world, block, player));

    Assert.Equal(0, mold.CurrentUnitAmount);
    Assert.Equal(
      "game:ingot-iron",
      player.StackInSlot(0)?.Collectible.Code.ToString()
    );
  }

  // Fails when a liquid cast is given out, the click is left to the hand, or the line is not sent.
  [Fact]
  public void A_click_on_a_liquid_cast_is_refused_once() {
    var world = new TestWorld();
    var (block, mold, player) = Filled(world, 1600f);

    Assert.True(Click(world, block, player));

    Assert.Equal(100, mold.CurrentUnitAmount);
    player
      .ServerPlayer!.Received(1)
      .SendIngameError("iiex-castmold-toohot", null, Arg.Any<object[]>());
  }

  // Fails when a client mold relights on a glow change (mutant: the Side == Server test out of UpdateGlow). Fails when
  // it keeps a stale glow (mutant: _lastGlow not set).
  [Fact]
  public void A_client_mold_takes_its_glow_without_a_relight() {
    var world = new TestWorld();
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Attach(mold);
    mold.Api = world.ClientApi;
    ReflectionHelpers.SetField(mold, "_moldTemperature", 1000f);
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    ReflectionHelpers.Invoke(mold, "UpdateGlow");

    Assert.True(mold.GlowLightLevel > 0);
    Assert.Equal(mold.GlowLightLevel, mold.LitGlow);
    world
      .ClientApi.World.BlockAccessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }
}
