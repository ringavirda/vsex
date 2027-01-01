using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using PipesAndPowerExpanded.BlockStructures.Boiler.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// The boiler's manual bucket fill/drain entry guards. Only a liquid container holding water (or,
/// for draining, an empty one) may interact, so an unrelated held item is a no-op and never touches
/// the water level. The transfer happy-path itself runs through vanilla
/// <c>BlockLiquidContainerBase</c> litre metering, which needs the game's water-tight-container
/// props - out of reach for the headless harness - so these pin the reject branches that protect the
/// water bookkeeping.
/// </summary>
public class BoilerManualWaterTests {
  private static BlockEntityBoilerCornish Boiler(float water) {
    var be = new BlockEntityBoilerCornish();
    ReflectionHelpers.SetField(be, "_waterVolume", water);
    return be;
  }

  private static ItemSlot HeldItem(string code) =>
    new DummySlot(new ItemStack(new Item { Code = new AssetLocation(code) }));

  private static float WaterOf(BlockEntityBoilerCornish be) =>
    (float)ReflectionHelpers.GetField(be, "_waterVolume")!;

  [Fact]
  public void Filling_rejects_a_held_item_that_is_not_a_liquid_container() {
    var be = Boiler(water: 100f);
    Assert.False(
      be.TryManualFill(Substitute.For<IPlayer>(), HeldItem("game:rock-granite"))
    );
    Assert.Equal(100f, WaterOf(be), 3);
  }

  [Fact]
  public void Filling_rejects_an_empty_hand() {
    var be = Boiler(water: 100f);
    Assert.False(be.TryManualFill(Substitute.For<IPlayer>(), new DummySlot()));
    Assert.Equal(100f, WaterOf(be), 3);
  }

  private sealed class Bucket : BlockLiquidContainerBase { }

  private static (
    BlockEntityBoilerCornish boiler,
    BlockLiquidContainerBase bucket,
    ItemSlot slot
  ) WithBucket(string liquid) {
    var world = new TestWorld();
    var boiler = Boiler(water: 400f);
    boiler.Pos = new BlockPos(0, 0, 0);
    boiler.Block = TestBlocks.Configure(
      new Block(),
      "ppex:boilercornish-north",
      1
    );
    world.Attach(boiler);
    var attributes = new JsonObject(
      JToken.Parse(
        "{ waterTightContainerProps: { containable: true, itemsPerLitre: 100 } }"
      )
    );
    foreach (string code in new[] { "waterportion", liquid })
      world.RegisterItem("game:" + code).Attributes = attributes;

    var bucket = TestBlocks.Configure(new Bucket(), "game:woodbucket", 2);
    bucket.Attributes = new JsonObject(JToken.Parse("{ capacityLitres: 10 }"));
    ReflectionHelpers.SetField(bucket, "capacityLitresFromAttributes", 10f);
    ReflectionHelpers.SetField(bucket, "api", world.Api);
    world.Register(bucket);
    var stack = new ItemStack(bucket);
    bucket.SetContent(
      stack,
      new ItemStack(
        world.World.GetItem(new AssetLocation("game:" + liquid)),
        500
      )
    );
    return (boiler, bucket, new DummySlot(stack));
  }

  [Theory]
  [InlineData("waterportion", true)]
  [InlineData("saltwaterportion", false)]
  [InlineData("limewaterportion", false)]
  [InlineData("boilingwaterportion", false)]
  public void Only_fresh_water_goes_in(string liquid, bool goesIn) {
    var (boiler, bucket, slot) = WithBucket(liquid);
    float space =
      (float)ReflectionHelpers.GetProperty(boiler, "MaxBoilWater")! - 400f;
    Assert.True(space > 5f, $"room for {space} L");

    Assert.Equal(goesIn, boiler.TryManualFill(Substitute.For<IPlayer>(), slot));
    Assert.Equal(goesIn ? 405f : 400f, WaterOf(boiler), 2);
    Assert.Equal(goesIn ? 0f : 5f, bucket.GetCurrentLitres(slot.Itemstack!), 2);
  }

  [Fact]
  public void Draining_rejects_a_held_item_that_is_not_a_liquid_container() {
    var be = Boiler(water: 400f);
    Assert.False(
      be.TryManualDrain(
        Substitute.For<IPlayer>(),
        HeldItem("game:rock-granite")
      )
    );
    Assert.Equal(400f, WaterOf(be), 3);
  }
}
