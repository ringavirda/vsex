using ExpandedLib.Blocks;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A tree read by a pipe that already stands in its run, as a pasted pipe reads its own.</summary>
public class PipeLateReadTests {
  private static readonly BlockPos At = new(0, 0, 0);

  private sealed class BrokenPipe : BlockEntityPipe {
    public override bool IsConnectionBroken() => true;
  }

  // Severed until its tree reads it open, as a valve is.
  private sealed class GatePipe : BlockEntityPipe {
    public bool Open;

    public override bool IsConnectionBroken() => !Open;

    protected override void DeclareState(ExBlockState state) =>
      state.Bool("open", () => Open, v => Open = v);
  }

  private static (TestWorld world, BlockEntityPipe pipe) Standing(
    BlockEntityPipe? pipe = null
  ) {
    var w = World();
    pipe ??= new BlockEntityPipe();
    Stand(w, At, pipe);
    return (w, pipe);
  }

  private static TestWorld World() {
    var w = new TestWorld();
    TestLang.Init();
    w.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    return w;
  }

  private static BlockEntityPipe Stand(
    TestWorld w,
    BlockPos at,
    BlockEntityPipe? pipe = null
  ) {
    var block = TestBlocks.Configure(
      new BlockPipe(),
      "test:pipe-cast-straight-we",
      98,
      ("type", "straight"),
      ("tier", "cast"),
      ("orientation", "we")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("we");
    pipe ??= new BlockEntityPipe();
    w.Place(at, block, pipe);
    w.Initialize(pipe);
    return pipe;
  }

  private static BlockPos X(int x) => new(x, 0, 0);

  // Stone at both ends of cells 0 to last, so the run has no open end.
  private static void Cap(TestWorld w, int last) {
    var stone = TestBlocks.Configure(new Block(), "test:stone", 99);
    stone.SideSolid = new SmallBoolArray(1 << 1 | 1 << 3);
    w.Place(X(-1), stone);
    w.Place(X(last + 1), stone);
  }

  private static TreeAttribute Saved(
    BlockEntityPipe pipe,
    float volume,
    float max
  ) {
    var tree = Saved(pipe, volume);
    tree.SetFloat("max", max);
    return tree;
  }

  private static TreeAttribute Saved(BlockEntityPipe pipe, float volume) {
    var tree = new TreeAttribute();
    pipe.ToTreeAttributes(tree);
    tree.SetFloat("vol", volume);
    tree.SetFloat("max", 30f);
    tree.SetString("medium", "Steam");
    return tree;
  }

  private static PipeNetworkState? Run(TestWorld world) =>
    Assert.IsType<PipeNetwork>(world.NetworkAt(At)).State;

  // Fails when a tree read after the join is left out of the run.
  [Fact]
  public void An_empty_run_takes_the_gas_of_a_tree_read_after_the_join() {
    var (w, pipe) = Standing();

    pipe.FromTreeAttributes(Saved(pipe, 20f), w.World);

    Assert.Equal(20f, Run(w)!.Volume);
    Assert.Equal("Steam", Run(w)!.MediumType);
  }

  // Fails when the read overwrites a run that holds gas.
  [Fact]
  public void A_run_holding_gas_keeps_it() {
    var (w, pipe) = Standing();
    pipe.FromTreeAttributes(Saved(pipe, 20f), w.World);

    pipe.FromTreeAttributes(Saved(pipe, 5f), w.World);

    Assert.Equal(20f, Run(w)!.Volume);
  }

  // Fails when a cell that severs its run restores a pool into it.
  [Fact]
  public void A_cell_with_a_broken_connection_restores_nothing() {
    var (w, pipe) = Standing(new BrokenPipe());

    pipe.FromTreeAttributes(Saved(pipe, 20f), w.World);

    Assert.Null(Run(w));
  }

  // Fails when a restored pool is left at the whole run's volume, is cut again on a later tick, or is
  // cut without a broadcast.
  [Fact]
  public void A_copied_part_of_a_run_holds_its_share() {
    var w = World();
    Cap(w, 2);
    var first = Stand(w, X(0));
    Stand(w, X(1));
    Stand(w, X(2));

    var tree = Saved(first, 600f, 600f);
    tree.SetFloat("pressure", 1f);

    first.FromTreeAttributes(tree, w.World);
    w.Tick();

    Assert.Equal(90f, Run(w)!.Volume, 3);
    Assert.Equal(90f, first.MaxVolume);
    w.Tick();
    Assert.Equal(90f, Run(w)!.Volume, 3);
  }

  // Fails when two restored copies of one pool add up.
  [Fact]
  public void Restored_parts_that_join_hold_one_pool() {
    var w = World();
    Cap(w, 2);
    var west = Stand(w, X(0));
    var east = Stand(w, X(2));
    west.FromTreeAttributes(Saved(west, 90f, 90f), w.World);
    east.FromTreeAttributes(Saved(east, 90f, 90f), w.World);

    Stand(w, X(1));
    w.Tick();

    Assert.Equal(90f, Run(w)!.Volume, 3);
  }

  // Fails when a restored pool joins a live one at the whole saved volume.
  [Theory]
  [InlineData(0, 2)]
  [InlineData(2, 0)]
  public void A_restored_part_is_sized_before_it_joins_a_live_run(
    int liveAt,
    int restoredAt
  ) {
    var w = World();
    Cap(w, 2);
    var live = Stand(w, X(liveAt));
    live.FromTreeAttributes(Saved(live, 20f, 30f), w.World);
    Assert
      .IsType<PipeNetwork>(w.NetworkAt(X(liveAt)))
      .TryProduceGas(1f, 20f, "Steam", w.Accessor, 2f);
    w.Tick();
    var restored = Stand(w, X(restoredAt));
    float held = Assert
      .IsType<PipeNetwork>(w.NetworkAt(X(liveAt)))
      .State!.Volume;
    restored.FromTreeAttributes(Saved(restored, 600f, 600f), w.World);

    Stand(w, X(1));
    float joined = Run(w)!.Volume;

    Assert.InRange(joined, held + 30f, held + 60f);
  }

  // Fails when a cell the read opens stays severed, or restores before it joins again.
  [Fact]
  public void A_cell_a_late_read_opens_joins_its_run_and_fills_it() {
    var w = World();
    var west = Stand(w, X(0));
    var gate = (GatePipe)Stand(w, X(1), new GatePipe());
    Stand(w, X(2));
    var tree = Saved(gate, 80f, 90f);
    tree.SetBool("open", true);

    gate.FromTreeAttributes(tree, w.World);

    Assert.Same(w.NetworkAt(X(0)), w.NetworkAt(X(2)));
    Assert.Equal(
      80f,
      Assert.IsType<PipeNetwork>(w.NetworkAt(X(0))).State!.Volume
    );
  }

  // Fails when a cell the read closes stays in its run.
  [Fact]
  public void A_cell_a_late_read_closes_severs_its_run() {
    var w = World();
    Stand(w, X(0));
    var gate = (GatePipe)Stand(w, X(1), new GatePipe { Open = true });
    Stand(w, X(2));
    var tree = Saved(gate, 80f, 90f);
    tree.SetBool("open", false);

    gate.FromTreeAttributes(tree, w.World);

    Assert.NotSame(w.NetworkAt(X(0)), w.NetworkAt(X(2)));
  }
}
