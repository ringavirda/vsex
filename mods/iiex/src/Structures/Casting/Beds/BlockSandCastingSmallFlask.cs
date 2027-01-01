using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>
/// The 1x1 small flask block: the code-first definition and the right-click route to
/// <see cref="BlockEntitySandStation.OnInteract"/>.
/// </summary>
[BlockRegister]
public partial class BlockSandCastingSmallFlask
  : Block,
    IExBlockDefProvider,
    IClickPipelineHost {
  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [SmallFlask(domain)];

  private static ExBlockDef SmallFlask(string domain) =>
    ExBlockDef
      .Create(domain, "casting-smallflask", "casting/smallflask")
      .Class<BlockSandCastingSmallFlask>()
      .EntityClass<BlockEntitySandCastingCell>()
      .Material(EnumBlockMaterial.Wood)
      .MiningTier(0)
      .Resistance(3.5f)
      .MaxStackSize(16)
      .Behavior("ExOrientable")
      .Attribute(
        "sandStation",
        new {
          station = "smallflask",
          cup = BlockEntitySandCastingCell.SmallFlaskCupVoxels,
        }
      )
      .Attribute(
        MoltenSpout.AttributeKey,
        BlockEntitySandCastingCell.SmallFlaskSpout
      )
      .EntityBehavior<BEBehaviorMoltenCell>(
        new JObject { ["capacity"] = 200, ["drainFitting"] = true }
      )
      .SideVariant()
      .ShapeSpunPerOrientation("iiex:casting/sandcastingsmallflask")
      .Texture("plank", "game:block/wood/planks/pine1")
      .Texture("backing", "game:block/stone/sand/basalt")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Texture("burned", "game:block/clay/vessel/sides/burned")
      .Texture("andesite", GreenSandItemDefinitions.Texture)
      .CreativeTab("general", "*-n")
      .CreativeTab("iiex", "*-n")
      .SingleSelectionBox(0f, 0f, 0f, 1f, 1f, 1f)
      .SingleCollisionBox(0f, 0f, 0f, 1f, 0.875f, 1f)
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false);

  #endregion

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var spills = MoltenSpill.LiquidAt(world, [pos]);
    ItemStack[] castings =
      (
        world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySandCastingCell
      )?.BreakHarvest() ?? [];
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    foreach (ItemStack stack in castings)
      world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));
    MoltenSpill.Land(world, spills, byPlayer?.PlayerUID ?? "");
  }

  #region Incandescent block light

  /// <summary>Emits the glow of the metal in the cavity at the principal's cell.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos? pos,
    ItemStack? stack = null
  ) =>
    BlockEntitySandCastingCell.GlowHsv(blockAccessor, pos)
    ?? base.GetLightHsv(blockAccessor, pos, stack);

  #endregion

  #region Interaction

  private readonly FlaskHelp _help = new("iiex:smallflask");

  /// <summary>Help for the flask's next click: ram the moulding sand, imprint or press a pattern, shake the
  /// casting out, each only while the flask is in the state its click needs.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    return
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is BlockEntitySandCastingCell cell
      ? [.. _help.Drag(world, cell), .. baseHelp]
      : baseHelp;
  }

  private readonly ClickPipeline _clicks = new ClickPipeline().Rule(
    "station",
    Work
  );

  /// <summary>The flask's station verbs on any box.</summary>
  public ClickPipeline Clicks => _clicks;

  private static ClickAnswer Work(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntitySandCastingCell cell
    && cell.OnInteract(click.Player)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    ControlPress.Holds(byPlayer, blockSel.Position)
    || base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    ControlPress.End(byPlayer);
    base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  public override bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    EnumItemUseCancelReason cancelReason
  ) {
    ControlPress.End(byPlayer);
    return base.OnBlockInteractCancel(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      cancelReason
    );
  }

  #endregion
}
