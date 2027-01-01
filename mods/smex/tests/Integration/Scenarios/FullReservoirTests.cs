using PipesAndPowerExpanded.Tests;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// A lit furnace whose reservoir is full keeps its fire and its charge, and its exhaust carries no heat until it
/// is tapped.
/// </summary>
public class FullReservoirTests {
  private const int Hour = 3600;

  private static BlastFurnaceRig Melting(float iron, float slag) =>
    new BlastFurnaceRig(burden: 608, pileSize: 16)
      .WithStove()
      .FeedBlast()
      .SetState(BlastFurnaceState.Melting)
      .SetTemp(1600f)
      .SetMoltenIron(iron)
      .SetMoltenSlag(slag);

  private static BlastFurnaceRig Full() =>
    Melting(SmexValues.BfMaxMoltenIron, 0f);

  // Fails when the exhaust of a furnace with a full reservoir is as hot as that of one that melts.
  [Theory]
  [InlineData(1f, 0f)]
  [InlineData(0f, 1f)]
  public void A_stove_gains_no_heat_from_a_furnace_left_full_for_an_hour(
    float iron,
    float slag
  ) {
    var rig = Melting(
      iron * SmexValues.BfMaxMoltenIron,
      slag * SmexValues.BfMaxMoltenSlag
    );
    int charge = rig.HearthBurden;

    rig.Tick(Hour);

    Assert.Equal(20f, rig.StoveCore, 1);
    Assert.True(rig.ExhaustVented > 0f);
    Assert.Equal(BlastFurnaceState.Melting, rig.State);
    Assert.True(rig.Temp >= 1600f, $"the hearth fell to {rig.Temp}");
    Assert.Equal(charge, rig.HearthBurden);
    Assert.Contains("smex:bf-info-reservoirfull", rig.Info());
  }

  // Fails when the exhaust stays cold after a tap, or warms up over several seconds.
  [Fact]
  public void The_tick_after_a_tap_makes_room_vents_hot_exhaust() {
    var rig = Melting(
        SmexValues.BfMaxMoltenIron - SmexValues.BfIronPerMeltCycle + 1f,
        0f
      )
      .Tick(60);
    Assert.Equal(20f, rig.FlueTemp, 1);

    rig.WithIronTapAndCanal().Tick(2);

    Assert.True(rig.FlueTemp > 200f, $"the flue holds {rig.FlueTemp} C");
  }

  // Fails when the stall leaves anything behind that a tapped furnace vents less heat for.
  [Fact]
  public void A_furnace_tapped_empty_heats_its_stove_as_one_that_never_stalled() {
    float never = Melting(0f, 0f).Tick(120).StoveCore;
    var tapped = Full().Tick(Hour).SetMoltenIron(0f).Tick(120);

    Assert.True(never > 150f, $"the stove reached {never} C");
    Assert.InRange(tapped.StoveCore, never * 0.95f, never * 1.05f);
    Assert.True(tapped.MoltenIron > 0f);
  }

  // Fails when the fastForward "loaded" of the furnace's blocktype is taken out.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_night_changes_nothing_in_the_stall(bool away) =>
    MissedTime.NightChangesNothing(() => Full().Left(), away);

  // Fails when the fastForward "loaded" of the furnace's blocktype is taken out.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_furnace_melts_no_missed_hour(bool away) =>
    MissedTime.NightChangesNothing(() => Melting(0f, 0f).Left(), away);
}
