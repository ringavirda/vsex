using System.Collections.Generic;

namespace ExpandedLib.Industry.Molten;

/// <summary>A block entity or behaviour that keeps molten metal in one or more <see cref="MoltenHold"/>s.</summary>
public interface IMoltenHeld {
  /// <summary>Every hold the owner keeps metal in, the empty ones included; a subclass lists its own after its
  /// base's. A change made through a hold calls only what that hold's owner gave it, so a caller reads.</summary>
  IReadOnlyList<MoltenHold> MoltenHolds { get; }
}
