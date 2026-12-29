using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The molten-canal start is the network's <see cref="ILiquidMetalSink"/>. Covers acceptance, the
/// server-side fill, and the pour tally that drives the block info readout.
/// </summary>
public class MoltenCanalStartTests {
  private const string Iron = "game:ingot-iron";
  private static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:ingot-copper", 1084f);
    world.RegisterItem(Slag, 1000f);
    return world;
  }

  private static BlockEntityMoltenCanalStart Start(TestWorld world) {
    var be = new BlockEntityMoltenCanalStart {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Attach(be);
    return be;
  }

  private static ItemStack Metal(TestWorld world, string code, float temp) =>
    MoltenMetal.CreateStack(world.World, code, temp)!;

  #region Capacity / predicates

  [Fact]
  public void Start_has_double_the_default_canal_capacity() {
    var world = NewWorld();
    Assert.Equal(
      IiexValues.CanalDefaultUnitCapacity * 2,
      Start(world).MaxUnitCapacity
    );
  }

  [Fact]
  public void CanReceiveAny_is_true_while_below_capacity_and_not_solid() {
    var world = NewWorld();
    var be = Start(world);
    Assert.True(be.CanReceiveAny);
  }

  [Fact]
  public void CanReceive_requires_a_matching_metal_once_filled() {
    var world = NewWorld();
    var be = Start(world);
    be.PushMetal(10, Metal(world, Iron, 1400f), world.World);

    Assert.True(be.CanReceive(Metal(world, Iron, 1400f)));
    Assert.False(be.CanReceive(Metal(world, "game:ingot-copper", 1200f)));
  }

  // Fails when the other material of a slag and metal pair is refused by CanReceive: a hand pour into the start never
  // begins, and the start is never offered the metal.
  [Fact]
  public void CanReceive_takes_slag_over_iron_and_iron_over_slag_but_not_copper_over_iron() {
    var world = NewWorld();
    var be = Start(world);
    be.PushMetal(10, Metal(world, Iron, 1400f), world.World);

    Assert.True(be.CanReceive(Metal(world, Slag, 1400f)));
    Assert.False(be.CanReceive(Metal(world, "game:ingot-copper", 1200f)));

    var slagged = Start(world);
    slagged.PushMetal(10, Metal(world, Slag, 1400f), world.World);
    Assert.True(slagged.CanReceive(Metal(world, Iron, 1400f)));
  }

  [Fact]
  public void Offer_stays_true_for_the_same_metal_even_when_full() {
    var world = NewWorld();
    var be = Start(world);
    be.PushMetal(be.MaxUnitCapacity, Metal(world, Iron, 1400f), world.World);

    Assert.False(be.CanReceive(Metal(world, Iron, 1400f)));
    Assert.True(be.Offer(Iron));
    Assert.False(be.Offer("game:ingot-copper"));
    Assert.False(be.Pushed);
  }

  // Fails when Offer marks the start only for one direction of the pair.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Offer_of_the_other_material_is_refused_and_marks_the_start(
    bool slagOnIron
  ) {
    var world = NewWorld();
    var be = Start(world);
    be.PushMetal(
      10,
      Metal(world, slagOnIron ? Iron : Slag, 1400f),
      world.World
    );

    Assert.False(be.Offer(slagOnIron ? Slag : Iron));

    Assert.True(be.Pushed);
  }

  [Fact]
  public void Offer_of_an_empty_start_takes_anything_and_marks_nothing() {
    var world = NewWorld();
    var be = Start(world);

    Assert.True(be.Offer(Slag));
    Assert.True(be.Offer(Iron));
    Assert.False(be.Pushed);
  }

  // Fails when the mark survives past the network tick that read it.
  [Fact]
  public void The_mark_is_forgotten_after_one_network_tick() {
    var world = NewWorld();
    world.RegisterNetwork("molten", sys => new MoltenNetwork(sys));
    var be = Start(world);
    world.Place(be.Pos, be.Block, be);
    world.AddNode(be.Pos, "molten");
    be.PushMetal(10, Metal(world, Iron, 1400f), world.World);
    be.Offer(Slag);
    Assert.True(be.Pushed);

    world.Tick();

    Assert.False(be.Pushed);
  }

  #endregion

  #region ReceiveLiquidMetal

  [Fact]
  public void ReceiveLiquidMetal_fills_the_cell_and_consumes_the_poured_amount() {
    var world = NewWorld();
    var be = Start(world);

    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1400f), ref amount, 1400f);

    Assert.Equal(0, amount); // all 20 fit
    Assert.Equal(20, be.CellAmount);
    Assert.Equal(Iron, be.CellMetalType);
  }

  [Fact]
  public void ReceiveLiquidMetal_leaves_overflow_in_the_pour_amount() {
    var world = NewWorld();
    var be = Start(world);
    int cap = be.MaxUnitCapacity;

    int amount = cap + 30;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1400f), ref amount, 1400f);

    Assert.Equal(cap, be.CellAmount);
    Assert.Equal(30, amount); // the overflow stays with the caller
  }

  // Fails when a mark is made without the slag and metal pair: copper over iron marks the start.
  [Fact]
  public void ReceiveLiquidMetal_rejects_a_different_metal() {
    var world = NewWorld();
    var be = Start(world);
    be.PushMetal(10, Metal(world, Iron, 1400f), world.World);

    int amount = 20;
    be.ReceiveLiquidMetal(
      Metal(world, "game:ingot-copper", 1200f),
      ref amount,
      1200f
    );

    Assert.Equal(20, amount); // nothing taken
    Assert.Equal(10, be.CellAmount);
    Assert.Equal(Iron, be.CellMetalType);
    Assert.False(be.Pushed);
  }

  // Fails when slag over iron is taken into the cell, or leaves it unmarked.
  [Fact]
  public void ReceiveLiquidMetal_of_slag_over_iron_takes_nothing_and_marks_the_start() {
    var world = NewWorld();
    var be = Start(world);
    be.PushMetal(10, Metal(world, Iron, 1400f), world.World);

    int amount = 20;
    be.ReceiveLiquidMetal(Metal(world, Slag, 1400f), ref amount, 1400f);

    Assert.Equal(20, amount);
    Assert.Equal((10, Iron), (be.CellAmount, be.CellMetalType));
    Assert.True(be.Pushed);
  }

  [Fact]
  public void ReceiveLiquidMetal_soaks_heat_into_a_full_cell_without_growing_it() {
    var world = NewWorld();
    var be = Start(world);
    be.PushMetal(be.MaxUnitCapacity, Metal(world, Iron, 1200f), world.World);

    int amount = 10; // nowhere to go, but it's hotter than what's there
    be.ReceiveLiquidMetal(Metal(world, Iron, 1490f), ref amount, 1490f);

    Assert.Equal(be.MaxUnitCapacity, be.CellAmount); // volume unchanged
    Assert.Equal(1490f, be.CellTemperature, 0); // heat soaked in
    Assert.Equal(10, amount); // overflow returned to caller
  }

  // Fails when the client side check is dropped and the client fills the cell itself.
  [Fact]
  public void ReceiveLiquidMetal_on_the_client_takes_the_whole_pour_and_only_shows_it() {
    var world = NewWorld();
    var be = Start(world);
    be.Api = world.ClientApi;
    int amount = 50;

    be.ReceiveLiquidMetal(Metal(world, Iron, 1400f), ref amount, 1400f);

    Assert.Equal(0, amount);
    Assert.Equal(0f, be.CellAmount);
    Assert.Equal(
      50f,
      (float)ReflectionHelpers.GetField(be, "_pendingFillAmount")!
    );
  }

  #endregion

  #region Pour tally serialization

  [Fact]
  public void Pour_tally_round_trips_through_the_tree() {
    var world = NewWorld();
    var be = Start(world);

    int amount = 25;
    be.ReceiveLiquidMetal(Metal(world, Iron, 1400f), ref amount, 1400f);

    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    Assert.Equal(25, tree.GetInt("pourTally"));

    var restored = Start(world);
    restored.FromTreeAttributes(tree, world.World);
    var roundTrip = new TreeAttribute();
    restored.ToTreeAttributes(roundTrip);
    Assert.Equal(25, roundTrip.GetInt("pourTally"));
  }

  #endregion
}
