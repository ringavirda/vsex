using System;
using System.Text;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.BeddingFloor;

/// <summary>
/// A mined lump of seam ore, worked as vanilla's graded ore chunk; the tooltip gives its yield as ore
/// units and as iron per route, and the <c>nugget</c> attribute sets the ore variant a hammer strikes.
/// </summary>
[ItemRegister]
public partial class ItemSeamLump : ItemOre {
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    string nugget = new AssetLocation(Attributes["nugget"].AsString()).Path;
    VariantStrict["ore"] = nugget.Substring(nugget.IndexOf('-') + 1);
  }

  public override string GetHeldItemName(ItemStack itemStack) =>
    Lang.GetMatching($"{Code.Domain}:item-{Code.Path}");

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    string ore =
      Code.Path
      == BulkOreItemDefinitions.LumpCode(BulkOreItemDefinitions.Ironstone)
        ? BulkOreItemDefinitions.Ironstone
        : BulkOreItemDefinitions.Hematite;
    int units = Attributes["metalUnits"].AsInt();
    int oreUnits = BulkOreItemDefinitions.OreUnits(units);
    long furnace = (long)Math.Round(oreUnits * IiexValues.BfIronPerOreUnit);
    bool roasts =
      world.GetItem(
        new AssetLocation(
          Code.Domain,
          BulkOreItemDefinitions.StageCode(ore, "roasted")
        )
      ) != null;

    dsc.AppendLine(
      roasts
        ? Lang.Get(
          "iiex:seamlump-yield-roasted",
          oreUnits,
          units,
          furnace,
          Math.Round(oreUnits * IiexValues.BfIronPerRoastedOreUnit)
        )
        : Lang.Get("iiex:seamlump-yield", oreUnits, units, furnace)
    );

    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
  }
}
