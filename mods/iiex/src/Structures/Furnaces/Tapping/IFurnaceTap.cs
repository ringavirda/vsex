using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Tapping;

/// <summary>A tap-hole of a shaft furnace as the furnace and the click verbs see it, whatever block entity hosts it.</summary>
public interface IFurnaceTap {
  /// <summary>The cell the tap stands in.</summary>
  BlockPos Pos { get; }

  /// <summary>The block the tap is drawn by; its domain names the mod's tools.</summary>
  Block Block { get; }

  /// <summary>The furnace this tap drains, or null while none is formed around it.</summary>
  BlockEntityFurnaceCore? Furnace { get; }

  /// <summary>Whether the tap-hole is stopped with a clay plug; true on a newly built tap.</summary>
  bool IsPlugged { get; }

  /// <summary>Whether the tap is open and pouring; does not close on its own.</summary>
  bool IsPouring { get; }

  /// <summary>The cell the tap pours into; null when the tap names no facing.</summary>
  BlockPos? SpoutPos();

  /// <summary>Whether a ladle, canal start or ladle support under the spout takes this tap.</summary>
  bool HasSinkBelow();

  /// <summary>Sets the plug state and republishes it; server-side only.</summary>
  /// <param name="byUid">The player who does it, to whom a fire of the falling metal is laid; empty for nobody.</param>
  void SetPlugged(bool plugged, string byUid = "");

  /// <summary>Pushes molten metal into the ladle, canal start or ladle support under the spout.</summary>
  /// <returns>The amount consumed; 0 if plugged or nothing was transferred.</returns>
  int TryPourMetal(ItemStack moltenMetal, float temperature);

  /// <summary>Records that the furnace has nothing to hand down this tick.</summary>
  void EndPour();

  /// <summary>Loads the canal under the spout, which couples a fast-forward member's tick to it.</summary>
  void CoupleOutput();
}
