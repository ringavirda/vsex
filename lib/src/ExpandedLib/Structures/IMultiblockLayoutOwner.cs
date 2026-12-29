using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>What <see cref="BEBehaviorMultiblockLayout"/> reads from the block entity that owns
/// it.</summary>
internal interface IMultiblockLayoutOwner {
  /// <summary>Where the layout check keeps the angle last given to it; -1 before the first.</summary>
  ref int CurrentAngle { get; }

  int CompletionTickMs { get; }

  bool CanRunProduction { get; }

  void UpdateStructureRotation();

  string? UnfinishedReason(BlockPos at);

  IEnumerable<BlockEntityMultiblockStructure.MissingCell> MissingBeyondLayout() =>
    [];

  bool OwnsBeyondLayout(BlockPos worldCell) => false;

  IEnumerable<BlockPos> NoSnowBeyondLayout() => [];

  void OnStructureCompleted();

  void OnStructureLost();

  void OnReadWhileStanding() { }

  string GetIncompleteMessage(int missingCount);

  string GetCompleteMessage();
}
