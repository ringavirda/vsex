using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Whole-process casting scenarios: molten iron flows down a canal run and casts at a tap, into a mold or a ladle.</summary>
public class CastingScenarioTests {
  #region Mold casting

  [Fact]
  public void Molten_iron_flows_down_the_canal_and_casts_into_a_mold_on_the_tap() {
    var scene = new Scene().Network("molten", s => new MoltenNetwork(s));
    var line = new CastingLine(scene, new BlockPos(0, 0, 0), length: 3);
    scene.Build();
    line.SetMold();

    line.PourIn(40); // furnace tap charges the head cell
    line.Run(20); // the network carries it to the tap, which casts it

    Assert.True(
      line.Tap.MoldCurrentUnits > 0,
      "the mold should have taken a cast"
    );
    // Conservation: every unit is either still in the run or cast into the mold (nothing vanished).
    Assert.Equal(40, line.TotalInRun + line.Tap.MoldCurrentUnits);
  }

  // Fails when a drain tick or an exchange the glow relight causes goes out as MarkDirty(true): the redraw packet is
  // another same-id exchange of the lit cell.
  [Fact]
  public void A_tap_filling_a_mold_syncs_the_entity_and_sends_no_redraw_packet() {
    var scene = new Scene().Network("molten", s => new MoltenNetwork(s));
    var line = new CastingLine(scene, new BlockPos(0, 0, 0), length: 3);
    scene.Build();
    line.SetMold();
    line.PourIn(40);
    IBlockAccessor accessor = line.World.Accessor;
    accessor.ClearReceivedCalls();

    line.Run(20);

    Assert.True(line.Tap.MoldCurrentUnits > 0);
    accessor.Received().MarkBlockEntityDirty(line.Tap.Pos);
    accessor.DidNotReceive().MarkBlockDirty(line.Tap.Pos, Arg.Any<IPlayer>());
  }

  #endregion

  #region Ladle tapping

  [Fact]
  public void A_canal_tap_drains_the_run_into_a_parked_ladle() {
    var scene = new Scene().Network("molten", s => new MoltenNetwork(s));
    var line = new CastingLine(scene, new BlockPos(0, 0, 0), length: 3);
    scene.Build();
    line.ParkLadle(drainSpeed: 8f);

    line.PourIn(40);
    line.Run(20);

    Assert.True(
      line.Tap.LadleCurrentUnits > 0,
      "the ladle should have filled from the run"
    );
    Assert.Equal(40, line.TotalInRun + line.Tap.LadleCurrentUnits);
  }

  // Fails when a drain tick goes out as MarkDirty(true): the redraw packet is a same-id exchange that removes and places
  // the hot cell's light on every tick the ladle fills.
  [Fact]
  public void A_tap_filling_a_ladle_syncs_the_entity_and_sends_no_redraw_packet() {
    var scene = new Scene().Network("molten", s => new MoltenNetwork(s));
    var line = new CastingLine(scene, new BlockPos(0, 0, 0), length: 3);
    scene.Build();
    line.ParkLadle(drainSpeed: 8f);
    line.PourIn(40);
    line.Run(2);
    IBlockAccessor accessor = line.World.Accessor;
    accessor.ClearReceivedCalls();
    int before = line.Tap.LadleCurrentUnits;

    line.Run(4);

    Assert.True(line.Tap.LadleCurrentUnits > before);
    accessor.Received().MarkBlockEntityDirty(line.Tap.Pos);
    accessor.DidNotReceive().MarkBlockDirty(line.Tap.Pos, Arg.Any<IPlayer>());
  }

  #endregion

  #region A forked yard (one heat, two stations)

  /// <summary>A single tap feeding a forked canal serving a mold and a ladle at once.</summary>
  [Fact]
  public void One_tap_feeds_two_casting_stations_through_a_forked_canal() {
    var scene = new Scene().Network("molten", s => new MoltenNetwork(s));
    var yard = new CastingYard(scene, new BlockPos(0, 0, 0));
    scene.Build();
    yard.OpenBothStations();

    // One cell holds 50 u; a heat is poured in over several taps, not one shot.
    for (int i = 0; i < 4; i++)
      yard.PourIn(40).Run(10);

    Assert.True(
      yard.MoldTap.MoldCurrentUnits > 0,
      "the mold station should have taken a cast"
    );
    Assert.True(
      yard.Tap.LadleCurrentUnits > 0,
      "the ladle station should have filled"
    );
    // Conservation across a branching run: poured metal is either in a cell or cast at a station.
    Assert.Equal(
      yard.TotalPoured,
      yard.TotalInRun
        + yard.MoldTap.MoldCurrentUnits
        + yard.Tap.LadleCurrentUnits
    );
  }

  #endregion

  #region A pour sized to its molds

  // Steps after the last unit goes in; the flow has stopped well before.
  private const int Settle = 400;

  private const float SteelPour = 1850f;

  /// <summary><see cref="MoldYard.Outcome"/> with every mold full and nothing in the canals.</summary>
  private static string Full(MoldYard yard) =>
    $"full={yard.Taps.Count()}/{yard.Taps.Count()} canals=0"
    + $" molds={string.Join(",", yard.Taps.Select(p => p.MoldMaxUnits))}";

  // Fails while no mold draws: a levelling step moves half the gap rounded down, so a one-unit gap
  // never closes and metal that ran past a mold cannot all come back to it.
  [Fact]
  public void A_pour_sized_to_three_molds_on_a_cross_fills_all_three_and_leaves_the_canals_empty() {
    var yard = new MoldYard(
      (0, 0, "start"),
      (0, 1, "canal-nswe"),
      (-1, 1, "tap-e"),
      (1, 1, "tap-w"),
      (0, 2, "tap-n")
    ).SetMolds();

    yard.Cast(600, SteelPour, Settle);

    Assert.Equal(Full(yard), yard.Outcome());
  }

  // Fails when the draw reaches past the radius: the settled runner drains into the mold.
  [Fact]
  public void A_mold_five_hops_from_a_filled_canal_stays_empty() {
    var plan = new List<(int, int, string)> { (0, 0, "start") };
    for (int z = 1; z <= 11; z++)
      plan.Add((0, z, "canal-ns"));
    plan.Add((0, 12, "tap-n"));
    var yard = new MoldYard([.. plan]);
    var world = yard.Scene.World.World;
    yard.Start.PushMetal(
      RunnerUnits,
      MoltenMetal.CreateStack(world, MoldYard.Steel, SteelPour)!,
      world
    );
    // The calendar stands still, so the runner stays liquid.
    yard.Scene.Step(Settle);
    int[] runner = [.. yard.Cells.Select(c => c.CellAmount)];
    int lastFilled = System.Array.FindLastIndex(runner, a => a > 0);
    Assert.Equal(12 - 5, lastFilled);
    var tap = yard.Taps.Single();

    tap.AddMold(yard.Mold(200));
    yard.Scene.Step(Settle);

    Assert.Equal(0, tap.MoldCurrentUnits);
    Assert.Equal(runner, yard.Cells.Select(c => c.CellAmount));
  }

  // Units a settled runner holds at 10 a cell over the start and the first seven canals.
  private const int RunnerUnits = 80;

  /// <summary>A start and six junctions down +Z from it, a tap on each side of every one:
  /// twelve 200-unit molds, one 2400-unit converter charge.</summary>
  private static MoldYard ConverterYard() {
    var plan = new List<(int, int, string)> { (0, 0, "start") };
    for (int z = 1; z <= 6; z++) {
      plan.Add((0, z, z < 6 ? "canal-nswe" : "canal-nwe"));
      plan.Add((-1, z, "tap-e"));
      plan.Add((1, z, "tap-w"));
    }
    return new MoldYard([.. plan]).SetMolds();
  }

  // Fails when a canal step drops or duplicates metal, and when the pour cannot all go in.
  [Fact]
  public void A_converter_charge_ends_in_the_molds_and_the_canals_with_nothing_lost() {
    var yard = ConverterYard();

    yard.Cast(2400, SteelPour, Settle);

    Assert.Equal(
      2400,
      yard.Cells.Sum(c => c.CellAmount) + yard.Taps.Sum(p => p.MoldCurrentUnits)
    );
  }

  // Fails when the canal cells convey: metal runs on past a junction's molds to the next one, and a
  // near mold fills after a far one or not at all. Fails when no mold fills.
  [Fact]
  public void The_near_molds_of_a_converter_yard_fill_no_later_than_the_far_ones() {
    var yard = ConverterYard();
    var taps = yard.Taps.ToArray();
    var filledAt = new int[taps.Length];
    int step = 0;

    yard.Cast(
      2400,
      SteelPour,
      Settle,
      () => {
        step++;
        for (int i = 0; i < taps.Length; i++)
          if (
            filledAt[i] == 0
            && taps[i].MoldCurrentUnits >= taps[i].MoldMaxUnits
          )
            filledAt[i] = step;
      }
    );

    // Taps come in pairs, one pair per junction, nearest the start first; a mold that never
    // fills counts as filling last.
    int[] order = [.. filledAt.Select(s => s == 0 ? int.MaxValue : s)];
    Assert.NotEqual(int.MaxValue, order[0]);
    for (int pair = 1; pair < taps.Length / 2; pair++)
      Assert.True(
        order[2 * pair - 2] <= order[2 * pair]
          && order[2 * pair - 1] <= order[2 * pair + 1],
        $"fill steps by tap: {string.Join(",", filledAt)}"
      );
  }

  #endregion
}
