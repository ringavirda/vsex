using System.Collections.Generic;
using ExpandedLib.Migrations;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>
/// Maps the nail cutter, the riveter, the shear and the rolling mill a world saved with the two orientations
/// <c>ns</c> and <c>we</c> onto the four-facing blocktypes: each keeps the way it was drawn and the state of its
/// block entity.
/// </summary>
public class MachineFacingMigration : IBlockCodeMigration, IBlockEntityMigration {
  /// <inheritdoc/>
  public string Name => "machine facings";

  /// <summary>The saved code and the facing it is drawn as now: the nail cutter's <c>ns</c> looked south and
  /// <c>we</c> east; the riveter's bed and bin were west and south; the shear was fed from the north and the west;
  /// the rolling mill's deck was on the north and the west.</summary>
  internal static readonly (string Saved, string Facing)[] Mapped =
  [
    ("forming-nailcutter-ns", "forming-nailcutter-s"),
    ("forming-nailcutter-we", "forming-nailcutter-e"),
    ("forming-riveter-ns", "forming-riveter-w"),
    ("forming-riveter-we", "forming-riveter-s"),
    ("forming-shear-ns", "forming-shear-n"),
    ("forming-shear-we", "forming-shear-w"),
    ("forming-rollingmill-we", "forming-rollingmill-n"),
    ("forming-rollingmill-ns", "forming-rollingmill-w"),
  ];

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    foreach (var (saved, facing) in Mapped)
      yield return (
        new AssetLocation("iiex", saved),
        new AssetLocation("iiex", facing)
      );
  }

  /// <inheritdoc/>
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
