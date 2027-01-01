using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.Helpers;
using SteelmakingExpanded.BlockStructures.Converter.BlockEntities;
using SteelmakingExpanded.BlockStructures.Converter.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// A whole, powered converter driven through its production tick with the calendar running: scrap
/// thrown in at the hatch, and a bath the scrap chills below the refining temperature, with the
/// blast on, across a reload, and with the blast cut.
/// </summary>
public class BessemerStalledBathTests {
  private const string Bits = "game:metalbit-iron";
  private const float Melt = 1500f;

  private readonly ConverterRig _rig = new ConverterRig().WithVessel();

  // Red with the progress left alone by the scrap.
  [Fact]
  public void Scrap_thrown_in_late_scales_the_progress() {
    Charge(1000, 1700f);
    ReflectionHelpers.SetField(_rig.Control, "_processSeconds", 90f);
    TestPlayer player = _rig.World.Player("smith");
    player.Hold(new ItemStack(_rig.World.World.GetItem(Bits), 40));

    Assert.True(_rig.Control.TryChargeScrap(player.Player, out string error));

    Assert.Equal("", error);
    Assert.Equal(75f, _rig.ProcessSeconds, 2);
  }

  // Red with the bath held at the blow's own figure below the melting point, and with the solid
  // check asking a bath the blast held.
  [Fact]
  public void A_bath_chilled_by_scrap_stalls_and_does_not_set() {
    Charge(1000, 1700f);
    Scrap(900);

    Blow(8);

    Assert.False(Solid);
    Assert.Equal(0f, _rig.ProcessSeconds);
    Assert.InRange(Temperature, Melt - 1f, Melt + 1f);

    Scrap(-900);
    Blow(1);
    Assert.True(_rig.ProcessSeconds > 0f);
  }

  // Red without the hold saved with the vessel.
  [Fact]
  public void A_stalled_bath_comes_through_a_reload() {
    Charge(1000, 1700f);
    Scrap(900);
    Blow(3);

    BlockEntityConverterControl fresh = Reload(_ => { });
    _rig.World.AdvanceHours(1 / 60.0);
    Assert.True(TemperatureOf(fresh) < Melt);
    Tick(fresh);

    Assert.False(IsSolid(fresh));
  }

  // Red with the hold assumed of a save that has no word of it.
  [Fact]
  public void A_chilled_bath_from_an_older_save_sets() {
    Charge(1000, 1700f);
    Scrap(900);
    Blow(3);

    BlockEntityConverterControl fresh = Reload(tree =>
      tree.RemoveAttribute("blastHeld")
    );
    Tick(fresh);

    Assert.True(IsSolid(fresh));
  }

  // Red with an older save's blow not taken for a hold: its own draw has the line under the gate.
  [Fact]
  public void A_blow_at_the_gate_pressure_from_an_older_save_goes_on() {
    Charge(1000, 1700f);
    _rig.ChargeBlast(2.51f);
    Tick();
    _rig.SettleBlast();
    float before = _rig.ProcessSeconds;
    Assert.True(before > 0f);
    Assert.True(LinePressure < SmexValues.BlastPressureThreshold);

    BlockEntityConverterControl fresh = Reload(tree =>
      tree.RemoveAttribute("blastHeld")
    );
    Tick(fresh);

    Assert.True(
      (float)ReflectionHelpers.GetField(fresh, "_processSeconds")! > before
    );
  }

  // Red with the hold taken for a melt: a bath gone cold in an unloaded chunk has set.
  [Fact]
  public void A_stalled_bath_left_for_a_day_has_set() {
    Charge(1000, 1700f);
    Scrap(900);
    Blow(3);
    Assert.False(Solid);

    BlockEntityConverterControl fresh = Reload(_ => { });
    _rig.World.AdvanceHours(24);
    _rig.ChargeBlast();
    Tick(fresh);

    Assert.True(IsSolid(fresh));
  }

  // Red with the tick before counted only when it refined: the draw of a stalled blow takes the line
  // under the gate and shuts it.
  [Fact]
  public void A_stalled_blow_at_the_gate_pressure_is_not_shut_by_its_own_draw() {
    Charge(1000, 1700f);
    Scrap(900);
    _rig.ChargeBlast(2.51f);
    Tick();
    _rig.SettleBlast();
    Assert.True(LinePressure < SmexValues.BlastPressureThreshold);

    Tick();

    Assert.False(Solid);
    Assert.True(
      (float)ReflectionHelpers.GetField(_rig.Control, "_airDrawn")! > 0f
    );
  }

  // Red with the solid check sparing a bath for longer than the tick after the blast.
  [Fact]
  public void Without_the_blast_a_stalled_bath_sets() {
    Charge(1000, 1700f);
    Scrap(900);
    Blow(3);
    Assert.False(Solid);

    _rig.CutBlast();
    for (int i = 0; i < 3; i++)
      Tick();

    Assert.True(Solid);
  }

  private bool Solid => IsSolid(_rig.Control);

  private float Temperature => TemperatureOf(_rig.Control);

  private float LinePressure =>
    GasLine.Pressure((PipeNetwork)ReflectionHelpers.GetField(_rig, "_blast")!);

  private static bool IsSolid(BlockEntityConverterControl control) =>
    (bool)ReflectionHelpers.GetField(control, "_solidified")!;

  private float TemperatureOf(BlockEntityConverterControl control) =>
    MoltenMetal.GetTemperature(
      _rig.World.World,
      (ItemStack)ReflectionHelpers.GetField(control, "_content")!
    );

  // Saves the control, edits the tree and loads it again.
  private BlockEntityConverterControl Reload(Action<ITreeAttribute> edit) {
    _rig.World.Reload(_rig.Control.Pos, edit);
    return _rig.Built().Control;
  }

  private void Charge(int units, float temp) => _rig.Charge(units, temp);

  private void Scrap(int units) {
    var scrap =
      (Dictionary<string, int>)
        ReflectionHelpers.GetField(_rig.Control, "_scrap")!;
    scrap[Bits] = scrap.GetValueOrDefault(Bits) + units;
  }

  private void Blow(int ticks) {
    for (int i = 0; i < ticks; i++) {
      _rig.ChargeBlast();
      Tick();
    }
  }

  // A second of play is a minute of the calendar.
  private void Tick() => Tick(_rig.Control);

  private void Tick(BlockEntityConverterControl control) {
    _rig.World.AdvanceHours(1 / 60.0);
    ReflectionHelpers.Invoke(control, "OnProductionTick", 1f);
  }
}
