using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Covers the block info lines of a blower: <see cref="PipeReadout"/> and
/// <see cref="BlowerReadout"/>.</summary>
public class BlowerReadoutTests {
  private const float Ceiling = 1.05f;

  private sealed class Machine : BlockEntity {
    public int Dirty;

    public override void MarkDirty(
      bool redrawOnClient = false,
      IPlayer? skipPlayer = null
    ) => Dirty++;
  }

  private static Machine Owner() =>
    new() { Block = TestBlocks.Configure(new Block(), "test:machine", 1) };

  private static PipeNetworkState Air(
    float pressure = 1.02f,
    float flow = 100f,
    float held = 0f,
    float passed = 0f
  ) =>
    new() {
      MediumType = "Air",
      MaxVolume = 90f,
      Volume = 90f * pressure,
      Temperature = 20f,
      Pressure = pressure,
      FlowRate = flow,
      HeldPressure = held,
      PassedFlow = passed,
    };

  private static string Status(PipeNetworkState? main, float litres) {
    var dsc = new StringBuilder();
    BlowerReadout.Append(dsc, "test", main, litres, 0.5f, Ceiling);
    return dsc.ToString().Trim();
  }

  // Fails with the flow or the pressure left out of the blocked case, or either taken from the figure a pipe shows.
  [Theory]
  [InlineData(1.05f, 0f, 100f, "test:blower-info-blocked")]
  [InlineData(1.05f, 0.9f, 100f, "test:blower-info-blocked")]
  [InlineData(1.05f, 1.1f, 100f, "test:blower-info-blowing")]
  [InlineData(1.05f, 100f, 100f, "test:blower-info-blowing")]
  [InlineData(1.02f, 0f, 100f, "test:blower-info-blowing")]
  [InlineData(1.05f, 0f, 0f, "test:blower-info-idle")]
  [InlineData(0f, 0f, 100f, "test:blower-info-blowing")]
  public void A_blower_says_what_it_does(
    float held,
    float passed,
    float litres,
    string key
  ) =>
    Assert.StartsWith(
      key,
      Status(Air(1.05f, 100f - passed, held, passed), litres)
    );

  // Fails with the two ticks cut to one, or the flow and the pressure read as a pipe shows them.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void Two_blowers_on_a_shut_main_both_read_blocked(int blower) =>
    Assert.Equal(
      ["blowing", "blowing", "blowing", "blocked", "blocked"],
      new Line(shut: true).Run(seconds: 5, blower)
    );

  // Fails when a main that stood empty is held blocked by the stroke that fills it.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void Two_blowers_on_an_open_main_never_read_blocked(int blower) =>
    Assert.All(
      new Line(shut: false).Run(seconds: 20, blower),
      word => Assert.Equal("blowing", word)
    );

  // Fails when a tick that only moves the held pressure is not told to the pipes.
  [Fact]
  public void A_full_main_read_from_a_save_tells_its_pipes_it_is_held() {
    var line = new Line(shut: true);
    line.Main.RestoreState(Air(Ceiling, flow: 0f));

    line.World.Tick(3);

    var tree = new TreeAttribute();
    line.Pipe.ToTreeAttributes(tree);
    Assert.Equal(Ceiling, tree.GetFloat("held"), 3);
  }

  // Three cells of main, 90 L at 1 atm, and two blowers on it that push 300 L/s each at 300 and 700 ms of the second.
  private sealed class Line {
    public TestWorld World { get; } = new();
    public PipeNetwork Main { get; }
    public BlockEntityPipe Pipe { get; } = new();

    public Line(bool shut) {
      World.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
      for (int x = 0; x < 3; x++) {
        var pos = new BlockPos(x, 0, 0);
        World.Place(
          pos,
          TestBlocks.Configure(new LineNode(), "test:linenode", 1),
          x == 0 ? Pipe : null
        );
        World.AddNode(pos, "pipe");
      }
      World.Attach(Pipe);
      Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 10);
      World.Place(new BlockPos(-1, 0, 0), rock);
      if (shut)
        World.Place(new BlockPos(3, 0, 0), rock);
      Main = (PipeNetwork)World.NetworkAt(new BlockPos(0, 0, 0))!;
    }

    // The blower's word after each of its strokes, as its client reads it.
    public List<string> Run(int seconds, int blower) {
      var server = new PipeReadout(Owner());
      var words = new List<string>();
      for (int ms = 0; ms < seconds * 1000; ms += 200) {
        for (int i = 0; i < 2; i++)
          if (ms % 1000 == (i == 0 ? 200 : 600)) {
            BlastMain.Blow(
              Main,
              new BlockPos(i, 1, 0),
              new BlockPos(i, 0, 0),
              300f,
              1f,
              20f,
              Ceiling
            );
            if (i != blower)
              continue;
            server.Read(Main.State);
            var tree = new TreeAttribute();
            server.ToTree(tree);
            var client = new PipeReadout(Owner());
            client.FromTree(tree);
            words.Add(
              Status(client.Shown, 300f)
                .Replace("test:blower-info-", "")
                .Split(' ')[0]
            );
          }
        World.Networks.ListenerTick(World.Accessor, 0.2f);
      }
      return words;
    }
  }

  private sealed class LineNode : BlockNetworkNode {
    public override string NetworkType => "pipe";

    public override bool HasConnectorAt(BlockFacing face) =>
      face == BlockFacing.EAST || face == BlockFacing.WEST;
  }

  [Fact]
  public void A_blower_with_no_main_blows() =>
    Assert.StartsWith("test:blower-info-blowing", Status(null, 100f));

  // Fails with a field left out of the tree.
  [Fact]
  public void The_run_read_reaches_the_other_side_of_the_tree() {
    var server = new PipeReadout(Owner());
    PipeNetworkState run = Air(held: 1.01f, passed: 7f);
    run.OpeningsCount = 2;
    server.Read(run);
    var tree = new TreeAttribute();
    server.ToTree(tree);
    var client = new PipeReadout(Owner());

    client.FromTree(tree);

    PipeNetworkState shown = client.Shown!;
    Assert.Equal(
      (run.MediumType, run.Volume, run.MaxVolume, run.Temperature),
      (shown.MediumType, shown.Volume, shown.MaxVolume, shown.Temperature)
    );
    Assert.Equal(
      (run.Pressure, run.FlowRate, run.OpeningsCount),
      (shown.Pressure, shown.FlowRate, shown.OpeningsCount)
    );
    Assert.Equal((1.01f, 7f), (shown.HeldPressure, shown.PassedFlow));
    client.FromTree(new TreeAttribute());
    Assert.Null(client.Shown);
  }

  // Fails with every read marking the machine dirty, or none, or one of the figures the blower's line reads left out.
  [Fact]
  public void A_read_syncs_only_what_reads_otherwise() {
    Machine owner = Owner();
    var readout = new PipeReadout(owner);

    readout.Read(null);
    Assert.Equal(0, owner.Dirty);
    readout.Read(Air());
    readout.Read(Air());
    Assert.Equal(1, owner.Dirty);
    readout.Read(Air(pressure: 1.05f));
    Assert.Equal(2, owner.Dirty);
    readout.Read(Air(pressure: 1.05f, held: 1.05f));
    Assert.Equal(3, owner.Dirty);
    readout.Read(Air(pressure: 1.05f, held: 1.05f, passed: 9f));
    Assert.Equal(4, owner.Dirty);
    readout.Read(null);
    Assert.Equal(5, owner.Dirty);
    Assert.Null(readout.Shown);
  }

  // Fails with the leak, the medium, the pressure or the empty line dropped.
  [Fact]
  public void The_lines_are_the_pipes() {
    static string Lines(PipeNetworkState? run) {
      var dsc = new StringBuilder();
      PipeReadout.Append(Owner(), dsc, run);
      return dsc.ToString();
    }
    PipeNetworkState open = Air();
    open.OpeningsCount = 1;

    Assert.DoesNotContain("pipe-info-leaking", Lines(Air()));
    Assert.Contains("pipe-info-leaking", Lines(open));
    Assert.Contains("pipe-info-medium", Lines(Air()));
    Assert.Contains("pipe-info-pressure", Lines(Air()));
    Assert.Equal("exlib:pipe-info-empty", Lines(null).Trim());
    Assert.Equal(
      "exlib:pipe-info-empty",
      Lines(new PipeNetworkState { MediumType = "" }).Trim()
    );
  }
}
