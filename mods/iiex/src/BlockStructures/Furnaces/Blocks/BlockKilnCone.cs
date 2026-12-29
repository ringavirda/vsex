using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The calcining kiln's cone: a cast-iron pyramid on the shaft floor under the pillar, turning the charge outward to the draw eyes, and the floor plates round it. Full cube in collision and selection.</summary>
[BlockRegister]
public partial class BlockKilnCone : Block, IExBlockDefProvider {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/kilncone")
        .Class<BlockKilnCone>()
        .Material(EnumBlockMaterial.Metal)
        .MaxStackSize(4)
        .Behavior("MultiblockStructure")
        .VariantGroup("type", "kilncone")
        .Shape("iiex:furnace/kilncone")
        .CreativeCommon("*")
        .Replaceable(400)
        .Resistance(4f)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion
}
