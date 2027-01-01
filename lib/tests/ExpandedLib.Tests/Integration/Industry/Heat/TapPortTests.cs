using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The pour, plug, stream and tree keys of a <see cref="TapPort"/> over a sink of another mod.</summary>
public class TapPortTests {
  #region Fixtures

  private const string Iron = "game:ingot-iron";

  private sealed class Sink : BlockEntity, ILiquidMetalSink {
    public int Room = 30;
    public int Received;
    public int Overs;
    public bool Refuses;

    public bool CanReceiveAny => Room > 0;

    public bool CanReceive(ItemStack key) => !Refuses && Room > 0;

    public void BeginFill(Vec3d hitPosition) { }

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) {
      int accepted = System.Math.Min(amount, Room);
      Room -= accepted;
      Received += accepted;
      amount -= accepted;
    }

    public void OnPourOver() => Overs++;
  }

  private sealed class Rig {
    public readonly TestWorld World = new();
    public readonly BlockEntity Host = new Sink { Pos = new(0, 5, 0) };
    public readonly BlockPos Under = new(1, 4, 0);
    public BlockPos? Spout;
    public Sink? Sink = new();
    public readonly TapPort Port;
    public int Spilled;

    public Rig(
      bool spills = false,
      float? level = null,
      bool redraws = false,
      bool unasked = false
    ) {
      World.RegisterItem(Iron, 1500f);
      World.Place(
        Host.Pos,
        TestBlocks.Configure(new Block(), "kit:tap", 11),
        Host
      );
      World.Attach(Host);
      Spout = Under;
      Port = new TapPort(Host, () => Spout, _ => Sink) {
        Spills = () => spills,
        Floor = (_, metal, _) => Spilled = metal.StackSize - 1,
        SinkLevel = _ => level,
        RedrawOnPlug = redraws,
        SkipsCanReceive = _ => unasked,
      };
    }

    public ItemStack Metal(int units) =>
      new(World.World.GetItem(new AssetLocation(Iron)), units);
  }

  #endregion

  // Fails with a plugged tap pouring.
  [Fact]
  public void A_new_port_is_plugged_and_pours_nothing() {
    var rig = new Rig();

    Assert.True(rig.Port.IsPlugged);
    Assert.Equal(0, rig.Port.TryPour(rig.Metal(10), 1500f));
    Assert.Equal(0, rig.Sink!.Received);
    Assert.False(rig.Port.Pouring);
  }

  // Fails with the sink not poured into, or told the pour is over when it took nothing.
  [Fact]
  public void A_sink_under_the_spout_fills_until_it_refuses() {
    var rig = new Rig(spills: true);
    rig.Port.SetPlugged(false);

    Assert.Equal(30, rig.Port.TryPour(rig.Metal(40), 1500f));
    Assert.True(rig.Port.Pouring);
    Assert.Equal(30, rig.Sink!.Received);
    Assert.Equal(1, rig.Sink.Overs);

    Assert.Equal(0, rig.Port.TryPour(rig.Metal(10), 1500f));
    Assert.False(rig.Port.Pouring);
    Assert.Equal(1, rig.Sink.Overs);
    Assert.Equal(0, rig.Spilled);
  }

  // Fails with a sink's CanReceive not asked, or asked of a sink the port is told to skip.
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 10)]
  public void A_sink_that_cannot_receive_is_handed_nothing_unless_skipped(
    bool unasked,
    int units
  ) {
    var rig = new Rig(spills: true, unasked: unasked);
    rig.Sink!.Refuses = true;
    rig.Port.SetPlugged(false);

    Assert.Equal(units, rig.Port.TryPour(rig.Metal(10), 1500f));
    Assert.Equal(units, rig.Sink.Received);
    Assert.Equal(0, rig.Spilled);
  }

  // Fails with the opener not saved, or kept when the hole is stopped or already open (mutants: openedBy not declared;
  // OpenedByUid set whatever the plug, or before the plug is compared).
  [Fact]
  public void An_open_hole_keeps_who_opened_it_over_a_save() {
    var rig = new Rig();
    rig.Port.SetPlugged(false, "opener");
    rig.Port.SetPlugged(false, "other");
    var state = new ExBlockState();
    rig.Port.Declare(state, "slag");
    var tree = new TreeAttribute();
    state.ToTree(tree);

    var back = new Rig();
    var read = new ExBlockState();
    back.Port.Declare(read, "slag");
    read.FromTree(tree, back.World.World);
    Assert.Equal("opener", back.Port.OpenedByUid);

    back.Port.SetPlugged(true, "opener");
    Assert.Equal("", back.Port.OpenedByUid);
  }

  // Fails with the floor asked by a hole that does not spill, or with its units not returned.
  [Theory]
  [InlineData(true, 9)]
  [InlineData(false, 0)]
  public void Only_a_spilling_hole_lets_metal_fall(bool spills, int units) {
    var rig = new Rig(spills) { Sink = null };
    rig.Port.SetPlugged(false);

    Assert.Equal(units, rig.Port.TryPour(rig.Metal(10), 1500f));
    Assert.Equal(units, rig.Spilled);
  }

  // Fails with a spout that names no cell taking metal.
  [Fact]
  public void A_tap_with_no_spout_cell_takes_nothing() {
    var rig = new Rig(spills: true);
    rig.Spout = null;
    rig.Port.SetPlugged(false);

    Assert.Equal(0, rig.Port.TryPour(rig.Metal(10), 1500f));
    Assert.Equal(0, rig.Port.TryPour(null, 1500f));
    Assert.Null(rig.Port.StreamFoot);
  }

  // Fails with plugging left pouring, or the stale limit not held.
  [Fact]
  public void The_pour_ends_on_the_plug_and_on_a_silent_source() {
    var rig = new Rig();
    rig.Port.SetPlugged(false);
    rig.Port.TryPour(rig.Metal(5), 1500f);

    rig.World.AdvanceBlockEntityTime(3000);
    rig.Port.EndStalePour();
    Assert.True(rig.Port.Pouring);

    rig.World.AdvanceBlockEntityTime(100);
    rig.Port.EndStalePour();
    Assert.False(rig.Port.Pouring);

    rig.Port.TryPour(rig.Metal(5), 1500f);
    rig.Port.SetPlugged(true);
    Assert.False(rig.Port.Pouring);
  }

  // Fails with the redraw asked whatever the host says, or never.
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void The_plug_redraws_only_a_host_that_asks(bool redraws, int draws) {
    var rig = new Rig(redraws: redraws);
    IBlockAccessor blocks = rig.World.World.BlockAccessor;
    blocks.ClearReceivedCalls();

    rig.Port.SetPlugged(false);
    rig.Port.SetPlugged(false);

    blocks.Received(draws).MarkBlockDirty(rig.Host.Pos, Arg.Any<IPlayer>());
  }

  // Fails with the level read in the hole's cell unshifted, or the floor drawn for a hole that does not spill.
  [Fact]
  public void The_stream_foot_is_the_sinks_level_or_the_floor() {
    var level = new Rig(level: 6f);
    Assert.Equal(-10f, level.Port.StreamFoot);

    foreach (bool spills in new[] { true, false }) {
      var floor = new Rig(spills);
      floor.World.Place(
        floor.Under.DownCopy(2),
        TestBlocks.Configure(new Block(), "kit:floor", 12)
      );

      Assert.Equal(spills ? -32f : null, floor.Port.StreamFoot);
    }
  }

  // Fails with the prefix's letter not raised, or the plug not saved.
  [Theory]
  [InlineData("", "plugged", "streamPouring", "streamMetal")]
  [InlineData("iron", "ironPlugged", "ironStreamPouring", "ironStreamMetal")]
  [InlineData("slag", "slagPlugged", "slagStreamPouring", "slagStreamMetal")]
  public void State_is_saved_under_its_keys(
    string prefix,
    string plugged,
    string pouring,
    string metal
  ) {
    var rig = new Rig();
    var state = new ExBlockState();
    rig.Port.Declare(state, prefix);
    var saved = new TreeAttribute();
    saved.SetBool(plugged, false);
    saved.SetBool(pouring, true);
    saved.SetString(metal, Iron);

    state.FromTree(saved, rig.World.World);
    Assert.False(rig.Port.IsPlugged);
    Assert.True(rig.Port.Pouring);

    var written = new TreeAttribute();
    state.ToTree(written);
    Assert.False(written.GetBool(plugged, true));
    Assert.Equal(Iron, written.GetString(metal));

    state.FromTree(new TreeAttribute(), rig.World.World);
    Assert.True(rig.Port.IsPlugged);
  }
}
