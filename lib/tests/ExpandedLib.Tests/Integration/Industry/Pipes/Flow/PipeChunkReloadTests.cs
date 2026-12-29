using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A pipe run over a chunk edge, one half of which unloads and loads again: five cells in each chunk,
/// stone at both ends.</summary>
public class PipeChunkReloadTests {
  private const int Half = 5;

  private static BlockPos Cell(int x) =>
    new(GlobalConstants.ChunkSize + x, 0, 0);

  private static IEnumerable<int> West => Enumerable.Range(-Half, Half);
  private static IEnumerable<int> East => Enumerable.Range(0, Half);

  private static TestWorld World() {
    var w = new TestWorld();
    TestLang.Init();
    w.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var stone = TestBlocks.Configure(new Block(), "test:stone", 99);
    stone.SideSolid = new SmallBoolArray(1 << 1 | 1 << 3);
    w.Place(Cell(-Half - 1), stone);
    w.Place(Cell(Half), stone);
    return w;
  }

  // Puts the pipes at `cells`, each read from its tree of `saved` before any is initialized.
  private static void Load(
    TestWorld w,
    IEnumerable<int> cells,
    IReadOnlyDictionary<int, TreeAttribute>? saved = null,
    bool tickBetween = false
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
    var pipes = new List<BlockEntityPipe>();
    foreach (int x in cells) {
      var pipe = new BlockEntityPipe();
      w.Place(Cell(x), block, pipe);
      if (saved != null)
        pipe.FromTreeAttributes(saved[x], w.World);
      pipes.Add(pipe);
    }
    foreach (var pipe in pipes) {
      w.Initialize(pipe);
      if (tickBetween)
        w.Tick();
    }
  }

  private static PipeNetwork Run(TestWorld w, int x) =>
    Assert.IsType<PipeNetwork>(w.NetworkAt(Cell(x)));

  private static TestWorld Filled(float litres = 200f) {
    var w = World();
    Load(w, West.Concat(East));
    Run(w, 0)
      .RestoreState(
        new PipeNetworkState {
          Volume = litres,
          MaxVolume = 300f,
          Temperature = 120f,
          MediumType = "Steam",
        }
      );
    w.Tick();
    Run(w, 0).BroadcastUpdate(w.Accessor);
    Assert.Equal(litres, Run(w, 0).State!.Volume, 3);
    return w;
  }

  private static Dictionary<int, TreeAttribute> Saved(TestWorld w) =>
    West.Concat(East)
      .ToDictionary(
        x => x,
        x => {
          var tree = new TreeAttribute();
          w.GetBlockEntity(Cell(x))!.ToTreeAttributes(tree);
          return tree;
        }
      );

  private static void Draw(TestWorld w, float litres) {
    float drawn = 0f;
    for (int i = 0; i < 100 && drawn < litres; i++)
      drawn += Run(w, -1).TryConsumeGas(litres - drawn, w.Accessor);
    Assert.Equal(litres, drawn, 3);
  }

  // Fails when a returning cell restores its save into the run that stood on without it.
  [Fact]
  public void Steam_drawn_while_the_far_half_is_away_stays_drawn() {
    var w = Filled();
    w.UnloadChunkAt(Cell(0), unloadEntities: true);
    Draw(w, 150f);

    w.LoadChunkAt(Cell(0));

    Assert.Equal(50f, Run(w, 0).State!.Volume, 3);
    Assert.Same(Run(w, -1), Run(w, 0));
    foreach (int x in East)
      Assert.Equal(
        50f,
        Assert.IsType<BlockEntityPipe>(w.GetBlockEntity(Cell(x))).Volume,
        3
      );
    w.Tick();
    Assert.Equal(50f, Run(w, 0).State!.Volume, 3);
  }

  // Fails when a returning cell restores its save into the run that stood on without it.
  [Fact]
  public void Steam_gained_while_the_far_half_is_away_is_kept() {
    var w = Filled(100f);
    w.UnloadChunkAt(Cell(0), unloadEntities: true);
    float gained = Run(w, -1)
      .ProduceGasMeasured(80f, 120f, "Steam", w.Accessor, 1f);
    Assert.True(gained > 0f);

    w.LoadChunkAt(Cell(0));

    Assert.Equal(100f + gained, Run(w, 0).State!.Volume, 3);
  }

  // Fails when a run that holds nothing is taken for one that was never restored.
  [Fact]
  public void A_run_drained_dry_while_the_far_half_is_away_stays_dry() {
    var w = Filled();
    w.UnloadChunkAt(Cell(0), unloadEntities: true);
    Draw(w, 200f);
    w.Tick(6);
    Assert.Null(Run(w, 0).State);

    w.LoadChunkAt(Cell(0));
    w.Tick();

    Assert.Null(Run(w, 0).State);
    var saved = new TreeAttribute();
    w.GetBlockEntity(Cell(0))!.ToTreeAttributes(saved);
    Assert.False(saved.HasAttribute("vol"));
  }

  // Fails when the run that keeps its contents with every cell away takes the older save of the first back.
  [Fact]
  public void A_run_wholly_away_comes_back_with_what_it_last_held() {
    var w = Filled();
    w.UnloadChunkAt(Cell(0), unloadEntities: true);
    Draw(w, 150f);
    w.UnloadChunkAt(Cell(-1), unloadEntities: true);

    w.LoadChunkAt(Cell(-1));
    w.LoadChunkAt(Cell(0));

    Assert.Equal(50f, Run(w, 0).State!.Volume, 3);
  }

  // Fails when the second half brings the whole saved run, or nothing: the first half held 100 of 200 L.
  [Theory]
  [InlineData(false, false, 0f, 200f)]
  [InlineData(false, false, 60f, 140f)]
  [InlineData(true, false, 60f, 140f)]
  [InlineData(false, true, 60f, 140f)]
  [InlineData(true, true, 60f, 140f)]
  [InlineData(false, false, 100f, 100f)]
  [InlineData(true, false, 100f, 100f)]
  public void Halves_of_a_saved_run_loading_apart_each_bring_their_share(
    bool farEndFirst,
    bool tickBetweenCells,
    float drawn,
    float expected
  ) {
    var saved = Saved(Filled());
    var w = World();
    w.UnloadChunkAt(Cell(0));
    Load(w, West, saved);
    w.Tick();
    Assert.Equal(100f, Run(w, -1).State!.Volume, 3);
    Draw(w, drawn);
    if (drawn == 100f) {
      w.Tick(6);
      Assert.Null(Run(w, -1).State);
    }

    w.LoadChunkAt(Cell(0));
    Load(w, farEndFirst ? East.Reverse() : East, saved, tickBetweenCells);
    w.Tick();

    Assert.Same(Run(w, -1), Run(w, 0));
    Assert.Equal(expected, Run(w, 0).State!.Volume, 2);
  }

  // Fails when a run drained dry takes the whole save of a half that loaded apart and meets it later.
  [Fact]
  public void A_dry_half_meeting_a_loading_half_adds_nothing() {
    var saved = Saved(Filled());
    var w = World();
    w.UnloadChunkAt(Cell(0));
    Load(w, West, saved);
    w.Tick();
    Draw(w, 100f);
    w.Tick(6);
    Assert.Null(Run(w, -1).State);

    w.LoadChunkAt(Cell(0));
    Load(w, [4, 3, 2, 1], saved);
    Load(w, [0]);
    w.Tick();

    Assert.Equal(80f, Run(w, 0).State!.Volume, 2);
  }

  // Fails when two halves read before the first tick add up.
  [Fact]
  public void Halves_loading_before_the_first_tick_hold_the_saved_run_once() {
    var saved = Saved(Filled());
    var w = World();
    Load(w, West.Concat(East.Reverse()), saved);
    w.Tick();

    Assert.Equal(200f, Run(w, 0).State!.Volume, 3);
  }
}
