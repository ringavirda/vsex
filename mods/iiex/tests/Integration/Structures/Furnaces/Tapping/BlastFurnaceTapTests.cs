using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A tap-hole as a spout: <c>TryPourMetal</c> gated on unplugged and a canal being there.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class BlastFurnaceTapTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:ingot-copper", 1084f);
    // Pool sits in hearth blocks the furnace places.
    HearthRig.Register(world, "iiex:hearthmetal-pigiron", 70);
    return world;
  }

  /// <summary>Stands metal on the crucible floor without running a melt.</summary>
  private static void Pool(
    BlockEntityBlastFurnaceCold furnace,
    int iron,
    int slag
  ) => ReflectionHelpers.Invoke(furnace, "PoolIntoHearth", iron, slag);

  /// <summary>Units standing in the furnace's pool, of the named material.</summary>
  private static float Pooled(
    TestWorld world,
    BlockEntityBlastFurnaceCold furnace,
    PoolMaterial material
  ) =>
    material == PoolMaterial.Iron
      ? furnace.PooledMetalUnits
      : furnace.PooledSlagUnits;

  private sealed class HoleHost : BlockEntity;

  /// <summary>A hole on a host of its own, its launder running out to the named side.</summary>
  private static FurnaceTapHole Tap(TestWorld world, string side = "north") {
    var host = new HoleHost {
      Pos = new BlockPos(0, 12, 0),
      Block = TestBlocks.Configure(
        new Block(),
        $"iiex:furnace-coldblasthearth-{side[0]}",
        1,
        ("side", side)
      ),
    };
    world.Place(host.Pos, host.Block, host);
    world.Attach(host);
    return new FurnaceTapHole(
      host,
      () => BlockFacing.FromCode(side),
      () => null
    );
  }

  /// <summary>Places a canal start under the hole's spout.</summary>
  private static BlockEntityMoltenCanalStart CanalBelow(
    TestWorld world,
    FurnaceTapHole tap
  ) => CanalAt(world, tap.SpoutPos()!);

  private static BlockEntityMoltenCanalStart CanalAt(
    TestWorld world,
    BlockPos pos
  ) {
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Place(pos, start.Block, start);
    world.Attach(start);
    return start;
  }

  private static ItemStack IronStack(TestWorld world, int units, float temp) =>
    new(world.World.GetItem(new AssetLocation(Iron))!, units) {
      // Temperature carrier for the canal start's pour path.
    };

  #region TryPourMetal

  [Fact]
  public void A_closed_tap_pours_nothing() {
    var world = NewWorld();
    var tap = Tap(world);
    CanalBelow(world, tap); // present, but the tap is still plugged

    int accepted = tap.TryPourMetal(IronStack(world, 20, 1400f), 1400f);

    Assert.Equal(0, accepted);
  }

  [Fact]
  public void An_open_tap_hands_metal_to_the_canal_start_below() {
    var world = NewWorld();
    var tap = Tap(world);
    var canal = CanalBelow(world, tap);
    tap.SetPlugged(false);

    int accepted = tap.TryPourMetal(IronStack(world, 20, 1400f), 1400f);

    Assert.True(accepted > 0);
    Assert.True(canal.CellAmount > 0);
    Assert.Equal(Iron, canal.CellMetalType);
  }

  [Fact]
  public void An_open_tap_over_nothing_pours_nothing() {
    var world = NewWorld();
    var tap = Tap(world);
    tap.SetPlugged(false); // open, but no canal beneath

    Assert.Equal(0, tap.TryPourMetal(IronStack(world, 20, 1400f), 1400f));
  }

  #endregion

  #region Ladle under the spout

  private static readonly BlockPos Spout = new(0, 11, 1);

  private static BlockShankLadle LadleBlock(
    TestWorld world,
    string daub = "dried"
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
      $"iiex:molten-shankladle-riveted-{daub}-n",
      daub == "wet" ? 61 : 60,
      ("construction", "riveted"),
      ("daub", daub),
      ("side", "n")
    );
    world.Register(block);
    return block;
  }

  private static BlockEntityShankLadle LadleAtSpout(
    TestWorld world,
    string daub = "dried"
  ) {
    BlockShankLadle block = LadleBlock(world, daub);
    var be = new BlockEntityShankLadle { Pos = Spout.Copy(), Block = block };
    world.Place(Spout, block, be);
    world.Attach(be);
    return be;
  }

  private static Block Solid(TestWorld world, int id) {
    var block = TestBlocks.Configure(new Block(), $"game:rock-{id}", id);
    block.SideSolid = new SmallBoolArray(SmallBoolArray.OnAllSides);
    world.Register(block);
    return block;
  }

  // Fails when the tap looks only for a canal start: the ladle in the spout cell takes nothing.
  [Fact]
  public void An_open_tap_fills_a_placed_ladle_under_its_spout_and_stops_full() {
    var world = NewWorld();
    var tap = Tap(world);
    BlockEntityShankLadle ladle = LadleAtSpout(world);
    ladle.MaxUnitAmount = 50;
    tap.SetPlugged(false);

    int first = tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f);
    int second = tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f);
    int third = tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f);

    Assert.Equal(30, first);
    Assert.Equal(20, second);
    Assert.Equal(0, third);
    Assert.Equal(50, ladle.CurrentUnitAmount);
    Assert.Equal(Iron, ladle.MetalContent!.Collectible.Code.ToString());
  }

  // Fails when the ladle is looked for before the plug is checked: a closed tap fills it.
  [Fact]
  public void A_closed_tap_fills_no_ladle() {
    var world = NewWorld();
    var tap = Tap(world);
    BlockEntityShankLadle ladle = LadleAtSpout(world);

    Assert.Equal(0, tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f));
    Assert.Equal(0, ladle.CurrentUnitAmount);
  }

  // Fails when the wet refusal is dropped from the ladle's CanReceive and ReceiveLiquidMetal: the wet ladle takes metal.
  [Fact]
  public void A_wet_ladle_under_the_spout_takes_no_metal() {
    var world = NewWorld();
    var tap = Tap(world);
    BlockEntityShankLadle ladle = LadleAtSpout(world, "wet");
    tap.SetPlugged(false);

    Assert.Equal(0, tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f));
    Assert.Equal(0, ladle.CurrentUnitAmount);
  }

  // Fails when the one-metal check is dropped from the ladle's CanReceive and ReceiveLiquidMetal: iron joins the copper.
  [Fact]
  public void A_ladle_holding_another_metal_takes_none() {
    var world = NewWorld();
    var tap = Tap(world);
    BlockEntityShankLadle ladle = LadleAtSpout(world);
    int amount = 30;
    ladle.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    ladle.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, "game:ingot-copper", 1100f)!,
      ref amount,
      1100f
    );
    tap.SetPlugged(false);

    Assert.Equal(0, tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f));
    Assert.Equal(30, ladle.CurrentUnitAmount);
  }

  private static FurnaceTapHole SupportedTap(TestWorld world) {
    FurnaceTapHole tap = Tap(world);
    world.Place(Spout.DownCopy(), Solid(world, 71));
    return tap;
  }

  private static (TestPlayer Player, List<string> Errors) Parker(
    TestWorld world,
    BlockShankLadle ladle
  ) {
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Hold(new ItemStack(ladle));
    var errors = new List<string>();
    ((IServerPlayer)player.Player)
      .When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => errors.Add(ci.ArgAt<string>(0)));
    return (player, errors);
  }

  private static bool Click(
    TestWorld world,
    TestPlayer player,
    IFurnaceTap tap
  ) =>
    FurnaceTapVerbs.Interact(
      world.World,
      player.Player,
      new BlockSelection {
        Position = tap.Pos,
        Face = BlockFacing.NORTH,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      tap
    );

  // Fails when the verb places nothing: the spout cell stays empty and the ladle stays in the hand.
  [Fact]
  public void A_click_with_a_ladle_on_the_tap_sets_it_in_the_spout_cell() {
    var world = NewWorld();
    var tap = SupportedTap(world);
    BlockShankLadle ladle = LadleBlock(world);
    var (player, errors) = Parker(world, ladle);

    Assert.True(Click(world, player, tap));

    Assert.IsType<BlockShankLadle>(world.GetBlock(Spout));
    Assert.True(player.ActiveSlot.Empty);
    Assert.Empty(errors);
  }

  // Fails when a placement leaves the ask held: the ladle parked afterwards stands as that ask said.
  [Fact]
  public void A_ladle_parked_after_an_ask_stands_shank_toward_the_player() {
    var world = NewWorld();
    var tap = SupportedTap(world);
    BlockShankLadle ladle = OrientableLadle(world);
    var (player, _) = Parker(world, ladle);
    player.Entity.Pos.SetPos(Spout.X + 0.5, Spout.Y + 0.5, Spout.Z + 5.5);
    player.Entity.LocalEyePos = new Vec3d();
    MegablockStands.Ask(
      world.World,
      player.Player,
      new MegablockStandAsk {
        X = Spout.X,
        Y = Spout.Y,
        Z = Spout.Z,
        Held = "iiex:molten-shankladle-riveted-dried-n",
        Stand = "iiex:molten-shankladle-riveted-dried-e",
      }
    );
    string failure = "";
    Assert.True(
      ladle.TryPlaceBlock(
        world.World,
        player.Player,
        player.ActiveSlot.Itemstack!,
        new BlockSelection {
          Position = Spout.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(
      "iiex:molten-shankladle-riveted-dried-e",
      world.GetBlock(Spout).Code.ToString()
    );
    Block support = world.GetBlock(Spout.DownCopy());
    world.Free(Spout.AddCopy(-1, 0, 0), 0);
    world.Free(Spout, 0);
    world.Place(Spout.DownCopy(), support);

    Assert.True(Click(world, player, tap));

    Assert.Equal(
      "iiex:molten-shankladle-riveted-dried-n",
      world.GetBlock(Spout).Code.ToString()
    );
  }

  // Fails when the verb takes no support check: a ladle is set in the air.
  [Fact]
  public void A_ladle_is_not_set_over_an_unsupported_spout_cell() {
    var world = NewWorld();
    var tap = SupportedTap(world);
    world.Place(Spout.DownCopy(), world.GetBlock(new BlockPos(9, 9, 9)));
    BlockShankLadle ladle = LadleBlock(world);
    var (player, _) = Parker(world, ladle);

    Assert.False(Click(world, player, tap));

    Assert.False(world.GetBlock(Spout) is BlockShankLadle);
    Assert.False(player.ActiveSlot.Empty);
  }

  // Fails when the placement is not asked: a block standing in the spout cell is built over.
  [Fact]
  public void A_ladle_is_not_set_in_a_taken_spout_cell() {
    var world = NewWorld();
    var tap = SupportedTap(world);
    world.Place(Spout, Solid(world, 72));
    BlockShankLadle ladle = LadleBlock(world);
    var (player, errors) = Parker(world, ladle);

    Assert.True(Click(world, player, tap));

    Assert.Equal(["iiex-ladlenospout"], errors);
    Assert.False(player.ActiveSlot.Empty);
  }

  // Fails when the shank's cell is not checked: with all four neighbours of the free spout cell taken the ladle is still set.
  [Fact]
  public void A_ladle_is_not_set_where_the_shanks_cell_is_taken() {
    var world = NewWorld();
    var tap = SupportedTap(world);
    foreach (BlockFacing face in BlockFacing.HORIZONTALS)
      world.Place(Spout.AddCopy(face), Solid(world, 73));
    BlockShankLadle ladle = LadleBlock(world);
    var (player, errors) = Parker(world, ladle);

    Assert.True(Click(world, player, tap));

    Assert.Equal(["iiex-ladlenoroom"], errors);
    Assert.False(world.GetBlock(Spout) is BlockShankLadle);
  }

  // Fails when the wet refusal is dropped from the verb: a wet ladle is set under the spout.
  [Fact]
  public void A_wet_ladle_is_not_set_under_the_spout() {
    var world = NewWorld();
    var tap = SupportedTap(world);
    BlockShankLadle ladle = LadleBlock(world, "wet");
    var (player, errors) = Parker(world, ladle);

    Assert.True(Click(world, player, tap));

    Assert.Equal(["iiex-ladlewet"], errors);
    Assert.False(world.GetBlock(Spout) is BlockShankLadle);
  }

  // Fails when the tap resolves the ladle through its filler: a ladle whose shank is in the spout cell takes the pour.
  [Fact]
  public void A_ladle_whose_shank_stands_under_the_spout_takes_nothing() {
    var world = NewWorld();
    var tap = Tap(world);
    BlockShankLadle block = LadleBlock(world);
    BlockPos bowl = Spout.AddCopy(0, 0, -1);
    var ladle = new BlockEntityShankLadle { Pos = bowl.Copy(), Block = block };
    world.Place(bowl, block, ladle);
    world.Attach(ladle);
    world.PlaceFiller(Spout, principal: bowl);
    tap.SetPlugged(false);

    Assert.Equal(0, tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f));
    Assert.Equal(0, ladle.CurrentUnitAmount);
  }

  // Fails when every placement failure but notenoughspace is reported as a taken spout cell: a claimed cell gets the mod's text, not the game's.
  [Fact]
  public void A_ladle_refused_by_a_land_claim_gets_the_games_own_refusal() {
    var world = NewWorld();
    var tap = SupportedTap(world);
    BlockShankLadle ladle = LadleBlock(world);
    var (player, errors) = Parker(world, ladle);
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(false);

    Assert.True(Click(world, player, tap));

    Assert.Equal(["claimed"], errors);
    ((IServerPlayer)player.Player)
      .Received(1)
      .SendIngameError(
        "claimed",
        Arg.Is<string>(line => line.EndsWith("placefailure-claimed")),
        Arg.Any<object[]>()
      );
    Assert.False(world.GetBlock(Spout) is BlockShankLadle);
  }

  // Fails when the placement ignores the player: the shank always runs north of the bowl instead of toward the player.
  [Theory]
  [InlineData(4, 0, 1, 0)]
  [InlineData(-4, 0, -1, 0)]
  [InlineData(0, -4, 0, -1)]
  public void A_ladle_set_at_the_tap_has_its_shank_toward_the_player(
    int dx,
    int dz,
    int shankDx,
    int shankDz
  ) {
    var world = NewWorld();
    var tap = SupportedTap(world);
    BlockShankLadle ladle = OrientableLadle(world);
    var (player, errors) = Parker(world, ladle);
    player.Entity.Pos.SetPos(
      Spout.X + 0.5 + dx,
      Spout.Y + 1,
      Spout.Z + 0.5 + dz
    );

    Assert.True(Click(world, player, tap));

    BlockPos shank = Spout.AddCopy(shankDx, 0, shankDz);
    Assert.Equal(world.Filler, world.GetBlock(shank));
    Assert.Equal(
      shank,
      BlockShankLadle.ShankPos(
        Spout,
        BlockShankLadle.SideOf(world.GetBlock(Spout))
      )
    );
    Assert.Empty(errors);
  }

  // Fails when the hint is dropped or its gates removed: a ladle in the hand has no line at a bare tap, or one at a tap whose spout holds a ladle.
  [Fact]
  public void The_tap_names_the_ladles_it_takes_while_its_spout_is_free() {
    var world = NewWorld();
    BlockEntityBlastFurnaceCold furnace = StandFurnace(world);
    world.Place(furnace.Pos, furnace.Block, furnace);
    FurnaceTapHole tap = furnace.IronHole;
    BlockPos spout = tap.SpoutPos()!;
    world.Place(spout.DownCopy(), Solid(world, 71));
    BlockShankLadle ladle = LadleBlock(world);

    WorldInteraction[] free = HelpOf(world, tap);
    var placed = new BlockEntityShankLadle {
      Pos = spout.Copy(),
      Block = ladle,
    };
    world.Place(spout, ladle, placed);
    world.Attach(placed);
    WorldInteraction[] taken = HelpOf(world, tap);

    WorldInteraction line = Assert.Single(
      free,
      h => h.ActionLangCode == "iiex:blockhelp-tap-placecontent"
    );
    Assert.Equal([ladle], line.Itemstacks.Select(i => i.Block));
    Assert.DoesNotContain(
      taken,
      h => h.ActionLangCode == "iiex:blockhelp-tap-placecontent"
    );
  }

  // Fails when either hint list is kept for every world: the second is offered the first's stacks.
  [Fact]
  public void Each_world_lists_its_own_ladles_and_fire_clay() {
    var first = NewWorld();
    first.RegisterItem("game:clay-fire");
    BlockShankLadle firstLadle = LadleBlock(first);
    var second = NewWorld();
    second.RegisterItem("game:clay-fire");
    BlockShankLadle secondLadle = LadleBlock(second);

    foreach (
      (TestWorld world, BlockShankLadle ladle) in new[]
      {
        (first, firstLadle),
        (second, secondLadle),
      }
    ) {
      Assert.Equal(
        [ladle],
        FurnaceTapVerbs.LadleStacks(world.World).Select(i => i.Block)
      );
      Assert.Same(
        world.World.GetItem(new AssetLocation("game:clay-fire")),
        Assert.Single(FurnaceTapVerbs.FireClayStacks(world.World)).Item
      );
    }
  }

  private static WorldInteraction[] HelpOf(
    TestWorld world,
    FurnaceTapHole tap
  ) =>
    ((IFillerInteractionTarget)tap.Block).GetFillerInteractionHelp(
      world.World,
      new BlockSelection { Position = tap.Furnace!.Pos.Copy() },
      world.Player().Player,
      tap.Pos
    );

  /// <summary>The four sides of the ladle, each carrying <c>ExOrientable</c>, as the game loads them; the north one is returned.</summary>
  private static BlockShankLadle OrientableLadle(TestWorld world) {
    BlockShankLadle north = LadleBlock(world);
    JObject def = BlockShankLadle.Definitions("iiex").Single().ToJson();
    int id = 80;
    foreach (string side in new[] { "n", "e", "s", "w" }) {
      BlockShankLadle block =
        side == "n"
          ? north
          : TestBlocks.Configure(
            new BlockShankLadle {
              Attributes = new JsonObject(def["attributes"]!),
            },
            $"iiex:molten-shankladle-riveted-dried-{side}",
            id++,
            ("construction", "riveted"),
            ("daub", "dried"),
            ("side", side)
          );
      var behaviour = new BlockBehaviorExOrientable(block);
      behaviour.Initialize(new JsonObject(JToken.Parse("{}")));
      block.BlockBehaviors = [behaviour];
      block.CollectibleBehaviors = [behaviour];
      world.Register(block);
    }
    return north;
  }

  #endregion

  #region Orientation (pour target tracks the side)

  /// <summary>The tap's one rotating piece is the pour target at <c>Pos + FromCode(side).Opposite</c>, one down.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("south")]
  [InlineData("east")]
  [InlineData("west")]
  public void An_open_tap_pours_into_the_cell_its_side_faces_away_from(
    string side
  ) {
    var world = NewWorld();
    var tap = Tap(world, side);
    var canal = CanalAt(
      world,
      tap.Pos.AddCopy(BlockFacing.FromCode(side).Opposite).DownCopy()
    );
    tap.SetPlugged(false);

    int accepted = tap.TryPourMetal(IronStack(world, 20, 1400f), 1400f);

    Assert.True(accepted > 0);
    Assert.True(canal.CellAmount > 0);
  }

  #endregion

  #region Throughput

  /// <summary><c>DrainIronTap</c>'s per-tick draw follows <see cref="IiexValues.TapDrainPerTick"/>, not a fixed clamp.</summary>
  [Fact]
  public void Retuning_the_tap_rate_moves_the_drain_with_it() {
    var world = NewWorld();
    // MetalRegistry is a process-global; the carrier item is asked for, not assumed.
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1500f);

    var furnace = StandFurnace(world);

    FurnaceTapHole tap = furnace.IronHole;
    var canal = CanalBelow(world, tap);
    tap.SetPlugged(false);

    Pool(furnace, 500, 0);

    int original = IiexValues.TapDrainPerTick;
    float originalFactor = IiexValues.TapIronStackFactor;
    IiexValues.Edit(c => {
      c.TapDrainPerTick = 45;
      c.TapIronStackFactor = 0.6f;
    });
    try {
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    } finally {
      IiexValues.Edit(c => {
        c.TapDrainPerTick = original;
        c.TapIronStackFactor = originalFactor;
      });
    }

    // 45 units x 0.6f, ceiling = 28.
    Assert.Equal(28, canal.CellAmount);
    Assert.Equal(472f, Pooled(world, furnace, PoolMaterial.Iron), 3);
  }

  /// <summary>The iron tap at its shipped values offers the network's 100 u/s. Fails with a TapIronStackFactor of 0.6 or a TapDrainPerTick of 50.</summary>
  [Fact]
  public void The_iron_tap_offers_the_canal_rate_at_the_shipped_values() {
    var world = NewWorld();
    // MetalRegistry is a process-global; the carrier item is asked for, not assumed.
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1500f);

    var furnace = StandFurnace(world);

    FurnaceTapHole tap = furnace.IronHole;
    var canal = CanalBelow(world, tap);
    tap.SetPlugged(false);

    Pool(furnace, 500, 0);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(100, canal.CellAmount);
    Assert.Equal(400f, Pooled(world, furnace, PoolMaterial.Iron), 3);
  }

  // Fails when the furnace's iron drain runs only while a canal start stands under the spout: the ladle under the spout stays empty.
  [Fact]
  public void The_iron_drain_fills_a_placed_ladle_under_the_open_tap() {
    var world = NewWorld();
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.IronHole;
    BlockPos spout = tap.SpoutPos()!;
    BlockShankLadle block = LadleBlock(world);
    var ladle = new BlockEntityShankLadle { Pos = spout.Copy(), Block = block };
    world.Place(spout, block, ladle);
    world.Attach(ladle);
    tap.SetPlugged(false);
    Pool(furnace, 500, 0);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(100, ladle.CurrentUnitAmount);
    Assert.Equal(400f, Pooled(world, furnace, PoolMaterial.Iron), 3);
  }

  private static BlockEntityBlastFurnaceCold StandFurnace(TestWorld world) {
    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockColdBlastHearth(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Attach(furnace);
    // The drain points come from the layout's tap roles, not literal offsets.
    StructureRig.Around(
      world,
      furnace,
      BlockColdBlastHearth.Definitions("iiex").Single()
    );
    furnace.ApplyStructureRotation();
    ReflectionHelpers.Invoke(furnace, "CacheAttributes");
    return furnace;
  }

  private static BlockEntityShankLadle LadleUnder(
    TestWorld world,
    FurnaceTapHole tap
  ) {
    BlockPos spout = tap.SpoutPos()!;
    BlockShankLadle block = LadleBlock(world);
    var ladle = new BlockEntityShankLadle { Pos = spout.Copy(), Block = block };
    world.Place(spout, block, ladle);
    world.Attach(ladle);
    return ladle;
  }

  // Fails when the slag drain runs only into a canal start: a ladle parked at the cinder notch takes no slag.
  [Fact]
  public void The_slag_drain_fills_a_parked_ladle_with_slag() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    BlockEntityShankLadle ladle = LadleUnder(world, tap);
    tap.SetPlugged(false);
    Pool(furnace, furnace.IronCapacityUnits, 10);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(8, ladle.CurrentUnitAmount);
    Assert.Equal(
      "game:ingot-slag",
      ladle.MetalContent!.Collectible.Code.ToString()
    );
    Assert.Equal(2, furnace.PooledSlagUnits);
  }

  // Fails when a slag tap with nothing under its spout holds its slag back, or heaps it somewhere other than the spout cell.
  [Fact]
  public void The_slag_tap_with_nothing_under_it_drops_its_slag_to_a_heap() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    SpillRig.Register(world);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    BlockPos spout = tap.SpoutPos()!;
    world.Place(
      spout.DownCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 91)
    );
    tap.SetPlugged(false);
    Pool(furnace, furnace.IronCapacityUnits, 10);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.True(tap.IsSlagTap);
    Assert.Equal(SpillRig.HeapId, world.GetBlock(spout).Id);
    Assert.Equal(2, furnace.PooledSlagUnits);
  }

  // Fails when a slag tap over a spout with no floor in reach holds the pool back (mutant: DropToFloor returns the units
  // SpillToFloor landed) or leaves a heap in the air.
  [Fact]
  public void The_slag_tap_over_no_floor_loses_its_slag() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    SpillRig.Register(world);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    tap.SetPlugged(false);
    Pool(furnace, furnace.IronCapacityUnits, 10);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(2, furnace.PooledSlagUnits);
    Assert.Equal(0, world.GetBlock(tap.SpoutPos()!).Id);
  }

  // Fails when a slag tap whose spout cell is taken spends its slag (mutant: the FallCell test out of DropToFloor).
  [Fact]
  public void The_slag_tap_with_its_spout_cell_taken_keeps_its_slag() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    SpillRig.Register(world);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    world.Place(
      tap.SpoutPos()!,
      TestBlocks.Configure(new Block(), "game:rock-granite", 91)
    );
    tap.SetPlugged(false);
    Pool(furnace, furnace.IronCapacityUnits, 10);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(10, furnace.PooledSlagUnits);
    Assert.False(tap.Pouring);
  }

  // Fails when the iron tap, which the slag rule must not reach, drops its metal to the floor with nothing under it.
  [Fact]
  public void The_iron_tap_with_nothing_under_it_pours_nothing() {
    var world = NewWorld();
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1500f);
    SpillRig.Register(world);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.IronHole;
    world.Place(
      tap.SpoutPos()!.DownCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 91)
    );
    tap.SetPlugged(false);
    Pool(furnace, 500, 0);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.False(tap.IsSlagTap);
    Assert.Equal(0, world.GetBlock(tap.SpoutPos()!).Id);
    Assert.Equal(500f, Pooled(world, furnace, PoolMaterial.Iron), 3);
  }

  // Fails when the notch forced by rising iron pours the iron the slag tap's ladle at the spout cannot take, or leaves the tap plugged.
  [Fact]
  public void The_notch_forced_by_rising_iron_pours_the_slag_tap_into_the_ladle_at_the_spout() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    BlockEntityShankLadle ladle = LadleUnder(world, tap);
    Pool(furnace, furnace.IronCapacityUnits, 300);
    Assert.True(tap.IsPlugged);

    for (int i = 0; i < 6; i++)
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.False(tap.IsPlugged);
    Assert.True(ladle.CurrentUnitAmount > 0);
    Assert.True(furnace.PooledSlagUnits < 300);
  }

  [Fact]
  public void The_iron_tap_stops_pouring_when_the_furnace_has_no_iron_left() {
    var world = NewWorld();
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.IronHole;
    CanalBelow(world, tap);
    tap.SetPlugged(false);
    Pool(furnace, 20, 0);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    Assert.True(tap.Pouring);

    for (
      int i = 0;
      i < 20 && Pooled(world, furnace, PoolMaterial.Iron) > 0.5f;
      i++
    )
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    Assert.True(tap.Pouring);

    for (
      int i = 0;
      i < 20 && Pooled(world, furnace, PoolMaterial.Slag) > 0.5f;
      i++
    )
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    Assert.True(tap.Pouring);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    Assert.False(tap.Pouring);
  }

  [Fact]
  public void The_slag_tap_stops_pouring_when_the_furnace_has_no_slag_left() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    CanalBelow(world, tap);
    tap.SetPlugged(false);
    Pool(furnace, furnace.IronCapacityUnits - 1, 10);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    Assert.True(tap.Pouring);

    for (
      int i = 0;
      i < 20
        && furnace.Pool.LiquidSlagAbove(
          IiexValues.HearthSlagSpoutBand,
          furnace.PoolCells.Count
        ) > 0;
      i++
    )
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    Assert.True(tap.Pouring);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    Assert.False(tap.Pouring);
  }

  // Fails when the slag tap draws slag standing under the notch, or reads the whole slag instead of what stands above it.
  [Fact]
  public void The_slag_tap_pours_nothing_while_the_slag_stands_under_the_notch() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    var canal = CanalBelow(world, tap);
    tap.SetPlugged(false);
    Pool(furnace, 1000, 500);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(0, canal.CellAmount);
    Assert.Equal(500, furnace.PooledSlagUnits);
  }

  // Fails when a coke heat's slag, at the shipped iron to slag ratio, does not stand over the notch before its iron does,
  // or when the open slag tap draws iron.
  [Fact]
  public void A_coke_heat_behind_plugged_taps_stands_slag_over_the_notch_before_its_iron_and_the_slag_tap_draws_only_slag() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    var canal = CanalBelow(world, tap);
    int cells = furnace.PoolCells.Count;
    int notchUnits =
      (IiexValues.HearthSlagSpoutBand - furnace.Pool.FloorBand)
      * cells
      * furnace.Pool.UnitsPerBand;
    int iron = notchUnits * 4 / 5;
    int slag = (int)(
      iron * IiexValues.BfSlagPerOreUnit / IiexValues.BfIronPerOreUnit
    );
    Pool(furnace, iron, slag);

    Assert.True(
      furnace.Pool.IronTopBand(cells) < IiexValues.HearthSlagSpoutBand,
      "the iron stands under the notch"
    );
    Assert.True(
      furnace.Pool.LiquidSlagAbove(IiexValues.HearthSlagSpoutBand, cells) > 0,
      "the slag stands over it"
    );

    tap.SetPlugged(false);
    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.True(canal.CellAmount > 0);
    Assert.Contains("slag", canal.CellMetalType);
    Assert.Equal(iron, furnace.PooledMetalUnits);
    Assert.True(furnace.PooledSlagUnits < slag);
  }

  /// <summary>Lays a start under the hole's spout and straight canals after it along +Z, all in one molten network.</summary>
  private static (
    BlockEntityMoltenCanalStart Start,
    List<BlockEntityMoltenCanal> Run
  ) RunBelow(TestWorld world, FurnaceTapHole tap, int cells) {
    world.RegisterNetwork("molten", sys => new MoltenNetwork(sys));
    BlockPos spout = tap.SpoutPos()!;
    var startBlock = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanalStart()),
      "iiex:molten-canal-start-fire-n",
      2,
      ("type", "start"),
      ("orientation", "ns")
    );
    startBlock.SetNetworkTypeForTest("start");
    startBlock.ApplyOrientationForTest("ns");
    var start = new BlockEntityMoltenCanalStart {
      Pos = spout,
      Block = startBlock,
    };
    world.Place(spout, startBlock, start);
    world.Attach(start);

    var straight = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:molten-canal-straight-red-ns",
      1,
      ("type", "straight"),
      ("orientation", "ns")
    );
    straight.SetNetworkTypeForTest("straight");
    straight.ApplyOrientationForTest("ns");
    var run = new List<BlockEntityMoltenCanal>();
    for (int i = 1; i <= cells; i++) {
      var cell = new BlockEntityMoltenCanal {
        Pos = new BlockPos(spout.X, spout.Y, spout.Z + i),
        Block = straight,
      };
      world.Place(cell.Pos, straight, cell);
      world.Attach(cell);
      run.Add(cell);
    }
    world.AddNode(spout, "molten");
    foreach (var cell in run)
      world.AddNode(cell.Pos, "molten");
    return (start, run);
  }

  private static float Held(
    BlockEntityMoltenCanalStart start,
    List<BlockEntityMoltenCanal> run,
    string metal
  ) =>
    run.Prepend(start)
      .Where(c => c.CellMetalType == metal)
      .Sum(c => c.CellAmount);

  // Fails when the start refuses the slag behind the iron: it stays in the hearth, or the canals are not left holding
  // every unit the furnace gave up.
  [Fact]
  public void The_iron_tap_runs_the_iron_out_and_then_passes_the_slag() {
    var world = NewWorld();
    string slagCode = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1150f);
    world.RegisterItem(slagCode, 720f);
    world.RegisterItem("iiex:slag", 720f);
    world.RegisterItem("game:ingot-slag", 720f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.IronHole;
    var (start, run) = RunBelow(world, tap, 4);
    tap.SetPlugged(false);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 100, 1500f);
    furnace.Pool.AddLiquid(PoolMaterial.Slag, 200, 1500f);
    float total = furnace.PooledMetalUnits + furnace.PooledSlagUnits;

    int slagWhileIronStood = int.MaxValue;
    for (int i = 0; i < 20 && furnace.Pool.LiquidIronUnits > 0; i++) {
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
      world.Tick();
      slagWhileIronStood = furnace.PooledSlagUnits;
    }
    for (int i = 0; i < 400 && furnace.PooledSlagUnits > 0; i++) {
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
      world.Tick();
    }

    Assert.Equal(0, furnace.Pool.LiquidIronUnits);
    Assert.Equal(200, slagWhileIronStood);
    Assert.Equal(0, furnace.PooledSlagUnits);
    float slag = Held(start, run, slagCode);
    float iron = run.Prepend(start)
      .Where(c => c.CellMetalType != slagCode)
      .Sum(c => c.CellAmount);
    Assert.True(slag > 0);
    Assert.Equal(total, slag + iron + furnace.PooledMetalUnits, 1);
  }

  // Fails when either hole asks a canal start's CanReceive before handing it the metal: a brim-full start
  // soaks no heat.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_brim_full_start_under_a_hole_soaks_the_pour_heat(bool partCell) {
    var world = NewWorld();
    world.RegisterItem(Iron, 1150f);
    FurnaceTapHole tap = partCell ? StandFurnace(world).IronHole : Tap(world);
    var start = CanalBelow(world, tap);
    tap.SetPlugged(false);
    start.PushMetalRaw(start.MaxUnitCapacity, Iron, 1200f, world.World);

    Assert.Equal(0, tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f));

    Assert.Equal(1400f, start.CellTemperature, 1f);
  }

  // Fails when the start refuses iron while it holds slag: the iron stays in the hearth for good.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Iron_offered_to_a_start_holding_slag_runs_once_the_slag_has_run_on(
    bool slagHole
  ) {
    var world = NewWorld();
    string slagCode = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(slagCode, 720f);
    world.RegisterItem(Iron, 1150f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = slagHole ? furnace.SlagHole : furnace.IronHole;
    var (start, run) = RunBelow(world, tap, 4);
    tap.SetPlugged(false);
    start.PushMetalRaw(60, slagCode, 1500f, world.World);

    int first = tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f);
    Assert.Equal(0, first);
    Assert.True(start.Pushed);

    int poured = 0;
    for (int i = 0; i < 60 && poured == 0; i++) {
      world.Tick();
      poured = tap.TryPourMetal(IronStack(world, 30, 1400f), 1400f);
    }

    Assert.True(poured > 0);
    Assert.Equal(60f, Held(start, run, slagCode), 1);
    Assert.Equal(poured, Held(start, run, Iron), 1);
  }

  // Fails when the iron tap drains liquid iron standing on a set layer that covers its notch.
  [Fact]
  public void A_set_layer_over_the_iron_notch_freezes_the_iron_tap() {
    var world = NewWorld();
    world.RegisterItem(MetalRegistry.MoltenItemOf("pigiron").ToString(), 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.IronHole;
    var canal = CanalBelow(world, tap);
    tap.SetPlugged(false);
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 1000, 1500f);
    furnace.Pool.SetAll();
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 500, 1600f);

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(0, canal.CellAmount);
    Assert.Equal(500, furnace.Pool.LiquidIronUnits);
  }

  // Fails when the slag tap drains liquid slag standing on a set layer that covers its notch.
  [Fact]
  public void A_set_layer_over_the_slag_notch_freezes_the_slag_tap() {
    var world = NewWorld();
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);
    var furnace = StandFurnace(world);
    FurnaceTapHole tap = furnace.SlagHole;
    var canal = CanalBelow(world, tap);
    tap.SetPlugged(false);
    int band = furnace.PoolCells.Count * 640;
    furnace.Pool.AddLiquid(PoolMaterial.Iron, 8 * band, 1500f);
    furnace.Pool.AddLiquid(PoolMaterial.Slag, band, 1500f);
    furnace.Pool.SetAll();
    furnace.Pool.AddLiquid(PoolMaterial.Slag, 2 * band, 1500f);
    Assert.True(
      furnace.Pool.LiquidSlagAbove(
        IiexValues.HearthSlagSpoutBand,
        furnace.PoolCells.Count
      ) > 0
    );

    ReflectionHelpers.Invoke(furnace, "DrainProducts", false);

    Assert.Equal(0, canal.CellAmount);
    Assert.Equal(2 * band, furnace.Pool.LiquidSlagUnits);
  }

  /// <summary><c>DrainSlagTap</c>'s per-tick draw follows its own <see cref="IiexValues.TapSlagStackFactor"/>, not the iron tap's.</summary>
  [Fact]
  public void The_slag_tap_drains_by_its_own_stack_factor_not_the_irons() {
    var world = NewWorld();
    // Both metal-registry spellings are registered, independent of prior state.
    world.RegisterItem("iiex:slag", 1500f);
    world.RegisterItem("game:ingot-slag", 1500f);

    var furnace = StandFurnace(world);

    FurnaceTapHole tap = furnace.SlagHole;
    var canal = CanalBelow(world, tap);
    tap.SetPlugged(false);

    Pool(furnace, furnace.IronCapacityUnits, 500);

    int original = IiexValues.TapDrainPerTick;
    IiexValues.Edit(c => c.TapDrainPerTick = 45);
    try {
      ReflectionHelpers.Invoke(furnace, "DrainProducts", false);
    } finally {
      IiexValues.Edit(c => c.TapDrainPerTick = original);
    }

    // 45 units x 0.8f (TapSlagStackFactor default), ceiling = 36.
    Assert.Equal(36, canal.CellAmount);
    Assert.Equal(464f, Pooled(world, furnace, PoolMaterial.Slag), 3);
  }

  #endregion
}
