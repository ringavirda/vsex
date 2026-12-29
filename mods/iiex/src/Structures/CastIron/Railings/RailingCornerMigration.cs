using System.Collections.Generic;
using ExpandedLib.Migrations;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.CastIron.Railings;

/// <summary>Turns the corner railing items a world saved in inventories into straight railings.</summary>
public class RailingCornerMigration : IItemCodeMigration {
  /// <inheritdoc/>
  public string Name => "corner railing";

  /// <inheritdoc/>
  public IEnumerable<(AssetLocation oldCode, AssetLocation newCode)> GetRemaps(
    ICoreServerAPI api
  ) {
    yield return (
      new AssetLocation("iiex", "castiron-railing-corner"),
      new AssetLocation("iiex", "castiron-railing-straight")
    );
  }
}
