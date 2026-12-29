using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.FastForwarding;

/// <summary>What a member saves of its place in a group: the positions it couples through (<c>ff_portsOff</c>) and the other members of its group (<c>ff_peersOff</c>), each as <see cref="SavedOffset"/> writes a list, counted from the member's own cell. An older save's <c>ff_ports</c> and <c>ff_peers</c>, flat lists of absolute x, y, z triples with y the dimension-aware <c>InternalY</c>, are read where the offsets are absent.</summary>
internal sealed class FastForwardRecord {
  internal const string PortsKey = "ff_portsOff";
  internal const string PeersKey = "ff_peersOff";
  internal const string AbsolutePortsKey = "ff_ports";
  internal const string AbsolutePeersKey = "ff_peers";

  internal List<BlockPos> Ports { get; private set; } = [];
  internal List<BlockPos> Peers { get; private set; } = [];
  private bool _absolute;

  /// <summary>Takes the positions saved in <paramref name="tree"/>; absent keys leave the lists empty.</summary>
  /// <param name="tree">The tree read from.</param>
  /// <param name="origin">The member's cell.</param>
  internal void Read(ITreeAttribute tree, BlockPos origin) {
    Ports = ReadList(tree, PortsKey, AbsolutePortsKey, origin);
    Peers = ReadList(tree, PeersKey, AbsolutePeersKey, origin);
    _absolute =
      tree.HasAttribute(AbsolutePortsKey)
      || tree.HasAttribute(AbsolutePeersKey);
  }

  /// <summary>Empties a record read from the absolute keys: in a pasted copy it names the original's cells.</summary>
  internal void ForgetAbsolute() {
    if (_absolute)
      (Ports, Peers) = ([], []);
  }

  /// <summary>Takes the positions <paramref name="driver"/> holds for <paramref name="member"/>.</summary>
  internal void Capture(FastForwardDriver driver, FastForwardMember member) =>
    (Ports, Peers) = driver.RecordOf(member);

  /// <summary>Writes both lists into <paramref name="tree"/> as offsets from <paramref name="origin"/>, the member's cell.</summary>
  internal void Write(ITreeAttribute tree, BlockPos origin) {
    SavedOffset.Write(tree, PortsKey, origin, Ports);
    SavedOffset.Write(tree, PeersKey, origin, Peers);
  }

  private static List<BlockPos> ReadList(
    ITreeAttribute tree,
    string key,
    string absoluteKey,
    BlockPos origin
  ) =>
    SavedOffset.ReadAll(tree, key, origin)?.ToList()
    ?? ReadAbsolute(tree, absoluteKey);

  private static List<BlockPos> ReadAbsolute(ITreeAttribute tree, string key) {
    int[] flat = (tree[key] as IntArrayAttribute)?.value ?? [];
    var positions = new List<BlockPos>(flat.Length / 3);
    for (int i = 0; i + 2 < flat.Length; i += 3)
      positions.Add(new BlockPos(flat[i], flat[i + 1], flat[i + 2]));
    return positions;
  }
}
