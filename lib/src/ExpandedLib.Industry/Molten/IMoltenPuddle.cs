using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Molten;

/// <summary>A block <see cref="MoltenSpill"/> places for liquid metal that lands on a floor. Its block entity is an
/// <see cref="IMoltenPuddle"/>; the class of the block is a <see cref="Block"/>.</summary>
public interface IMoltenPuddleBlock {
  /// <summary>True for the heap slag falls as, false for the puddle every other metal makes.</summary>
  bool TakesSlag { get; }
}

/// <summary>The block entity of an <see cref="IMoltenPuddleBlock"/>: one cell of spilled metal.</summary>
public interface IMoltenPuddle {
  /// <summary>The share of the charge, 0 to 1, that breaking the puddle gives back; set once when the first metal
  /// lands.</summary>
  float Yield { get; set; }

  /// <summary>The cell the spill is poured into; null takes no metal.</summary>
  BEBehaviorMoltenCell? Cell { get; }

  /// <summary>Called on the server when a spill filled this cell or one beside it.</summary>
  void OnNeighbourChanged();
}
