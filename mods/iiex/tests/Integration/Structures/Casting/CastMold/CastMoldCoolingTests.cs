using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast-iron mold's body shedding its heat-sink glow with the calendar.</summary>
public class CastMoldCoolingTests {
  // Fails when the body drops 25 a tick in place of CastMoldBodyCooldownPerHour per calendar hour.
  [Fact]
  public void The_mould_body_cools_by_game_hours() {
    var world = new TestWorld();
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Initialize(mold);
    ReflectionHelpers.SetField(mold, "_moldTemperature", 1000f);

    world.AdvanceHours(0.4);
    ReflectionHelpers.Invoke(mold, "OnServerTick");

    Assert.Equal(
      IiexValues.MoltenAmbientTemperature,
      (float)ReflectionHelpers.GetField(mold, "_moldTemperature")!
    );
  }

  // Fails when the mold's relight drops the removal of the last lit light: a cooled body stays lit.
  [Fact]
  public void A_body_that_cools_dark_removes_the_light_it_last_showed() {
    var world = new TestWorld();
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Initialize(mold);
    ReflectionHelpers.SetField(mold, "_moldTemperature", 1000f);
    ReflectionHelpers.Invoke(mold, "UpdateGlow");
    byte lit = mold.GlowLightLevel;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    world.AdvanceHours(0.4);
    ReflectionHelpers.Invoke(mold, "OnServerTick");
    world.AdvanceHours(GlowHold.Hours + 0.01);
    ReflectionHelpers.Invoke(mold, "OnServerTick");

    Assert.Equal(0, mold.GlowLightLevel);
    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, mold.Pos);
  }

  // Fails when Initialize leaves the last glow at 0: a mold loaded hot never takes its light out as it cools.
  [Fact]
  public void A_body_loaded_hot_removes_its_loaded_light_when_it_cools_dark() {
    var world = new TestWorld();
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Initialize(mold);
    ReflectionHelpers.SetField(mold, "_moldTemperature", 1000f);
    ReflectionHelpers.SetField(mold, "_lastGlow", (byte)0);
    world.Initialize(mold);
    byte lit = mold.GlowLightLevel;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    world.AdvanceHours(0.4);
    ReflectionHelpers.Invoke(mold, "OnServerTick");
    world.AdvanceHours(GlowHold.Hours + 0.01);
    ReflectionHelpers.Invoke(mold, "OnServerTick");

    Assert.Equal(0, mold.GlowLightLevel);
    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, mold.Pos);
  }

  // Fails when the mold syncs a received pour as MarkDirty(true): the redraw packet is a same-id exchange that removes
  // and places the lit cell's light.
  [Fact]
  public void A_received_pour_syncs_the_entity_and_sends_no_redraw_packet() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Initialize(mold);
    world.Accessor.ClearReceivedCalls();
    int amount = 20;

    mold.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, "game:ingot-iron", 1400f)!,
      ref amount,
      1400f
    );

    Assert.Equal(0, amount);
    world.Accessor.Received().MarkBlockEntityDirty(mold.Pos);
    world.Accessor.DidNotReceive().MarkBlockDirty(mold.Pos, Arg.Any<IPlayer>());
  }

  // Fails when the mold syncs its pour as MarkDirty(true): the redraw packet is a same-id exchange that removes and
  // places the lit cell's light.
  [Fact]
  public void A_pour_over_syncs_the_entity_and_sends_no_redraw_packet() {
    var world = new TestWorld();
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Initialize(mold);
    world.Accessor.ClearReceivedCalls();

    mold.OnPourOver();

    world.Accessor.Received().MarkBlockEntityDirty(mold.Pos);
    world.Accessor.DidNotReceive().MarkBlockDirty(mold.Pos, Arg.Any<IPlayer>());
  }

  // Fails when a broken mold leaves its light (mutant: the GlowRelight.Clear call of BlockEntityCastMold.OnBlockRemoved
  // removed).
  [Fact]
  public void A_broken_hot_mold_takes_its_light_out() {
    var world = new TestWorld();
    var mold = new BlockEntityCastMold {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-mold-ingot", 920),
    };
    world.Initialize(mold);
    ReflectionHelpers.SetField(mold, "_moldTemperature", 1000f);
    ReflectionHelpers.Invoke(mold, "UpdateGlow");
    byte lit = mold.LitGlow;
    Assert.True(lit > 0);
    world.Accessor.ClearReceivedCalls();

    mold.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(world.Accessor, lit, mold.Pos);
    Assert.Equal(0, mold.LitGlow);
  }
}
