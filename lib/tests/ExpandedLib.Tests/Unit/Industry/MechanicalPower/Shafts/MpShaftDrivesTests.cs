using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// Covers how the drives of an "mpshaft" run share its load: <see cref="MpShaftStore.Drives"/>.
/// </summary>
public class MpShaftDrivesTests {
  private static NodeKey Key(int index) =>
    NodeKey.Centre(new BlockPos(index, 0, 0));

  private static void Drive(
    MpShaftStore store,
    int node,
    float torqueNm,
    float mostNm,
    int sense = 1
  ) {
    store.SetDrive(node, torqueNm, sense: sense);
    store.SetDriveMost(node, mostNm, sense);
  }

  // Fails when the load is read at the group's speed and not the node's own, or is split evenly.
  [Fact]
  public void Drives_ReadsAcrossARatioAtTheNodesOwnSpeed() {
    var store = new MpShaftStore();
    int slow = store.AddNode(Key(0), store.AddGroup(), 5f, 0f);
    int fast = store.AddNode(Key(1), store.AddGroup(), 5f, 0f);
    Assert.True(store.TryAddEdge(slow, fast, 0.5f, 1));
    Assert.Equal(2f, store.RatioOf(fast) / store.RatioOf(slow), 5);
    Drive(store, slow, 300f, 500f);
    Drive(store, fast, 50f, 100f);
    store.SetLoad(slow, 200f);

    Assert.Equal(new MpDriveShare(1, 0, 150f, 200f, 700f), store.Drives(slow));
    Assert.Equal(new MpDriveShare(1, 0, 25f, 100f, 350f), store.Drives(fast));
  }

  // Fails when a drive that pushes the other way counts as help and not as load.
  [Fact]
  public void Drives_ADriveAgainstIsLoad() {
    var store = new MpShaftStore();
    int group = store.AddGroup();
    int first = store.AddNode(Key(0), group, 5f, 0f);
    int second = store.AddNode(Key(1), group, 5f, 0f);
    int against = store.AddNode(Key(2), group, 5f, 0f);
    Drive(store, first, 300f, 500f);
    Drive(store, second, 100f, 400f);
    Drive(store, against, 80f, 90f, -1);
    store.SetLoad(second, 40f);

    Assert.Equal(new MpDriveShare(2, 1, 90f, 120f, 900f), store.Drives(first));
    Assert.Equal(
      new MpDriveShare(2, 2, 440f, 440f, 90f),
      store.Drives(against)
    );
  }

  // Fails when a drive across a joint that turns its output backward is read by its own sense alone.
  [Fact]
  public void Drives_AReversingJointTurnsTheSense() {
    var store = new MpShaftStore();
    int first = store.AddNode(Key(0), store.AddGroup(), 5f, 0f);
    int second = store.AddNode(Key(1), store.AddGroup(), 5f, 0f);
    Assert.True(store.TryAddEdge(first, second, 1f, -1));
    Drive(store, first, 60f, 100f);
    store.SetLoad(first, 40f);

    Drive(store, second, 20f, 100f, -1);
    Assert.Equal(new MpDriveShare(1, 0, 30f, 40f, 200f), store.Drives(first));

    Drive(store, second, 20f, 100f);
    Assert.Equal(new MpDriveShare(1, 1, 60f, 60f, 100f), store.Drives(first));
  }

  // Fails when drives that all give nothing at the present speed divide by nothing or split the load evenly.
  [Fact]
  public void Drives_AllOverrunningShareByTheirMost() {
    var store = new MpShaftStore();
    int group = store.AddGroup(9f);
    int large = store.AddNode(Key(0), group, 5f, 0f);
    int small = store.AddNode(Key(1), group, 5f, 0f);
    Drive(store, large, 0f, 300f);
    Drive(store, small, 0f, 100f);
    store.SetLoad(small, 80f);

    Assert.Equal(60f, store.Drives(large).ShareNm);
    Assert.Equal(20f, store.Drives(small).ShareNm);
    Assert.Equal(400f, store.Drives(small).MostNm);
  }

  // Fails when a node with no drive bears a part, or is not read the way its run turns, or at rest the way it is pushed.
  [Theory]
  [InlineData(0f, 80f, 500f)]
  [InlineData(2f, 80f, 500f)]
  [InlineData(-2f, 330f, 100f)]
  public void Drives_ANodeWithNoDriveBearsNothing(
    float speed,
    float load,
    float most
  ) {
    var store = new MpShaftStore();
    int group = store.AddGroup(speed);
    int bare = store.AddNode(Key(0), group, 5f, 0f);
    int drive = store.AddNode(Key(1), group, 5f, 0f);
    int back = store.AddNode(Key(2), group, 5f, 0f);
    Drive(store, drive, 300f, 500f);
    Drive(store, back, 50f, 100f, -1);
    store.SetLoad(bare, 30f);

    Assert.Equal(2, store.Drives(bare).Others);
    Assert.Equal(1, store.Drives(bare).Against);
    Assert.Equal(0f, store.Drives(bare).ShareNm);
    Assert.Equal(load, store.Drives(bare).LoadNm);
    Assert.Equal(most, store.Drives(bare).MostNm);
  }

  // Fails when a node of ratio 0 divides by it, or drives of another run on the store are counted.
  [Fact]
  public void Drives_CountsNoOtherRun() {
    var store = new MpShaftStore();
    int one = store.AddNode(Key(0), store.AddGroup(), 5f, 0f);
    int other = store.AddNode(Key(1), store.AddGroup(), 5f, 0f);
    int still = store.AddNode(Key(2), store.AddGroup(), 5f, 0f, 0f);
    Drive(store, one, 10f, 20f);
    Drive(store, other, 30f, 40f);
    store.SetLoad(one, 5f);

    Assert.Equal(new MpDriveShare(0, 0, 5f, 5f, 20f), store.Drives(one));
    Assert.Equal(MpDriveShare.None, store.Drives(still));
  }
}
