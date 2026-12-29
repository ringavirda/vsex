using System.Collections.Generic;
using ExpandedLib.Migrations;

namespace ExpandedLib.FastForwarding;

/// <summary>The fast-forward keys of an older save, absolute positions now saved as offsets.</summary>
internal sealed class FastForwardKeys : ISavedKeyMoves {
  public IEnumerable<SavedKeyMove> Moves =>
    [
      new("*", FastForwardRecord.AbsolutePortsKey, FastForwardRecord.PortsKey),
      new("*", FastForwardRecord.AbsolutePeersKey, FastForwardRecord.PeersKey),
    ];
}
