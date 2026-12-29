using System.Collections.Generic;
using ExpandedLib.Migrations;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Compat;

/// <summary>
/// The legacy plated names of the riveted pipe family and shank ladle in a world saved on preview 6: the block and
/// item remaps, a tuyere kind (<see cref="Kind"/>) and a parked ladle code (<see cref="Ladle"/>).
/// </summary>
public static class PlatedToRiveted {
  /// <summary>Block code bases, each carrying its variants across: (old, new), without a domain.</summary>
  internal static readonly (string Old, string New)[] BlockBases =
  [
    ("pipe-plated", "pipe-riveted"),
    ("molten-shankladle-plated", "molten-shankladle-riveted"),
  ];

  /// <summary>Item code bases, each carrying its variants across: (old, new), without a domain.</summary>
  internal static readonly (string Old, string New)[] ItemBases =
  [
    ("pipecap-plated", "pipecap-riveted"),
    ("plated-tuyere", "riveted-tuyere"),
    ("diagram-pipe-plated", "diagram-pipe-riveted"),
  ];

  /// <summary>The tuyere kind a hearth saved before the rename, as it reads now.</summary>
  /// <param name="saved">The saved kind; null or empty for none.</param>
  /// <returns>Null for none, <c>riveted</c> for a saved <c>plated</c>, anything else as saved.</returns>
  public static string? Kind(string? saved) =>
    string.IsNullOrEmpty(saved) ? null
    : saved == "plated" ? "riveted"
    : saved;

  /// <summary>The ladle code a canal tap saved before the rename, as it reads now.</summary>
  /// <param name="saved">The saved full code, such as <c>iiex:molten-shankladle-plated-dried-n</c>; null or empty for none.</param>
  /// <returns>The riveted code for a plated ladle's, anything else as saved.</returns>
  public static string? Ladle(string? saved) =>
    saved != null && saved.StartsWith(OldLadle, System.StringComparison.Ordinal)
      ? NewLadle + saved[OldLadle.Length..]
      : saved;

  private const string OldLadle = "iiex:molten-shankladle-plated";
  private const string NewLadle = "iiex:molten-shankladle-riveted";
}

/// <summary>Moves every plated pipe and shank ladle block, with the state its block entity holds, to the riveted one.</summary>
public class PlatedToRivetedBlocks : IBlockCodeMigration, IBlockEntityMigration {
  public string Name => "plated pipe and shank ladle to riveted";

  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach ((string old, string now) in PlatedToRiveted.BlockBases)
      foreach (var pair in CodeRelocation.Remap(api, "iiex", old, "iiex", now))
        yield return pair;
  }

  public void MigrateBlockEntity(
    AssetLocation oldCode,
    AssetLocation newCode,
    ITreeAttribute? oldState,
    BlockEntity newBlockEntity,
    IWorldAccessor world
  ) {
    if (oldState != null)
      newBlockEntity.FromTreeAttributes(oldState, world);
  }
}

/// <summary>Moves the plated pipe cap, tuyere and diagram, held anywhere, to the riveted ones.</summary>
public class PlatedToRivetedItems : IItemCodeMigration {
  public string Name => "plated pipe items to riveted pipe items";

  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach ((string old, string now) in PlatedToRiveted.ItemBases)
      foreach (
        var pair in CodeRelocation.RemapItems(api, "iiex", old, "iiex", now)
      )
        yield return pair;
  }
}
