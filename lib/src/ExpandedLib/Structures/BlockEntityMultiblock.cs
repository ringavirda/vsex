using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace ExpandedLib.Structures;

/// <summary>
/// Concrete <see cref="BlockEntityMultiblockStructure"/> for a JSON-only mega-block: no C# subclass is
/// needed to get orientation, completion monitoring and the incomplete/complete messages.
/// </summary>
[BlockEntityRegister("ExMultiblock", PrefixModId = false)]
public class BlockEntityMultiblock : BlockEntityMultiblockStructure {
  /// <inheritdoc/>
  protected override void UpdateStructureRotation() {
    if (Block == null)
      return;
    SetStructureAngle(BEBehaviorMultiblockLayout.SideAngle(Block));
  }

  /// <inheritdoc/>
  protected override string GetIncompleteMessage(int missingCount) =>
    BEBehaviorMultiblockLayout.IncompleteMessage(Block, missingCount);

  /// <inheritdoc/>
  protected override string GetCompleteMessage() =>
    BEBehaviorMultiblockLayout.CompleteMessage(Block);

  /// <summary>Exposes <see cref="GetIncompleteMessage"/> to callers with no client API.</summary>
  internal string IncompleteMessageForTest(int missingCount) =>
    GetIncompleteMessage(missingCount);
}
