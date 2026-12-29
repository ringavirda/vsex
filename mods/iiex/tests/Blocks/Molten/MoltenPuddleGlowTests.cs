using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A spilled puddle lights its block like a canal while its metal is liquid and hot, and goes dark once it
/// sets.</summary>
public class MoltenPuddleGlowTests {
  private const string Iron = "game:ingot-iron";
  private const string Copper = "game:ingot-copper";
  private static readonly BlockPos Spot = new(16, 16, 16, 0);

  private static TestWorld Spilled(float temperature, string metal = Iron) {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem(Copper, 1084f);
    SpillRig.Register(world);
    world.Place(
      new BlockPos(Spot.X, Spot.Y - 1, Spot.Z, 0),
      SpillRig.CastFloor(961)
    );
    MoltenSpill.Land(world.World, Spot, metal, temperature, 100);
    return world;
  }

  private static BlockEntityMoltenPuddle Puddle(TestWorld world) =>
    (BlockEntityMoltenPuddle)world.Accessor.GetBlockEntity(Spot)!;

  private static byte LightOf(TestWorld world) =>
    world.Accessor.GetBlock(Spot).GetLightHsv(world.Accessor, Spot)[2];

  // Fails when the puddle's block gives no light (mutant: the GetLightHsv override of BlockMoltenPuddle removed) or its
  // entity publishes none (mutant: the UpdateGlow call of BlockEntityMoltenPuddle.OnServerTick commented out).
  [Fact]
  public void A_hot_puddle_lights_its_block() {
    TestWorld world = Spilled(1580f);

    world.AdvanceBlockEntityTime(1000);

    Assert.Equal(24, Puddle(world).LitGlow);
    Assert.Equal(24, LightOf(world));
  }

  // Fails when a cooler puddle lights as a hotter one (mutant: GlowLightLevel returns the top step).
  [Fact]
  public void A_cooler_puddle_lights_in_a_lower_step() {
    TestWorld world = Spilled(1095f, Copper);

    world.AdvanceBlockEntityTime(1000);

    Assert.InRange(Puddle(world).LitGlow, 1, 20);
  }

  // Fails when a set puddle keeps its light (mutant: the Solidified test dropped from GlowLightLevel).
  [Fact]
  public void A_set_puddle_goes_dark() {
    TestWorld world = Spilled(1580f);
    world.AdvanceBlockEntityTime(1000);
    Assert.Equal(24, Puddle(world).LitGlow);

    BEBehaviorMoltenCell cell = Puddle(world).Cell!;
    var tree = new TreeAttribute();
    cell.ToTreeAttributes(tree);
    tree.SetBool(cell.Key + "solid", true);
    cell.FromTreeAttributes(tree, world.World);
    world.AdvanceBlockEntityTime(1000);
    world.AdvanceHours(GlowHold.Hours + 0.01);
    world.AdvanceBlockEntityTime(1000);

    Assert.Equal(0, Puddle(world).LitGlow);
    Assert.Equal(0, LightOf(world));
  }

  // Fails when a steady puddle relights each tick (mutant: the equal-level return of GlowRelight.Apply removed).
  [Fact]
  public void A_steady_puddle_relights_nothing_over_sixty_ticks() {
    TestWorld world = Spilled(1580f);
    world.AdvanceBlockEntityTime(1000);
    Assert.Equal(24, Puddle(world).LitGlow);
    world.Accessor.ClearReceivedCalls();

    for (int i = 0; i < 60; i++)
      world.AdvanceBlockEntityTime(1000);

    Assert.Equal(24, Puddle(world).LitGlow);
    world
      .Accessor.DidNotReceive()
      .ExchangeBlock(Arg.Any<int>(), Arg.Any<BlockPos>());
    world
      .Accessor.DidNotReceive()
      .RemoveBlockLight(Arg.Any<byte[]>(), Arg.Any<BlockPos>());
  }

  // Fails when a broken puddle leaves its light in the cell (mutant: ClearGlow of BlockEntityMoltenPuddle taking out
  // nothing).
  [Fact]
  public void A_broken_puddle_takes_its_light_out() {
    TestWorld world = Spilled(1580f);
    world.AdvanceBlockEntityTime(1000);
    world.Accessor.ClearReceivedCalls();

    Puddle(world).OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(world.Accessor, 24, Spot);
    Assert.Equal(0, Puddle(world).LitGlow);
  }
}
