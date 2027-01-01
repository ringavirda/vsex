using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The cells a belt, a gear mesh and a turning part save: offsets from their entity, read from the
/// absolute ints of an older save. The entity stands outside dimension 0.</summary>
public class MpSavedLinkTests {
  private static readonly BlockPos At = new(100, 60, -40, 1);

  private sealed class Host : BlockEntity;

  private static Host Entity(BlockPos pos) => new() { Pos = pos.Copy() };

  private static void Cell(
    ITreeAttribute tree,
    string name,
    int x,
    int y,
    int z
  ) {
    tree.SetInt(name + "X", x);
    tree.SetInt(name + "Y", y);
    tree.SetInt(name + "Z", z);
  }

  private static int[]? Offset(ITreeAttribute tree, string key) =>
    (tree[key] as IntArrayAttribute)?.value;

  private static TreeAttribute Saved(BlockEntityBehavior behaviour) {
    var tree = new TreeAttribute();
    behaviour.ToTreeAttributes(tree);
    return tree;
  }

  // Fails when the older ints are not read, read in dimension 0, or dy is taken from Y.
  [Fact]
  public void An_older_belt_keeps_its_link_and_is_saved_as_offsets() {
    var old = new TreeAttribute();
    Cell(old, "mpBeltFar", 100, 62, -36);
    Cell(old, "mpBeltFrom", 100, 60, -40);
    Cell(old, "mpBeltTo", 100, 62, -36);
    old.SetInt("mpBeltFromSlot", 3);
    old.SetInt("mpBeltToSlot", 4);
    var belt = new BEBehaviorMpBelt(Entity(At));

    belt.FromTreeAttributes(old, new TestWorld().World);
    TreeAttribute written = Saved(belt);

    Assert.Equal(new BlockPos(100, 62, -36, 1), belt.FarCell);
    Assert.Equal([0, 2, 4], Offset(written, "mpBeltFarOff"));
    Assert.Equal([0, 0, 0], Offset(written, "mpBeltFromOff"));
    Assert.Equal([0, 2, 4], Offset(written, "mpBeltToOff"));
    Assert.Equal(3, written.GetInt("mpBeltFromSlot"));
    Assert.Equal(4, written.GetInt("mpBeltToSlot"));
    Assert.False(written.HasAttribute("mpBeltFarX"));
  }

  // Fails when either digit of the saved sizes is not held to 1..2: the read throws, and the game drops the entity.
  [Theory]
  [InlineData(31, 21)]
  [InlineData(13, 12)]
  [InlineData(0, 11)]
  [InlineData(-5, 11)]
  [InlineData(21, 21)]
  public void A_belt_saved_with_a_size_no_pulley_has_is_read_at_the_nearest(
    int saved,
    int read
  ) {
    var tree = new TreeAttribute();
    tree["mpBeltFarOff"] = new IntArrayAttribute([0, 2, 4]);
    tree["mpBeltFromOff"] = new IntArrayAttribute([0, 0, 0]);
    tree["mpBeltToOff"] = new IntArrayAttribute([0, 2, 4]);
    tree.SetInt("mpBeltSizes", saved);
    var belt = new BEBehaviorMpBelt(Entity(At));

    belt.FromTreeAttributes(tree, new TestWorld().World);

    Assert.Equal(new BlockPos(100, 62, -36, 1), belt.FarCell);
    Assert.Equal(read, Saved(belt).GetInt("mpBeltSizes"));
  }

  // Fails when a belt is read as fitted only by the older ints, or its ends are not read beside the new entity.
  [Fact]
  public void A_saved_belt_is_read_beside_the_entity_that_loads_it() {
    var saved = new TreeAttribute();
    saved["mpBeltFarOff"] = new IntArrayAttribute([0, 2, 4]);
    saved["mpBeltFromOff"] = new IntArrayAttribute([0, 0, 0]);
    saved["mpBeltToOff"] = new IntArrayAttribute([0, 2, 4]);
    saved.SetInt("mpBeltToSlot", 4);
    var belt = new BEBehaviorMpBelt(Entity(new BlockPos(7, 8, 9, 1)));

    belt.FromTreeAttributes(saved, new TestWorld().World);

    Assert.Equal(new BlockPos(7, 10, 13, 1), belt.FarCell);
    Assert.Equal(new BlockPos(7, 8, 9, 1), belt.From.Pos);
    Assert.Equal(new BlockPos(7, 10, 13, 1), belt.To.Pos);
    Assert.Equal(4, belt.To.Slot);
  }

  // Fails when the older ints of a mesh are not read, or are read in dimension 0.
  [Fact]
  public void An_older_mesh_keeps_its_gears_and_is_saved_as_offsets() {
    var sub = new TreeAttribute();
    Cell(sub, "from", 100, 60, -40);
    Cell(sub, "to", 101, 59, -40);
    sub.SetInt("toSlot", 2);
    var old = new TreeAttribute();
    old.SetInt("mpMeshCount", 1);
    old["mpMesh0"] = sub;
    var mesh = new BEBehaviorMpMesh(Entity(At));

    mesh.FromTreeAttributes(old, new TestWorld().World);
    var written = (ITreeAttribute)Saved(mesh)["mpMesh0"];

    Assert.Equal(new BlockPos(101, 59, -40, 1), mesh.Meshes[0].FarCell);
    Assert.Equal([0, 0, 0], Offset(written, "fromOff"));
    Assert.Equal([1, -1, 0], Offset(written, "toOff"));
    Assert.Equal(2, written.GetInt("toSlot"));
    Assert.False(written.HasAttribute("toX"));
  }

  // Fails when the older ints of a run's anchor are not read, or are read in dimension 0.
  [Fact]
  public void An_older_turning_part_keeps_its_run_and_is_saved_as_an_offset() {
    var run = new TreeAttribute();
    run.SetInt("x", 90);
    run.SetInt("y", 61);
    run.SetInt("z", -40);
    run.SetInt("sl", 5);
    run.SetFloat("r", -2f);
    var runs = new TreeAttribute();
    runs["s0"] = run;
    var old = new TreeAttribute();
    old["turnRun"] = runs;
    var turning = new BEBehaviorTurningParts(Entity(At));

    turning.FromTreeAttributes(old, new TestWorld().World);
    var written = ((ITreeAttribute)Saved(turning)["turnRun"]).GetTreeAttribute(
      "s0"
    );

    Assert.Equal([-10, 1, 0], Offset(written, "off"));
    Assert.Equal(5, written.GetInt("sl"));
    Assert.Equal(-2f, written.GetFloat("r"));
    Assert.False(written.HasAttribute("x"));
  }
}
