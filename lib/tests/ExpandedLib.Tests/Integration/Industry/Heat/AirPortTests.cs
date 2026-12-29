using System;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Covers <see cref="AirPort"/>. A main is an east-west line of three stand-in nodes shut at both ends by
/// rock; the machines stand above it.</summary>
public class AirPortTests {
  #region Fixtures

  private const float CeilingAtm = 1.2f;

  private static readonly BlockPos West = new(0, 0, 0);
  private static readonly BlockPos Middle = new(1, 0, 0);
  private static readonly BlockPos East = new(2, 0, 0);
  private static readonly BlockPos Nowhere = new(0, 0, 9);
  private static readonly BlockPos Blower = new(0, 1, 0);

  private sealed class Host : BlockEntity;

  internal sealed class Scene {
    public readonly TestWorld World = new();
    private long _ms;

    public Scene() {
      World.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
      Lay(0);
    }

    public PipeNetwork Lay(int z, BlockEntityPipe? westPipe = null) {
      for (int x = 0; x < 3; x++) {
        var pos = new BlockPos(x, 0, z);
        BlockEntityPipe? be = x == 0 ? westPipe : null;
        if (be != null)
          be.Pos = pos;
        World.Place(pos, LineNode.Shut(), be);
        World.AddNode(pos, "pipe");
      }
      Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 10);
      World.Place(new BlockPos(-1, 0, z), rock);
      World.Place(new BlockPos(3, 0, z), rock);
      return Main(z);
    }

    public PipeNetwork Main(int z = 0) =>
      Assert.IsType<PipeNetwork>(World.NetworkAt(new BlockPos(0, 0, z)));

    public AirPort Port(int x) {
      var host = new Host { Pos = new BlockPos(x, 2, 0) };
      World.Attach(host);
      return new AirPort(host);
    }

    // One second passes and the blower offers the litres on the main.
    public void Second(
      float litres,
      int z = 0,
      float temperature = 20f,
      string medium = "Air"
    ) {
      _ms += 1000;
      World.World.ElapsedMilliseconds.Returns(_ms);
      Offer(litres, z, temperature, medium);
    }

    public void Offer(
      float litres,
      int z = 0,
      float temperature = 20f,
      string medium = "Air"
    ) {
      PipeNetwork net = Main(z);
      double before = net.OfferedTotalLitres;
      for (float left = litres; left > 0f; left -= 50f)
        net.TryProduceGas(
          Math.Min(left, 50f),
          temperature,
          medium,
          World.Accessor,
          maxOutputPressure: CeilingAtm
        );
      BlastMain.RecordOffer(
        net,
        Blower,
        new BlockPos(0, 0, z),
        (float)(net.OfferedTotalLitres - before),
        1f,
        _ms
      );
    }
  }

  #endregion

  // Fails with the line resistance not scaled by the cells off the main (both take 150).
  [Fact]
  public void Two_ports_share_a_main_by_their_resistances() {
    var scene = new Scene();
    AirPort near = scene.Port(0);
    AirPort half = scene.Port(1);
    AirTaken a = default,
      b = default;

    for (int i = 0; i < 4; i++) {
      scene.Second(300f);
      a = near.Take([West], 20f, 1f);
      b = half.Take([East, Nowhere], 20f, 1f);
    }

    Assert.Equal(200f, a.Litres, 0.5f);
    Assert.Equal(100f, b.Litres, 0.5f);
    Assert.Equal(1, b.CellsFed);
    Assert.Equal(2, BlastMain.ConsumerCount(scene.Main()));
  }

  // Fails with the accounting not carried to the next read (the stroke is never read: the pool's excess only).
  [Fact]
  public void A_stroke_is_read_once() {
    var scene = new Scene();
    AirPort port = scene.Port(0);
    scene.Second(50f);
    scene.Second(0f);
    port.Take([West], 20f, 1f);

    scene.Second(300f);
    scene.Second(0f);
    float stroke = port.Take([West], 20f, 2f).Litres;
    scene.Second(0f);
    float after = port.Take([West], 20f, 1f).Litres;

    Assert.Equal(300f, stroke, 0.5f);
    Assert.InRange(after, 0f, 30f);
  }

  // Fails with a fed main's temperature maxed against 0, or the colder of two mains kept.
  [Fact]
  public void The_air_is_as_warm_as_the_warmest_main_that_feeds() {
    var scene = new Scene();
    scene.Lay(4);
    AirPort port = scene.Port(0);
    BlockPos[] cells = [West, East, new(0, 0, 4)];
    AirTaken taken = default;

    for (int i = 0; i < 3; i++) {
      scene.Second(100f, temperature: -10f);
      scene.Offer(100f, 4, -5f);
      taken = port.Take(cells, 20f, 1f);
    }

    Assert.Equal(3, taken.CellsFed);
    Assert.Equal(-5f, taken.Temperature, 0.01f);
    Assert.Equal(200f, taken.Litres, 1f);
  }

  // Fails with a lone cold main reported at 0.
  [Fact]
  public void A_cold_main_reads_below_zero() {
    var scene = new Scene();
    AirPort port = scene.Port(0);
    AirTaken taken = default;

    for (int i = 0; i < 3; i++) {
      scene.Second(100f, temperature: -10f);
      taken = port.Take([West, East], 20f, 1f);
    }

    Assert.Equal(2, taken.CellsFed);
    Assert.Equal(-10f, taken.Temperature, 0.01f);
  }

  // Fails with the main's state read over the pipe at the cell.
  [Fact]
  public void The_pipe_at_the_cell_states_the_air() {
    var scene = new Scene();
    var pipe = new BlockEntityPipe();
    scene.Lay(4, pipe);
    AirPort port = scene.Port(0);
    AirTaken taken = default;

    for (int i = 0; i < 3; i++) {
      scene.Second(100f, 4);
      ReflectionHelpers.SetProperty(pipe, nameof(pipe.Medium), "Air");
      ReflectionHelpers.SetProperty(pipe, nameof(pipe.Temperature), 60f);
      taken = port.Take([new BlockPos(0, 0, 4)], 20f, 1f);
    }

    Assert.Equal(60f, taken.Temperature, 0.01f);
  }

  // Fails with the medium not asked.
  [Fact]
  public void A_main_without_air_is_passed_over() {
    var scene = new Scene();
    AirPort port = scene.Port(0);
    scene.Second(100f, medium: "Exhaust");

    AirTaken taken = port.Take([West], 20f, 1f);

    Assert.Equal(default, taken);
    Assert.Equal(0, BlastMain.ConsumerCount(scene.Main()));
  }

  // Fails with no withdrawal at no resistance.
  [Theory]
  [InlineData(0f)]
  [InlineData(-1f)]
  public void No_resistance_withdraws(float k) {
    var scene = new Scene();
    AirPort port = scene.Port(0);
    scene.Second(100f);
    port.Take([West], 20f, 1f);
    Assert.Equal(1, BlastMain.ConsumerCount(scene.Main()));

    AirTaken taken = port.Take([West], k, 1f);

    Assert.Equal(default, taken);
    Assert.Equal(0, BlastMain.ConsumerCount(scene.Main()));
  }

  // Fails when Close withdraws nothing, or keeps what it accounted (the shut time's stroke is read).
  [Fact]
  public void Close_leaves_the_main_and_reads_it_anew() {
    var scene = new Scene();
    AirPort port = scene.Port(0);
    scene.Second(100f);
    port.Take([West], 20f, 1f);

    port.Close();

    Assert.Equal(0, BlastMain.ConsumerCount(scene.Main()));
    scene.Second(300f);
    scene.Second(0f);
    Assert.InRange(port.Take([West], 20f, 1f).Litres, 0f, 30f);
  }

  private sealed class LineNode : BlockNetworkNode {
    public override string NetworkType => "pipe";

    public override bool HasConnectorAt(BlockFacing face) =>
      face == BlockFacing.EAST || face == BlockFacing.WEST;

    public static LineNode Shut() =>
      TestBlocks.Configure(new LineNode(), "test:linenode-shut", 1);
  }
}
