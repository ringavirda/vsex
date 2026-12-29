using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Crafting.Blocks;

/// <summary>The drawing table: a four-cell frame built on site, built once its board is paid, with candles
/// fitted at any time after. Right-click opens <see cref="BlockEntityDesignTable"/>'s drafting dialog; a flame
/// lights fitted candles and an empty hand snuffs them.</summary>
[BlockRegister]
public partial class BlockDesignTable
  : BlockCandleCounter,
    IExBlockDefProvider,
    IFinishedLook {
  /// <inheritdoc/>
  public string[] FinishedElements =>
    BlockEntityDesignTable.Compose(
      ExRightClickConstructable.Staged(this),
      false,
      0,
      false,
      false
    );

  #region Code-first definition

  /// <summary>The drawing table blocktype.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "crafting-designtable", "crafting/designtable")
        .HiddenInHand()
        .Class<BlockDesignTable>()
        .EntityClass<BlockEntityDesignTable>()
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .SideVariant()
        .Attribute("placed", new { front = "south", worked = true })
        .Drop("block", $"{domain}:{DropCode}")
        .CreativeCommon("*-n")
        .ShapeSpunPerOrientation("iiex:crafting/designtable")
        .Material(EnumBlockMaterial.Wood)
        .MaxStackSize(1)
        .Resistance(2f)
        .Sound("walk", "game:walk/wood")
        .Sound("place", "game:block/planks")
        .MaterialDensity(600)
        .ShapeSelectiveElements("Frame/*")
        .HandbookPage("iiex-designtable")
        .Layout("iiex:crafting/designtable")
        .Construction(c =>
          c.Stage("frame", _ => { })
            .Stage(
              BlockEntityDesignTable.BoardStage,
              s =>
                s.RequirePlanks(domain, 1)
                  .RequireMetalNails(domain, 1)
                  .Skipping("steel")
            )
            .Stage(
              "candles",
              s =>
                s.Require(
                    CandleCode,
                    CandleCount,
                    $"{domain}:rcc-ingredient-candle"
                  )
                  .Optional()
            )
        )
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  /// <inheritdoc/>
  protected override Vec3i CandleOffset => new(1, 1, 0);

  /// <inheritdoc/>
  protected override string OpenHelpCode => "iiex:blockhelp-designtable-open";

  #endregion
}
