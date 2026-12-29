using System;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The molten-canal cell block entity: each cell owns its metal (amount, type, temperature) plus the
/// solidified latch and plate face that sever the network. Covers the save/reload round trip, the
/// connectivity rules and the derived state, none of which need a resolved game item.
/// </summary>
public class MoltenCanalBeTests(MoltenCanalBeWorld shared)
  : IClassFixture<MoltenCanalBeWorld> {
  private BlockEntityMoltenCanal Canal(TestWorld? world = null) {
    var be = new BlockEntityMoltenCanal {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanal-straight-ns",
        1,
        ("type", "straight"),
        ("orientation", "ns")
      ),
    };
    (world ?? shared.World).Attach(be);
    return be;
  }

  /// <summary>Loads cell state through the save tree (the only public way to set the protected fields).</summary>
  private BlockEntityMoltenCanal CanalWith(
    int amount,
    string metal,
    float temp,
    bool solidified = false
  ) {
    var be = Canal();
    var tree = new TreeAttribute();
    tree.SetInt("cellAmount", amount);
    tree.SetString("cellMetalType", metal);
    tree.SetFloat("cellTemperature", temp);
    tree.SetBool("solidified", solidified);
    be.FromTreeAttributes(tree, shared.World.World);
    return be;
  }

  [Fact]
  public void Cell_state_round_trips_through_the_tree() {
    var src = Canal();
    var srcTree = new TreeAttribute();
    srcTree.SetInt("cellAmount", 42);
    srcTree.SetString("cellMetalType", "game:ingot-iron");
    srcTree.SetFloat("cellTemperature", 1300f);
    srcTree.SetBool("solidified", true);
    src.FromTreeAttributes(srcTree, shared.World.World);

    var tree = new TreeAttribute();
    src.ToTreeAttributes(tree);

    var restored = Canal();
    restored.FromTreeAttributes(tree, shared.World.World);

    Assert.Equal(42, restored.CellAmount);
    Assert.Equal("game:ingot-iron", restored.CellMetalType);
    Assert.Equal(1300f, restored.CellTemperature, 3);
    Assert.True(restored.Solidified);
  }

  [Fact]
  public void An_empty_cell_is_never_solidified_on_load() {
    // Scrubs a solidified+empty combination out of a loaded save.
    var be = CanalWith(
      amount: 0,
      metal: "game:ingot-iron",
      temp: 0f,
      solidified: true
    );
    Assert.False(be.Solidified);
    Assert.Equal("", be.CellMetalType);
    Assert.True(be.IsCellEmpty);
  }

  [Fact]
  public void Solidified_cells_sever_the_network() {
    Assert.True(
      CanalWith(10, "game:ingot-iron", 1400f, solidified: true)
        .IsConnectionBroken()
    );
    Assert.False(CanalWith(10, "game:ingot-iron", 1400f).IsConnectionBroken());
  }

  [Fact]
  public void A_glow_level_change_relights_the_block_and_the_same_level_does_not() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 1500f);
    var be = Canal(world);
    var pos = new BlockPos(0, 0, 0);

    be.PushMetalRaw(10, "game:ingot-iron", 800f, world.World);
    world.Accessor.Received(1).ExchangeBlock(Arg.Any<int>(), pos);

    world.Accessor.ClearReceivedCalls();
    be.PushMetalRaw(10, "game:ingot-iron", 800f, world.World);
    world
      .Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  [Fact]
  public void A_cooling_cell_relights_the_block_when_its_thermal_update_drops_a_glow_level() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron", 700f);
    var be = Canal(world);
    var pos = new BlockPos(0, 0, 0);
    be.PushMetalRaw(10, "game:ingot-iron", 800f, world.World);
    int hot = be.GlowLightLevel;

    world.AdvanceHours(1);
    world.Accessor.ClearReceivedCalls();
    be.UpdateThermal(world.World);
    world.AdvanceHours(GlowHold.Hours + 0.01);
    be.UpdateThermal(world.World);

    Assert.True(be.GlowLightLevel < hot);
    GlowRelightTests.ReceivedRemoval(
      world.Accessor,
      (byte)(hot + 1),
      pos.NorthCopy()
    );
    world
      .Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());

    world.Accessor.ClearReceivedCalls();
    be.UpdateThermal(world.World);
    world
      .Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
  }

  [Fact]
  public void HasMoltenMetal_requires_liquid_metal_present() {
    Assert.True(CanalWith(10, "game:ingot-iron", 1400f).HasMoltenMetal);
    Assert.False(CanalWith(0, "", 0f).HasMoltenMetal);
    Assert.False(
      CanalWith(10, "game:ingot-iron", 400f, solidified: true).HasMoltenMetal
    );
  }

  [Fact]
  public void WouldSpillOnRemoval_only_for_unsolidified_liquid() {
    Assert.True(CanalWith(10, "game:ingot-iron", 1400f).WouldSpillOnRemoval());
    Assert.False(
      CanalWith(10, "game:ingot-iron", 400f, solidified: true)
        .WouldSpillOnRemoval()
    );
    Assert.False(CanalWith(0, "", 0f).WouldSpillOnRemoval());
  }

  [Theory]
  [InlineData(0, 400f, 0)] // empty -> no glow regardless of temp
  [InlineData(10, 400f, 0)] // below the 500 C glow floor
  [InlineData(10, 800f, 12)] // third step, from 740
  public void GlowLightLevel_reflects_fill_and_temperature(
    int amount,
    float temp,
    int expected
  ) {
    var be = CanalWith(amount, amount > 0 ? "game:ingot-iron" : "", temp);
    Assert.Equal((byte)expected, be.GlowLightLevel);
  }
}

/// <summary>A non-null world for the canal tests: BlockEntity.FromTreeAttributes dereferences it to resolve blocks.</summary>
public sealed class MoltenCanalBeWorld : IDisposable {
  public TestWorld World { get; } = new();

  public void Dispose() => World.Dispose();
}
