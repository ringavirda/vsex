using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the firebox branch's production tick: ignition, the fire cadence and the melt phase.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FireboxTickTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>A heating hearth stood complete with a <see cref="BEBehaviorFuelBed"/> bed in every firebox cell, lit unless <paramref name="lit"/> is false.</summary>
  internal static BlockEntityHeatingFurnace LoadedHearth(
    int unitsPerCell,
    bool lit = true
  ) {
    var hearth = new BlockEntityHeatingFurnace();
    StructureRig rig = Stand(
      hearth,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );

    LoadFireboxes(rig, hearth, unitsPerCell, lit: lit);
    return hearth;
  }

  /// <summary>A puddling furnace on its shipped layout, its one firebox cell loaded full.</summary>
  internal static (
    BlockEntityPuddlingFurnace Furnace,
    StructureRig Rig
  ) LoadedPuddler(
    BlockEntityPuddlingFurnace? built = null,
    string fuelCode = "game:coke",
    float burnTemperature = 0f,
    BlockPos? anchor = null
  ) {
    BlockEntityPuddlingFurnace furnace =
      built ?? new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      anchor ?? Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(
      rig,
      furnace,
      FuelBedText.DefaultCellCapacity,
      fuelCode,
      burnTemperature: burnTemperature
    );
    return (furnace, rig);
  }

  /// <summary>Fettles the furnace's bed and charges it to capacity.</summary>
  internal static PuddlingHearth ChargedBed(
    StructureRig rig,
    BlockEntityPuddlingFurnace furnace
  ) {
    PuddlingHearth bed = furnace.Hearth;
    bed.TryFettle();
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        bed.TryChargePig(row);

    ReflectionHelpers.Invoke(furnace, "ScanForOutlets");
    return bed;
  }

  /// <summary>Runs <paramref name="hours"/> game hours of one-second production ticks through the protected <c>OnProductionTick</c>.</summary>
  private static void Tick(BlockEntityFurnaceCore be, double hours) =>
    FurnaceClock.RunHours(be, hours);

  private static double Cadence(BlockEntityFurnaceCore be, string member) =>
    System.Convert.ToDouble(ReflectionHelpers.GetProperty(be, member)!);

  private const double Second = FurnaceClock.Second;

  private static float Temp(BlockEntityFurnaceCore be) =>
    (float)ReflectionHelpers.GetProperty(be, "_internalTemp")!;

  /// <summary>Sets the furnace's own lit flag, leaving its beds' copies as they stand.</summary>
  internal static void PutFlag(BlockEntityFireboxFurnace furnace, bool lit) =>
    ReflectionHelpers.SetProperty(
      ReflectionHelpers.GetField(furnace, "_fire")!,
      "Lit",
      lit
    );

  /// <summary>The fuel beds a hearth's firebox cells stand for, read by the branch's own charge walk.</summary>
  internal static IEnumerable<BEBehaviorFuelBed> BedsOf(
    BlockEntityFireboxFurnace hearth
  ) =>
    (
      (List<(BlockPos pos, BEBehaviorFuelBed bed)>)
        ReflectionHelpers.Invoke(hearth, "CollectCharge")!
    ).Select(b => b.bed);

  /// <summary>Items in the beds less the fraction the stack has drawn but not yet burnt; falls by the kilograms burnt over the fuel's item mass.</summary>
  internal static float ItemsLeft(BlockEntityFireboxFurnace furnace) {
    BEBehaviorFuelBed[] beds = BedsOf(furnace).ToArray();
    float owed = furnace.Fuel.OwedKg;
    float mass = BlockEntityFurnaceCore.FuelItemMassKg(beds[0].FuelCode);
    return beds.Sum(b => b.Units) - owed / mass;
  }

  /// <summary>Runs one game hour in 60 ticks with the chamber held at <paramref name="heat"/> before each, and returns the items the beds burnt.</summary>
  internal static float ItemsBurntInAnHour(
    BlockEntityFireboxFurnace furnace,
    float heat
  ) {
    Tick(furnace, Second);
    float before = ItemsLeft(furnace);
    for (int i = 0; i < 60; i++) {
      ReflectionHelpers.SetProperty(furnace, "_internalTemp", heat);
      FurnaceClock.Jump(furnace, 1.0 / 60);
    }
    return before - ItemsLeft(furnace);
  }

  /// <summary>Burns every item in the furnace's beds, as the draw would over the hours that take.</summary>
  internal static void SpendBeds(BlockEntityFireboxFurnace furnace) {
    foreach (BEBehaviorFuelBed bed in BedsOf(furnace))
      bed.Consume(bed.Units);
  }

  /// <summary>Game hours the heating furnace's beds last at the heat its 4 m stack settles at: their kilograms over the stack's draw there.</summary>
  /// <param name="heat">The settled chamber heat in degrees C.</param>
  internal static float BurnOutHours(
    BlockEntityHeatingFurnace hearth,
    out float heat
  ) {
    heat = DraughtSettle.Settles(hearth, 4f);
    float kg =
      BedsOf(hearth).Sum(b => b.Units)
      * BlockEntityFurnaceCore.FuelItemMassKg("game:coke");
    float draw = StackDraught.FuelKgPerHour(
      4f,
      heat,
      Ambient(hearth),
      IiexValues.HeatingFlueAreaM2,
      9f,
      IiexValues.GrateResistance,
      BlockEntityFurnaceCore.DraughtRates
    );
    return kg / draw;
  }

  private static float Ambient(object furnace) =>
    (float)ReflectionHelpers.GetProperty(furnace, "_ambientTemp")!;

  #endregion

  #region The branch's tick reaches ignition

  /// <summary>A hearth stood lit with its beds charged is Firing after one tick.</summary>
  [Fact]
  public void A_lit_hearth_fires_on_its_own_production_tick() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );

    Assert.True(hearth.StructureComplete);
    Assert.NotEmpty(hearth.FireboxCells);
    Assert.Equal(FurnaceState.Idle, hearth.State);

    Tick(hearth, Second);

    Assert.True(hearth.Lit);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
  }

  // Fails when the self-ignition is kept: a full bed lighting itself from cold.
  [Fact]
  public void A_full_bed_does_not_light_without_a_flame() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity,
      lit: false
    );

    Tick(hearth, 60 * Second);

    Assert.False(hearth.Lit);
    Assert.Equal(FurnaceState.Idle, hearth.State);
  }

  /// <summary>An empty hearth stays idle however long it is ticked.</summary>
  [Fact]
  public void An_empty_hearth_stays_idle_however_long_it_is_ticked() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(0);

    Tick(hearth, 60 * Second);

    Assert.Equal(FurnaceState.Idle, hearth.State);
  }

  #endregion

  #region Lighting

  internal static readonly float CatchHeat = (float)
    ReflectionHelpers.GetProperty(
      new BlockEntityHeatingFurnace(),
      "CatchTemp"
    )!;

  /// <summary>A hearth with its first bed holding <paramref name="units"/> and the rest empty, unlit.</summary>
  private static (BlockEntityHeatingFurnace Hearth, TestWorld World) BedWith(
    int units
  ) {
    (BlockEntityHeatingFurnace hearth, StructureRig rig) = BedWithRig(units);
    return (hearth, rig.World);
  }

  private static (
    BlockEntityHeatingFurnace Hearth,
    StructureRig Rig
  ) BedWithRig(int units) {
    var hearth = new BlockEntityHeatingFurnace();
    StructureRig rig = Stand(
      hearth,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    BlockPos first = hearth.FireboxCells[0];
    LoadFireboxes(rig, hearth, units, where: c => c.Equals(first), lit: false);
    return (hearth, rig);
  }

  private static BlockPos FirstCell(BlockEntityFireboxFurnace hearth) =>
    hearth.FireboxCells[0];

  /// <summary>Holds a flame on the first firebox cell for <paramref name="seconds"/> through the block's ignite verbs; the state the hold reports.</summary>
  private static EnumIgniteState Hold(
    BlockEntityFireboxFurnace hearth,
    TestWorld world,
    float seconds
  ) {
    var player = world.Player();
    BlockPos cell = FirstCell(hearth);
    var block = (IIgnitable)new BlockFirebox();
    EnumIgniteState state = block.OnTryIgniteBlock(
      player.Entity,
      cell,
      seconds
    );
    EnumHandling handling = EnumHandling.PassThrough;
    block.OnTryIgniteBlockOver(player.Entity, cell, seconds, ref handling);
    return state;
  }

  // Fails when a fill threshold returns: the hold on a bed of one course would not light it. Fails when the hold is
  // under vanilla's firepit 3 s (mutant: FireboxIgnition.HoldSeconds 1.5): 2.9 s lights.
  [Fact]
  public void The_ignite_hold_lights_a_bed_holding_one_course() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );

    Assert.Equal(EnumIgniteState.Ignitable, Hold(hearth, world, 0f));
    Assert.Equal(EnumIgniteState.Ignitable, Hold(hearth, world, 2.9f));
    Assert.False(hearth.Lit);
    Assert.Equal(EnumIgniteState.IgniteNow, Hold(hearth, world, 3f));

    Assert.True(hearth.Lit);
    Assert.True(hearth.InternalTemperature >= 900f);
  }

  // Fails when the fuel check is dropped: a flame would catch a bed with nothing in it.
  [Fact]
  public void An_empty_bed_does_not_catch() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(0);

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      Hold(hearth, world, 3f)
    );
    Assert.False(hearth.Lit);

    ReflectionHelpers.SetProperty(hearth, "_internalTemp", CatchHeat + 400f);
    Tick(hearth, 10 * Second);
    Assert.False(hearth.Lit);
  }

  // Fails when the heat test is dropped (a cold bed catches) or inverted (a hot one does not).
  [Theory]
  [InlineData(-1f, false)]
  [InlineData(0f, true)]
  [InlineData(300f, true)]
  public void A_charged_bed_catches_from_the_chamber_only_at_or_above_the_catch_heat(
    float offset,
    bool catches
  ) {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );
    ReflectionHelpers.SetProperty(hearth, "_internalTemp", CatchHeat + offset);

    Tick(hearth, Second);

    Assert.Equal(catches, hearth.Lit);
  }

  // Fails when a flame is read as fuel (mutant: the igniter check dropped from the click) or its click is taken
  // on either side (mutant: the check answers Taken, or runs below the side check).
  [Fact]
  public void A_flame_in_hand_is_not_offered_as_fuel() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );
    var firestarter = new ItemFirestarter {
      Code = new AssetLocation("game:firestarter"),
      ItemId = 7001,
    };
    ItemStack torch = BlowInRig.LitTorch(world);
    Item iron = world.RegisterItem("game:ingot-iron");

    var errors = new List<string>();
    foreach (
      (ItemStack stack, bool refused) in new[]
      {
        (new ItemStack(firestarter), false),
        (torch, false),
        (new ItemStack(iron), true),
      }
    ) {
      errors.Clear();
      var player = world.Player();
      player.Hold(stack);
      ((IServerPlayer)player.Player)
        .When(p =>
          p.SendIngameError(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<object[]>()
          )
        )
        .Do(ci => errors.Add(ci.ArgAt<string>(0)));

      var block = TestBlocks.Configure(
        new BlockFirebox(),
        "iiex:furnace-firebox-tier1-n",
        900,
        ("side", "north")
      );
      foreach (
        EnumAppSide side in new[] { EnumAppSide.Client, EnumAppSide.Server }
      ) {
        world.World.Side.Returns(side);
        Assert.Equal(
          refused,
          block.OnBlockInteractStart(
            hearth.Api.World,
            player.Player,
            new BlockSelection { Position = FirstCell(hearth).Copy() }
          )
        );
      }
      Assert.Equal(refused ? ["iiex-firebox-notfuel"] : [], errors);
    }
  }

  // Fails when the firebox's reach to its core is cut back to the shared scan, leaving the far cell with no furnace to spill into.
  [Fact]
  public void A_charge_from_outside_reaches_both_fireboxes_of_the_reheat_furnace() {
    var hearth = new BlockEntityHeatingFurnace();
    StructureRig rig = Stand(
      hearth,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    LoadFireboxes(rig, hearth, 0, lit: false);
    // The cell behind the stoke-hole door is the only one a player outside can point at.
    BlockPos reachable = hearth
      .FireboxCells.OrderByDescending(c => hearth.LocalOf(c).Z)
      .First();
    var player = rig.World.Player();
    player.CtrlHeld = true;
    player.Hold(
      new ItemStack(
        rig.World.RegisterItem("game:coke"),
        2 * FuelBedText.DefaultCellCapacity
      )
    );
    var block = TestBlocks.Configure(
      new BlockFirebox(),
      "iiex:furnace-firebox-tier1-n",
      900,
      ("side", "north")
    );

    block.OnBlockInteractStart(
      hearth.Api.World,
      player.Player,
      new BlockSelection { Position = reachable.Copy() }
    );

    Assert.Equal(2, hearth.FireboxCells.Count);
    Assert.All(
      BedsOf(hearth),
      bed => Assert.Equal(FuelBedText.DefaultCellCapacity, bed.Units)
    );
  }

  // Fails when a click without Ctrl fills the cells (mutant: `fill` forced true in BlockFirebox.Fuel).
  [Fact]
  public void A_click_without_ctrl_lays_one_course_in_the_first_cell() {
    var hearth = new BlockEntityHeatingFurnace();
    StructureRig rig = Stand(
      hearth,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    LoadFireboxes(rig, hearth, 0, lit: false);
    BlockPos reachable = hearth
      .FireboxCells.OrderByDescending(c => hearth.LocalOf(c).Z)
      .First();
    var player = rig.World.Player();
    var held = new ItemStack(
      rig.World.RegisterItem("game:coke"),
      2 * FuelBedText.DefaultCellCapacity
    );
    player.Hold(held);
    var block = TestBlocks.Configure(
      new BlockFirebox(),
      "iiex:furnace-firebox-tier1-n",
      900,
      ("side", "north")
    );

    block.OnBlockInteractStart(
      hearth.Api.World,
      player.Player,
      new BlockSelection { Position = reachable.Copy() }
    );

    Assert.Equal(
      FuelBedText.DefaultUnitsPerLayer,
      BedsOf(hearth).Sum(bed => bed.Units)
    );
    Assert.Equal(
      2 * FuelBedText.DefaultCellCapacity - FuelBedText.DefaultUnitsPerLayer,
      held.StackSize
    );
  }

  // Fails when `!Lit` is dropped from CanIgnite: a burning furnace would read as ignitable.
  [Fact]
  public void A_flame_does_not_catch_a_lit_furnace() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );
    Assert.True(hearth.TryIgnite());

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      Hold(hearth, world, 3f)
    );
    Assert.False(hearth.CanIgnite);
  }

  // Fails when `StructureComplete` is dropped from CanIgnite: an incomplete furnace would light.
  [Fact]
  public void A_flame_does_not_catch_an_incomplete_furnace() {
    (BlockEntityHeatingFurnace hearth, StructureRig rig) = BedWithRig(
      FuelBedText.DefaultUnitsPerLayer
    );
    BlockPos brick = rig
      .Cells.First(c =>
        !c.Pos.Equals(hearth.Pos)
        && !hearth.FireboxCells.Contains(c.Pos)
        && rig.World.GetBlock(c.Pos).Id != 0
      )
      .Pos;
    rig.World.Accessor.SetBlock(0, brick);
    rig.World.AdvanceBlockEntityTime(3000);
    Assert.False(hearth.StructureComplete);

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      Hold(hearth, rig.World, 2f)
    );
    Assert.False(hearth.Lit);
  }

  // Fails when `!IsChoked` is dropped from CanIgnite: a furnace whose exhaust is full would light.
  [Fact]
  public void A_flame_does_not_catch_a_choked_furnace() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );
    ReflectionHelpers.SetProperty(hearth, nameof(hearth.IsChoked), true);

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      Hold(hearth, world, 3f)
    );
    Assert.False(hearth.Lit);
  }

  // Fails when TryIgnite writes IgnitionTemp outright: a flame held on a 1200 C chamber would snap it down to 900 C.
  [Fact]
  public void A_flame_does_not_cool_a_chamber_above_the_ignition_heat() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );
    ReflectionHelpers.SetProperty(hearth, "_internalTemp", 1200f);

    Hold(hearth, world, 3f);

    Assert.True(hearth.Lit);
    Assert.Equal(1200f, hearth.InternalTemperature);
  }

  // Fails when a lit furnace stops lighting a held torch (the stack verb answers NotIgnitable) or an unlit one starts to.
  [Fact]
  public void A_lit_furnace_lights_a_held_torch_after_two_seconds_as_a_burning_coal_pile_does() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );
    var player = world.Player();
    var block = (IIgnitable)new BlockFirebox();
    ItemSlot slot = new DummySlot(BlowInRig.LitTorch(world));
    BlockPos cell = FirstCell(hearth);

    Assert.Equal(
      EnumIgniteState.NotIgnitable,
      block.OnTryIgniteStack(player.Entity, cell, slot, 3f)
    );

    hearth.TryIgnite();

    Assert.Equal(
      EnumIgniteState.Ignitable,
      block.OnTryIgniteStack(player.Entity, cell, slot, 1f)
    );
    Assert.Equal(
      EnumIgniteState.IgniteNow,
      block.OnTryIgniteStack(player.Entity, cell, slot, 2.5f)
    );
  }

  // Fails when the light verb's help stops following CanIgnite: it would be offered on a lit furnace, or never.
  [Fact]
  public void The_help_offers_the_shift_light_verb_only_while_the_bed_can_catch() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );
    var selection = new BlockSelection { Position = FirstCell(hearth).Copy() };
    WorldInteraction[] help = new BlockFirebox().GetPlacedBlockInteractionHelp(
      world.World,
      selection,
      world.Player().Player
    );
    WorldInteraction light = help.Single(h =>
      h.ActionLangCode == "iiex:firebox-help-ignite"
    );

    Assert.Equal("shift", light.HotKeyCode);
    Assert.NotNull(light.GetMatchingStacks(light, selection, null!));

    hearth.TryIgnite();

    Assert.Null(light.GetMatchingStacks(light, selection, null!));
  }

  // Fails when the puddling firebox part, found through its filler, finds no furnace and takes lignite.
  [Fact]
  public void The_puddling_firebox_finds_its_furnace_and_refuses_lignite() {
    var puddling = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      puddling,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north"
    );
    LoadFireboxes(rig, puddling, 0, lit: false);
    BlockEntityPuddlingFirebox firebox =
      BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingFirebox>(
        puddling.Api.World,
        puddling.FireboxCells[0]
      )!;
    Item lignite = rig.World.RegisterItem("game:ore-lignite");

    Assert.True(BEBehaviorFuelBed.IsFuel(new ItemStack(lignite)));
    Assert.Same(puddling, firebox.ResolveOwningAnchor());
    Assert.False(firebox.Accepts(new ItemStack(lignite)));
  }

  #endregion

  #region Block info

  private static string Info(BlockEntityFireboxFurnace hearth, TestWorld world) {
    world.World.ElapsedMilliseconds.Returns(10000L);
    var sb = new StringBuilder();
    hearth.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  // Fails when the unlit firebox reads the full-bed rule: a part-filled bed would say it needs more charge.
  [Fact]
  public void An_unlit_charged_firebox_asks_for_a_flame_at_any_fill() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(
      FuelBedText.DefaultUnitsPerLayer
    );

    string info = Info(hearth, world);

    Assert.Contains("iiex:firebox-info-light", info);
    Assert.DoesNotContain("iiex:firebox-info-empty", info);
    Assert.DoesNotContain("needsmix", info);
  }

  // Fails when an empty unlit firebox asks for a flame instead of fuel.
  [Fact]
  public void An_unlit_empty_firebox_asks_for_fuel() {
    (BlockEntityHeatingFurnace hearth, TestWorld world) = BedWith(0);

    string info = Info(hearth, world);

    Assert.Contains("iiex:firebox-info-empty", info);
    Assert.DoesNotContain("iiex:firebox-info-light", info);
  }

  #endregion

  #region The fire cadence is live

  /// <summary>A full hearth stays lit past the extinguish grace.</summary>
  [Fact]
  public void A_full_firebox_outlasts_the_extinguish_grace() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );
    double grace = Cadence(hearth, "ExtinguishGraceHours");
    Assert.True(grace > 0, $"the grace must be a real duration, got {grace}");

    Tick(hearth, Second);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);

    Tick(hearth, grace * 3);

    Assert.NotEqual(FurnaceState.Idle, hearth.State);
  }

  /// <summary>A lit hearth reads Melting on the tick after its chamber reaches its line, with no delay.</summary>
  // Fails when the label waits on a soak delay after the chamber reaches the line.
  [Fact]
  public void A_lit_hearth_reads_melting_the_tick_after_it_reaches_its_line() {
    float line = IiexValues.RollingTempC;
    IiexValues.Edit(c => c.RollingTempC = 1000f);
    try {
      BlockEntityHeatingFurnace hearth = LoadedHearth(
        FuelBedText.DefaultCellCapacity
      );
      Tick(hearth, Second);
      Assert.Equal(FurnaceState.Firing, hearth.State);

      FurnaceClock.Jump(hearth, 0.1);
      Assert.Equal(FurnaceState.Firing, hearth.State);

      FurnaceClock.Jump(hearth, 0.15);
      Assert.True(Temp(hearth) >= 1000f);

      FurnaceClock.Jump(hearth, 0.05);
      Assert.Equal(FurnaceState.Melting, hearth.State);
    } finally {
      IiexValues.Edit(c => c.RollingTempC = line);
    }
  }

  /// <summary>The puddling furnace crosses into its melt phase.</summary>
  [Fact]
  public void A_puddling_furnace_crosses_into_its_melt_phase() {
    var (furnace, _) = LoadedPuddler();

    Assert.True(furnace.StructureComplete);
    Assert.Equal(2, furnace.FireboxCells.Count);

    Tick(furnace, Second);
    Assert.Equal(FurnaceState.Firing, furnace.State);

    Tick(furnace, ClimbToProcess(furnace) + 2 * Second);

    Assert.Equal(FurnaceState.Melting, furnace.State);
  }

  /// <summary>Game hours, in whole seconds, for a hearth to climb from ignition to process temperature at its fixed heat rate.</summary>
  private static double ClimbToProcess(BlockEntityFurnaceCore be) =>
    System.Math.Ceiling(
      (Cadence(be, "MeltingPoint") - Cadence(be, "IgnitionTemp"))
        / IiexValues.FireboxHeatRatePerHour
        / Second
    ) * Second;

  /// <summary>A fettled and charged bed in a lit furnace melts its pigs down to a bath.</summary>
  [Fact]
  public void A_lit_puddling_furnace_melts_its_charge_down_to_a_bath() {
    var (furnace, rig) = LoadedPuddler();
    PuddlingHearth bed = ChargedBed(rig, furnace);

    Assert.Equal(PuddlingHearthLayout.PigCapacity, bed.PigCount);

    Tick(
      furnace,
      Second
        + ClimbToProcess(furnace)
        + IiexValues.PuddlingMeltHours
        + 10 * Second
    );

    Assert.Equal(FurnaceState.Melting, furnace.State);
    Assert.True(bed.HasBath, $"the bed is {bed.MeltProgress:P0} melted down");
    Assert.Equal(0, bed.PigCount);
    Assert.Equal(
      PuddlingHearthLayout.PigCapacity * ItemPig.PigUnits,
      bed.BathUnits
    );
  }

  /// <summary>A lit firebox raked thin burns on past the extinguish grace.</summary>
  // Fails when a disruption count puts a thinned bed out.
  [Fact]
  public void A_lit_firebox_raked_thin_burns_on() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );
    double grace = Cadence(hearth, "ExtinguishGraceHours");
    int floor = (int)Cadence(hearth, "DisruptionMixFloor");

    Tick(hearth, Second);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);

    foreach (BEBehaviorFuelBed bed in BedsOf(hearth))
      bed.Consume(bed.Units - (floor / hearth.FireboxCells.Count) + 1);

    Tick(hearth, grace * 3);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
  }

  /// <summary>The stack draws once for the furnace: the reheat's two beds lose one item between them, from the fuller.</summary>
  // Fails when every fed bed burns the item in place of the fullest alone.
  [Fact]
  public void The_stack_draws_once_for_two_beds() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );
    Tick(hearth, Second);
    BEBehaviorFuelBed[] beds = BedsOf(hearth).ToArray();
    Assert.Equal(2, beds.Length);
    beds[0].Consume(3);
    int fuller = beds[1].Units;
    int thinner = beds[0].Units;
    float mass = BlockEntityFurnaceCore.FuelItemMassKg(beds[1].FuelCode);
    hearth.Fuel.OwedKg = mass - 0.001f;

    Tick(hearth, Second);

    Assert.Equal(fuller - 1, beds[1].Units);
    Assert.Equal(thinner, beds[0].Units);
  }

  /// <summary>The branch reads only the melt cadence from config; the fuel hours and the melt start delay are zero.</summary>
  [Fact]
  public void The_branch_reads_the_melt_cadence_and_zeroes_the_retorts_two() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(0);

    Assert.Equal(
      0f,
      (float)ReflectionHelpers.GetProperty(hearth, "MaxFuelBurnHours")!
    );
    Assert.Equal(
      0f,
      (float)ReflectionHelpers.GetProperty(hearth, "MeltStartDelayHours")!
    );
    Assert.Equal(
      IiexValues.FireboxMeltIntervalHours,
      (float)ReflectionHelpers.GetProperty(hearth, "MeltIntervalHours")!
    );
    Assert.True(IiexValues.FireboxMeltIntervalHours > 0);
  }

  #endregion

  #region The temperature transient is live

  /// <summary>A lit hearth climbs toward its target by its hourly rate times the game hours of the tick.</summary>
  // Fails when the hearth's temperature chase reads the tick's dt in place of its game hours.
  [Fact]
  public void The_hearth_climbs_by_game_hours() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );

    Tick(hearth, Second);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
    float lit = Temp(hearth);

    const double hours = 0.25;
    FurnaceClock.Jump(hearth, hours);
    float later = Temp(hearth);

    Assert.NotEqual(FurnaceState.Idle, hearth.State);
    Assert.Equal(hours * IiexValues.FireboxHeatRatePerHour, later - lit, 2);
  }

  [Fact]
  public void The_two_chase_rates_are_live_positive_values() {
    Assert.True(IiexValues.FireboxHeatRatePerHour > 0);
    Assert.True(IiexValues.FireboxCoolRatePerHour > 0);
  }

  #endregion

  #region The burn

  /// <summary>Kilograms of fuel the puddling stack draws a game hour at <paramref name="heat"/>, from the stack's own functions.</summary>
  private static float PuddlerDrawKgPerHour(
    BlockEntityPuddlingFurnace furnace,
    float heat
  ) =>
    StackDraught.FuelKgPerHour(
      11f,
      heat,
      Ambient(furnace),
      IiexValues.PuddlingFlueAreaM2,
      (float)ReflectionHelpers.GetProperty(furnace, "FlueRunMetres")! + 11f,
      IiexValues.GrateResistance,
      BlockEntityFurnaceCore.DraughtRates
    );

  /// <summary>An hour at the settled heat takes the stack's draw in coal: 94.7 kg over 95.9 kg an item.</summary>
  // Fails when every fuel is burnt at the charcoal mass, which reads 4.93 items.
  [Fact]
  public void The_puddling_furnace_burns_its_stacks_draw_in_coal() {
    var (furnace, _) = LoadedPuddler(fuelCode: "game:ore-bituminouscoal");
    float heat = DraughtSettle.Settles(furnace, 11f);

    float burnt = ItemsBurntInAnHour(furnace, heat);

    Assert.Equal(1470.8f, heat, 0.1f);
    Assert.Equal(0.987f, burnt, 0.01f);
    Assert.Equal(
      PuddlerDrawKgPerHour(furnace, heat) / IiexValues.FuelItemMassCoalKg,
      burnt,
      0.01f
    );
  }

  /// <summary>The same hour with the damper shut takes the shut factor of the open burn at that heat.</summary>
  // Fails when the damper's factor is left out of the burn.
  [Fact]
  public void A_shut_damper_banks_the_fire() {
    var (furnace, _) = LoadedPuddler(
      new ShutPuddler(),
      "game:ore-bituminouscoal"
    );
    float heat = DraughtSettle.Settles(furnace, 11f, damperOpen: false);

    float burnt = ItemsBurntInAnHour(furnace, heat);

    Assert.Equal(982.9f, heat, 0.5f);
    Assert.Equal(
      IiexValues.StackDamperShutFactor
        * PuddlerDrawKgPerHour(furnace, heat)
        / IiexValues.FuelItemMassCoalKg,
      burnt,
      0.01f
    );
  }

  /// <summary>Every bed draws the furnace's flag: lit with it, out when the fuel is spent.</summary>
  // Fails when a bed keeps its ember after the fire (mutant: the Show dropped from Fire.GoOut).
  [Fact]
  public void The_beds_follow_the_furnace_into_and_out_of_the_fire() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(4);
    Tick(hearth, Second);
    BEBehaviorFuelBed[] beds = [.. BedsOf(hearth)];
    Assert.True(hearth.Lit);
    Assert.All(beds, b => Assert.True(b.Lit));

    SpendBeds(hearth);
    Tick(hearth, Second);

    Assert.False(hearth.Lit);
    Assert.All(beds, b => Assert.False(b.Lit));
  }

  /// <summary>A bed that is gone puts the fire out, and the one set down in its place is not lit.</summary>
  // Fails when the flag outlives the fuel (mutant: HasHeat not asked in DeriveState).
  [Fact]
  public void A_broken_firebox_puts_the_fire_out() {
    var (furnace, rig) = LoadedPuddler();
    Tick(furnace, Second);
    Assert.True(furnace.Lit);

    foreach (BlockPos cell in furnace.FireboxCells)
      rig.World.Accessor.SetBlock(0, cell);
    Tick(furnace, Second);

    Assert.False(furnace.Lit);
    Assert.Empty(BedsOf(furnace));
  }

  /// <summary>A save with the furnace lit and its bed not loads lit, keeps what the stack is owed and has the bed
  /// drawn as ember in one tick.</summary>
  // Fails when the beds are not shown the flag each tick (mutant: the Show dropped from DeriveState), or when the debt
  // is not saved (mutant: Fuel.Declare dropped).
  [Fact]
  public void A_lit_save_puts_an_unlit_bed_right_in_one_tick() {
    var (furnace, rig) = LoadedPuddler();
    Tick(furnace, Second);
    furnace.Fuel.OwedKg = 0.125f;
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);
    Assert.True(tree.GetBool("fireboxLit"));
    Assert.Equal(0.125f, tree.GetFloat("bedBurnOwed"));

    PutFlag(furnace, false);
    furnace.Fuel.OwedKg = 0f;
    foreach (BEBehaviorFuelBed bed in BedsOf(furnace))
      bed.SetLit(false);
    furnace.FromTreeAttributes(tree, rig.World.World);
    Assert.True(furnace.Lit);
    Assert.Equal(0.125f, furnace.Fuel.OwedKg);

    Tick(furnace, Second);

    Assert.True(furnace.Lit);
    Assert.All(BedsOf(furnace), b => Assert.True(b.Lit));
  }

  /// <summary>Debt under one item's mass burns nothing and stays owed; the tick that crosses the mass burns one item.</summary>
  // Fails when the debt is cleared every tick.
  [Fact]
  public void A_fraction_carries_to_the_next_item() {
    var (furnace, _) = LoadedPuddler(fuelCode: "game:ore-bituminouscoal");
    Tick(furnace, Second);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1470.8f);
    int before = BedsOf(furnace).Sum(b => b.Units);
    FurnaceClock.Jump(furnace, 0.01);

    float owed = furnace.Fuel.OwedKg;
    Assert.Equal(before, BedsOf(furnace).Sum(b => b.Units));
    Assert.True(owed > 0f);

    furnace.Fuel.OwedKg = IiexValues.FuelItemMassCoalKg - 0.001f;
    FurnaceClock.Jump(furnace, 0.01);

    Assert.Equal(before - 1, BedsOf(furnace).Sum(b => b.Units));
    Assert.True(furnace.Fuel.OwedKg < owed * 2f);
  }

  /// <summary>A fuel the table does not name burns at the charcoal mass.</summary>
  // Fails when the fallback is the coal mass, which reads 0.99 items.
  [Fact]
  public void An_unnamed_fuel_burns_as_charcoal() {
    Assert.Equal(
      IiexValues.FuelItemMassCharcoalKg,
      BlockEntityFurnaceCore.FuelItemMassKg("game:testfuel")
    );
    Assert.Equal(
      IiexValues.FuelItemMassCharcoalKg,
      BlockEntityFurnaceCore.FuelItemMassKg(null)
    );

    var (furnace, _) = LoadedPuddler(
      fuelCode: "game:testfuel",
      burnTemperature: 1100f
    );
    float heat = DraughtSettle.Settles(furnace, 11f);

    float burnt = ItemsBurntInAnHour(furnace, heat);

    Assert.Equal(
      PuddlerDrawKgPerHour(furnace, heat) / IiexValues.FuelItemMassCharcoalKg,
      burnt,
      0.01f
    );
  }

  /// <summary>A lit furnace burns out as the beds' kilograms over the stack's draw say: 24 coke items at 65 kg an hour last about 20 hours, within an hour.</summary>
  // Fails when SpendFuel burns the old 1.2 units an hour a bed, which puts the fire out in 10 hours.
  [Fact]
  public void A_lit_furnace_goes_out_when_the_draw_has_spent_its_beds() {
    BlockEntityHeatingFurnace hearth = LitHearth();
    float spent = BurnOutHours(hearth, out float heat);

    const double step = 0.05;
    double hours = 0;
    while (hearth.State != FurnaceState.Idle && hours < spent * 2) {
      ReflectionHelpers.SetProperty(hearth, "_internalTemp", heat);
      FurnaceClock.Jump(hearth, step);
      hours += step;
    }

    Assert.Equal(FurnaceState.Idle, hearth.State);
    Assert.InRange(hours, spent - 1.0, spent + 1.0);
  }

  #endregion

  #region The draught readout

  private sealed class ShutPuddler : BlockEntityPuddlingFurnace {
    protected override bool DamperOpen => false;
  }

  private static BlockEntityPuddlingFurnace DrawnPuddler(
    BlockEntityPuddlingFurnace be
  ) {
    var world = new TestWorld();
    be.Pos = new BlockPos(0, 16, 0);
    world.Attach(be);
    OrientWithLayout(
      be,
      BlockPuddlingHearth.Definitions("iiex").First(),
      "iiex:furnace-puddlinghearth-n",
      "north"
    );
    ReflectionHelpers.Invoke(be, "CacheAttributes");
    return be;
  }

  // Fails when the share is read from the capped air factor, which reads 100 at the top.
  [Fact]
  public void The_draught_line_names_head_height_and_share() {
    BlockEntityPuddlingFurnace be = DrawnPuddler(
      new BlockEntityPuddlingFurnace()
    );
    float heat = DraughtSettle.Settles(be, 11f);
    ReflectionHelpers.SetProperty(be, "_internalTemp", heat);

    object[] args = DraughtSettle.Readout(
      be,
      "iiex:bf-info-draught",
      "AppendDraughtInfo"
    )!;

    Assert.Equal(1470.8f, heat, 0.1f);
    Assert.Equal(new object[] { 107, 11, 106 }, args);
  }

  // Fails when the shut damper's factor is left off the share.
  [Fact]
  public void A_shut_damper_reads_its_share() {
    BlockEntityPuddlingFurnace be = DrawnPuddler(new ShutPuddler());
    float heat = DraughtSettle.Settles(be, 11f, damperOpen: false);
    ReflectionHelpers.SetProperty(be, "_internalTemp", heat);

    object[] args = DraughtSettle.Readout(
      be,
      "iiex:bf-info-draught",
      "AppendDraughtInfo"
    )!;

    Assert.Equal(982.9f, heat, 0.5f);
    Assert.Equal(42, args[2]);
    Assert.NotNull(
      DraughtSettle.Readout(
        be,
        "iiex:bf-info-draught-damped",
        "AppendDraughtInfo"
      )
    );
  }

  #endregion

  #region The stored clocks count the calendar

  /// <summary>A hearth lit by a real tick.</summary>
  private static BlockEntityHeatingFurnace LitHearth() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );
    Tick(hearth, Second);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
    return hearth;
  }

  /// <summary>The label follows the chamber each tick: the line put out of reach reads Firing, put back it reads Melting on the next.</summary>
  // Fails when the label is stored and not read from the chamber each tick.
  [Fact]
  public void The_label_follows_the_chamber_against_its_line() {
    float line = IiexValues.RollingTempC;
    try {
      BlockEntityHeatingFurnace hearth = LitHearth();
      IiexValues.Edit(c => c.RollingTempC = 5000f);
      FurnaceClock.Jump(hearth, 0.05);
      Assert.Equal(FurnaceState.Firing, hearth.State);

      IiexValues.Edit(c => c.RollingTempC = line);
      FurnaceClock.Jump(hearth, 0.05);
      Assert.Equal(FurnaceState.Melting, hearth.State);
    } finally {
      IiexValues.Edit(c => c.RollingTempC = line);
    }
  }

  /// <summary>Every cycle the span covers runs: half the melt hours at 1400 C melts half the charge to within a cycle, the remainder of each call carried to the next.</summary>
  // Fails when the cadence zeroes _meltHours in place of subtracting the period.
  [Fact]
  public void A_span_runs_every_melt_cycle_it_covers() {
    using var pinned = FurnaceClock.PinMeltSpeed();
    var (furnace, rig) = LoadedPuddler();
    PuddlingHearth bed = ChargedBed(rig, furnace);
    Tick(furnace, Second);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1400f);

    FurnaceClock.Jump(furnace, IiexValues.PuddlingMeltHours / 2);

    // A cycle short at most: the span's last partial period waits in the cadence.
    Assert.InRange(bed.MeltProgress, 0.46f, 0.5f);
  }

  private sealed class ZeroIntervalPuddler : BlockEntityPuddlingFurnace {
    protected override float MeltIntervalHours => 0f;
  }

  /// <summary>A zero cycle interval does not spin the cadence loop: an hour runs at most the floor's 120 cycles.</summary>
  // Fails when MaxMeltCyclesPerCall and the period floor are removed: the drive does not return in 5 s.
  [Fact]
  public void The_melt_cadence_is_bounded() {
    using var pinned = FurnaceClock.PinMeltSpeed();
    float hours = IiexValues.PuddlingMeltHours;
    IiexValues.Edit(c => c.PuddlingMeltHours = 1000f);
    try {
      var (furnace, rig) = LoadedPuddler(new ZeroIntervalPuddler());
      PuddlingHearth bed = ChargedBed(rig, furnace);
      Tick(furnace, Second);
      ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1400f);

      var drive = System.Threading.Tasks.Task.Run(() =>
        FurnaceClock.Jump(furnace, 1)
      );

      Assert.True(drive.Wait(5000), "the drive did not return");
      int cycles = (int)System.Math.Round(bed.MeltProgress * 1000f * 120f);
      Assert.InRange(cycles, 1, 120);
    } finally {
      IiexValues.Edit(c => c.PuddlingMeltHours = hours);
    }
  }

  /// <summary>The countdown line reads the grace left in real seconds at the calendar's speed.</summary>
  // Fails when the HUD casts the remaining hours to int seconds in place of converting them, or when GameSecondsPerRealSecond returns 30.0 in place of the calendar's speed.
  [Fact]
  public void The_extinguish_countdown_reads_real_seconds() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );
    Tick(hearth, Second);
    Assert.NotEqual(FurnaceState.Idle, hearth.State);
    hearth.Api.World.ElapsedMilliseconds.Returns(10000L);
    double grace = Cadence(hearth, "ExtinguishGraceHours");
    ReflectionHelpers.SetField(hearth, "_extinguishHours", (float)(grace / 2));

    hearth.Api.World.Calendar.SpeedOfTime.Returns(120f);
    hearth.Api.World.Calendar.CalendarSpeedMul.Returns(0.5f);

    const string key = "iiex:bf-info-extinguishingin";
    TestLang
      .Service.Get(key, Arg.Any<object[]>())
      .Returns(ci => key + "|" + string.Join("|", ci.Arg<object[]>()));
    string info;
    try {
      var sb = new StringBuilder();
      hearth.GetBlockInfo(null!, sb);
      info = sb.ToString();
    } finally {
      TestLang
        .Service.Get(key, Arg.Any<object[]>())
        .Returns(ci => ci.Arg<string>());
    }

    double gameSecondsPerRealSecond = 120 * 0.5;
    double expected = grace / 2 * 3600 / gameSecondsPerRealSecond;
    Assert.Contains(key + "|" + (int)expected, info);
  }

  /// <summary>A lit firebox furnace at its line prints Firing and never Melting.</summary>
  // Fails when the firebox branch does not map the Melting label to Firing in the block info.
  [Fact]
  public void A_lit_firebox_furnace_at_heat_prints_firing_and_never_melting() {
    BlockEntityHeatingFurnace hearth = LoadedHearth(
      FuelBedText.DefaultCellCapacity
    );
    Tick(hearth, Second);
    ReflectionHelpers.SetProperty(
      hearth,
      "_internalTemp",
      IiexValues.RollingTempC + 100f
    );
    Tick(hearth, 2 * Second);
    Assert.Equal(FurnaceState.Melting, hearth.State);
    hearth.Api.World.ElapsedMilliseconds.Returns(10000L);

    const string key = "iiex:bf-info-state";
    TestLang
      .Service.Get(key, Arg.Any<object[]>())
      .Returns(ci => key + "|" + string.Join("|", ci.Arg<object[]>()));
    string info;
    try {
      var sb = new StringBuilder();
      hearth.GetBlockInfo(null!, sb);
      info = sb.ToString();
    } finally {
      TestLang
        .Service.Get(key, Arg.Any<object[]>())
        .Returns(ci => ci.Arg<string>());
    }

    Assert.Contains(key + "|iiex:bf-state-firing", info);
    Assert.DoesNotContain("bf-state-melting", info);
  }

  /// <summary>A bath stands while the bed burns and is frozen once the burnt-out chamber has cooled under the puddling line.</summary>
  // Fails when CoolingTick drops the FreezeBath call.
  [Fact]
  public void A_bath_stands_while_the_bed_burns_and_freezes_once_the_chamber_has_cooled() {
    var (furnace, rig) = LoadedPuddler();
    PuddlingHearth bed = ChargedBed(rig, furnace);
    Tick(furnace, Second);
    Assert.True(bed.MeltDown(1f));
    Assert.True(bed.HasBath);
    Assert.True(Temp(furnace) < IiexValues.PuddlingProcessTempC);

    Tick(furnace, 8 * 120 * Second);
    Assert.True(furnace.Lit);
    Assert.False(bed.IsFrozen, "the bath froze while the bed still burned");

    SpendBeds(furnace);
    Tick(furnace, 2 * 120 * Second);
    Assert.False(furnace.Lit);
    Assert.True(bed.IsFrozen, "the bath stood molten on a spent bed");
  }

  /// <summary>A bath on a burnt-out hearth freezes as the cooling chamber crosses the puddling line, not at burn-out.</summary>
  // Fails when the freeze is called at burn-out whatever the chamber reads.
  [Fact]
  public void A_bath_freezes_at_the_crossing_of_the_line_not_at_burn_out() {
    var (furnace, rig) = LoadedPuddler();
    PuddlingHearth bed = ChargedBed(rig, furnace);
    Tick(furnace, Second);
    Assert.True(bed.MeltDown(1f));

    Tick(furnace, 8 * 120 * Second);
    SpendBeds(furnace);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1700f);
    Tick(furnace, 0.2 * 120 * Second);
    Assert.False(furnace.Lit);
    Assert.True(Temp(furnace) >= IiexValues.PuddlingProcessTempC);
    Assert.False(
      bed.IsFrozen,
      "the bath froze at burn-out with the chamber still over the line"
    );

    Tick(furnace, 0.5 * 120 * Second);
    Assert.True(Temp(furnace) < IiexValues.PuddlingProcessTempC);
    Assert.True(bed.IsFrozen, "the bath stood molten under the line");
  }

  #endregion
}
