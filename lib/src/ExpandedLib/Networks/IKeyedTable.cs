using System.Collections.Generic;

namespace ExpandedLib.Networks;

/// <summary>A <see cref="KeyedTable{T}"/> with its value type hidden. Both members take a table of the same value type.</summary>
internal interface IKeyedTable {
  void Absorb(IKeyedTable other);

  void Take(IKeyedTable other, IReadOnlySet<NodeKey> keys);
}
