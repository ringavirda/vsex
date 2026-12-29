using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests;

public class SavedNodeTests {
  private static readonly PipeNodeSave Entry = new(0.5, 0.25, 3, 120, 90, 0, 2);

  private static TreeAttribute Saved() {
    var tree = new TreeAttribute();
    PipeFlowSave.Codec.Write(tree, 1, Entry);
    return tree;
  }

  private static SavedNode<PipeNodeSave> Loaded() {
    var node = new SavedNode<PipeNodeSave>(PipeFlowSave.Codec, 1);
    node.Load(Saved());
    return node;
  }

  private static PipeNodeSave? WrittenBy(SavedNode<PipeNodeSave> node) {
    var tree = new TreeAttribute();
    node.Save(tree);
    return PipeFlowSave.Codec.TryRead(tree, 1, out var written)
      ? written
      : null;
  }

  // Fails when Save writes nothing, or when TryTake leaves the entry held.
  [Fact]
  public void A_loaded_entry_is_written_back_until_the_run_takes_it() {
    var node = Loaded();

    Assert.Equal(Entry, WrittenBy(node));
    Assert.True(node.TryTake(out var taken));
    Assert.Equal(Entry, taken);
    Assert.Null(WrittenBy(node));
    Assert.False(node.TryTake(out _));
  }

  // Fails when Load keeps the earlier entry over a tree that holds none.
  [Fact]
  public void A_load_of_a_tree_without_an_entry_drops_the_held_one() {
    var node = Loaded();

    node.Load(new TreeAttribute());

    Assert.Null(WrittenBy(node));
    Assert.False(node.TryTake(out _));
  }

  // Fails when Forget keeps the entry.
  [Fact]
  public void A_forgotten_entry_is_neither_written_nor_taken() {
    var node = Loaded();

    node.Forget();

    Assert.Null(WrittenBy(node));
    Assert.False(node.TryTake(out _));
  }
}
