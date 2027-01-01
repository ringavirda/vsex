using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Materials;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Puddles;

/// <summary>
/// Metal spilled on a floor, or slag fallen as a heap: one flat cell hosting a molten cell that cools on its own and is
/// chiselled or broken into bits (slag for a heap) once hard. Placed by <see cref="MoltenSpill.Land"/>, never by hand.
/// </summary>
[BlockRegister]
public partial class BlockMoltenPuddle
  : Block,
    IExBlockDefProvider,
    ICrowbarVerb,
    IMoltenPuddleBlock,
    ISurfaceSource,
    IClickPipelineHost {
  /// <summary>The block <see cref="MoltenSpill.Land"/> places for metal.</summary>
  public static readonly AssetLocation PuddleCode = new("iiex", "moltenpuddle");

  /// <summary>The block <see cref="MoltenSpill.Land"/> places for slag.</summary>
  public static readonly AssetLocation HeapCode = new("iiex", "slagheap");

  /// <inheritdoc/>
  public bool TakesSlag => HeapCode.Equals(Code);

  /// <inheritdoc/>
  public IEnumerable<SurfaceUse> SurfaceUses() =>
    Enumerable.Range(0, 16).Select(PuddleShapes.Use);

  /// <summary>Metal units one puddle cell holds.</summary>
  public const int CellCapacity = 100;

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Definition(
        domain,
        PuddleCode.Path,
        "game:block/metal/tarnished/iron",
        EnumBlockMaterial.Metal
      ),
      Definition(
        domain,
        HeapCode.Path,
        SlagItemDefinitions.Texture,
        EnumBlockMaterial.Stone
      ),
    ];

  private static ExBlockDef Definition(
    string domain,
    string code,
    string texture,
    EnumBlockMaterial material
  ) =>
    ExBlockDef
      .Create(domain, code)
      .Class<BlockMoltenPuddle>()
      .EntityClass<BlockEntityMoltenPuddle>()
      .EntityBehavior<BEBehaviorMoltenCell>(
        new JObject { ["capacity"] = CellCapacity, ["solidifies"] = true }
      )
      .Material(material)
      .Shape("iiex:molten/puddle/puddle-none")
      .Texture("metal", texture)
      .NoDrops()
      .NonSolid()
      .LightAbsorption(0)
      .Resistance(1f)
      .SingleCollisionBox(0f, 0f, 0f, 1f, 0.0625f, 1f)
      .SingleSelectionBox(0f, 0f, 0f, 1f, 0.0625f, 1f)
      .HandbookExclude()
      .MetalSounds();

  private ICoreAPI? _api;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    _api = api;
  }

  /// <summary>Emits incandescent block light off the liquid metal the puddle holds.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos) is BlockEntityMoltenPuddle be
    ) {
      byte val = be.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityMoltenPuddle puddle
    )
      puddle.OnNeighbourChanged();
  }

  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    DrawnBox(blockAccessor, pos) ?? base.GetCollisionBoxes(blockAccessor, pos);

  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    DrawnBox(blockAccessor, pos) ?? base.GetSelectionBoxes(blockAccessor, pos);

  /// <summary>The bounding box of the boxes the cell's shape draws at its fill level, or null before the shape is known.</summary>
  private Cuboidf[]? DrawnBox(IBlockAccessor blocks, BlockPos pos) =>
    _api != null
    && blocks.GetBlockEntity(pos) is BlockEntityMoltenPuddle puddle
    && PuddleShapes.Get(_api, PuddleShapes.MaskAt(blocks, pos)) is { } entry
      ? [PuddleShapes.Bounds(entry.Levels[puddle.Level - 1])]
      : null;

  private readonly ClickPipeline _clicks;

  public BlockMoltenPuddle() =>
    _clicks = new ClickPipeline()
      .Before("crowbar", Crowbar)
      .Rule("chisel", ChipOut);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private static ClickAnswer Crowbar(StructureClick click) =>
    MoltenBar.Start(click.World, click.Player, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static ClickAnswer ChipOut(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityMoltenPuddle puddle
    && MoltenChisel.TryChisel(
      click.World,
      click.Player,
      click.PrincipalSelection.Position,
      puddle,
      ExSounds.AnvilHit,
      yOffset: 0.2
    ) != ChiselOutcome.NotChiseling
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>Continues the crowbar hold; any other use is the base's.</summary>
  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    MoltenBar.IsHeldBy(byPlayer)
      ? MoltenBar.Step(secondsUsed, world, byPlayer, blockSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  /// <summary>Whether a crowbar would break set metal out of this cell, see <see cref="MoltenBar.Acts"/>.</summary>
  public bool CrowbarActs(IBlockAccessor blocks, BlockPos pos) =>
    MoltenBar.Acts(blocks, pos);

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      .. MoltenBar.Help(world, selection.Position),
    ];

  /// <summary>Ends the crowbar hold, breaking the set metal out; any other use is the base's.</summary>
  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (MoltenBar.IsHeldBy(byPlayer))
      MoltenBar.Stop(secondsUsed, world, byPlayer, blockSel);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var spills = MoltenSpill.LiquidAt(world, [pos]);
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;

    if (spills.Count > 0)
      ExSounds.PlayAt(world, pos, ExSounds.Sizzle);
    MoltenSpill.Land(world, spills, byPlayer?.PlayerUID ?? "");
  }

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityMoltenPuddle { Cell: { Solidified: true } cell } puddle
    && cell.GetSpillRecoveryDrop(world, puddle.Yield) is { } bits
      ? [bits]
      : [];
}
