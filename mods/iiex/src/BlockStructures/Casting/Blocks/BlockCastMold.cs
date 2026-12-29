using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Casting.Blocks;

/// <summary>
/// The cast-iron casting mold block, filled by a pour and emptied by right-click with an empty
/// hand. One tool type, <c>ingot</c>: a single-bay tray of 100 units yielding one ingot.
/// </summary>
[BlockRegister]
public partial class BlockCastMold
  : Block,
    IExBlockDefProvider,
    IClickPipelineHost {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Mold(domain)];

  private static ExBlockDef Mold(string domain) =>
    ExBlockDef
      .Create(domain, "casting-mold", "casting/mold")
      .Class<BlockCastMold>()
      .EntityClass<BlockEntityCastMold>()
      .Material(EnumBlockMaterial.Metal)
      .Resistance(3.5f)
      .MaxStackSize(8)
      .LightAbsorption(0)
      .VariantGroup("tooltype", "ingot")
      .ShapeByType("*-ingot", "iiex:molten/molds/ingot", rotateY: 90)
      .SingleCollisionBox(0.0625f, 0f, 0.0625f, 0.9375f, 0.125f, 0.9375f)
      .SingleSelectionBox(0.0625f, 0f, 0.0625f, 0.9375f, 0.125f, 0.9375f)
      .SideSolid(false)
      .SideOpaque(false)
      .CreativeTab("general", "*")
      .CreativeTab("iiex", "*")
      .Sound("place", "game:block/anvil")
      .Sound("break", "game:block/anvil")
      .Sound("hit", "game:block/anvil")
      .Sound("walk", "game:walk/stone")
      // 100 units per ingot, matching vanilla's ingot arithmetic.
      .RootKeyByType(
        "attributesByType",
        "casting-mold-ingot",
        new {
          requiredUnits = 100,
          fillHeight = 1,
          drops = new[]
          {
            new
            {
              type = "item",
              code = "game:ingot-{metal}",
              quantity = 1,
            },
          },
        }
      );

  #endregion

  #region Interaction (take out the cast)

  private readonly ClickPipeline _clicks = new ClickPipeline().Rule(
    "take out",
    TakeOut
  );

  /// <summary>Takes the hardened casting out.</summary>
  public ClickPipeline Clicks => _clicks;

  private static ClickAnswer TakeOut(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityCastMold mold
      ? mold.TakeOutAnswer(click.Player)
      : ClickAnswer.Pass;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  #endregion

  #region Drops

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    // The mold drops itself and carries its cast in the stack.
    var moldStack = new ItemStack(this);
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityCastMold mold
      && mold is { CurrentUnitAmount: > 0, MetalContent: { } metal }
    )
      ExpandedLib.Industry.Molten.MoltenContents.Write(
        moldStack,
        ExpandedLib.Industry.Molten.MoltenContents.MoldUnitsKey,
        metal,
        mold.CurrentUnitAmount
      );
    return [moldStack];
  }

  #endregion

  #region Heat-sink glow

  /// <summary>Emits incandescent block light off the hotter of the cast and the mold body.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos) is BlockEntityCastMold mold
    ) {
      byte val = mold.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  #endregion
}
