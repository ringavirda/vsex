using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the crucible furnace's damper-driven preheat and melt cycle.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class CrucibleFurnaceTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static ExBlockDef Def =>
    BlockCrucibleFurnaceCore.Definitions("iiex").Single();

  /// <summary>A furnace stood at north, with a real hearth in its one firebox cell.</summary>
  private static (
    BlockEntityCrucibleFurnace Furnace,
    BlockEntityCrucibleHearth Hearth,
    StructureRig Rig
  ) Stood(int fuel = 12) {
    var furnace = new BlockEntityCrucibleFurnace();
    StructureRig rig = Stand(
      furnace,
      Def,
      Anchor,
      "iiex:furnace-cruciblecore-tier1",
      "north"
    );
    SeatCrucibleHearth(rig, furnace, fuel);
    rig.World.RegisterItem(BlisterBreaking.ChunkCode);
    rig.World.RegisterItem(BlisterBreaking.BitCode);
    rig.World.RegisterItem("iiex:ingot-cruciblesteel");
    rig.World.Register(
      TestBlocks.Configure(
        new BlockSteelCrucible(),
        "iiex:steelcrucible-burned",
        910,
        ("type", "burned")
      )
    );
    rig.World.Register(
      TestBlocks.Configure(
        new BlockSteelCruciblePour(),
        "iiex:steelcrucible-smelted",
        911,
        ("type", "smelted")
      )
    );
    return (furnace, furnace.Hearth!, rig);
  }

  /// <summary>A pot in every hole, each charged full.</summary>
  private static void Load(
    BlockEntityCrucibleHearth hearth,
    StructureRig rig,
    int pots = 4
  ) {
    Block pot = rig.World.World.GetBlock(
      new AssetLocation("iiex:steelcrucible-burned")
    )!;
    Item chunk = rig.World.World.GetItem(
      new AssetLocation(BlisterBreaking.ChunkCode)
    )!;
    Item bit = rig.World.World.GetItem(
      new AssetLocation(BlisterBreaking.BitCode)
    )!;
    for (int i = 0; i < pots; i++) {
      hearth.Seat(new ItemStack(pot));
      hearth.Charge(new ItemStack(chunk, 4));
      hearth.Charge(new ItemStack(bit, 2));
    }
  }

  #endregion

  #region The temperature gate

  /// <summary>Walked courses the furnace is rated with, over its drawn stack.</summary>
  private static int Rated(BlockEntityCrucibleFurnace furnace) =>
    (int)(furnace.RatedStackHeightMetres - Metres(furnace));

  private static float Metres(object furnace) =>
    (float)ReflectionHelpers.GetProperty(furnace, "StackHeightMetres")!;

  /// <summary>A full hearth at the rated chimney height, damper open, clears the crucible melting point.</summary>
  [Fact]
  public void At_its_rated_chimney_the_furnace_clears_its_process_temperature() {
    (BlockEntityCrucibleFurnace furnace, _, _) = Stood();

    float best = DraughtSettle.Settles(furnace, furnace.RatedStackHeightMetres);

    Assert.Equal(12f, furnace.RatedStackHeightMetres);
    Assert.Equal(1620.8f, best, 0.5f);
    Assert.True(
      best >= IiexValues.CrucibleMeltingPointC,
      $"a rated stack settles at {best} C against a process of "
        + $"{IiexValues.CrucibleMeltingPointC} C"
    );
  }

  /// <summary>With no chimney built the furnace falls short of the process temperature.</summary>
  [Fact]
  public void With_no_chimney_built_the_furnace_falls_short() {
    (BlockEntityCrucibleFurnace furnace, _, _) = Stood();

    Assert.Equal(3f, Metres(furnace));
    float bare = DraughtSettle.Settles(furnace, Metres(furnace));

    Assert.Equal(1259.7f, bare, 0.5f);
    Assert.True(bare < IiexValues.CrucibleMeltingPointC);
  }

  /// <summary>A shut damper settles at a lower temperature than an open one, at the same chimney height.</summary>
  [Fact]
  public void A_shut_damper_is_a_cooler_fire() {
    (BlockEntityCrucibleFurnace furnace, _, _) = Stood();
    float rated = furnace.RatedStackHeightMetres;

    float open = DraughtSettle.Settles(furnace, rated, damperOpen: true);
    float shut = DraughtSettle.Settles(furnace, rated, damperOpen: false);

    Assert.True(shut < open);
    Assert.True(shut < IiexValues.CrucibleMeltingPointC);
  }

  /// <summary>Eight walked courses are the least that melt crucible steel; seven do not.</summary>
  [Fact]
  public void Eight_walked_courses_melt_crucible_steel() {
    float Walked(int courses) {
      (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
      BuildChimney(rig, furnace, courses);
      ReflectionHelpers.SetField(
        furnace,
        "_builtCourses",
        furnace.WalkChimney()
      );
      return DraughtSettle.Settles(furnace, Metres(furnace));
    }

    Assert.Equal(1620.8f, Walked(8), 0.5f);
    Assert.True(Walked(8) >= IiexValues.CrucibleMeltingPointC);
    Assert.Equal(1589.6f, Walked(7), 0.5f);
    Assert.True(Walked(7) < 1600f);
  }

  /// <summary>The crucible's eight walked courses draw 118.4 kg of coke an hour: 2.197 items at the coke mass.</summary>
  // Fails when coke is read at the coal mass, which reads 1.23 items.
  [Fact]
  public void Coke_burns_at_its_mass() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
    BuildChimney(rig, furnace, 8);
    HangDamperDoor(rig, furnace, open: true);
    Assert.True(DamperOpen(furnace));
    ReflectionHelpers.SetField(furnace, "_builtCourses", furnace.WalkChimney());
    float heat = DraughtSettle.Settles(furnace, Metres(furnace));
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", heat);

    float burnt = FireboxTickTests.ItemsBurntInAnHour(furnace, heat);

    Assert.Equal(1620.8f, heat, 0.5f);
    Assert.Equal(2.197f, burnt, 0.01f);
  }

  #endregion

  #region The damper

  /// <summary>The vanilla coke-oven door the layout places in the damper cell opens and shuts the
  /// draught when swung by its own right-click. Fails if <c>DamperOpen</c> reads the cell as
  /// anything but that door's <c>state</c> variant, such as a block entity the door does not carry.</summary>
  [Fact]
  public void The_door_the_layout_places_in_the_damper_cell_opens_and_shuts_the_draught() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
    Assert.False(DamperOpen(furnace));

    BlockPos cell = HangDamperDoor(rig, furnace, open: false);
    Assert.Equal(0, rig.Missing);
    Assert.False(DamperOpen(furnace));

    SwingDoor(rig, cell);
    Assert.True(DamperOpen(furnace));

    SwingDoor(rig, cell);
    Assert.False(DamperOpen(furnace));
  }

  private static bool DamperOpen(BlockEntityCrucibleFurnace furnace) =>
    (bool)ReflectionHelpers.GetProperty(furnace, "DamperOpen")!;

  #endregion

  #region Preheat and the crack

  /// <summary>With the damper shut the pots preheat and none break.</summary>
  [Fact]
  public void A_shut_damper_brings_the_pots_up_and_breaks_nothing() {
    (_, BlockEntityCrucibleHearth hearth, StructureRig rig) = Stood();
    Load(hearth, rig);

    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);

    Assert.All(hearth.Holes, h => Assert.True(h.Occupied));
    Assert.All(hearth.Holes, h => Assert.True(h.Preheated));
  }

  /// <summary>Two game hours of lit furnace with the damper shut bring the pots up; a little less does not.</summary>
  // Fails when FireTick is passed the tick's dt in place of TickGameHours.
  [Fact]
  public void A_pot_preheats_in_two_game_hours_with_the_damper_shut() {
    bool Preheats(double hours) {
      (
        BlockEntityCrucibleFurnace furnace,
        BlockEntityCrucibleHearth hearth,
        StructureRig rig
      ) = Stood();
      Load(hearth, rig);
      FurnaceClock.RunHours(furnace, FurnaceClock.Second);
      FurnaceClock.Jump(furnace, hours);
      return hearth.Holes.All(h => h.Preheated);
    }

    Assert.True(Preheats(2.1));
    Assert.False(Preheats(1.9));
  }

  /// <summary>A preheated pot in a melting furnace is molten after five game hours and not after four and a half.</summary>
  // Fails when MeltStep adds each cycle in the old seconds (60) in place of CrucibleMeltIntervalHours.
  [Fact]
  public void A_pot_melts_in_five_game_hours() {
    using var pinned = FurnaceClock.PinMeltSpeed();

    bool Melts(double hours) {
      (
        BlockEntityCrucibleFurnace furnace,
        BlockEntityCrucibleHearth hearth,
        StructureRig rig
      ) = Stood(FuelBedText.DefaultCellCapacity);
      Load(hearth, rig, pots: 1);
      BuildChimney(rig, furnace, Rated(furnace));
      hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);
      HangDamperDoor(rig, furnace, open: true);
      FurnaceClock.RunHours(furnace, FurnaceClock.Second);
      ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1700f);
      FurnaceClock.Jump(furnace, hours);
      return hearth.Holes[0].Molten;
    }

    Assert.True(Melts(5.1));
    Assert.False(Melts(4.5));
  }

  /// <summary>A pot's melt clock keeps running after the bed is spent while the chamber is over the pot's line, and stops under it.</summary>
  // Fails when the cooling pass gates the melt on the fire being lit, or runs it under the line.
  [Fact]
  public void A_pot_melts_on_while_the_spent_chamber_stays_over_its_line() {
    using var pinned = FurnaceClock.PinMeltSpeed();
    (
      BlockEntityCrucibleFurnace furnace,
      BlockEntityCrucibleHearth hearth,
      StructureRig rig
    ) = Stood(FuelBedText.DefaultCellCapacity);
    Load(hearth, rig, pots: 1);
    BuildChimney(rig, furnace, Rated(furnace));
    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);
    HangDamperDoor(rig, furnace, open: true);
    FurnaceClock.RunHours(furnace, FurnaceClock.Second);
    foreach (BlockPos cell in furnace.FireboxCells)
      furnace
        .Api.World.BlockAccessor.GetBlockEntity(cell)!
        .GetBehavior<BEBehaviorFuelBed>()
        .Consume(FuelBedText.DefaultCellCapacity);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 2000f);

    FurnaceClock.RunHours(furnace, 0.6);
    Assert.Equal(FurnaceState.Idle, furnace.State);
    Assert.True(
      furnace.InternalTemperature >= IiexValues.CrucibleMeltingPointC
    );
    float melt = hearth.Holes[0].Melt;
    Assert.True(melt > 0f, "the pot stopped at burn-out");

    FurnaceClock.RunHours(furnace, 2);
    Assert.True(furnace.InternalTemperature < IiexValues.CrucibleMeltingPointC);
    Assert.Equal(melt, hearth.Holes[0].Melt);
  }

  /// <summary>Full draught taken on a cold, unpreheated pot destroys it.</summary>
  [Fact]
  public void Full_draught_on_a_cold_pot_breaks_it() {
    (_, BlockEntityCrucibleHearth hearth, StructureRig rig) = Stood();
    Load(hearth, rig);

    hearth.FireTick(1f, damperOpen: true);

    Assert.All(hearth.Holes, h => Assert.False(h.Occupied));
  }

  /// <summary>A preheated pot takes the full draught without breaking.</summary>
  [Fact]
  public void A_preheated_pot_takes_the_full_draught() {
    (_, BlockEntityCrucibleHearth hearth, StructureRig rig) = Stood();
    Load(hearth, rig);

    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);
    hearth.FireTick(1f, damperOpen: true);

    Assert.All(hearth.Holes, h => Assert.True(h.Occupied));
  }

  /// <summary>A cracked pot spills its charge as items into the ash pit below.</summary>
  [Fact]
  public void A_cracked_pot_spills_its_charge_into_the_pit() {
    (_, BlockEntityCrucibleHearth hearth, StructureRig rig) = Stood();
    Load(hearth, rig, pots: 1);

    hearth.FireTick(1f, damperOpen: true);

    int units = rig.World.Drops.Sum(s =>
      s.Collectible.Code?.ToString() == BlisterBreaking.ChunkCode
        ? s.StackSize * BlisterBreaking.ChunkUnits
        : s.StackSize * BlisterBreaking.BitUnits
    );

    Assert.Equal(IiexValues.CruciblePotChargeUnits, units);
    // Drops land below the hearth, in the ash pit.
    Assert.All(SpawnPositions(rig), p => Assert.True(p.Y < hearth.Pos.Y));
  }

  #endregion

  #region The heat

  /// <summary>A heat's melt loss is paid once, not once per melt cycle.</summary>
  [Fact]
  public void A_heat_pays_its_melt_loss_once() {
    (_, BlockEntityCrucibleHearth hearth, StructureRig rig) = Stood();
    Load(hearth, rig, pots: 1);
    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);

    for (
      float t = 0;
      t < IiexValues.CrucibleMeltHours * 2;
      t += IiexValues.CrucibleMeltIntervalHours
    )
      hearth.MeltStep(IiexValues.CrucibleMeltIntervalHours);

    Assert.Equal(IiexValues.CruciblePotYieldUnits, hearth.Holes[0].Metal);
    Assert.Equal(0, hearth.Holes[0].Charge);
  }

  /// <summary>Each pot's melt runs independently of the others.</summary>
  [Fact]
  public void Four_pots_are_four_independent_heats() {
    (_, BlockEntityCrucibleHearth hearth, StructureRig rig) = Stood();
    Load(hearth, rig, pots: 3);
    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);

    hearth.MeltStep(IiexValues.CrucibleMeltHours - 1f);
    Load(hearth, rig, pots: 1);
    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);
    hearth.MeltStep(1f);

    Assert.Equal(3, hearth.Holes.Count(h => h.Molten));
    Assert.False(hearth.Holes[3].Molten);
    Assert.True(hearth.Holes[3].Charged);
  }

  /// <summary>The melt clock resets when a pot is recharged.</summary>
  [Fact]
  public void A_recharged_pot_starts_its_next_heat_from_nothing() {
    (_, BlockEntityCrucibleHearth hearth, StructureRig rig) = Stood();
    Load(hearth, rig, pots: 1);
    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);
    hearth.MeltStep(IiexValues.CrucibleMeltHours);

    Assert.True(hearth.Holes[0].Molten);
    hearth.Pull();
    Load(hearth, rig, pots: 1);

    hearth.MeltStep(1f);

    Assert.False(hearth.Holes[0].Molten);
  }

  #endregion

  #region The chimney

  /// <summary>The chimney height is counted from the world, course by course above the drawing's flue.</summary>
  [Fact]
  public void The_chimney_counts_the_courses_the_player_built() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();

    Assert.Equal(0, furnace.WalkChimney());

    BuildChimney(rig, furnace, 4);

    Assert.Equal(4, furnace.WalkChimney());
  }

  /// <summary>A gap in the chimney ends the course count rather than being stepped over.</summary>
  [Fact]
  public void A_gap_in_the_chimney_ends_the_count() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
    BuildChimney(rig, furnace, 4);

    BlockPos top = furnace
      .CellsWithRole(FurnaceCellRoles.Flue)
      .Aggregate((a, b) => b.Y > a.Y ? b : a);
    rig.World.Place(
      top.UpCopy().UpCopy().UpCopy().AddCopy(BlockFacing.NORTH),
      rig.World.Air
    );

    Assert.Equal(2, furnace.WalkChimney());
  }

  // Fails when a crucible furnace at fire sends no smoke up its chimney (mutant: StackSmoke dropped from EmitFlame).
  [Fact]
  public void The_fire_smokes_up_the_chimney() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1470f);

    furnace.EmitFlame();

    Assert.Equal(
      furnace.CellsWithRole(FurnaceCellRoles.Flue).Min(c => c.Y),
      FireboxFlameTests
        .Spawned(rig)
        .Where(p => p.Color == ExParticles.Smoke)
        .Min(p => p.MinPos.Y),
      3
    );
  }

  /// <summary>Where every item this world has spawned was dropped.</summary>
  private static System.Collections.Generic.List<Vec3d> SpawnPositions(
    StructureRig rig
  ) =>
    [
      .. rig
        .World.World.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SpawnItemEntity")
        .Select(c => (Vec3d)c.GetArguments()[1]!),
    ];

  /// <summary>A course whose flue hole is bricked up also ends the count.</summary>
  [Fact]
  public void A_blocked_flue_ends_the_count() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
    BuildChimney(rig, furnace, 4);

    BlockPos top = furnace
      .CellsWithRole(FurnaceCellRoles.Flue)
      .Aggregate((a, b) => b.Y > a.Y ? b : a);
    rig.World.Place(
      top.UpCopy().UpCopy().UpCopy(),
      TestBlocks.Configure(
        new Block(),
        "game:brickcourse-four-running-black",
        907
      )
    );

    Assert.Equal(2, furnace.WalkChimney());
  }

  /// <summary>The counted chimney height is what the draught calculation reads.</summary>
  [Fact]
  public void The_counted_chimney_is_what_the_draught_reads() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
    float drawn = Metres(furnace);
    BuildChimney(rig, furnace, 4);

    furnace.GetBehavior<BEBehaviorProductionMachine>().DriveProductionTick(1f);

    Assert.Equal(drawn + 4f, Metres(furnace));
  }

  private static void BuildChimney(
    StructureRig rig,
    BlockEntityCrucibleFurnace furnace,
    int courses
  ) {
    var brick = TestBlocks.Configure(
      new Block(),
      "game:brickcourse-four-running-black",
      907
    );
    BlockPos above = furnace
      .CellsWithRole(FurnaceCellRoles.Flue)
      .Aggregate((a, b) => b.Y > a.Y ? b : a)
      .UpCopy();

    for (int i = 0; i < courses; i++) {
      foreach (BlockFacing side in BlockFacing.HORIZONTALS)
        rig.World.Place(above.AddCopy(side), brick);
      above = above.UpCopy();
    }
  }

  #endregion

  #region The readout

  // Fails when the readout names the drawn height alone, 3 m, and not the courses walked above it.
  [Fact]
  public void The_crucible_readout_names_its_walked_height() {
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();
    BuildChimney(rig, furnace, 8);
    ReflectionHelpers.SetField(furnace, "_builtCourses", furnace.WalkChimney());

    object[] args = DraughtSettle.Readout(furnace, "iiex:bf-info-draught")!;

    Assert.Equal(11, args[1]);
  }

  // Fails when the walked courses are not written to the tree, so a client reads the drawn 3 m.
  [Fact]
  public void The_walked_height_reaches_the_client_in_the_tree() {
    (BlockEntityCrucibleFurnace server, _, StructureRig rig) = Stood();
    BuildChimney(rig, server, 8);
    ReflectionHelpers.SetField(server, "_builtCourses", server.WalkChimney());
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);

    (BlockEntityCrucibleFurnace client, _, StructureRig clientRig) = Stood();
    client.FromTreeAttributes(tree, clientRig.World.World);
    object[] args = DraughtSettle.Readout(client, "iiex:bf-info-draught")!;

    Assert.Equal(11, args[1]);
  }

  /// <summary>The readout also names which way the damper stands.</summary>
  [Fact]
  public void The_readout_says_which_way_the_damper_stands() {
    TestLang.Init();
    (BlockEntityCrucibleFurnace furnace, _, StructureRig rig) = Stood();

    var shut = new System.Text.StringBuilder();
    ReflectionHelpers.Invoke(furnace, "AppendHeatExtras", shut);
    Assert.Contains("cruciblefurnace-damper-preheat", shut.ToString());

    HangDamperDoor(rig, furnace, open: true);
    var open = new System.Text.StringBuilder();
    ReflectionHelpers.Invoke(furnace, "AppendHeatExtras", open);
    Assert.Contains("cruciblefurnace-damper-melt", open.ToString());
  }

  #endregion

  #region Absences

  /// <summary>The crucible furnace is not on the shaft branch that accumulates molten slag.</summary>
  [Fact]
  public void The_furnace_is_not_on_the_branch_that_accumulates_slag() {
    (
      BlockEntityCrucibleFurnace furnace,
      BlockEntityCrucibleHearth hearth,
      StructureRig rig
    ) = Stood();
    Load(hearth, rig, pots: 1);
    hearth.FireTick(IiexValues.CruciblePreheatHours, damperOpen: false);
    hearth.MeltStep(IiexValues.CrucibleMeltHours);

    Assert.True(hearth.Holes[0].Molten);
    Assert.IsNotAssignableFrom<BlockEntityShaftFurnace>(furnace);

    var sb = new System.Text.StringBuilder();
    furnace.AppendMoltenSlagInfo(sb);
    Assert.Equal(string.Empty, sb.ToString());
  }

  #endregion

  #region Client side

  // Fails when the side check is dropped and the client seats the held pot itself.
  [Fact]
  public void A_client_click_with_a_pot_leaves_the_hole_to_the_server() {
    var world = new TestWorld();
    var hearth = new BlockEntityCrucibleHearth();
    var block = TestBlocks.Configure(
      new BlockCrucibleHearth(),
      "iiex:furnace-cruciblehearth-tier1-n",
      905,
      ("side", "north")
    );
    var pos = new BlockPos(0, 16, 0);
    world.Place(pos, block, hearth);
    world.Attach(hearth);
    var player = world.Player();
    player.Hold(
      new ItemStack(
        TestBlocks.Configure(
          new BlockSteelCrucible(),
          "iiex:" + BlockSteelCrucible.BurnedCode,
          906
        )
      )
    );

    ClientTwin.Stand(world, hearth);
    Assert.True(
      block.OnBlockInteractStart(
        world.ClientApi.World,
        player.Player,
        new BlockSelection { Position = pos }
      )
    );
    Assert.Equal(1, player.ActiveSlot.StackSize);
    Assert.NotEmpty(hearth.Holes);
    Assert.DoesNotContain(hearth.Holes, h => h.Occupied);
  }

  private static (
    TestWorld,
    BlockCrucibleHearth,
    TestPlayer,
    BlockSelection
  ) HeldAtHoles(string code, int count) {
    var world = new TestWorld();
    var hearth = new BlockEntityCrucibleHearth();
    var block = TestBlocks.Configure(
      new BlockCrucibleHearth(),
      "iiex:furnace-cruciblehearth-tier1-n",
      905,
      ("side", "north")
    );
    var pos = new BlockPos(0, 16, 0);
    world.Place(pos, block, hearth);
    world.Attach(hearth);
    var player = world.Player();
    player.Hold(new ItemStack(world.RegisterItem(code), count));
    return (world, block, player, new BlockSelection { Position = pos });
  }

  // Fails when the holes take a flame's click on either side (mutant: TakesAtHoles answers true for any held
  // item).
  [Fact]
  public void A_flame_at_the_holes_is_left_to_the_held_item() {
    var (world, block, player, at) = HeldAtHoles("game:stick", 1);
    player.Hold(BlowInRig.Firestarter(world));

    foreach (
      IWorldAccessor side in new IWorldAccessor[]
      {
        world.ClientApi.World,
        world.World,
      }
    )
      Assert.False(block.OnBlockInteractStart(side, player.Player, at));
  }

  // Fails when a charge with no pot to take it says nothing (mutant: Taken in place of the refusal).
  [Fact]
  public void Blister_with_no_pot_stood_is_refused_with_its_line() {
    var (world, block, player, at) = HeldAtHoles(BlisterBreaking.ChunkCode, 1);

    Assert.True(block.OnBlockInteractStart(world.World, player.Player, at));

    player.ServerPlayer!.Received(1).SendIngameError("iiex-crucible-nopot");
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when a held item the holes pass on never reaches the fuel bed (mutant: the "fuel" rule dropped).
  [Fact]
  public void A_held_item_the_holes_pass_on_reaches_the_fuel_bed() {
    var (world, block, player, at) = HeldAtHoles("game:stick", 1);

    Assert.True(block.OnBlockInteractStart(world.World, player.Player, at));

    player.ServerPlayer!.Received(1).SendIngameError("iiex-firebox-notfuel");
  }

  // Fails when the client takes an empty hand with no pot to pull (mutant: the TakesAtHoles return left out), or
  // passes on one the server pulls with (mutant: TakesAtHoles without HasPot, or the holes not synced).
  [Fact]
  public void A_client_answers_an_empty_hand_at_the_holes_as_the_server_does() {
    var world = new TestWorld();
    var hearth = new BlockEntityCrucibleHearth();
    var block = TestBlocks.Configure(
      new BlockCrucibleHearth(),
      "iiex:furnace-cruciblehearth-tier1-n",
      905,
      ("side", "north")
    );
    var pos = new BlockPos(0, 16, 0);
    world.Place(pos, block, hearth);
    world.Attach(hearth);
    ClientTwin twin = ClientTwin.Stand(world, hearth)[0];
    var bare = world.Player();
    var at = new BlockSelection { Position = pos };
    bool Client(TestPlayer player) =>
      block.OnBlockInteractStart(world.ClientApi.World, player.Player, at);

    Assert.False(block.OnBlockInteractStart(world.World, bare.Player, at));
    Assert.False(Client(bare));

    var blister = world.Player();
    blister.Hold(
      new ItemStack(world.RegisterItem(BlisterBreaking.ChunkCode), 1)
    );
    Assert.True(Client(blister));

    Assert.True(
      hearth.Seat(
        new ItemStack(
          TestBlocks.Configure(
            new BlockSteelCrucible(),
            "iiex:" + BlockSteelCrucible.BurnedCode,
            906
          )
        )
      )
    );
    Assert.True(twin.Sync());
    Assert.True(Client(bare));
  }

  #endregion
}
