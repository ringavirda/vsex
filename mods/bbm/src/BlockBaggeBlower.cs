using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace BaggeBlower;

/// <summary>The blower in either hand. Its shape carries both halves of the shaft port's keyed lap and the lap's key. It
/// draws the half the shaft joined there leaves out, and never the key, which the shaft draws.</summary>
[BlockRegister]
public class BlockBaggeBlower : BlockFilledMegastructure, IUndrawnElements {
  /// <summary>Whether this is the mirrored hand, its shaft port on the west side of the north-facing frame.</summary>
  internal bool Mirrored =>
    GetBehavior<BlockBehaviorExSideChoice>() is { IsMirrored: true };

  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    [HiddenPortLip(), .. PortKey];

  private static readonly string[] PortKey =
  [
    "PortKeyKey0",
    "PortKeyTaper1",
    "PortKeyGib2",
  ];

  // iiex's main shaft draws LipN on its south or east end and LipS on the other; a port looking the same way as that
  // end draws the same half.
  private string HiddenPortLip() {
    BlockFacing port = ExOrientation.RotateFacing(
      Mirrored ? BlockFacing.WEST : BlockFacing.EAST,
      (int)Shape.rotateY
    );
    return port == BlockFacing.SOUTH || port == BlockFacing.EAST
      ? "CouplingELipS"
      : "CouplingELipN";
  }
}
