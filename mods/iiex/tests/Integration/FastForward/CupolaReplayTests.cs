using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>A lit cupola on its blower and water wheel over a calendar gap: the gap leaves the furnace where the same span run live leaves it.</summary>
public class CupolaReplayTests(ITestOutputHelper output) {
  private const int WarmSeconds = 30;

  // Seconds the skipped cupola's iron may stand off the played one's when a gap ends between two runs of the melt.
  private const float FrontLag = 5f;

  // The longest wait for the next iron after such a gap, seconds.
  private const int NextIron = 30;

  // Seconds a plant runs after a gap before it is read.
  private const int Settle = 3;

  private static readonly double HoursPerSecond =
    1.0 / GameTime.MachineSecondsPerHour;

  // The rig stands pipe blocks in the tuyere fillers, which the structure monitor would read as breaches.
  private static void Second(CupolaPlant plant) {
    TestWorld world = plant.Rig.World;
    HashSet<long> ids = world.TickListenerIds();
    ids.Remove(
      (long)
        ReflectionHelpers.GetField(
          plant.Rig.Furnace.GetBehavior<BEBehaviorMultiblockLayout>()!,
          "_completionTickId"
        )!
    );
    for (int fire = 0; fire < 5; fire++) {
      world.Networks.ListenerTick(
        world.Accessor,
        BlockNetworkModSystem.ListenerIntervalMs / 1000f
      );
      world.AdvanceBlockEntityTime(
        BlockNetworkModSystem.ListenerIntervalMs,
        ids
      );
    }
  }

  private static void Live(CupolaPlant plant, int seconds) {
    for (int i = 0; i < seconds; i++)
      Second(plant);
  }

  private static CupolaPlant Lit() {
    var plant = new CupolaPlant();
    Live(plant, WarmSeconds);
    plant.Rig.BlowIn();
    Live(plant, WarmSeconds);
    return plant;
  }

  // The wheel has turned for `spinSeconds` when the cupola is lit, and the gap starts at once.
  private static CupolaPlant LitAtOnce(int spinSeconds) {
    var plant = new CupolaPlant();
    Live(plant, spinSeconds);
    plant.Rig.BlowIn();
    return plant;
  }

  private static CupolaPlant Skipped(int seconds) {
    var plant = Lit();
    plant.Rig.World.AdvanceHours(seconds * HoursPerSecond);
    Second(plant);
    Live(plant, Settle);
    return plant;
  }

  private static CupolaPlant Played(int seconds) {
    var plant = Lit();
    Live(plant, seconds + Settle);
    return plant;
  }

  private static float Burned(CupolaPlant plant, float fuelAtLight) =>
    fuelAtLight - plant.Rig.FuelBandUnits;

  // Fails when a replay leaves the cupola where it was lit (with the furnace's replay off, PacedByGameTime true, the skipped hour burns no fuel) or burns more or less fuel than the hour played: the fuel read is within 1% of the fuel at light, the temperature within 3%.
  [Fact]
  public void A_game_hour_skipped_burns_what_an_hour_played_burns() {
    float fuelAtLight = Lit().Rig.FuelBandUnits;
    var played = Played(GameTime.MachineSecondsPerHour);
    var skipped = Skipped(GameTime.MachineSecondsPerHour);

    Assert.True(Burned(played, fuelAtLight) > 0f);
    Assert.Equal(
      Burned(played, fuelAtLight),
      Burned(skipped, fuelAtLight),
      0.01f * fuelAtLight
    );
    Assert.Equal(played.Rig.Temp, skipped.Rig.Temp, 0.03f * played.Rig.Temp);
    Assert.Equal(played.Rig.State, skipped.Rig.State);
  }

  // Fails when a replay melts less or more than the same span played: with the furnace's replay off the skipped span pools no iron; the span is an hour of real play at the default calendar speed, long enough for the hearth to fill and the shaft to burn down.
  [Fact]
  public void A_real_hour_skipped_melts_what_an_hour_played_melts() {
    int seconds = 30 * GameTime.MachineSecondsPerHour;
    float fuelAtLight = Lit().Rig.FuelBandUnits;
    var played = Played(seconds);
    var skipped = Skipped(seconds);

    Assert.True(played.Rig.MoltenCastIron > 0f);
    Assert.Equal(
      played.Rig.MoltenCastIron,
      skipped.Rig.MoltenCastIron,
      0.02f * played.Rig.MoltenCastIron
    );
    Assert.Equal(
      Burned(played, fuelAtLight),
      Burned(skipped, fuelAtLight),
      0.03f * Burned(played, fuelAtLight)
    );
    Assert.Equal(played.Rig.State, skipped.Rig.State);
  }

  // Fails when a replay blows the crank's last one-second read instead of its running mean (BlockEntityTwinTubMPBlower.CrankSpeed returning held in a replay): that read stands 7% over the wheel's mean under load, the melt runs ahead and the bed's burn-off over the slice comes early, so the skipped span burns 89% more fuel than played at 240 s and 47% more at 300 s. Fuel burned within 15% of the span played, pooled iron within 2%.
  [Theory]
  [InlineData(240)]
  [InlineData(300)]
  public void A_gap_mid_melt_burns_the_fuel_the_span_played_burns(int seconds) {
    float fuelAtLight = Lit().Rig.FuelBandUnits;
    var played = Played(seconds);
    var skipped = Skipped(seconds);

    Assert.True(played.Rig.MoltenCastIron > 0f);
    Assert.Equal(
      played.Rig.MoltenCastIron,
      skipped.Rig.MoltenCastIron,
      0.02f * played.Rig.MoltenCastIron
    );
    Assert.Equal(
      Burned(played, fuelAtLight),
      Burned(skipped, fuelAtLight),
      0.15f * Burned(played, fuelAtLight)
    );
  }

  // Fails when CrankSpeed keeps the spin-up reads (restart ratio off) or returns held over a replayed gap: iron, fuel
  // and temperature stay within 2 to 4% of the same span played, and after 2 h the next iron comes within 5 s of it.
  [Theory]
  [InlineData(1, 0.04f, false)]
  [InlineData(2, 0.03f, true)]
  [InlineData(4, 0.03f, false)]
  [InlineData(12, 0.03f, false)]
  [InlineData(30, 0.03f, false)]
  public void A_gap_right_after_lighting_leaves_what_the_span_played_leaves(
    int hours,
    float tolerance,
    bool onMeltFront
  ) => GapAfterLighting(WarmSeconds, hours, tolerance, onMeltFront);

  // Fails when a skip that begins while the blower's running mean holds only the wheel's spin-up reads replays at that mean (BlockEntityTwinTubMPBlower.IsWarming false, so the replay's first seconds do not read the wheel as it turns): the skipped span blows at 0.169 where the settled wheel turns 0.215 and burns a fraction of the fuel the span played. The cupola is lit 3 s after the wheel starts; tolerances as above. A player who skips the time finds the cupola some seconds behind one that was watched, as the replay blows about half a percent less air.
  [Theory]
  [InlineData(1, 0.03f, false)]
  [InlineData(2, 0.03f, true)]
  [InlineData(4, 0.04f, false)]
  [InlineData(12, 0.03f, false)]
  [InlineData(30, 0.03f, false)]
  public void A_gap_three_seconds_after_the_wheel_starts_leaves_what_the_span_played_leaves(
    int hours,
    float tolerance,
    bool onMeltFront
  ) => GapAfterLighting(3, hours, tolerance, onMeltFront);

  private void GapAfterLighting(
    int spinSeconds,
    int hours,
    float tolerance,
    bool onMeltFront
  ) {
    int seconds = hours * GameTime.MachineSecondsPerHour;
    var playedPlant = LitAtOnce(spinSeconds);
    float fuelAtLight = playedPlant.Rig.FuelBandUnits;
    var iron = new List<float> { playedPlant.Rig.MoltenCastIron };
    for (int i = 0; i < seconds + Settle; i++) {
      Second(playedPlant);
      iron.Add(playedPlant.Rig.MoltenCastIron);
    }
    var skippedPlant = LitAtOnce(spinSeconds);
    skippedPlant.Rig.World.AdvanceHours(seconds * HoursPerSecond);
    Second(skippedPlant);
    Live(skippedPlant, Settle);

    float playedBurn = Burned(playedPlant, fuelAtLight);
    float skippedBurn = Burned(skippedPlant, fuelAtLight);
    output.WriteLine(
      $"spin {spinSeconds} s, {hours} h: iron {playedPlant.Rig.MoltenCastIron}/{skippedPlant.Rig.MoltenCastIron} fuel {playedBurn}/{skippedBurn} temp {playedPlant.Rig.Temp}/{skippedPlant.Rig.Temp} state {playedPlant.Rig.State}/{skippedPlant.Rig.State}"
    );
    if (onMeltFront)
      Assert.True(
        skippedPlant.Rig.State is FurnaceState.Melting or FurnaceState.Firing,
        $"state {skippedPlant.Rig.State}"
      );
    else {
      Assert.Equal(playedPlant.Rig.State, skippedPlant.Rig.State);
      Assert.Equal(
        playedPlant.Rig.MoltenCastIron,
        skippedPlant.Rig.MoltenCastIron,
        0.02f * playedPlant.Rig.MoltenCastIron
      );
    }
    Assert.Equal(playedBurn, skippedBurn, tolerance * playedBurn);
    Assert.Equal(
      playedPlant.Rig.Temp,
      skippedPlant.Rig.Temp,
      tolerance * playedPlant.Rig.Temp
    );
    if (onMeltFront) {
      float lag = SecondsBehind(playedPlant, iron, skippedPlant);
      Assert.True(System.Math.Abs(lag) <= FrontLag, $"{lag} s behind");
    }
  }

  // Runs both plants on to the first iron the skipped one melts, and returns how many seconds after the played one it
  // reached it. `iron` is the played plant's iron at each second, its last reading now.
  private static float SecondsBehind(
    CupolaPlant played,
    List<float> iron,
    CupolaPlant skipped
  ) {
    float stood = skipped.Rig.MoltenCastIron;
    int at = iron.Count - 1;
    for (int i = 0; i < NextIron && skipped.Rig.MoltenCastIron <= stood; i++) {
      Second(skipped);
      at++;
    }
    float melted = skipped.Rig.MoltenCastIron;
    Assert.True(melted > stood);
    while (iron.Count <= at + FrontLag + 1) {
      Second(played);
      iron.Add(played.Rig.MoltenCastIron);
    }
    int next = iron.FindIndex(i => i >= melted);
    Assert.True(next > 0, $"played iron {iron[^1]}, skipped {melted}");
    return at - next + ((iron[next] - melted) / (iron[next] - iron[next - 1]));
  }
}
