using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The shank ladle stores a single liquid metal as an <see cref="ILiquidMetalSink"/>: it accepts
/// matching metal up to capacity, rejects a foreign metal, and tracks temperature for its glow and drops.
/// </summary>
public class ShankLadleTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:ingot-copper", 1084f);
    world.RegisterItem("game:metalbit-iron");
    return world;
  }

  private static readonly Vec3d Bowl = new(0.5, 0.5, 0.5);

  private static BlockEntityShankLadle Ladle(TestWorld world) {
    var be = new BlockEntityShankLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-shankladle-riveted-dried-n",
        50
      ),
    };
    world.Attach(be);
    be.BeginFill(Bowl);
    return be;
  }

  private static BlockEntityShankLadle WetLadle(TestWorld world) {
    var be = new BlockEntityShankLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-shankladle-riveted-wet-n",
        51,
        ("construction", "riveted"),
        ("daub", "wet"),
        ("side", "n")
      ),
    };
    world.Attach(be);
    be.BeginFill(Bowl);
    return be;
  }

  private static ItemStack Metal(TestWorld world, string code, float temp) =>
    MoltenMetal.CreateStack(world.World, code, temp)!;

  #region Wet and dried

  // Fails when the wet check is removed from CanReceiveAny, CanReceive or ReceiveLiquidMetal: a wet ladle takes the pour.
  [Fact]
  public void A_wet_ladle_refuses_a_pour_and_takes_no_metal() {
    var world = NewWorld();
    var be = WetLadle(world);
    var pour = Metal(world, Iron, 1300f);

    Assert.False(be.CanReceiveAny);
    Assert.False(be.CanReceive(pour));
    int amount = 30;
    be.ReceiveLiquidMetal(pour, ref amount, 1300f);

    Assert.Equal(30, amount);
    Assert.Equal(0, be.CurrentUnitAmount);
    Assert.Null(be.MetalContent);
  }

  // Fails when smeltedStack names the wet variant: the campfire cooks a wet ladle into a wet ladle.
  [Theory]
  [InlineData("riveted", "n")]
  [InlineData("cast", "e")]
  public void A_campfire_cook_turns_the_wet_stack_into_the_dried_block(
    string construction,
    string side
  ) {
    var world = NewWorld();
    JObject def = BlockShankLadle.Definitions("iiex").Single().ToJson();
    JObject props = (JObject)
      def["combustiblePropsByType"]![$"*-{construction}-wet-{side}"]!;
    var wet = TestBlocks.Configure(
      new Block(),
      $"iiex:molten-shankladle-{construction}-wet-{side}",
      52,
      ("construction", construction),
      ("daub", "wet"),
      ("side", side)
    );
    wet.CombustibleProps = new JsonObject(
      props
    ).AsObject<CombustibleProperties>();
    var dried = TestBlocks.Configure(
      new Block(),
      $"iiex:molten-shankladle-{construction}-dried-{side}",
      53,
      ("construction", construction),
      ("daub", "dried"),
      ("side", side)
    );
    world.Register(wet);
    world.Register(dried);
    wet.CombustibleProps.SmeltedStack.Resolve(world.World, "shank ladle");
    var input = new DummySlot(new ItemStack(wet));
    var output = new DummySlot();

    Assert.True(wet.CanSmelt(world.World, null!, input.Itemstack, null));
    Assert.Equal(600f, wet.CombustibleProps.MeltingPoint);
    wet.DoSmelt(world.World, null!, input, output);

    Assert.Equal(dried.Id, output.Itemstack.Block.Id);
    Assert.False(BlockShankLadle.IsWet(output.Itemstack.Block));
  }

  #endregion

  #region Filled in the hand

  private static BlockShankLadle HeldBlock(string daub) =>
    TestBlocks.Configure(
      new BlockShankLadle(),
      $"iiex:molten-shankladle-riveted-{daub}-n",
      60,
      ("construction", "riveted"),
      ("daub", daub),
      ("side", "n")
    );

  private static (ItemStack content, int units) Carried(
    TestWorld world,
    ItemStack vessel
  ) => MoltenContents.Read(vessel, MoltenContents.BarrelUnitsKey, world.World);

  // Fails when the units are not written onto the stack: the ladle comes out empty.
  [Fact]
  public void A_dried_ladle_filled_in_the_hand_carries_the_units_and_runs() {
    var world = NewWorld();
    var block = HeldBlock("dried");
    var vessel = new ItemStack(block);

    int taken = block.FillHeld(
      world.World,
      vessel,
      Metal(world, Iron, 1600f),
      250
    );

    Assert.Equal(250, taken);
    var (content, units) = Carried(world, vessel);
    Assert.Equal(250, units);
    Assert.Equal(Iron, content.Collectible.Code.ToString());
    Assert.True(BlockShankLadle.Runs(world.World, content));
  }

  // Fails when the cooldown is not stamped: the carried metal cools at the game's default, not the ladle's.
  [Fact]
  public void The_carried_metal_cools_at_the_ladle_s_own_rate() {
    var world = NewWorld();
    var block = HeldBlock("dried");
    var vessel = new ItemStack(block);

    block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 100);

    var (content, _) = Carried(world, vessel);
    Assert.Equal(
      LadleCooling.ShankRate(100, null),
      ((ITreeAttribute)content.Attributes["temperature"]).GetFloat(
        "cooldownSpeed"
      ),
      3
    );
  }

  // Fails when the fill is not capped at the room left: 600 + 100 units are written.
  [Fact]
  public void A_fill_in_the_hand_stops_at_the_ladle_s_capacity() {
    var world = NewWorld();
    var block = HeldBlock("dried");
    var vessel = new ItemStack(block);
    block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 500);

    int taken = block.FillHeld(
      world.World,
      vessel,
      Metal(world, Iron, 1600f),
      300
    );

    Assert.Equal(block.MaxUnits - 500, taken);
    Assert.Equal(block.MaxUnits, Carried(world, vessel).units);
    Assert.Equal(
      0,
      block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 10)
    );
  }

  // Fails when the wet check is dropped: a wet ladle takes the fill.
  [Fact]
  public void A_wet_ladle_takes_no_fill_in_the_hand() {
    var world = NewWorld();
    var block = HeldBlock("wet");
    var vessel = new ItemStack(block);

    Assert.Equal(
      0,
      block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 100)
    );
    Assert.Equal(0, Carried(world, vessel).units);
  }

  // Fails when the metal match is dropped: copper is poured onto iron.
  [Fact]
  public void A_ladle_holding_one_metal_takes_no_other_in_the_hand() {
    var world = NewWorld();
    var block = HeldBlock("dried");
    var vessel = new ItemStack(block);
    block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 100);

    int taken = block.FillHeld(
      world.World,
      vessel,
      Metal(world, "game:ingot-copper", 1200f),
      100
    );

    Assert.Equal(0, taken);
    Assert.Equal(100, Carried(world, vessel).units);
  }

  #endregion

  #region Receiving metal

  [Fact]
  public void An_empty_ladle_can_receive_and_is_not_full() {
    var world = NewWorld();
    var be = Ladle(world);
    Assert.True(be.CanReceiveAny);
    Assert.False(be.IsFull);
  }

  [Fact]
  public void ReceiveLiquidMetal_stores_metal_and_consumes_the_amount() {
    var world = NewWorld();
    var be = Ladle(world);

    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref amount, 1300f);

    Assert.Equal(0, amount);
    Assert.Equal(30, be.CurrentUnitAmount);
    Assert.NotNull(be.MetalContent);
    Assert.Equal(1300f, be.Temperature, 0);
  }

  [Fact]
  public void ReceiveLiquidMetal_clamps_to_capacity_and_returns_overflow() {
    var world = NewWorld();
    var be = Ladle(world);

    int amount = be.MaxUnitAmount + 25;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref amount, 1300f);

    Assert.Equal(be.MaxUnitAmount, be.CurrentUnitAmount);
    Assert.Equal(25, amount); // overflow stays with the caller
    Assert.True(be.IsFull);
    Assert.False(be.CanReceiveAny);
  }

  [Fact]
  public void ReceiveLiquidMetal_rejects_a_foreign_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    int first = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref first, 1300f);

    int amount = 20;
    be.ReceiveLiquidMetal(
      Metal(world, "game:ingot-copper", 1000f),
      ref amount,
      1000f
    );

    Assert.Equal(20, amount); // nothing taken
    Assert.Equal(20, be.CurrentUnitAmount);
  }

  // Fails when CanReceive asks GetMoldedStacks for a drop again: a ladle has none, so a crucible poured over it moves nothing.
  [Fact]
  public void CanReceive_is_a_capacity_test_for_a_hand_pour() {
    var world = NewWorld();
    var be = Ladle(world);
    var pour = Metal(world, Iron, 1300f);
    Assert.True(be.CanReceive(pour));

    int first = be.MaxUnitAmount - 1;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref first, 1300f);
    Assert.True(be.CanReceive(pour)); // one unit of room left

    int rest = 1;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref rest, 1300f);
    Assert.False(be.CanReceive(pour));
  }

  // Fails when CanReceive drops the check that a ladle holding one metal refuses another.
  [Fact]
  public void CanReceive_rejects_a_foreign_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    int first = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref first, 1300f);

    Assert.False(be.CanReceive(Metal(world, "game:ingot-copper", 1000f)));
  }

  #endregion

  #region Placed help

  private static string[] HelpCodes(TestWorld world, BlockEntityShankLadle be) {
    var block = TestBlocks.Configure(
      new BlockShankLadle(),
      be.Block.Code.ToString(),
      be.Block.Id,
      be.Block.Variant.Select(v => (v.Key, v.Value)).ToArray()
    );
    be.Block = block;
    world.Accessor.GetBlockEntity(be.Pos).Returns(be);
    var player = Substitute.For<IPlayer>();
    return
    [
      .. block
        .GetPlacedBlockInteractionHelp(
          world.World,
          new BlockSelection { Position = be.Pos.Copy() },
          player
        )
        .Select(w => w.ActionLangCode),
    ];
  }

  // Fails when the pour line is gated on the ladle being unhardened instead of on CanReceiveAny: a cold ladle with room shows no pour.
  [Fact]
  public void A_hardened_ladle_with_room_shows_the_pour() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 300f), ref amount, 300f);
    Assert.True(be.IsHardened);
    Assert.True(be.CanReceiveAny);

    Assert.Contains("iiex:blockhelp-shankladle-pour", HelpCodes(world, be));
  }

  // Fails when the pour line ignores a full ladle.
  [Fact]
  public void A_full_ladle_shows_no_pour() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = be.MaxUnitAmount;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref amount, 1300f);
    Assert.True(be.IsFull);

    Assert.DoesNotContain(
      "iiex:blockhelp-shankladle-pour",
      HelpCodes(world, be)
    );
  }

  // Fails when the pour line ignores the wet daub.
  [Fact]
  public void A_wet_ladle_shows_no_pour() {
    var world = NewWorld();
    var be = WetLadle(world);

    Assert.DoesNotContain(
      "iiex:blockhelp-shankladle-pour",
      HelpCodes(world, be)
    );
  }

  #endregion

  #region Thermal state

  [Theory]
  [InlineData(1400f, false)] // liquid
  [InlineData(300f, true)] // below the hardened threshold
  public void IsHardened_tracks_the_stored_temperature(
    float temp,
    bool hardened
  ) {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, temp), ref amount, temp);

    Assert.Equal(hardened, be.IsHardened);
  }

  [Theory]
  [InlineData(400f, 0)] // below glow floor
  [InlineData(800f, 12)] // third step, from 740
  public void GlowLightLevel_follows_the_metal_temperature(float temp, int glow) {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, temp), ref amount, temp);

    Assert.Equal((byte)glow, be.GlowLightLevel);
  }

  // Fails when Initialize leaves the last glow at 0: a ladle loaded hot never takes its light out as it cools.
  [Fact]
  public void A_ladle_loaded_hot_removes_its_loaded_light_when_it_cools_dark() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 800f), ref amount, 800f);
    ReflectionHelpers.SetField(be, "_lastGlow", (byte)0);
    world.Initialize(be);
    Assert.Equal(12, be.GlowLightLevel);
    MoltenMetal.SetTemperature(world.World, be.MetalContent!, 20f);
    world.AdvanceHours(1);
    world.Accessor.ClearReceivedCalls();
    world.AdvanceBlockEntityTime(1000);
    world.AdvanceHours(GlowHold.Hours + 0.01);
    world.AdvanceBlockEntityTime(1000);
    Assert.Equal(0, be.GlowLightLevel);

    GlowRelightTests.ReceivedRemoval(world.Accessor, 12, be.Pos);
  }

  // Fails when the client ladle takes the glow and leaves its cell unlit (mutant: the GlowRelight.Follow call removed),
  // or keeps a stale glow (mutant: _lastGlow not set).
  [Fact]
  public void A_synced_glow_level_change_lights_the_clients_cell_once() {
    var world = NewWorld();
    var source = Ladle(world);
    int amount = 20;
    source.ReceiveLiquidMetal(Metal(world, Iron, 800f), ref amount, 800f);
    var tree = new TreeAttribute();
    source.ToTreeAttributes(tree);

    var be = new BlockEntityShankLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-shankladle-riveted-dried-n",
        50
      ),
    };
    be.Api = world.ClientApi;
    world.ClientApi.World.BlockAccessor.ClearReceivedCalls();

    be.FromTreeAttributes(tree, world.ClientApi.World);
    Assert.Equal(12, be.GlowLightLevel);
    Assert.Equal(12, be.LitGlow);
    world
      .ClientApi.World.BlockAccessor.Received(1)
      .ExchangeBlock(Arg.Any<int>(), be.Pos);
    world
      .ClientApi.World.BlockAccessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
  }

  // Fails when the ladle syncs a pour as MarkDirty(true): the redraw packet is a same-id exchange that removes and
  // places the lit cell's light.
  [Fact]
  public void A_pour_syncs_the_entity_and_sends_no_redraw_packet() {
    var world = NewWorld();
    var be = Ladle(world);
    world.Initialize(be);
    world.Accessor.ClearReceivedCalls();
    int amount = 20;

    be.ReceiveLiquidMetal(Metal(world, Iron, 800f), ref amount, 800f);

    world.Accessor.Received().MarkBlockEntityDirty(be.Pos);
    world.Accessor.DidNotReceive().MarkBlockDirty(be.Pos, Arg.Any<IPlayer>());

    world.Accessor.ClearReceivedCalls();

    be.OnPourOver();

    world.Accessor.Received().MarkBlockEntityDirty(be.Pos);
    world.Accessor.DidNotReceive().MarkBlockDirty(be.Pos, Arg.Any<IPlayer>());
  }

  [Fact]
  public void The_server_tick_relights_the_block_when_the_cooling_metal_drops_a_glow_level() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 800f), ref amount, 800f);
    world.Initialize(be);
    int hot = be.GlowLightLevel;

    world.AdvanceHours(1);
    world.Accessor.ClearReceivedCalls();
    world.AdvanceBlockEntityTime(1000);
    world.AdvanceHours(GlowHold.Hours + 0.01);
    world.AdvanceBlockEntityTime(1000);

    Assert.True(be.GlowLightLevel < hot);
    GlowRelightTests.ReceivedRemoval(
      world.Accessor,
      (byte)(hot + 1),
      be.Pos.NorthCopy()
    );
    world
      .Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  // Fails when the ladle's relight drops the removal of the last lit light: it stays lit once the metal is cold.
  [Fact]
  public void A_ladle_that_cools_dark_removes_the_light_it_last_showed() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 800f), ref amount, 800f);
    world.Initialize(be);
    Assert.Equal(12, be.GlowLightLevel);
    MoltenMetal.SetTemperature(world.World, be.MetalContent!, 20f);
    world.AdvanceHours(1);
    world.Accessor.ClearReceivedCalls();
    world.AdvanceBlockEntityTime(1000);
    world.AdvanceHours(GlowHold.Hours + 0.01);
    world.AdvanceBlockEntityTime(1000);
    Assert.Equal(0, be.GlowLightLevel);

    GlowRelightTests.ReceivedRemoval(world.Accessor, 12, be.Pos);
  }

  [Fact]
  public void An_empty_ladle_has_no_glow_and_zero_temperature() {
    var world = NewWorld();
    var be = Ladle(world);
    Assert.Equal(0, be.GlowLightLevel);
    Assert.Equal(0f, be.Temperature);
  }

  #endregion

  #region Cooldown speed (live)

  // The VS time-based cooldown speed lives on the stack's temperature tree.
  private static float CooldownSpeedOf(ItemStack stack) =>
    (stack.Attributes["temperature"] as ITreeAttribute)?.GetFloat(
      "cooldownSpeed"
    ) ?? 0f;

  [Fact]
  public void The_ladle_pour_rate_and_capacity_default_to_the_authored_values() {
    Assert.Equal(50, IiexValues.ShankLadlePourRate);
    Assert.Equal(600, IiexValues.ShankLadleMaxUnits);
  }

  // Fails when the ladle's capacity is the barrel's 800: the pour overshoots 600 and the overflow shrinks.
  [Fact]
  public void A_pour_of_more_than_600_units_fills_the_ladle_to_600_and_returns_the_rest() {
    var world = NewWorld();
    var be = Ladle(world);

    int amount = 750;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref amount, 1300f);

    Assert.Equal(600, be.CurrentUnitAmount);
    Assert.Equal(150, amount);
  }

  [Fact]
  public void Stored_metal_carries_the_ladle_cooldown_speed() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref amount, 1300f);

    Assert.Equal(
      LadleCooling.ShankRate(20, null),
      CooldownSpeedOf(be.MetalContent!),
      3
    );
  }

  // A config change must reach metal already in the ladle, not just the next pour.
  [Fact]
  public void Changing_the_cooling_constant_reaches_metal_already_in_the_ladle() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref amount, 1300f);
    float before = CooldownSpeedOf(be.MetalContent!);

    float original = IndustryValues.MoltenCoolingConstant;
    try {
      IndustryValues.Edit(c => c.MoltenCoolingConstant = original * 10f);
      ReflectionHelpers.Invoke(be, "OnServerTick");

      Assert.Equal(before * 10f, CooldownSpeedOf(be.MetalContent!), 0.1f);
    } finally {
      IndustryValues.Edit(c => c.MoltenCoolingConstant = original);
    }
  }

  #endregion

  #region Drops

  [Fact]
  public void GetMetalDrops_yields_metalbits_for_a_partly_filled_set_ladle() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 300f), ref amount, 300f);

    var drops = be.GetMetalDrops();

    Assert.Single(drops);
    Assert.Equal("game:metalbit-iron", drops[0].Collectible.Code.ToString());
    Assert.Equal(20 / 5, drops[0].StackSize); // 1 bit per 5 units
  }

  [Fact]
  public void GetMetalDrops_is_empty_for_an_empty_ladle() {
    var world = NewWorld();
    Assert.Empty(Ladle(world).GetMetalDrops());
  }

  #endregion

  #region Chiselling

  // Fails when ChiselOut's side check is dropped and the client empties the ladle itself.
  [Fact]
  public void A_client_chisel_leaves_the_hardened_metal_to_the_server() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 300f), ref amount, 300f);
    be.Api = world.ClientApi;

    Assert.Null(be.ChiselOut());
    Assert.Equal(20, be.CurrentUnitAmount);
  }

  // Fails when the chisel's bit is not the break's 5 units (mutant: Recovery passes unitsPerBit 10).
  [Fact]
  public void A_server_chisel_takes_a_hardened_ladle_out_in_bits_of_5_units() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 300f), ref amount, 300f);

    ItemStack? bits = be.ChiselOut();

    Assert.Equal("game:metalbit-iron", bits!.Collectible.Code.ToString());
    Assert.Equal(30 / 5, bits.StackSize);
    Assert.Equal(0, be.CurrentUnitAmount);
    Assert.Null(be.MetalContent);
  }

  // Fails when CanChiselOut is on the melting-point line: iron at half its melting point is chiselled before it hardens.
  [Fact]
  public void The_chisel_refuses_a_set_ladle_until_it_is_hardened() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 750f), ref amount, 750f);
    var chisel = (IChiselableMolten)be;

    Assert.False(chisel.CanChiselOut);
    Assert.True(chisel.CanBreakOut);

    var cold = Ladle(world);
    int coldAmount = 30;
    cold.ReceiveLiquidMetal(Metal(world, Iron, 300f), ref coldAmount, 300f);
    Assert.True(((IChiselableMolten)cold).CanChiselOut);
  }

  // Fails when the ladle's CanBreakOut keeps the hardened gate: the ladle at 1300 C is set but not hard, so no bits come out.
  [Fact]
  public void A_crowbar_breaks_a_hot_set_ladle_out_in_bits_of_5_units() {
    var world = NewWorld();
    var be = Ladle(world);
    var block = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      50
    );
    world.Place(be.Pos, block, be);
    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1300f), ref amount, 1300f);
    var chisel = (IChiselableMolten)be;
    Assert.True(chisel.CanBreakOut);
    Assert.False(chisel.CanChiselOut);
    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;
    ItemStack crowbar = CrowbarTool.In(world);

    Assert.True(player.Interact(be.Pos, crowbar, seconds: 1f));

    (ItemStack drop, _) = Assert.Single(world.Spawns);
    Assert.Equal("game:metalbit-iron", drop.Collectible.Code.ToString());
    Assert.Equal(6, drop.StackSize);
    Assert.Equal(0, be.CurrentUnitAmount);
    Assert.Equal(CrowbarTool.Durability - 1, CrowbarTool.Remaining(crowbar));
  }

  // Fails when the ladle's CanBreakOut ignores the melting point: a ladle above it is claimed and no refusal is sent.
  [Fact]
  public void A_crowbar_leaves_a_liquid_ladle_alone() {
    var world = NewWorld();
    var be = Ladle(world);
    var block = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      50
    );
    world.Place(be.Pos, block, be);
    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1600f), ref amount, 1600f);
    Assert.False(((IChiselableMolten)be).CanBreakOut);
    var player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    player.Interact(be.Pos, CrowbarTool.In(world), seconds: 1f);

    Assert.Equal(1, CrowbarTool.Refusals(player));
    Assert.Empty(world.Spawns);
    Assert.Equal(30, be.CurrentUnitAmount);
  }

  #endregion

  #region Pick up and set down

  // Fails when OnBlockPlaced drops the stack's contents, or ToStack writes none: the placed ladle is empty.
  [Fact]
  public void A_picked_up_ladle_keeps_its_metal_when_it_is_set_down() {
    var world = NewWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    RegisterFiller(world);
    JObject def = BlockShankLadle.Definitions("iiex").Single().ToJson();
    var block = TestBlocks.Configure(
      new BlockShankLadle { Attributes = new JsonObject(def["attributes"]!) },
      "iiex:molten-shankladle-riveted-dried-n",
      60,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );
    world.Register(block);
    var pos = new BlockPos(5, 5, 5);
    var be = new BlockEntityShankLadle { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, be);
    world.Attach(be);

    ItemStack stack = block.ToStack(world.World, Metal(world, Iron, 1300f), 40);
    block.OnBlockPlaced(world.World, pos, stack);

    Assert.Equal(40, be.CurrentUnitAmount);
    Assert.Equal(Iron, be.MetalContent!.Collectible.Code.ToString());
  }

  #endregion

  #region Serialization

  [Fact]
  public void Contents_round_trip_through_the_tree() {
    var world = NewWorld();
    var src = Ladle(world);
    int amount = 35;
    src.ReceiveLiquidMetal(Metal(world, Iron, 1250f), ref amount, 1250f);

    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    var restored = Ladle(world);
    restored.FromTreeAttributes(tree, world.World);

    Assert.Equal(35, restored.CurrentUnitAmount);
    Assert.NotNull(restored.MetalContent);
    Assert.Equal(Iron, restored.MetalContent!.Collectible.Code.ToString());
  }

  // Fails when a saved metal whose item is gone loads with a null collectible (mutant: the contents read with
  // GetItemstack and ResolveBlockOrItem in place of GetResolvedStack).
  [Fact]
  public void A_saved_metal_whose_item_is_gone_loads_as_empty_and_is_logged() {
    var world = NewWorld();
    var tree = new TreeAttribute();
    Ladle(world).ToTreeAttributes(tree);
    tree.SetItemstack("contents", new ItemStack(new Item { ItemId = 9999 }));
    tree.SetInt("currentUnitAmount", 35);
    world.Log.Expect(EnumLogType.Warning, "under contents");

    var restored = Ladle(world);
    restored.FromTreeAttributes(tree, world.World);

    Assert.Null(restored.MetalContent);
  }

  #endregion

  #region Client side

  // Fails when the side check is dropped and a client sneak click picks the ladle up itself.
  [Fact]
  public void A_client_sneak_click_leaves_the_ladle_in_place() {
    var world = NewWorld();
    var be = Ladle(world);
    var block = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      50
    );
    world.Place(be.Pos, block, be);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 300f), ref amount, 300f);
    var player = world.Player();
    player.Entity.Controls.ShiftKey = true;

    ClientTwin.Stand(world, be);
    Assert.True(
      block.OnBlockInteractStart(
        world.ClientApi.World,
        player.Player,
        new BlockSelection { Position = be.Pos }
      )
    );
    Assert.Same(block, world.GetBlock(be.Pos));
    Assert.Equal(20, be.CurrentUnitAmount);
    player
      .Player.InventoryManager.DidNotReceive()
      .TryGiveItemstack(Arg.Any<ItemStack>(), Arg.Any<bool>());
  }

  #endregion

  #region Drawn shape

  private static string[] ChildNames(JArray elements, params string[] path) {
    JArray level = elements;
    foreach (string name in path)
      level = (JArray)
        level.Single(e => (string?)e["name"] == name)["children"]!;
    return level.Select(e => (string)e["name"]!).ToArray();
  }

  // Fails when a drawn element is left out of a construction's list: the part vanishes from the placed
  // block, or the metal element joins the list and the shape's own surface draws beside the fill renderer.
  [Theory]
  [InlineData("riveted")]
  [InlineData("cast")]
  public void The_drawn_elements_are_the_whole_shape_but_the_metal_surface(
    string construction
  ) {
    JArray elements = (JArray)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "molten",
            $"shankladle-{construction}.json"
          )
        )
      )["elements"]!;
    string[] expected =
    [
      .. ChildNames(elements, "Ladle").Select(n => $"Ladle/{n}"),
      .. ChildNames(elements, "Ladle", "Bowl").Select(n => $"Ladle/Bowl/{n}"),
    ];
    string[] drawn = BlockShankLadle
      .DrawnElements(construction)
      .Select(p => p.EndsWith("/*") ? p[..^2] : p)
      .ToArray();

    Assert.Equal(
      expected.Where(p => p != "Ladle/Bowl" && !p.EndsWith("/Metal")).Order(),
      drawn.Order()
    );
  }

  #endregion

  #region Cover

  private static TestPlayer Holding(TestWorld world, string code, int count) {
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hold(new ItemStack(world.RegisterItem(code), count));
    return player;
  }

  private static BlockEntityShankLadle Filled(TestWorld world, float temp) {
    var be = Ladle(world);
    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, temp), ref amount, temp);
    return be;
  }

  private static float CooldownOf(ItemStack stack) =>
    ((ITreeAttribute)stack.Attributes["temperature"]).GetFloat("cooldownSpeed");

  // Fails when the cover is not applied to the stored metal's rate, or the fuel is not taken: the ladle cools bare and the hand is whole.
  [Fact]
  public void A_cover_halves_the_stored_metals_rate_and_costs_one_piece() {
    var world = NewWorld();
    var be = Filled(world, 1500f);
    TestPlayer player = Holding(world, "game:charcoal", 3);

    Assert.True(be.TryCover(player.Player));

    Assert.Equal(LadleCover.Charcoal, be.Cover);
    Assert.Equal(2, player.ActiveSlot.StackSize);
    Assert.Equal(
      LadleCooling.ShankRate(30, LadleCover.Charcoal),
      CooldownOf(be.MetalContent!),
      3
    );
  }

  // Fails when the tick restamps the bare rate over a covered bath.
  [Fact]
  public void The_tick_keeps_the_covered_rate() {
    var world = NewWorld();
    var be = Filled(world, 1500f);
    be.TryCover(Holding(world, "game:coke", 3).Player);

    ReflectionHelpers.Invoke(be, "OnServerTick");

    Assert.Equal(
      LadleCooling.ShankRate(30, LadleCover.Coke),
      CooldownOf(be.MetalContent!),
      3
    );
  }

  // Fails when the null-metal guard is gone: a cover is laid on a ladle with no metal stack and the piece is spent.
  [Fact]
  public void A_cover_is_not_laid_on_a_ladle_with_no_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    be.CurrentUnitAmount = 30;
    TestPlayer player = Holding(world, "game:charcoal", 3);

    Assert.False(be.TryCover(player.Player));

    Assert.Null(be.Cover);
    Assert.Equal(3, player.ActiveSlot.StackSize);
  }

  // Fails when coal on a bare ladle says nothing or names another cost (mutant: TryCover returns false for a stack that
  // is no cover).
  [Fact]
  public void Coal_on_a_bare_ladle_is_refused_with_what_a_cover_takes() {
    var world = NewWorld();
    var be = Filled(world, 1500f);
    TestPlayer player = Holding(world, "game:ore-bituminouscoal", 3);
    player.ActiveSlot.Itemstack.Collectible.CombustibleProps =
      new CombustibleProperties { BurnTemperature = 1200 };

    Assert.True(be.TryCover(player.Player));

    Assert.Null(be.Cover);
    Assert.Equal(3, player.ActiveSlot.StackSize);
    player
      .ServerPlayer!.Received(1)
      .SendIngameError(
        "iiex-ladlecover",
        null,
        Arg.Is<object[]>(a => (int)a[0] == IiexValues.ShankLadleCoverItems)
      );
  }

  // Fails when the unit guard is gone: a cover is laid on a spent bath and the piece is spent.
  [Fact]
  public void A_cover_is_not_laid_on_a_ladle_with_no_units() {
    var world = NewWorld();
    var be = Filled(world, 1500f);
    be.CurrentUnitAmount = 0;
    TestPlayer player = Holding(world, "game:charcoal", 3);

    Assert.False(be.TryCover(player.Player));

    Assert.Null(be.Cover);
    Assert.Equal(3, player.ActiveSlot.StackSize);
  }

  // Fails when the cover only stamps the halved rate: the hours before it are cooled at the halved rate too and the metal reads hotter than its bare twin.
  [Fact]
  public void A_late_cover_leaves_the_heat_the_bath_had() {
    var world = NewWorld();
    var covered = Filled(world, 1600f);
    var bare = Filled(world, 1600f);
    world.AdvanceHours(5);
    float before = MoltenMetal.GetTemperature(world.World, bare.MetalContent!);

    covered.TryCover(Holding(world, "game:charcoal", 3).Player);

    Assert.True(before < 1600f);
    Assert.Equal(
      before,
      MoltenMetal.GetTemperature(world.World, covered.MetalContent!),
      1
    );
  }

  // Fails when a covered ladle takes a second cover.
  [Fact]
  public void A_covered_ladle_takes_no_second_cover() {
    var world = NewWorld();
    var be = Filled(world, 1500f);
    TestPlayer player = Holding(world, "game:charcoal", 3);
    be.TryCover(player.Player);

    Assert.False(be.TryCover(player.Player));

    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  // Fails when the fuel is not told apart: coke is named charcoal, or another item lays a cover.
  [Fact]
  public void Coke_lays_a_coke_cover_and_other_items_none() {
    var world = NewWorld();
    var be = Filled(world, 1500f);

    Assert.False(be.TryCover(Holding(world, "game:ingot-iron", 2).Player));
    Assert.Null(be.Cover);
    be.TryCover(Holding(world, "game:coke", 2).Player);

    Assert.Equal(LadleCover.Coke, be.Cover);
  }

  // Fails when the cover is not in the save: it is lost on reload.
  [Fact]
  public void The_cover_survives_a_reload() {
    var world = NewWorld();
    var be = Filled(world, 1500f);
    be.TryCover(Holding(world, "game:charcoal", 2).Player);
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);

    var restored = Ladle(world);
    restored.FromTreeAttributes(tree, world.World);

    Assert.Equal(LadleCover.Charcoal, restored.Cover);
  }

  // Fails when a ladle chiselled empty keeps its cover for the next metal.
  [Fact]
  public void The_cover_is_spent_when_the_metal_is_chiselled_out() {
    var world = NewWorld();
    world.RegisterItem("game:metalbit-iron");
    var be = Filled(world, 300f);
    be.TryCover(Holding(world, "game:charcoal", 2).Player);

    be.ChiselOut();

    Assert.Equal(0, be.CurrentUnitAmount);
    Assert.Null(be.Cover);
  }

  // Fails when the readout does not name the cover.
  [Fact]
  public void The_readout_names_the_cover() {
    var world = NewWorld();
    var be = Filled(world, 1500f);
    be.TryCover(Holding(world, "game:coke", 2).Player);
    var text = new System.Text.StringBuilder();

    be.GetBlockInfo(world.Player().Player, text);

    Assert.Contains("iiex:ladle-info-cover-coke", text.ToString());
  }

  // Fails when the placed ladle's line does not name its metal (mutant: the name argument read from another metal).
  [Fact]
  public void The_readout_names_the_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    int amount = 30;
    be.ReceiveLiquidMetal(
      Metal(world, "game:ingot-copper", 1300f),
      ref amount,
      1300f
    );
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(world.Player().Player, new System.Text.StringBuilder());

    TestLang
      .Service.Received(1)
      .Get(
        "iiex:moltenshankladle-info-content",
        Arg.Is<object[]>(a =>
          a.Length == 5
          && (int)a[0] == 30
          && (string)a[2] == MoltenMetal.DisplayName("game:ingot-copper")
        )
      );
  }

  private static void RegisterFiller(TestWorld world) {
    world.Filler.EntityClass = "StructureFiller";
    world.RegisterBlockEntityFactory(
      "StructureFiller",
      () => new BlockEntityStructureFiller()
    );
    world.Register(world.Filler);
  }

  private static (BlockShankLadle Block, BlockEntityShankLadle Be) Placed(
    TestWorld world
  ) {
    world.World.Side.Returns(EnumAppSide.Server);
    world.Filler.EntityClass = "StructureFiller";
    world.RegisterBlockEntityFactory(
      "StructureFiller",
      () => new BlockEntityStructureFiller()
    );
    world.Register(world.Filler);
    JObject def = BlockShankLadle.Definitions("iiex").Single().ToJson();
    var block = TestBlocks.Configure(
      new BlockShankLadle { Attributes = new JsonObject(def["attributes"]!) },
      "iiex:molten-shankladle-riveted-dried-n",
      60,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );
    world.Register(block);
    var pos = new BlockPos(5, 5, 5);
    var be = new BlockEntityShankLadle { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, be);
    world.Attach(be);
    be.BeginFill(Bowl);
    return (block, be);
  }

  private static bool Click(
    TestWorld world,
    BlockShankLadle block,
    BlockEntityShankLadle be,
    TestPlayer player
  ) =>
    block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = be.Pos }
    );

  // Fails when Shift with a chisel picks the ladle up (mutant: the chisel guard dropped from the pick-up rule), or a
  // covered ladle takes a second fuel (mutant: the Cover test dropped from TryCover).
  [Theory]
  [InlineData(0f, "hand", false, false, "no 0 - there 0 0")]
  [InlineData(1600f, "hand", false, false, "no 30 - there 0 0")]
  [InlineData(1600f, "hand", true, false, "yes 30 - gone 0 1")]
  [InlineData(1600f, "hand", false, true, "no 30 - there 0 0")]
  [InlineData(1600f, "chisel", false, false, "no 30 - there 0 1")]
  [InlineData(1600f, "chisel", true, false, "no 30 - there 0 1")]
  [InlineData(1600f, "crowbar", false, false, "yes 30 - there 1 1")]
  [InlineData(1600f, "crowbar", true, false, "yes 30 - there 1 1")]
  [InlineData(1600f, "coke", false, false, "yes 30 coke there 0 2")]
  [InlineData(1600f, "coke", false, true, "yes 30 coke there 0 2")]
  [InlineData(1600f, "coke", true, false, "yes 30 - gone 0 3")]
  [InlineData(1000f, "hand", true, false, "yes 30 - gone 0 1")]
  [InlineData(1000f, "chisel", false, false, "no 30 - there 0 1")]
  [InlineData(1000f, "crowbar", false, false, "yes 30 - there 0 1")]
  [InlineData(300f, "chisel", false, false, "yes 0 - there 0 1")]
  [InlineData(300f, "chisel", true, false, "yes 0 - there 0 1")]
  [InlineData(300f, "crowbar", true, false, "yes 30 - there 0 1")]
  [InlineData(0f, "crowbar", true, false, "yes 0 - gone 0 1")]
  [InlineData(0f, "chisel", true, false, "no 0 - there 0 1")]
  [InlineData(0f, "coke", false, false, "no 0 - there 0 3")]
  [InlineData(1600f, "hand", false, false, "no 30 coke there 0 0", true)]
  [InlineData(1600f, "hand", true, false, "yes 30 coke gone 0 1", true)]
  [InlineData(1600f, "charcoal", false, false, "no 30 coke there 0 3", true)]
  [InlineData(1600f, "coke", false, false, "no 30 coke there 0 3", true)]
  [InlineData(1600f, "coke", true, false, "yes 30 coke gone 0 3", true)]
  [InlineData(1600f, "chisel", false, false, "no 30 coke there 0 1", true)]
  [InlineData(1600f, "chisel", true, false, "no 30 coke there 0 1", true)]
  [InlineData(1600f, "crowbar", false, false, "yes 30 coke there 1 1", true)]
  [InlineData(1600f, "crowbar", true, false, "yes 30 coke there 1 1", true)]
  [InlineData(300f, "chisel", false, false, "yes 0 - there 0 1", true)]
  public void A_click_on_the_placed_ladle_answers_by_what_it_holds(
    float temperature,
    string held,
    bool shift,
    bool ctrl,
    string expected,
    bool covered = false
  ) {
    var world = NewWorld();
    var (block, be) = Placed(world);
    if (temperature > 0f) {
      int amount = 30;
      be.ReceiveLiquidMetal(
        Metal(world, Iron, temperature),
        ref amount,
        temperature
      );
    }
    if (covered)
      Assert.True(be.TryCover(Holding(world, "game:coke", 3).Player));
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    if (held is "coke" or "charcoal")
      player.Hold(new ItemStack(world.RegisterItem($"game:{held}"), 3));
    else if (held == "crowbar")
      player.Hold(CrowbarTool.In(world));
    else if (held == "chisel") {
      player.Hold(Tool(world, "game:chisel-iron", EnumTool.Chisel));
      player.HoldOffHand(Tool(world, "game:hammer-iron", EnumTool.Hammer));
    }
    player.Entity.Controls.ShiftKey = shift;
    player.Entity.Controls.CtrlKey = ctrl;

    bool taken = Click(world, block, be, player);

    Assert.Equal(
      expected,
      $"{(taken ? "yes" : "no")} {be.CurrentUnitAmount} {be.Cover?.ToString().ToLowerInvariant() ?? "-"} "
        + $"{(world.GetBlock(be.Pos).Id == block.Id ? "there" : "gone")} "
        + $"{CrowbarTool.Refusals(player)} {player.ActiveSlot.StackSize}"
    );
  }

  private static ItemStack Tool(TestWorld world, string code, EnumTool tool) {
    Item item = world.RegisterItem(code);
    item.Tool = tool;
    item.StorageFlags |= EnumItemStorageFlags.Offhand;
    return new ItemStack(item);
  }

  // Fails when the right-click handler no longer offers the click to the cover: the fuel stays in the hand and the bath bare.
  [Fact]
  public void A_right_click_with_fuel_covers_the_placed_ladle() {
    var world = NewWorld();
    var (block, be) = Placed(world);
    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1500f), ref amount, 1500f);
    TestPlayer player = Holding(world, "game:coke", 3);

    Assert.True(Click(world, block, be, player));

    Assert.Equal(LadleCover.Coke, be.Cover);
    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  // Fails when the cover is left off the carried stack: the ladle picked up with a sneak click and set down is bare again.
  [Fact]
  public void A_picked_up_ladle_keeps_its_cover_when_it_is_set_down() {
    var world = NewWorld();
    var (block, be) = Placed(world);
    int amount = 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1500f), ref amount, 1500f);
    be.TryCover(Holding(world, "game:coke", 3).Player);
    TestPlayer player = world.Player();
    player.Entity.Controls.ShiftKey = true;
    ItemStack? carried = null;
    player
      .Player.InventoryManager.TryGiveItemstack(
        Arg.Do<ItemStack>(stack => carried = stack),
        Arg.Any<bool>()
      )
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    Assert.True(Click(world, block, be, player));

    Assert.Equal(LadleCover.Coke, LadleCover.Of(carried!));
    var pos = new BlockPos(6, 5, 5);
    var set = new BlockEntityShankLadle { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, set);
    world.Attach(set);
    block.OnBlockPlaced(world.World, pos, carried);
    Assert.Equal(LadleCover.Coke, set.Cover);
  }

  // Fails when a fill in the hand drops the carried cover, or stamps the bare rate on a covered ladle.
  [Fact]
  public void A_fill_in_the_hand_keeps_the_cover_and_its_rate() {
    var world = NewWorld();
    var block = HeldBlock("dried");
    var vessel = new ItemStack(block);
    block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 100);
    LadleCover.Set(vessel, LadleCover.Charcoal);

    block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 100);

    Assert.Equal(LadleCover.Charcoal, LadleCover.Of(vessel));
    Assert.Equal(200, Carried(world, vessel).units);
    Assert.Equal(
      LadleCooling.ShankRate(200, LadleCover.Charcoal),
      CooldownOf(Carried(world, vessel).content),
      3
    );
  }

  private static (
    BlockShankLadle Block,
    ItemSlot Slot,
    TestPlayer Player
  ) Carrying(TestWorld world, int units) {
    world.World.Side.Returns(EnumAppSide.Server);
    var block = HeldBlock("dried");
    var vessel = new ItemStack(block);
    if (units > 0)
      block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), units);
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.World = world.World;
    Item charcoal = world.RegisterItem("game:charcoal");
    charcoal.StorageFlags |= EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(charcoal, 3));
    return (block, new DummySlot(vessel), player);
  }

  private static void StartHeld(
    BlockShankLadle block,
    ItemSlot slot,
    TestPlayer player
  ) {
    var handling = EnumHandHandling.NotHandled;
    block.OnHeldInteractStart(
      slot,
      player.Entity,
      null,
      null,
      true,
      ref handling
    );
  }

  // Fails when the off-hand fuel does not cover the carried metal, takes the wrong count, or leaves the bare rate on it.
  [Fact]
  public void Fuel_in_the_off_hand_covers_the_carried_metal() {
    var world = NewWorld();
    var (block, slot, player) = Carrying(world, 100);

    StartHeld(block, slot, player);

    Assert.Equal(LadleCover.Charcoal, LadleCover.Of(slot.Itemstack!));
    Assert.Equal(2, player.OffHandSlot.StackSize);
    Assert.Equal(
      LadleCooling.ShankRate(100, LadleCover.Charcoal),
      CooldownOf(Carried(world, slot.Itemstack!).content),
      3
    );
    Assert.Equal(100, Carried(world, slot.Itemstack!).units);
  }

  // Fails when a click that sets the ladle down is claimed by the cover: the fuel is spent and the ladle stays in the hand.
  [Fact]
  public void A_click_that_sets_the_carried_ladle_down_lays_no_cover() {
    var world = NewWorld();
    var (block, slot, player) = Carrying(world, 100);
    RegisterFiller(world);
    ReflectionHelpers.SetField(block, "api", world.Api);
    var handling = EnumHandHandling.NotHandled;

    block.OnHeldInteractStart(
      slot,
      player.Entity,
      new BlockSelection {
        Position = new BlockPos(5, 4, 5),
        Face = BlockFacing.UP,
        Block = world.Air,
      },
      null,
      true,
      ref handling
    );

    Assert.Null(LadleCover.Of(slot.Itemstack!));
    Assert.Equal(3, player.OffHandSlot.StackSize);
  }

  // Fails when the held ladle's metal is not brought up to date as it is held: a long hold cools in one straight step at the starting
  // speed, colder than the same ladle read each second (mutant: BlockShankLadle.Warm does not store the read temperature back).
  [Fact]
  public void A_held_ladle_cools_as_if_read_each_second() {
    var world = NewWorld();
    var (block, slot, player) = Carrying(world, 100);
    var (_, twin, _) = Carrying(world, 100);

    for (int second = 0; second < 600; second++) {
      world.AdvanceHours(1.0 / 120);
      block.OnHeldIdle(slot, player.Entity);
    }

    float held = MoltenMetal.GetTemperature(
      world.World,
      Carried(world, slot.Itemstack!).content
    );
    float unread = MoltenMetal.GetTemperature(
      world.World,
      Carried(world, twin.Itemstack!).content
    );
    Assert.True(held > unread + 20f);
  }

  // Fails when a cover laid late on a carried ladle only stamps the halved rate: the hours before it read hotter than the bare twin.
  [Fact]
  public void A_late_cover_on_a_carried_ladle_leaves_the_heat_it_had() {
    var world = NewWorld();
    var (block, slot, player) = Carrying(world, 100);
    var (_, twin, _) = Carrying(world, 100);
    world.AdvanceHours(5);
    float before = MoltenMetal.GetTemperature(
      world.World,
      Carried(world, twin.Itemstack!).content
    );

    StartHeld(block, slot, player);

    Assert.True(before < 1600f);
    Assert.Equal(
      before,
      MoltenMetal.GetTemperature(
        world.World,
        Carried(world, slot.Itemstack!).content
      ),
      1
    );
  }

  // Fails when an empty carried ladle takes a cover, or a covered one a second.
  [Fact]
  public void An_empty_or_covered_carried_ladle_takes_no_cover() {
    var world = NewWorld();
    var (block, slot, player) = Carrying(world, 0);
    StartHeld(block, slot, player);
    Assert.Equal(3, player.OffHandSlot.StackSize);

    var (block2, slot2, player2) = Carrying(world, 100);
    StartHeld(block2, slot2, player2);
    StartHeld(block2, slot2, player2);
    Assert.Equal(2, player2.OffHandSlot.StackSize);
  }

  // Fails when the cover and the rate do not lie in the same step, or the ladle in the hand is a different shape from the placed one.
  [Fact]
  public void The_cover_groups_ride_the_metal_group_in_both_shapes() {
    foreach (string construction in new[] { "riveted", "cast" }) {
      JObject shape = JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "molten",
            $"shankladle-{construction}.json"
          )
        )
      );
      foreach (string fuel in new[] { LadleCover.Charcoal, LadleCover.Coke }) {
        string[] path = ShankLadleSurface
          .CoverElements(construction, fuel)[0]
          .Replace("/*", "")
          .Split('/');
        JToken level = shape["elements"]!;
        foreach (string name in path)
          level = level.Single(e => (string?)e["name"] == name)["children"]!;
        Assert.NotEmpty(level);

        string[] drawn = BlockShankLadle.DrawnElements(construction).ToArray();
        Assert.False(
          ExpandedLib.Helpers.ExShapeElements.Matches(
            string.Join("/", path),
            drawn
          )
        );
      }
    }
  }

  #endregion

  #region Slag

  private static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();

  private static string SlagDrop =>
    MetalRegistry.SolidDropOf(MetalRegistry.MoltenItemOf("slag")).ToString();

  private static TestWorld SlagWorld() {
    TestWorld world = NewWorld();
    world.RegisterItem(Slag, 720f);
    world.RegisterItem(SlagDrop);
    CinderMetal.Register(world);
    return world;
  }

  private static int Offer(
    TestWorld world,
    BlockEntityShankLadle be,
    string code,
    int units,
    float temperature
  ) {
    int amount = units;
    be.ReceiveLiquidMetal(
      Metal(world, code, temperature),
      ref amount,
      temperature
    );
    return units - amount;
  }

  private static ItemStack Cinder(TestWorld world, float temperature) =>
    Metal(world, CinderMetal.Code, temperature);

  // Fails when the capacity counts the metal alone (mutant: IsFull reads CurrentUnitAmount).
  [Fact]
  public void The_ladle_takes_iron_then_slag_to_its_capacity_and_stops() {
    var world = SlagWorld();
    var be = Ladle(world);
    int capacity = be.MaxUnitAmount;

    int iron = Offer(world, be, Iron, capacity - 100, 1500f);
    int slag = Offer(world, be, Slag, 300, 1500f);

    Assert.Equal(capacity - 100, iron);
    Assert.Equal(100, slag);
    Assert.Equal(capacity, be.CurrentUnitAmount + be.SlagUnits);
    Assert.Equal(capacity, be.Held);
    Assert.True(be.IsFull);
    Assert.False(be.CanReceive(Metal(world, Slag, 1500f)));
    Assert.Equal(0, Offer(world, be, Slag, 50, 1500f));
  }

  // Fails when a metal poured on slag alone leaves the slag as the bottom layer (mutant: the carrier stack is kept
  // when the metal arrives).
  [Fact]
  public void Iron_poured_on_slag_alone_goes_under_it() {
    var world = SlagWorld();
    var be = Ladle(world);
    Offer(world, be, Slag, 50, 1500f);

    int iron = Offer(world, be, Iron, 70, 1500f);

    Assert.Equal(70, iron);
    Assert.Equal(Iron, be.MetalContent!.Collectible.Code.ToString());
    Assert.Equal(70, be.CurrentUnitAmount);
    Assert.Equal(50, be.SlagUnits);
  }

  // Fails when a second metal is taken while slag floats (mutant: CanReceive skips the bath's refusal).
  [Fact]
  public void A_second_metal_is_refused_while_slag_floats() {
    var world = SlagWorld();
    var be = Ladle(world);
    Offer(world, be, Iron, 20, 1500f);
    Offer(world, be, Slag, 10, 1500f);
    ItemStack copper = Metal(world, "game:ingot-copper", 1100f);

    Assert.False(be.CanReceive(copper));
    Assert.Equal(0, Offer(world, be, "game:ingot-copper", 20, 1100f));
    Assert.Equal(20, be.CurrentUnitAmount);
    Assert.Equal(10, be.SlagUnits);
    Assert.True(be.RefusesMetal("game:ingot-copper"));
    Assert.False(be.RefusesMetal(Slag));
    Assert.False(be.RefusesMetal(Iron));
  }

  // Fails when cinder floats on iron or iron goes under cinder (mutant: MoltenBath takes slag and cinder over each other).
  [Fact]
  public void A_cinder_ladle_takes_no_iron_and_an_iron_ladle_no_cinder() {
    var world = SlagWorld();
    var cinderLadle = Ladle(world);
    var cinder = Cinder(world, 1500f);
    int amount = 40;
    cinderLadle.ReceiveLiquidMetal(cinder, ref amount, 1500f);
    Assert.Equal(40, cinderLadle.CurrentUnitAmount);

    Assert.False(cinderLadle.CanReceive(Metal(world, Iron, 1500f)));
    Assert.False(cinderLadle.CanReceive(Metal(world, Slag, 1500f)));
    Assert.True(cinderLadle.CanReceive(Cinder(world, 1500f)));
    Assert.Equal(0, Offer(world, cinderLadle, Iron, 20, 1500f));
    Assert.Equal(0, cinderLadle.SlagUnits);

    var ironLadle = Ladle(world);
    Offer(world, ironLadle, Iron, 40, 1500f);
    Assert.False(ironLadle.CanReceive(Cinder(world, 1500f)));
    int offered = 20;
    ironLadle.ReceiveLiquidMetal(Cinder(world, 1500f), ref offered, 1500f);
    Assert.Equal(20, offered);
    Assert.Equal(0, ironLadle.SlagUnits);
  }

  // Fails when an arrival gives the bath its own temperature (mutant: the ladle takes ArrivalHeat.Incoming).
  [Fact]
  public void Slag_cools_the_bath_by_units_and_iron_on_iron_takes_the_mean() {
    var world = SlagWorld();
    var be = Ladle(world);
    Offer(world, be, Iron, 100, 1600f);
    Offer(world, be, Slag, 100, 1000f);
    Assert.Equal(1300f, be.Temperature, 0);

    var plain = Ladle(world);
    Offer(world, plain, Iron, 100, 300f);
    Offer(world, plain, Iron, 10, 1600f);
    Assert.Equal(418f, plain.Temperature, 0);
  }

  // Fails when a few hot units re-melt a set bath (mutant: the placed ladle takes ArrivalHeat.Incoming).
  [Fact]
  public void A_set_ladle_melts_again_only_under_enough_hot_metal() {
    var world = NewWorld();
    var be = Ladle(world);
    Offer(world, be, Iron, 100, 1400f);
    (float, bool) Heat() =>
      (
        MathF.Round(be.Temperature),
        BlockEntityShankLadle.IsSetMetal(world.World, be.MetalContent!)
      );

    Offer(world, be, Iron, 10, 1600f);
    Assert.Equal((1418f, true), Heat());
    Offer(world, be, Iron, 100, 1700f);
    Assert.Equal((1552f, false), Heat());
  }

  // Fails when the carried ladle takes the arriving temperature (mutant: FillHeld's hold takes ArrivalHeat.Incoming).
  [Fact]
  public void A_set_carried_ladle_melts_again_only_under_enough_hot_metal() {
    var world = NewWorld();
    var block = HeldBlock("dried");
    var vessel = new ItemStack(block);
    block.FillHeld(world.World, vessel, Metal(world, Iron, 1400f), 100);
    (float, bool) Heat() {
      ItemStack content = Carried(world, vessel).Item1;
      return (
        MathF.Round(MoltenMetal.GetTemperature(world.World, content)),
        BlockEntityShankLadle.IsSetMetal(world.World, content)
      );
    }

    block.FillHeld(world.World, vessel, Metal(world, Iron, 1600f), 10);
    Assert.Equal((1418f, true), Heat());
    block.FillHeld(world.World, vessel, Metal(world, Iron, 1700f), 100);
    Assert.Equal((1552f, false), Heat());
  }

  // Fails when the slag is cooled as nothing (mutant: the cooldown reads CurrentUnitAmount).
  [Fact]
  public void The_cooldown_rate_counts_the_slag() {
    var world = SlagWorld();
    var be = Ladle(world);
    Offer(world, be, Iron, 20, 1500f);
    Offer(world, be, Slag, 30, 1500f);

    Assert.Equal(
      LadleCooling.ShankRate(50, null),
      CooldownSpeedOf(be.MetalContent!),
      3
    );
  }

  // Fails when the surface under a stream is measured by the metal alone (mutant: MoltenFeet.Over reads
  // CurrentUnitAmount).
  [Fact]
  public void The_stream_foot_stands_on_the_slag_surface() {
    var world = SlagWorld();
    var floated = Ladle(world);
    Offer(world, floated, Iron, 300, 1500f);
    Offer(world, floated, Slag, 100, 1500f);
    var iron = Ladle(world);
    Offer(world, iron, Iron, 400, 1500f);

    Assert.Equal(MoltenFeet.Over(iron), MoltenFeet.Over(floated));
    Assert.True(MoltenFeet.Over(floated) > MoltenFeet.Over(Ladle(world)));
  }

  // Fails when the chisel or the break leaves the slag out, or counts its lumps by another size (mutants: the
  // slag share dropped; the chisel's bit size 10).
  [Fact]
  public void A_set_bath_gives_bits_and_lumps_at_five_to_the_chisel_and_the_break() {
    var world = SlagWorld();
    var be = Ladle(world);
    Offer(world, be, Iron, 60, 300f);
    Offer(world, be, Slag, 20, 300f);
    be.TryCover(Holding(world, "game:charcoal", 2).Player);

    ItemStack[] broken = be.GetMetalDrops();
    Assert.Equal(
      ["game:metalbit-iron", SlagDrop],
      broken.Select(d => d.Collectible.Code.ToString())
    );
    Assert.Equal([12, 4], broken.Select(d => d.StackSize));

    IReadOnlyList<ItemStack> chipped = ((IChiselableMolten)be).ChiselOutAll();
    Assert.Equal(
      ["game:metalbit-iron", SlagDrop],
      chipped.Select(d => d.Collectible.Code.ToString())
    );
    Assert.Equal([12, 4], chipped.Select(d => d.StackSize));
    Assert.Equal(0, be.CurrentUnitAmount);
    Assert.Equal(0, be.SlagUnits);
    Assert.Null(be.MetalContent);
    Assert.Null(be.Cover);
  }

  // Fails when a liquid bath breaks into drops (mutant: the liquid check dropped from GetMetalDrops).
  [Fact]
  public void A_liquid_bath_drops_nothing_for_either_layer() {
    var world = SlagWorld();
    var be = Ladle(world);
    Offer(world, be, Iron, 60, 1600f);
    Offer(world, be, Slag, 20, 1600f);

    Assert.Empty(be.GetMetalDrops());
  }

  // Fails when the slag is left out of the saved tree, or a tree without the key keeps the old count (mutants: the
  // key not written; the key read only when present).
  [Fact]
  public void The_slag_round_trips_and_an_old_tree_reads_none() {
    var world = SlagWorld();
    var src = Ladle(world);
    Offer(world, src, Iron, 35, 1250f);
    Offer(world, src, Slag, 15, 1250f);
    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    var restored = Ladle(world);
    restored.FromTreeAttributes(tree, world.World);
    Assert.Equal(35, restored.CurrentUnitAmount);
    Assert.Equal(15, restored.SlagUnits);

    var old = new TreeAttribute();
    Filled(world, 1250f).ToTreeAttributes(old);
    restored.FromTreeAttributes(old, world.World);
    Assert.Equal(0, restored.SlagUnits);
    Assert.Equal(30, restored.CurrentUnitAmount);
  }

  // Fails when a ladle picked up with slag floating sets it down without the slag (mutant: ToStack does not write
  // the slag).
  [Fact]
  public void A_picked_up_ladle_keeps_its_slag_when_it_is_set_down() {
    var world = SlagWorld();
    (BlockShankLadle block, BlockEntityShankLadle be) = Placed(world);
    be.Cover = LadleCover.Coke;

    ItemStack stack = block.ToStack(
      world.World,
      Metal(world, Iron, 1300f),
      40,
      LadleCover.Coke,
      25
    );
    block.OnBlockPlaced(world.World, be.Pos, stack);

    Assert.Equal(40, be.CurrentUnitAmount);
    Assert.Equal(25, be.SlagUnits);
    Assert.Equal(LadleCover.Coke, be.Cover);
    Assert.Equal(Iron, be.MetalContent!.Collectible.Code.ToString());
    Assert.Equal(1300f, be.Temperature, 0);

    ItemStack bare = block.ToStack(world.World, Metal(world, Iron, 1300f), 40);
    block.OnBlockPlaced(world.World, be.Pos, bare);
    Assert.Equal(0, be.SlagUnits);
  }

  // Fails when the readout hides the slag (mutant: the slag line is never chosen).
  [Fact]
  public void The_readout_gives_the_slag_beside_the_metal() {
    var world = SlagWorld();
    var be = Ladle(world);
    Offer(world, be, Iron, 30, 1500f);
    Offer(world, be, Slag, 12, 1500f);
    TestLang.Service.ClearReceivedCalls();

    be.GetBlockInfo(world.Player().Player, new System.Text.StringBuilder());

    TestLang
      .Service.Received(1)
      .Get(
        IiexLang.LadleInfoBathSlag,
        Arg.Is<object[]>(a =>
          a.Length == 6
          && (string)a[0] == MoltenMetal.DisplayName(Iron)
          && (int)a[1] == 30
          && (int)a[2] == 12
          && (int)a[3] == be.MaxUnitAmount
        )
      );
  }

  private static ItemStack SlagCarrier(TestWorld world, float temperature) =>
    Metal(world, Slag, temperature);

  // Fails when a carried ladle does not float slag over iron, lets iron go under slag alone, or takes a second metal
  // (mutants: the carrier kept under slag; the incoming code replaced by the held one).
  [Fact]
  public void A_fill_in_the_hand_floats_slag_goes_under_it_and_refuses_a_second_metal() {
    var world = SlagWorld();
    var block = HeldBlock("dried");
    var floated = new ItemStack(block);
    var under = new ItemStack(block);

    int iron = block.FillHeld(
      world.World,
      floated,
      Metal(world, Iron, 1500f),
      40
    );
    int slag = block.FillHeld(
      world.World,
      floated,
      SlagCarrier(world, 1500f),
      25
    );
    int copper = block.FillHeld(
      world.World,
      floated,
      Metal(world, "game:ingot-copper", 1500f),
      10
    );
    block.FillHeld(world.World, under, SlagCarrier(world, 1500f), 30);
    int beneath = block.FillHeld(
      world.World,
      under,
      Metal(world, Iron, 1500f),
      40
    );

    Assert.Equal((40, 25, 0), (iron, slag, copper));
    var (content, units) = Carried(world, floated);
    Assert.Equal(
      (Iron, 40, 25),
      (
        content.Collectible.Code.ToString(),
        units,
        BlockShankLadle.SlagOf(floated)
      )
    );
    Assert.Equal(40, beneath);
    var (bottom, bottomUnits) = Carried(world, under);
    Assert.Equal(
      (Iron, 40, 30),
      (
        bottom.Collectible.Code.ToString(),
        bottomUnits,
        BlockShankLadle.SlagOf(under)
      )
    );
    Assert.Equal(LadleCooling.ShankRate(65, null), CooldownOf(content), 3);
  }

  private static (
    BlockShankLadle Block,
    ItemSlot Slot,
    TestPlayer Player
  ) Poured(TestWorld world, int iron, int slag) {
    var (block, slot, player) = Carrying(world, iron);
    if (slag > 0)
      block.FillHeld(
        world.World,
        slot.Itemstack!,
        SlagCarrier(world, 1600f),
        slag
      );
    return (block, slot, player);
  }

  private static bool PourInto(
    BlockShankLadle block,
    ItemSlot slot,
    TestPlayer player,
    BlockEntityShankLadle sink
  ) {
    var aim = new BlockSelection {
      Position = sink.Pos.Copy(),
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };
    var handling = EnumHandHandling.NotHandled;
    block.OnHeldInteractStart(
      slot,
      player.Entity,
      aim,
      null,
      true,
      ref handling
    );
    bool going = block.OnHeldInteractStep(30f, slot, player.Entity, aim, null);
    block.OnHeldInteractStop(30f, slot, player.Entity, aim, null);
    return going;
  }

  // Fails when a hold goes on into the slag after its iron is out (mutant: the step returns true while slag stands),
  // or the stack loses the slag, or the second click does not pour it; units are conserved.
  [Fact]
  public void A_hold_pours_the_iron_and_stops_and_a_fresh_click_pours_the_slag() {
    var world = SlagWorld();
    var (block, slot, player) = Poured(world, 40, 25);
    var (_, sink) = Placed(world);

    bool going = PourInto(block, slot, player, sink);

    Assert.False(going);
    Assert.Equal((40, 0), (sink.CurrentUnitAmount, sink.SlagUnits));
    var (left, leftUnits) = Carried(world, slot.Itemstack!);
    Assert.Equal((Slag, 25), (left.Collectible.Code.ToString(), leftUnits));

    PourInto(block, slot, player, sink);

    Assert.Equal((40, 25), (sink.CurrentUnitAmount, sink.SlagUnits));
    Assert.Equal(0, Carried(world, slot.Itemstack!).units);
    Assert.Equal(0, BlockShankLadle.SlagOf(slot.Itemstack));
  }

  // Fails when a cover laid in the hand is lost as the iron pours (mutant: the cover not set after the write).
  [Fact]
  public void A_cover_laid_in_the_hand_over_slag_stays_through_a_pour_of_the_iron() {
    var world = SlagWorld();
    var (block, slot, player) = Poured(world, 40, 25);
    StartHeld(block, slot, player);
    var (_, sink) = Placed(world);

    PourInto(block, slot, player, sink);

    Assert.Equal(LadleCover.Charcoal, LadleCover.Of(slot.Itemstack!));
    Assert.Equal(
      (Slag, 25),
      (
        Carried(world, slot.Itemstack!).content.Collectible.Code.ToString(),
        Carried(world, slot.Itemstack!).units
      )
    );
    Assert.Equal(
      LadleCooling.ShankRate(25, LadleCover.Charcoal),
      CooldownOf(Carried(world, slot.Itemstack!).content),
      3
    );
  }

  // Fails when the covered carried bath is cooled by its metal alone, or the cover drops the slag (mutant: the cover
  // written without the slag).
  [Fact]
  public void A_cover_in_the_hand_counts_and_keeps_the_slag() {
    var world = SlagWorld();
    var (block, slot, player) = Poured(world, 40, 25);

    StartHeld(block, slot, player);

    Assert.Equal(25, BlockShankLadle.SlagOf(slot.Itemstack));
    Assert.Equal(
      LadleCooling.ShankRate(65, LadleCover.Charcoal),
      CooldownOf(Carried(world, slot.Itemstack!).content),
      3
    );
  }

  // Fails when the held readout hides the slag (mutant: the slag line is never chosen).
  [Fact]
  public void The_held_readout_gives_the_slag_beside_the_metal() {
    var world = SlagWorld();
    var (block, slot, _) = Poured(world, 30, 12);
    TestLang.Service.ClearReceivedCalls();

    BlockShankLadle.ContentLine(
      world.World,
      Carried(world, slot.Itemstack!).content,
      30,
      BlockShankLadle.SlagOf(slot.Itemstack),
      block.MaxUnits
    );

    TestLang
      .Service.Received(1)
      .Get(
        IiexLang.LadleInfoBathSlag,
        Arg.Is<object[]>(a =>
          a.Length == 6
          && (string)a[0] == MoltenMetal.DisplayName(Iron)
          && (int)a[1] == 30
          && (int)a[2] == 12
          && (int)a[3] == block.MaxUnits
        )
      );
  }

  #endregion

  // Fails when a broken shank ladle leaves its light (mutant: the GlowRelight.Clear call of
  // BlockEntityShankLadle.OnBlockRemoved removed).
  [Fact]
  public void A_broken_shank_ladle_takes_its_light_out() {
    var world = NewWorld();
    BlockEntityShankLadle be = Ladle(world);
    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 800f), ref amount, 800f);
    Assert.Equal(12, be.LitGlow);
    world.Accessor.ClearReceivedCalls();

    be.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(world.Accessor, 12, be.Pos);
    Assert.Equal(0, be.LitGlow);
  }
}
