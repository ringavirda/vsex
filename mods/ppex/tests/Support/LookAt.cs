using System;
using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// The look-at text of a machine as a client prints it: from the tree the server last sent, which
/// it sends only when it marks the entity dirty.
/// </summary>
internal sealed class LookAt {
  private readonly TestWorld _world;
  private readonly BlockEntity _server;
  private readonly bool _constructed;
  private TreeAttribute _sent;

  /// <summary>Takes the tree <paramref name="server"/> holds now, as a client that has just loaded
  /// the chunk.</summary>
  /// <param name="constructed">Whether the client's copy reads as a finished construction.</param>
  public LookAt(TestWorld world, BlockEntity server, bool constructed = true) {
    _world = world;
    _server = server;
    _constructed = constructed;
    _sent = Tree();
  }

  /// <summary>The lines shown, in order.</summary>
  public string[] Lines() {
    bool marked = _world
      .Accessor.ReceivedCalls()
      .Any(c =>
        c.GetMethodInfo().Name == nameof(IBlockAccessor.MarkBlockEntityDirty)
        && _server.Pos.Equals((BlockPos)c.GetArguments()[0]!)
      );
    _world.Accessor.ClearReceivedCalls();
    if (marked)
      _sent = Tree();

    var client = (BlockEntity)Activator.CreateInstance(_server.GetType())!;
    client.Pos = _server.Pos.Copy();
    client.Block = _server.Block;
    _world.Attach(client);
    if (_constructed)
      RccFake.Complete(client);
    client.FromTreeAttributes(_sent, _world.World);

    var text = new StringBuilder();
    client.GetBlockInfo(null!, text);
    return text.ToString()
      .Split('\n', StringSplitOptions.RemoveEmptyEntries)
      .Select(line => line.TrimEnd('\r'))
      .ToArray();
  }

  private TreeAttribute Tree() {
    var tree = new TreeAttribute();
    _server.ToTreeAttributes(tree);
    return (TreeAttribute)tree.Clone();
  }
}
