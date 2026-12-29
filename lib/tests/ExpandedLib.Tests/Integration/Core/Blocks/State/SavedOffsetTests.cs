using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Positions saved relative to the entity that saves them.</summary>
public class SavedOffsetTests {
  private static readonly BlockPos Origin = new(100, 60, -40, 0);

  private sealed class Linked(BlockEntity be) : ExBlockEntityBehavior(be) {
    [Persist("link")]
    public BlockPos? Link;
  }

  private sealed class Host : BlockEntity {
    public readonly Linked Behaviour;

    public Host() {
      Behaviour = new Linked(this);
      Behaviors.Add(Behaviour);
      Block = TestBlocks.Configure(new Block(), "test:linked", 1);
    }
  }

  // Fails when Write stores the position itself.
  [Fact]
  public void A_position_is_saved_as_its_offset_and_read_beside_another_origin() {
    var tree = new TreeAttribute();

    SavedOffset.Write(tree, "far", Origin, new BlockPos(103, 58, -45, 0));

    Assert.Equal([3, -2, -5], ((IntArrayAttribute)tree["far"]).value);
    Assert.Equal(
      new BlockPos(13, 8, 5, 0),
      SavedOffset.Read(tree, "far", new BlockPos(10, 10, 10, 0))
    );
  }

  // Fails when ReadAll drops the origin's dimension, or Write takes the offset from Y.
  [Fact]
  public void The_result_is_in_the_dimension_of_its_origin() {
    var tree = new TreeAttribute();
    var origin = new BlockPos(1, 2, 3, 1);

    SavedOffset.Write(tree, "far", origin, new BlockPos(1, -4, 3, 1));
    BlockPos read = SavedOffset.Read(tree, "far", origin)!;
    SavedOffset.Write(tree, "above", Origin, new BlockPos(100, 60, -40, 1));

    Assert.Equal((-4, 1), (read.Y, read.dimension));
    Assert.Equal(
      [0, BlockPos.DimensionBoundary, 0],
      ((IntArrayAttribute)tree["above"]).value
    );
  }

  // Fails when Read gives the origin for a key that is not there, or an empty list reads as absent.
  [Fact]
  public void An_absent_key_is_null_and_an_empty_list_is_empty() {
    var tree = new TreeAttribute();
    Assert.Null(SavedOffset.Read(tree, "far", Origin));
    Assert.Null(SavedOffset.ReadAll(tree, "far", Origin));

    SavedOffset.Write(tree, "far", Origin, []);

    Assert.Null(SavedOffset.Read(tree, "far", Origin));
    Assert.Empty(SavedOffset.ReadAll(tree, "far", Origin)!);
  }

  // Fails when ReadAll steps by anything but three, or reads past an incomplete last offset.
  [Fact]
  public void Many_positions_keep_their_order() {
    var tree = new TreeAttribute();
    BlockPos[] cells = [new(100, 61, -40, 0), new(99, 60, -38, 0)];

    SavedOffset.Write(tree, "peers", Origin, cells);
    Assert.Equal(cells, SavedOffset.ReadAll(tree, "peers", Origin));

    tree["peers"] = new IntArrayAttribute([1, 0, 0, 7]);
    Assert.Equal(
      [new BlockPos(101, 60, -40, 0)],
      SavedOffset.ReadAll(tree, "peers", Origin)
    );
  }

  // Fails when the state measures from another cell than the entity's own, such as the zero cell or the one
  // the entity stood at before the tree was read.
  [Fact]
  public void A_behaviours_persisted_position_follows_a_copy_of_its_entity() {
    var original = new Host { Pos = new BlockPos(10, 20, 30, 0) };
    original.Behaviour.Link = new BlockPos(12, 20, 30, 0);
    var tree = new TreeAttribute();
    original.ToTreeAttributes(tree);
    Assert.Equal([2, 0, 0], ((IntArrayAttribute)tree["linkOff"]).value);
    Assert.False(tree.HasAttribute("linkX"));

    tree.SetInt("posx", 50);
    tree.SetInt("posy", 5);
    tree.SetInt("posz", 60);
    var copy = new Host { Pos = new BlockPos(1, 1, 1, 0) };
    copy.FromTreeAttributes(tree, new TestWorld().World);

    Assert.Equal(new BlockPos(52, 5, 60, 0), copy.Behaviour.Link);
  }

  // Fails when Pos stops reading the three ints an older save holds, or writes them again.
  [Fact]
  public void An_older_saves_three_ints_load_and_are_written_as_an_offset() {
    var tree = new TreeAttribute();
    tree.SetInt("posx", 10);
    tree.SetInt("posy", 20);
    tree.SetInt("posz", 30);
    tree.SetInt("linkX", 9);
    tree.SetInt("linkY", 21);
    tree.SetInt("linkZ", 30);
    var loaded = new Host();

    loaded.FromTreeAttributes(tree, new TestWorld().World);
    Assert.Equal(new BlockPos(9, 21, 30, 0), loaded.Behaviour.Link);

    var saved = new TreeAttribute();
    loaded.ToTreeAttributes(saved);
    Assert.Equal([-1, 1, 0], ((IntArrayAttribute)saved["linkOff"]).value);
    Assert.False(saved.HasAttribute("linkX"));
  }
}
