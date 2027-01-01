using System;
using ExpandedLib.Testing;
using HarmonyLib;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using SteelmakingExpanded.Patches;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// A hearth alight under blast that can not start: it goes out and keeps its charge. The coal pile
/// patches are applied under a test-only Harmony id and removed on dispose.
/// </summary>
public sealed class HearthThatCannotStartTests : IDisposable {
  private const string HarmonyId = "legacytest.hearththatcannotstart";

  private readonly Harmony _harmony = new(HarmonyId);

  public HearthThatCannotStartTests() =>
    _harmony.CreateClassProcessor(typeof(CoalPileBurdenPatches)).Patch();

  public void Dispose() => _harmony.UnpatchAll(HarmonyId);

  private static readonly int Grace = (int)SmexValues.BfUnblownIgnitionSeconds;

  // Fails when only a missing blast puts a hearth being lit out.
  [Fact]
  public void On_a_part_charge_it_goes_out_with_the_charge_kept() =>
    GoesOut(new BlastFurnaceRig(burden: 100).FeedBlast(), after: Grace);

  // Fails when an open door only keeps the furnace from starting.
  [Fact]
  public void With_the_door_open_it_goes_out_with_the_charge_kept() =>
    GoesOut(new BlastFurnaceRig().FeedBlast().OpenDoor(), after: Grace);

  // Fails when a choked exhaust only keeps the furnace from starting.
  [Fact]
  public void With_the_exhaust_choked_it_goes_out_with_the_charge_kept() {
    var rig = new BlastFurnaceRig()
      .LeaveOnePileUnlit()
      .WithBlockedExhaust()
      .FeedBlast();
    while (!rig.Furnace.IsChoked)
      rig.Tick();

    GoesOut(rig, after: Grace - 1);
  }

  // Fails when a flue that stands full at its open end counts as choked.
  [Fact]
  public void With_one_open_end_on_each_flue_it_starts_and_melts() {
    var rig = new BlastFurnaceRig(burden: 100)
      .WithOneOpenEndAFlue()
      .FeedBlast()
      .TickWithFlues(Grace - 1);
    Assert.False(rig.Furnace.IsChoked);

    rig.Load(SmexValues.BurdenRequiredToFire - 100).TickWithFlues(1);
    Assert.Equal(BlastFurnaceState.Firing, rig.State);

    for (int i = 0; i < 900 && rig.MoltenIron <= 0f; i++) {
      rig.TickWithFlues(1);
      Assert.False(rig.Furnace.IsChoked);
    }
    Assert.True(rig.MoltenIron > 0f);
  }

  // Fails when water leaving an open end passes for the furnace's exhaust.
  [Fact]
  public void With_water_in_its_open_flues_it_goes_out() {
    var rig = new BlastFurnaceRig()
      .LeaveOnePileUnlit()
      .WithOneOpenEndAFlue()
      .FeedBlast()
      .TickWithFlues(Grace + 1, "Water");

    Assert.False(rig.HearthAlight);
  }

  // Fails when a full charge waits for the fire whether or not it can reach every pile.
  [Fact]
  public void With_a_pile_out_of_the_fires_reach_it_goes_out_with_the_charge_kept() =>
    GoesOut(new BlastFurnaceRig().WithAPileApart().FeedBlast(), after: Grace);

  // Fails when a pile that touches a burning one is held to be out of its reach.
  [Fact]
  public void One_lit_pile_of_a_full_charge_starts_the_furnace() {
    var rig = new BlastFurnaceRig(burden: 400, pileSize: 16)
      .LightOnePileOnly()
      .FeedBlast();

    for (int i = 0; i < 1800 && rig.State == BlastFurnaceState.Idle; i++) {
      Assert.True(rig.HearthAlight);
      rig.RunOnGameClock(1);
    }

    Assert.Equal(BlastFurnaceState.Firing, rig.State);
    Assert.Equal(400, rig.HearthBurden);
  }

  // Fails when a lit part charge goes out before its grace, or is put out once it is full.
  [Fact]
  public void The_rest_of_the_charge_loaded_while_it_burns_starts_the_furnace() {
    var rig = new BlastFurnaceRig(burden: 100).FeedBlast().Tick(Grace - 1);

    rig.Load(SmexValues.BurdenRequiredToFire - 100).Tick();

    Assert.Equal(BlastFurnaceState.Firing, rig.State);
  }

  // Fails when a hearth that went out stays unlightable.
  [Fact]
  public void A_part_charge_gone_out_is_filled_and_lit_again() {
    var rig = new BlastFurnaceRig(burden: 100).FeedBlast().Tick(Grace);
    Assert.False(rig.HearthAlight);

    rig.Load(SmexValues.BurdenRequiredToFire - 100).Tick();
    foreach (var pile in rig.HearthPiles)
      pile.TryIgnite();
    rig.Tick();

    Assert.Equal(BlastFurnaceState.Firing, rig.State);
  }

  private static void GoesOut(BlastFurnaceRig rig, int after) {
    int charge = rig.HearthBurden;

    rig.Tick(after - 1);
    Assert.True(rig.HearthAlight);

    rig.Tick();
    Assert.False(rig.HearthAlight);
    Assert.Equal(BlastFurnaceState.Idle, rig.State);
    Assert.Equal(charge, rig.HearthBurden);
  }
}
