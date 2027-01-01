using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// Covers <see cref="PipeNetworkState.SettledPressure"/> and <see cref="PipeNetworkState.SupplyPressure"/>
/// through the network tick, produce and consume, restore, merge and split. The runs are east-west lines of
/// stand-in nodes, open to air at both ends and leaking every tick unless a test seals them.
/// </summary>
public class PipeSettledPressureTests {
  #region Fixtures

  private static readonly BlockPos West = new(0, 0, 0);
  private static readonly BlockPos Middle = new(1, 0, 0);
  private static readonly BlockPos East = new(2, 0, 0);

  private static TestWorld NewWorld(params BlockPos[] nodes) {
    var w = new TestWorld();
    w.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    foreach (BlockPos pos in nodes)
      Add(w, pos);
    return w;
  }

  private static void Add(TestWorld w, BlockPos pos, bool openUp = false) {
    w.Place(pos, LineNode.Of(openUp));
    w.AddNode(pos, "pipe");
  }

  private static PipeNetwork Run(TestWorld w, BlockPos pos) =>
    Assert.IsType<PipeNetwork>(w.NetworkAt(pos));

  private static void Charge(TestWorld w, BlockPos pos, float litres) =>
    Run(w, pos).TryProduceGas(litres, 20f, "Steam", w.Accessor);

  #endregion

  #region Network tick

  // Fails when the network tick does not set the settled pressure.
  [Fact]
  public void The_network_tick_settles_the_runs_pressure() {
    var w = NewWorld(West, Middle, East);
    Charge(w, West, 60f);

    Assert.Equal(0f, Run(w, West).State!.SettledPressure);
    w.Tick();

    PipeNetworkState state = Run(w, West).State!;
    Assert.InRange(state.Volume, 1f, 59f);
    Assert.Equal(
      state.Volume / (3 * IndustryValues.LitresPerPipe),
      state.SettledPressure,
      4
    );
  }

  // Fails when the settled pressure follows a produce or consume call between ticks.
  [Fact]
  public void Producing_and_consuming_between_ticks_leave_the_settled_pressure() {
    var w = NewWorld(West, Middle, East);
    Charge(w, West, 60f);
    w.Tick();
    PipeNetwork run = Run(w, West);
    float settled = run.State!.SettledPressure;

    Charge(w, West, 15f);
    run.TryConsumeGas(40f, w.Accessor);

    Assert.Equal(settled, run.State!.SettledPressure);
    Assert.NotEqual(settled, run.State!.Pressure, 3);
  }

  // Fails when the settled pressure is taken before the tick's leak loss.
  [Fact]
  public void The_settled_pressure_is_taken_after_the_leaks() {
    var w = new TestWorld();
    w.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    Add(w, West);
    Add(w, Middle, openUp: true);
    Add(w, East);
    PipeNetwork run = Run(w, West);
    run.RestoreState(
      new PipeNetworkState {
        Volume = 3 * IndustryValues.LitresPerPipe,
        MediumType = "Steam",
      }
    );

    w.Tick();

    Assert.Equal(
      run.State!.Volume / (3 * IndustryValues.LitresPerPipe),
      run.State!.SettledPressure,
      4
    );
    Assert.True(run.State!.SettledPressure < 1f);
  }

  #endregion

  #region Restore, merge, split

  // Fails when a restored run does not start settled at its saved pressure.
  [Fact]
  public void A_restored_run_starts_settled_at_its_pressure() {
    var w = NewWorld(West);
    PipeNetwork run = Run(w, West);

    run.RestoreState(
      new PipeNetworkState {
        Volume = 40f,
        MaxVolume = IndustryValues.LitresPerPipe,
        MediumType = "Steam",
        Pressure = 1.7f,
      }
    );

    Assert.Equal(1.7f, run.State!.SettledPressure);
  }

  // Fails when two gas runs merged keep either run's settled pressure.
  [Fact]
  public void Two_gas_runs_merged_settle_at_their_combined_pressure() {
    var w = NewWorld(West, East);
    Charge(w, West, 20f);
    Charge(w, East, 10f);

    Add(w, Middle);

    PipeNetwork run = Run(w, Middle);
    Assert.Equal(
      30f / (3 * IndustryValues.LitresPerPipe),
      run.State!.SettledPressure,
      4
    );
  }

  // Fails when a run that wins a merge over an incompatible medium keeps its settled pressure.
  [Fact]
  public void A_run_that_wins_a_merge_over_water_settles_at_its_new_pressure() {
    var w = NewWorld(West, East);
    Charge(w, West, 20f);
    Run(w, East).TryProduceLiquid(5f, 20f, 1f, w.Accessor);

    Add(w, Middle);

    PipeNetwork run = Run(w, Middle);
    Assert.Equal("Steam", run.State!.MediumType);
    Assert.Equal(
      20f / (3 * IndustryValues.LitresPerPipe),
      run.State!.SettledPressure,
      4
    );
  }

  // Fails when a split fragment does not start settled at its share's pressure.
  [Fact]
  public void A_split_fragment_starts_settled_at_its_pressure() {
    var w = NewWorld(West, Middle, East);
    Charge(w, West, 60f);
    w.Tick();
    Run(w, West).TryConsumeGas(30f, w.Accessor);

    float before = Run(w, West).State!.SettledPressure;

    w.RemoveNode(Middle);

    PipeNetworkState fragment = Run(w, West).State!;
    Assert.NotEqual(before, fragment.Pressure, 3);
    Assert.Equal(fragment.Pressure, fragment.SettledPressure, 4);
  }

  #endregion

  #region Supply

  /// <summary>Three sealed pipes brought to 2 atm.</summary>
  private static (TestWorld, PipeNetwork) Sealed() {
    var w = NewWorld(West, Middle, East);
    w.Place(West.WestCopy(), TestBlocks.Configure(new Block(), "game:rock", 9));
    w.Place(East.EastCopy(), TestBlocks.Configure(new Block(), "game:rock", 9));
    Feed(w, West, 2f);
    return (w, Run(w, West));
  }

  /// <summary>Brings the run at <paramref name="pos"/> to <paramref name="atm"/> of steam.</summary>
  private static void Feed(TestWorld w, BlockPos pos, float atm) {
    PipeNetwork run = Run(w, pos);
    run.TryProduceGas(
      atm * run.Nodes.Count * IndustryValues.LitresPerPipe
        - (run.State?.Volume ?? 0f),
      20f,
      "Steam",
      w.Accessor,
      maxOutputPressure: atm
    );
  }

  /// <summary>One second in <paramref name="order"/>: N the network tick, F a feed to
  /// <paramref name="atm"/>, D a draw of 30 L.</summary>
  private static void Second(TestWorld w, string order, float atm = 2f) {
    foreach (char slot in order)
      if (slot == 'N')
        w.Tick();
      else if (slot == 'F')
        Feed(w, West, atm);
      else
        Run(w, West).TryConsumeGas(30f, w.Accessor);
  }

  // Fails when the supply is told before two whole network seconds are known.
  [Fact]
  public void The_supply_of_a_new_run_is_unknown_for_three_network_ticks() {
    var (w, run) = Sealed();

    Assert.Null(run.State!.SupplyPressure);
    w.Tick();
    Assert.Null(run.State!.SupplyPressure);
    w.Tick();
    Assert.Null(run.State!.SupplyPressure);
    w.Tick();
    Assert.Equal(2f, run.State!.SupplyPressure!.Value, 4);
  }

  // Fails when a producer's refill is not taken (NoteFed) or the draw is not left out.
  [Theory]
  [InlineData("NFD")]
  [InlineData("NDF")]
  [InlineData("FND")]
  [InlineData("DNF")]
  [InlineData("FDN")]
  [InlineData("DFN")]
  public void The_supply_is_what_the_run_is_fed_to_in_every_order(string order) {
    var (w, run) = Sealed();

    for (int s = 0; s < 6; s++)
      Second(w, order);

    Assert.Equal(2f, run.State!.SupplyPressure!.Value, 4);
  }

  // Fails when the supply looks back one network second, or more than two.
  [Fact]
  public void The_supply_outlasts_one_second_without_a_producer_and_not_two() {
    var (w, run) = Sealed();
    for (int s = 0; s < 6; s++)
      Second(w, "DNF");

    Second(w, "DN");
    Assert.Equal(2f, run.State!.SupplyPressure!.Value, 4);
    Second(w, "DN");
    Assert.Equal(2f, run.State!.SupplyPressure!.Value, 4);
    Second(w, "DN");
    Assert.InRange(run.State!.SupplyPressure!.Value, 0.5f, 1.7f);
  }

  // Fails when a leaking run keeps the supply it had while it was shut (the IsLeaking arm of CloseTick).
  [Fact]
  public void A_run_opened_to_air_is_supplied_only_what_stands_in_it() {
    var (w, run) = Sealed();
    for (int s = 0; s < 4; s++)
      Second(w, "NF");

    w.Place(East.EastCopy(), w.Air);
    w.Tick();

    Assert.True(run.State!.SettledPressure < 2f);
    Assert.Equal(run.State!.SettledPressure, run.State!.SupplyPressure);
  }

  // Fails when a restored run is given a supply before its producers have ticked.
  [Fact]
  public void A_restored_runs_supply_is_unknown() {
    var (w, run) = Sealed();
    for (int s = 0; s < 4; s++)
      Second(w, "NF");
    PipeNetworkState saved = run.State!;
    Assert.NotNull(saved.SupplyPressure);

    run.RestoreState(saved);

    Assert.Null(run.State!.SupplyPressure);
    w.Tick();
    w.Tick();
    Assert.Null(run.State!.SupplyPressure);
  }

  // Fails when a merged run keeps the supply of one of its two halves.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_merged_runs_supply_is_unknown(bool water) {
    var w = NewWorld(West, East);
    for (int s = 0; s < 4; s++) {
      Feed(w, West, 1f);
      if (!water)
        Feed(w, East, 1f);
      w.Tick();
    }
    Assert.NotNull(Run(w, West).State!.SupplyPressure);
    if (water)
      Run(w, East).TryProduceLiquid(5f, 20f, 1f, w.Accessor);

    Add(w, Middle);

    Assert.Equal("Steam", Run(w, Middle).State!.MediumType);
    Assert.Null(Run(w, Middle).State!.SupplyPressure);
    w.Tick();
    w.Tick();
    Assert.Null(Run(w, Middle).State!.SupplyPressure);
  }

  // Fails when a split fragment keeps the supply of the run it was cut from.
  [Fact]
  public void A_split_fragments_supply_is_unknown() {
    var (w, run) = Sealed();
    for (int s = 0; s < 4; s++)
      Second(w, "NF");
    Assert.NotNull(run.State!.SupplyPressure);

    w.RemoveNode(Middle);

    Assert.Null(Run(w, West).State!.SupplyPressure);
    Assert.Null(Run(w, East).State!.SupplyPressure);
  }

  #endregion

  #region Stand-in blocks

  /// <summary>A pipe node with connectors east and west, and up when <see cref="OpenUp"/>; a
  /// connector with no node beyond it faces air.</summary>
  private sealed class LineNode : BlockNetworkNode {
    public bool OpenUp { get; init; }

    public override string NetworkType => "pipe";

    public override bool HasConnectorAt(BlockFacing face) =>
      face == BlockFacing.EAST
      || face == BlockFacing.WEST
      || (OpenUp && face == BlockFacing.UP);

    public static LineNode Of(bool openUp) =>
      TestBlocks.Configure(
        new LineNode { OpenUp = openUp },
        $"test:linenode-{(openUp ? "open" : "shut")}",
        openUp ? 2 : 1
      );
  }

  #endregion
}
