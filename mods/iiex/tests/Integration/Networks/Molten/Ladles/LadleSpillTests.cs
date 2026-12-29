using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>An open ladle with no canal start under its nozzle: the stream falls and puddles on the floor by
/// <see cref="MoltenSpill"/> as a canal tap's does, or the readout names why it holds.</summary>
public class LadleSpillTests {
  private const string Iron = "game:ingot-iron";
  private static string Slag => MetalRegistry.MoltenItemOf("slag").ToString();

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:ingot-copper", 1084f);
    world.RegisterItem(Slag, 720f);
    SpillRig.Register(world);
    return world;
  }

  private static BlockEntityLadle Ladle(TestWorld world) {
    var be = new BlockEntityLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:molten-ladle-n", 60),
    };
    world.Attach(be);
    RccFake.Complete(be);
    return be;
  }

  private static BlockEntityLadle Filled(
    TestWorld world,
    int units,
    float temperature = 1700f,
    string code = Iron
  ) {
    BlockEntityLadle be = Ladle(world);
    be.Receive(
      MoltenMetal.CreateStack(world.World, code, temperature)!,
      units,
      temperature
    );
    be.SetStopper(true);
    return be;
  }

  private static Block Stone(int id) =>
    TestBlocks.Configure(
      new Block { BlockMaterial = EnumBlockMaterial.Stone },
      "game:rock-granite",
      id
    );

  private static void Floor(TestWorld world, int y, int x = 0, int z = 0) =>
    world.Place(new BlockPos(x, y, z), Stone(91 + x * 7 + z * 13));

  private static BlockEntityMoltenCanalStart StartAt(
    TestWorld world,
    BlockPos at
  ) {
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:moltencanalstart-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Place(at, start.Block, start);
    world.Attach(start);
    return start;
  }

  private static int PuddleUnits(TestWorld world, int x, int y, int z) =>
    world
      .Accessor.GetBlockEntity(new BlockPos(x, y, z))
      ?.GetBehavior<BEBehaviorMoltenCell>()
      ?.CellAmount
    ?? 0;

  private static int SoundsPlayed(TestWorld world) =>
    world
      .World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "PlaySoundAt");

  // Fails when an open ladle over an open cell holds its metal, lands it off the floor's cell, or keeps what it poured
  // (mutant: Drain returns 0 when no canal start stands under the nozzle).
  [Fact]
  public void An_open_ladle_over_an_open_cell_puddles_the_rate_on_the_floor() {
    TestWorld world = NewWorld();
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000);

    int poured = be.Pour(1f);

    Assert.Equal(44, poured);
    Assert.Equal(SpillRig.PuddleId, world.GetBlock(new BlockPos(0, -2, 0)).Id);
    Assert.Equal(44, PuddleUnits(world, 0, -2, 0));
    Assert.Equal(956, be.Units);
    Assert.True(be.Pouring);
  }

  // Fails when the fall takes the cell directly under the nozzle when it is open rather than the last open cell above
  // the floor (mutant: the landing cell is the cell under the nozzle).
  [Fact]
  public void The_stream_falls_through_open_cells_to_the_floor() {
    TestWorld world = NewWorld();
    Floor(world, -5);
    BlockEntityLadle be = Filled(world, 1000);

    be.Pour(1f);

    Assert.Equal(0, world.GetBlock(new BlockPos(0, -1, 0)).Id);
    Assert.Equal(44, PuddleUnits(world, 0, -4, 0));
  }

  // Fails when the stream stops at the puddle that already lies under it and does not add to it (mutant: the landing
  // cell is taken past a puddle).
  [Fact]
  public void The_stream_lands_on_the_puddle_it_made() {
    TestWorld world = NewWorld();
    Floor(world, -2);
    BlockEntityLadle be = Filled(world, 1000);

    be.Pour(1f);
    be.Pour(1f);

    Assert.Equal(88, PuddleUnits(world, 0, -1, 0));
  }

  // Fails when the bath's slag lands as a puddle of metal (mutant: the spill is poured under the metal's code), or the
  // slag is poured ahead of the metal under it.
  [Fact]
  public void The_metal_pours_first_and_the_slag_after_it_as_a_heap() {
    TestWorld world = NewWorld();
    Floor(world, -2);
    Floor(world, -2, 1);
    BlockEntityLadle be = Filled(world, 30);
    be.Receive(MoltenMetal.CreateStack(world.World, Slag, 1700f)!, 20, 1700f);

    Assert.Equal(30, be.Pour(1f));
    Assert.Equal(SpillRig.PuddleId, world.GetBlock(new BlockPos(0, -1, 0)).Id);
    Assert.Equal(20, be.SlagUnits + be.Units);

    Assert.Equal(20, be.Pour(1f));
    Assert.Equal(SpillRig.HeapId, world.GetBlock(new BlockPos(1, -1, 0)).Id);
    Assert.Equal(20, PuddleUnits(world, 1, -1, 0));
    Assert.Equal(0, be.Held);
  }

  // Fails when a shut stopper spills (mutant: Drain skips the stopper check on the spill path).
  [Fact]
  public void A_shut_stopper_spills_nothing() {
    TestWorld world = NewWorld();
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000);
    be.SetStopper(false);

    Assert.Equal(0, be.Pour(1f));

    Assert.Equal(0, world.GetBlock(new BlockPos(0, -2, 0)).Id);
    Assert.Equal(1000, be.Units);
  }

  // Fails when a bath under its melting point spills (mutant: the spill path skips TooColdToPour).
  [Fact]
  public void A_bath_too_cold_to_flow_spills_nothing() {
    TestWorld world = NewWorld();
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000, 1400f);

    Assert.True(be.TooColdToPour);
    Assert.Equal(0, be.Pour(1f));

    Assert.Equal(0, world.GetBlock(new BlockPos(0, -2, 0)).Id);
    Assert.Equal(1000, be.Units);
  }

  // Fails when the temperature of the puddle is not the bath's (mutant: the spill is landed at a fixed temperature).
  [Fact]
  public void The_puddle_takes_the_baths_temperature() {
    TestWorld world = NewWorld();
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000, 1650f);

    be.Pour(1f);

    Assert.Equal(
      1650f,
      world
        .Accessor.GetBlockEntity(new BlockPos(0, -2, 0))!
        .GetBehavior<BEBehaviorMoltenCell>()!
        .CellTemperature,
      1f
    );
  }

  // Fails when the stopper draws past what landed (mutant: Drain discards MoltenSpill.Pour's answer), overfills
  // a cell, or sounds over a full floor (mutant: MoltenSpill.Pour drops its landed check).
  [Fact]
  public void What_the_floor_has_no_room_for_stays_in_the_bath() {
    TestWorld world = NewWorld();
    world.World.ElapsedMilliseconds.Returns(100000L);
    Floor(world, -2);
    BlockEntityLadle be = Filled(world, 1000);

    for (int i = 0; i < 3; i++)
      be.Pour(1f);

    Assert.Equal(100, PuddleUnits(world, 0, -1, 0));
    Assert.Equal(900, be.Units);
    world.World.ElapsedMilliseconds.Returns(200000L);
    world.World.ClearReceivedCalls();
    Assert.Equal(0, be.Pour(1f));
    Assert.Equal(0, SoundsPlayed(world));
  }

  // Fails when a stream over a full puddle does not spread to the floor around it, or spreads past MaxCells (mutant:
  // the ladle lands one cell only).
  [Fact]
  public void A_full_bath_spreads_over_the_cells_the_spill_rule_allows() {
    TestWorld world = NewWorld();
    for (int x = -4; x <= 4; x++)
      for (int z = -4; z <= 4; z++)
        Floor(world, -2, x, z);
    BlockEntityLadle be = Filled(world, BlockEntityLadle.Capacity);

    int poured = 0;
    for (int tick = 0; tick < 1000 && be.Held > 0; tick++)
      poured += be.Pour(1f);

    int landed = 0;
    int cells = 0;
    for (int x = -4; x <= 4; x++)
      for (int z = -4; z <= 4; z++) {
        int units = PuddleUnits(world, x, -1, z);
        landed += units;
        cells += units > 0 ? 1 : 0;
      }
    Assert.Equal(1600, poured);
    Assert.Equal(BlockEntityLadle.Capacity - 1600, be.Held);
    Assert.Equal(16, cells);
    Assert.Equal(1600, landed);
  }

  // Fails when the spill plays no sound (mutant: the landing skips the pour's sound).
  [Fact]
  public void The_spill_plays_the_pour_sound() {
    TestWorld world = NewWorld();
    world.World.ElapsedMilliseconds.Returns(100000L);
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000);
    world.World.ClearReceivedCalls();

    be.Pour(1f);

    Assert.True(SoundsPlayed(world) > 0);
  }

  // Fails when the stream is drawn to the nozzle's own cell floor over a spill (mutant: NozzleFoot is null without a
  // canal start), or not onto the puddle's surface once one lies there.
  [Fact]
  public void The_stream_foot_is_the_floor_then_the_puddles_surface() {
    TestWorld world = NewWorld();
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000);
    float Foot() => (float)ReflectionHelpers.GetProperty(be, "NozzleFoot")!;

    Assert.Equal(-32f, Foot(), 0.01f);

    be.Pour(1f);

    Assert.True(Foot() > -32f);
  }

  // Fails when a canal start placed under a spilling nozzle is passed over for the floor (mutant: the spill is tried
  // before the start).
  [Fact]
  public void A_canal_start_placed_under_a_spilling_ladle_takes_the_next_pour() {
    TestWorld world = NewWorld();
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000);
    be.Pour(1f);
    Assert.Equal(44, PuddleUnits(world, 0, -2, 0));

    BlockEntityMoltenCanalStart start = StartAt(world, new BlockPos(0, -1, 0));
    be.Pour(1f);

    Assert.Equal(44, start.CellAmount);
    Assert.Equal(44, PuddleUnits(world, 0, -2, 0));
    Assert.Equal(912, be.Units);
  }

  // Fails when water under the nozzle spills or is not named (mutant: water counts as an open cell).
  [Fact]
  public void Over_water_nothing_runs_and_the_readout_says_so() {
    TestWorld world = NewWorld();
    Block water = TestBlocks.Configure(
      new Block { BlockMaterial = EnumBlockMaterial.Water },
      "game:water-still-7",
      971
    );
    water.MatterState = EnumMatterState.Liquid;
    world.Place(new BlockPos(0, -1, 0), water);
    Floor(world, -2);
    BlockEntityLadle be = Filled(world, 1000);

    Assert.Equal(0, be.Pour(1f));
    Assert.Equal(IiexLang.LadleInfoOutletWater, be.StoppedKey);
    Assert.Equal(1000, be.Units);
  }

  // Fails when a drop with no floor spills or is not named (mutants: the floor is not required of the landing; the
  // readout gives the blocked reason for an open cell).
  [Fact]
  public void Over_a_drop_with_no_catching_floor_nothing_runs_and_the_readout_says_so() {
    TestWorld world = NewWorld();
    BlockEntityLadle be = Filled(world, 1000);

    Assert.Equal(0, be.Pour(1f));
    Assert.Equal(IiexLang.LadleInfoOutletNoFloor, be.StoppedKey);
    Assert.Equal(1000, be.Units);
  }

  // Fails when a block that is neither open nor a canal start spills or is not named (mutant: a solid block under the
  // nozzle is read as the floor).
  [Fact]
  public void Over_a_closed_block_nothing_runs_and_the_readout_says_so() {
    TestWorld world = NewWorld();
    Floor(world, -1);
    BlockEntityLadle be = Filled(world, 1000);

    Assert.Equal(0, be.Pour(1f));
    Assert.Equal(IiexLang.LadleInfoOutletBlocked, be.StoppedKey);
    Assert.Equal(1000, be.Units);
  }

  // Fails when a spilling ladle names a reason (mutant: the open-cell case returns the no-floor key).
  [Fact]
  public void A_spilling_ladle_names_no_stop() {
    TestWorld world = NewWorld();
    Floor(world, -3);
    BlockEntityLadle be = Filled(world, 1000);

    Assert.Null(be.StoppedKey);
  }
}
