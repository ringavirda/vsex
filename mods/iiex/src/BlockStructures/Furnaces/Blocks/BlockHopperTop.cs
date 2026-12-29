using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The top hopper: one cell of masonry round an iron funnel, standing on a furnace and dripping
/// what is put in it into the chamber below. The coke oven's crowns carry one under each charge lid.</summary>
[BlockRegister]
public partial class BlockHopperTop
  : Block,
    IExBlockDefProvider,
    IClickPipelineHost {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "hopper-top", "hopper/top")
        .Class<BlockHopperTop>()
        .EntityClass<BlockEntityHopperTop>()
        // The hopper is a functional cell of the furnace layout; must precede other rmb consumers.
        .Behavior("MultiblockStructure")
        .Material(EnumBlockMaterial.Ceramic)
        .MaxStackSize(1)
        .VariantGroup(
          "brick",
          "fire",
          "black",
          "brown",
          "cream",
          "gray",
          "orange",
          "red",
          "tan"
        )
        .Shape("iiex:furnace/hoppertop")
        .Texture(
          "fire1",
          "game:block/clay/brick/four/running/cream1",
          "game:block/clay/brick/four/running/{brick}1"
        )
        .CreativeCommon("*")
        .Replaceable(400)
        .Resistance(3.5f)
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion

  #region Drops

  // A broken hopper drops itself plus whatever burden the tank still held.
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var drops = new List<ItemStack>(
      base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier) ?? []
    );
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityHopperTop be
      && be.TankContents is { } burden
    )
      drops.Add(burden.Clone());
    return [.. drops];
  }

  #endregion

  #region Interaction

  /// <summary>A top hopper answering its clicks through one pipeline.</summary>
  public BlockHopperTop() =>
    Clicks = new ClickPipeline().Rule("charging face", ChargingFace);

  /// <summary>Right-click on the top face: a held charge stack is poured in (Ctrl: the whole stack); an
  /// empty hand does nothing. The build-outline gesture is consumed first; other faces fall through.</summary>
  public ClickPipeline Clicks { get; }

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private static ClickAnswer ChargingFace(StructureClick click) {
    if (
      click.PrincipalSelection.Face != BlockFacing.UP
      || click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      )
        is not BlockEntityHopperTop be
    )
      return ClickAnswer.Pass;

    be.Use(click.Player, click.Ctrl);
    return ClickAnswer.Taken;
  }

  private readonly Dictionary<Type, ItemStack[]> _chargeStacks = [];

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var be =
      world.BlockAccessor.GetBlockEntity(selection.Position)
      as BlockEntityHopperTop;
    List<WorldInteraction> help =
      selection.Face == BlockFacing.UP
        ? be?.InteractionHelp(world, _chargeStacks) ?? []
        : [];

    if (be?.ResolveOwningAnchor() is { StructureComplete: false })
      help.AddRange(BlockBehaviorMultiblockStructure.ProjectionHelp(this));

    return [.. help];
  }

  #endregion
}
