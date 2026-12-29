using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The calcining kiln's pillar head: a cast-iron seat on the top of the pillar, carrying the top hopper, and the ring round the mouth. Full cube in collision and selection.</summary>
[BlockRegister]
public partial class BlockKilnHead : Block, IExBlockDefProvider {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/kilnhead")
        .Class<BlockKilnHead>()
        .Material(EnumBlockMaterial.Metal)
        .MaxStackSize(4)
        .Behavior("MultiblockStructure")
        .VariantGroup("type", "kilnhead")
        .Shape("iiex:furnace/kilnhead")
        .Views(ItemViewKind.Multicell, new Vec3d(-35, -45, 0))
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
