using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A furnace with a chunk under its layout unloaded stands as one whose own chunk is unloaded, and catches up when the chunk is back.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceHalfLoadedTests {
  #region Harness

  // Two cells short of the chunk border at x 32, which every layout here crosses.
  private static readonly BlockPos Anchor = new(30, 16, 16);
  private static readonly BlockPos Far = new(33, 16, 16);

  private static void Seconds(TestWorld world, int seconds) {
    for (int fire = 0; fire < seconds * 5; fire++) {
      world.AdvanceHours(FurnaceClock.Second / 5);
      world.Networks.ListenerTick(world.Accessor, 0.2f);
      world.AdvanceBlockEntityTime(200);
    }
  }

  private static string Tree(BlockEntity be) {
    var tree = new TreeAttribute();
    be.ToTreeAttributes(tree);
    return tree.ToJsonToken();
  }

  private static BlockEntityPuddlingFurnace Puddler(TestWorld world) =>
    Assert.IsType<BlockEntityPuddlingFurnace>(world.GetBlockEntity(Anchor));

  private static TestWorld ChargedPuddler() {
    var (furnace, rig) = FireboxTickTests.LoadedPuddler(anchor: Anchor);
    FireboxTickTests.ChargedBed(rig, furnace);
    ReloadsWithItsBeds(furnace.FirePart!, rig.World);
    Seconds(rig.World, 5);
    Assert.True(furnace.Lit);
    Assert.False(furnace.IsPartlyUnloaded);
    return rig.World;
  }

  // The rig's fire end is a bare block with its beds added by hand, which a reload would drop.
  private static void ReloadsWithItsBeds(BlockEntity part, TestWorld world) {
    Block block = world.GetBlock(part.Pos);
    block.EntityClass = "test.puddlingfirebox";
    world.RegisterBlockEntityFactory(
      block.EntityClass,
      () => {
        var fresh = new BlockEntityPuddlingFirebox();
        fresh.Behaviors.Add(
          new BEBehaviorFuelBed(fresh) {
            properties = new JsonObject(new JObject()),
          }
        );
        fresh.Behaviors.Add(
          new BEBehaviorSecondFuelBed(fresh) {
            properties = new JsonObject(
              new JObject {
                ["capacity"] = BlockPuddlingFirebox.FireplaceCapacity,
              }
            ),
          }
        );
        return fresh;
      }
    );
  }

  #endregion

  #region Puddling furnace

  // Fails when StandsStill answers false: the furnace ticks on through the hour without its far cells.
  [Fact]
  public void A_half_loaded_puddler_stands_still_and_whole() {
    TestWorld world = ChargedPuddler();
    string before = Tree(Puddler(world));
    string fuel = Tree(Puddler(world).FirePart!);

    world.UnloadChunkAt(Far, unloadEntities: true);
    Assert.True(Puddler(world).IsPartlyUnloaded);
    Seconds(world, FurnaceClock.Seconds(1));

    Assert.True(Puddler(world).Lit);
    Assert.True(Puddler(world).StructureComplete);
    Assert.Equal(before, Tree(Puddler(world)));
    Assert.Equal(fuel, Tree(Puddler(world).FirePart!));
  }

  // Fails when StandsStill answers false: the hour is burnt without the far cells instead of caught up.
  [Fact]
  public void A_puddler_catches_up_as_one_whose_own_chunk_was_away() {
    string half = PuddlerAfterAnHourWithout(Far);
    string whole = PuddlerAfterAnHourWithout(Anchor);

    Assert.Equal(whole, half);
  }

  private static string PuddlerAfterAnHourWithout(BlockPos away) {
    TestWorld world = ChargedPuddler();
    string before = Tree(Puddler(world));
    world.UnloadChunkAt(away, unloadEntities: true);
    Seconds(world, FurnaceClock.Seconds(1));
    world.LoadChunkAt(away);
    Seconds(world, 1);
    string after = Tree(Puddler(world));
    Assert.NotEqual(before, after);
    return after;
  }

  // Fails when TickTap runs with a chunk away: the bath pours into the ladle meanwhile.
  [Fact]
  public void A_half_loaded_puddler_taps_nothing() {
    PuddlingTapTests.Rig rig = PuddlingTapTests.StoodComplete(anchor: Anchor);
    PuddlingTapTests.WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = PuddlingTapTests.StandLadle(rig);
    Assert.True(PuddlingTapTests.ClickRabble(rig));
    string before = Tree(ladle);

    rig.World.UnloadChunkAt(Far, unloadEntities: true);
    Assert.Same(ladle, rig.World.GetBlockEntity(ladle.Pos));
    Seconds(rig.World, 10);
    Assert.Equal(before, Tree(ladle));

    rig.World.LoadChunkAt(Far);
    Seconds(rig.World, 10);
    Assert.NotEqual(before, Tree(ladle));
  }

  #endregion

  #region Blast furnace

  // Fails when StandsStill answers false: the furnace burns on without its far cells while the chunk is away.
  [Fact]
  public void A_half_loaded_blast_furnace_stands_still_and_burns_on() {
    var rig = new ColdBlastFurnaceRig(
      burden: ColdBlastFurnaceScenes.HighCoke,
      anchor: Anchor
    )
      .PressuriseBlast()
      .BlowIn();
    int charged = rig.CokeUnits;
    Assert.NotEqual(-1, SecondsUntilCokeIsUnder(rig, charged));
    (int column, int coke) = (rig.ColumnUnits, rig.CokeUnits);
    string before = Tree(rig.Core);

    rig.World.UnloadChunkAt(Far, unloadEntities: true);
    Assert.True(rig.Core.IsPartlyUnloaded);
    rig.RunLive(120, WorldSecond);

    Assert.True(rig.Core.StructureComplete);
    Assert.Equal(FurnaceState.Melting, rig.State);
    Assert.Equal(column, rig.ColumnUnits);
    Assert.Equal(coke, rig.CokeUnits);
    Assert.Equal(before, Tree(rig.Core));

    rig.World.LoadChunkAt(Far);

    Assert.NotEqual(-1, SecondsUntilCokeIsUnder(rig, coke));
    Assert.True(rig.Core.StructureComplete);
    Assert.Equal(FurnaceState.Melting, rig.State);
  }

  private static int SecondsUntilCokeIsUnder(
    ColdBlastFurnaceRig rig,
    int coke
  ) => rig.RunUntil(r => r.CokeUnits < coke, 1200, WorldSecond);

  // RunLive fires the block entities' listeners; the calendar and the networks are moved beside it.
  private static void WorldSecond(ColdBlastFurnaceRig rig) {
    for (int fire = 0; fire < 5; fire++) {
      rig.World.AdvanceHours(FurnaceClock.Second / 5);
      rig.World.Networks.ListenerTick(rig.World.Accessor, 0.2f);
    }
  }

  #endregion

  #region Hollow fire

  // Fails when the fire ticks with a chunk under its body away.
  [Fact]
  public void A_half_loaded_hollow_fire_stands_still() {
    HollowFireBlockTests.Rig rig = BurningHollowFire();
    string before = Tree(rig.Fire);

    rig.World.UnloadChunkAt(rig.Fire.Pos.WestCopy(), unloadEntities: true);
    Seconds(rig.World, FurnaceClock.Seconds(1));

    Assert.True(rig.Fire.Lit);
    Assert.Equal(before, Tree(rig.Fire));
  }

  // Fails when the fire stamps its clock before it stands still, so the hour is never burnt.
  [Fact]
  public void A_hollow_fire_catches_up_as_one_whose_own_chunk_was_away() {
    string half = HollowFireAfterAnHourWithout(at => at.WestCopy());
    string whole = HollowFireAfterAnHourWithout(at => at);

    Assert.Equal(whole, half);
  }

  private static string HollowFireAfterAnHourWithout(
    System.Func<BlockPos, BlockPos> away
  ) {
    HollowFireBlockTests.Rig rig = BurningHollowFire();
    BlockPos at = rig.Fire.Pos.Copy();
    string before = Tree(rig.Fire);
    rig.World.UnloadChunkAt(away(at), unloadEntities: true);
    Seconds(rig.World, FurnaceClock.Seconds(1));
    rig.World.LoadChunkAt(away(at));
    Seconds(rig.World, 1);
    string after = Tree(rig.World.GetBlockEntity(at)!);
    Assert.NotEqual(before, after);
    return after;
  }

  private static HollowFireBlockTests.Rig BurningHollowFire() {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand();
    HollowFireFireTests.Charge(
      rig,
      HollowFireLayout.Place.WestBack,
      HollowFireFireTests.Bloom
    );
    // Past GlowHold.Hours, so the glow of the lifted leaves has fallen.
    Seconds(rig.World, 20);
    return rig;
  }

  #endregion
}
