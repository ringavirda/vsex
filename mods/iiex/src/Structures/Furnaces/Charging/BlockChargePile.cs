using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>One horizontal slice of a shaft column, drawn as a 16-band window onto the
/// <see cref="ChargeColumn"/> its furnace owns. A renderer, not a container: no inventory, no
/// per-block save.</summary>
[BlockRegister]
public partial class BlockChargePile
  : Block,
    IExBlockDefProvider,
    IClickPipelineHost {
  #region Code-first definition

  /// <summary>The block code <c>SyncChargeBlocks</c> places into a chargeable cell; must match the
  /// code the def renders (<c>iiex:furnace-chargepile</c>).</summary>
  public static readonly AssetLocation PileCode = new(
    "iiex",
    "furnace-chargepile"
  );

  /// <summary>No creative-inventory entry and no drops: the pile is materialised by the furnace,
  /// never hand-placed.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/chargepile")
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "chargepile")
        .Class<BlockChargePile>()
        .EntityClass<BlockEntityChargePile>()
        .Material(EnumBlockMaterial.Soil)
        // A pile is a cell of the furnace layout, previewed and completed like a door or a tap.
        .Behavior("MultiblockStructure")
        .Shape("iiex:furnace/chargepile")
        // One pile group is drawn by the block entity for the material it holds.
        .ShapeSelectiveElements(CokeElement + "/*")
        .Texture("coke", "game:block/coal/coke")
        // The two fuel stripes must stay visually distinct; priced apart in materialroles.json.
        .Texture("charcoal", "game:block/coal/charcoal")
        // The burden stripe reuses the burden item's own ore-coal mix texture.
        .Texture("burden", "game:block/coal/orecoalmix")
        .Texture("coal", "game:block/coal/bituminous")
        .Texture("scrap", "game:block/metal/tarnished/iron")
        .Texture("kilncharge", "iiex:item/resource/kilncharge")
        .Texture("roastedore", "iiex:item/resource/roasted-ironstone")
        .Texture("clinker", "iiex:item/resource/oreclinker")
        .Texture("flint", "game:block/stone/flint")
        .Texture("calcinedflint", "game:item/resource/crushed/lime")
        .NoDrops()
        // Loose shaft material: no face culling, no light absorption.
        .NonSolid()
        .LightAbsorption(0)
        .Replaceable(100)
        .Resistance(1.2f)
        .MaterialDensity(600)
        // Declared flat; the real boxes are computed per block entity below.
        .SingleCollisionBox(0f, 0f, 0f, 1f, 0f, 1f)
        .SingleSelectionBox(0f, 0f, 0f, 1f, 0f, 1f)
        .Sound("walk", "game:walk/gravel")
        .Sound("place", "game:block/loosestone")
        .SoundByTool(EnumTool.Shovel, "game:block/gravel", "game:block/gravel")
        // Not obtainable; documented on the furnace's handbook page.
        .HandbookExclude(),
    ];

  #endregion

  #region Band geometry

  /// <summary>Shape element drawing coke, and the fallback for any material not named below.</summary>
  public const string CokeElement = "Coke";

  /// <summary>Shape element drawing charcoal.</summary>
  public const string CharcoalElement = "Charcoal";

  /// <summary>Shape element drawing the ore-bearing charge.</summary>
  public const string BurdenElement = "Burden";

  /// <summary>Shape element drawing coal.</summary>
  public const string CoalElement = "Coal";

  /// <summary>Shape element drawing scrap and pig iron.</summary>
  public const string ScrapElement = "Scrap";

  /// <summary>Shape element drawing the kiln charge.</summary>
  public const string KilnChargeElement = "KilnCharge";

  /// <summary>Shape element drawing roasted ironstone.</summary>
  public const string RoastedOreElement = "RoastedOre";

  /// <summary>Shape element drawing ore clinker.</summary>
  public const string ClinkerElement = "Clinker";

  /// <summary>Shape element drawing flint.</summary>
  public const string FlintElement = "Flint";

  /// <summary>Shape element drawing calcined flint.</summary>
  public const string CalcinedFlintElement = "CalcinedFlint";

  /// <summary>Block-local height of one band, as a fraction of a block.</summary>
  public const float BandHeight = 1f / ChargeColumn.BandsPerBlock;

  /// <summary>
  /// A drawn stripe: one <see cref="ChargeBandRun"/> placed at its height in the block, in block-local
  /// units where 0 is the block floor and 1 its ceiling.
  /// </summary>
  /// <param name="Material">Item code the run draws, as <see cref="ChargeSegment.Material"/>.</param>
  /// <param name="Mix">Burden composition of the segment it came from; <c>default</c> for fuel.</param>
  /// <param name="FromY">Bottom of the stripe.</param>
  /// <param name="ToY">Top of the stripe.</param>
  /// <param name="Band">Heat band of the stripe, see <see cref="HeatGlow.Band(float)"/>; 0 draws it cold.</param>
  public readonly record struct ChargeBandSlab(
    string Material,
    BurdenMix Mix,
    float FromY,
    float ToY,
    byte Band = 0
  );

  /// <summary>Whether <paramref name="slab"/> draws as embers: fuel in a band that
  /// <see cref="HeatGlow.Embers"/>.</summary>
  public static bool DrawsAsEmbers(in ChargeBandSlab slab) =>
    BlockEntityFurnaceCore.IsFuelCode(slab.Material)
    && HeatGlow.Embers(slab.Band);

  /// <summary>The heat <paramref name="slab"/> is drawn with, by the fuel rule for a fuel.</summary>
  public static HeatShape HeatOfSlab(in ChargeBandSlab slab) =>
    HeatOfBand(
      slab.Band,
      BlockEntityFurnaceCore.IsFuelCode(slab.Material),
      ElementOf(slab.Material) == ScrapElement
    );

  /// <summary>The heat a stripe of <paramref name="band"/> is drawn with.</summary>
  /// <param name="band">0..<see cref="HeatGlow.TopBand"/>.</param>
  /// <param name="fuel">Whether the stripe is fuel, see <see cref="HeatShape.Fuel"/>.</param>
  /// <param name="metal">Whether the stripe is metal pieces, drawn as <see cref="HeatShape.At"/>; other stripes
  /// that are no fuel are drawn as <see cref="HeatShape.Surface"/>.</param>
  internal static HeatShape HeatOfBand(int band, bool fuel, bool metal) {
    float? temperature = band > 0 ? HeatGlow.BandTemp(band) : null;
    if (fuel)
      return HeatShape.Fuel(temperature);
    return metal ? HeatShape.At(temperature) : HeatShape.Surface(temperature);
  }

  /// <summary><see cref="SlabsOf"/> of block <paramref name="blockIndex"/> of <paramref name="column"/>, each stripe
  /// in the heat band of its hottest unit; none for a null column.</summary>
  /// <param name="perBlock">Charge units a block of the column holds; above 0.</param>
  public static List<ChargeBandSlab> GlowingSlabsOf(
    ChargeColumn? column,
    int blockIndex,
    int perBlock
  ) {
    if (column == null || blockIndex < 0)
      return [];
    List<ChargeBandSlab> slabs = SlabsOf(column.BandsAt(blockIndex, perBlock));
    int start = blockIndex * perBlock;
    for (int i = 0; i < slabs.Count; i++) {
      int from = start + (int)MathF.Round(slabs[i].FromY * perBlock);
      int to = start + (int)MathF.Round(slabs[i].ToY * perBlock);
      float peak = column.PeakTemperature(from, Math.Max(1, to - from));
      slabs[i] = slabs[i] with { Band = (byte)HeatGlow.Band(peak) };
    }
    return slabs;
  }

  /// <summary>Incandescent block light off the hottest band this pile draws.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos) is BlockEntityChargePile pile
    ) {
      byte val = pile.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  /// <summary>The stripes <paramref name="runs"/> draw, bottom-first and touching, up to
  /// <see cref="HeightOf"/>.</summary>
  public static List<ChargeBandSlab> SlabsOf(IReadOnlyList<ChargeBandRun>? runs) {
    var slabs = new List<ChargeBandSlab>();
    if (runs == null)
      return slabs;

    int band = 0;
    foreach (ChargeBandRun run in runs) {
      if (run.Bands <= 0)
        continue;
      int top = Math.Min(band + run.Bands, ChargeColumn.BandsPerBlock);
      if (top <= band)
        break;
      slabs.Add(
        new ChargeBandSlab(
          run.Material,
          run.Mix,
          band * BandHeight,
          top * BandHeight
        )
      );
      band = top;
    }
    return slabs;
  }

  /// <summary>How far up the block the charge stands: 0 above the stockline, 1 for a full block.</summary>
  public static float HeightOf(IReadOnlyList<ChargeBandRun>? runs) {
    if (runs == null)
      return 0f;
    int bands = 0;
    foreach (ChargeBandRun run in runs)
      bands += Math.Max(0, run.Bands);
    return Math.Min(bands, ChargeColumn.BandsPerBlock) * BandHeight;
  }

  /// <summary>Which shape element draws <paramref name="material"/>: burden, charcoal, coal, scrap, a kiln material, or
  /// coke for everything else; runs on the tesselation thread.</summary>
  public static string ElementOf(string? material) {
    if (string.IsNullOrEmpty(material))
      return CokeElement;
    int colon = material.IndexOf(':');
    string path = colon >= 0 ? material[(colon + 1)..] : material;
    // Burden first: it is the one stripe tested by suffix, and a burden code can never also be a fuel.
    if (path.EndsWith("burden", StringComparison.Ordinal))
      return BurdenElement;
    if (FuelBedRegistry.For(material)?.As == FuelKind.Charcoal)
      return CharcoalElement;
    if (path.Contains("coal", StringComparison.Ordinal))
      return CoalElement;
    if (
      path.StartsWith("metalbit", StringComparison.Ordinal)
      || path.StartsWith("metalchunk", StringComparison.Ordinal)
      || path.StartsWith("metallump", StringComparison.Ordinal)
      || path.StartsWith("pig", StringComparison.Ordinal)
      || path.StartsWith("anvil", StringComparison.Ordinal)
    )
      return ScrapElement;
    // The kiln's own materials, by path: charge, its roasted, fused and flint products.
    if (path == "kilncharge")
      return KilnChargeElement;
    if (path.StartsWith("roasted", StringComparison.Ordinal))
      return RoastedOreElement;
    if (path == "oreclinker")
      return ClinkerElement;
    if (path == "calcined-flint")
      return CalcinedFlintElement;
    if (path == "flint")
      return FlintElement;
    // Fallback: an unknown material draws as coke.
    return CokeElement;
  }

  #endregion

  #region Collision and selection

  // The selection box keeps a one-band floor even with nothing drawn.
  private static readonly Cuboidf[] Nothing = [];

  private Cuboidf[] BoxesAt(IBlockAccessor accessor, BlockPos pos, float floor) {
    float height = accessor.GetBlockEntity(pos) is BlockEntityChargePile pile
      ? ControlBoxes.Guarded(this, pos, () => pile.FillHeight, pile.DrawnHeight)
      : 0f;
    height = Math.Max(height, floor);
    return height <= 0f ? Nothing : [new Cuboidf(0f, 0f, 0f, 1f, height, 1f)];
  }

  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor accessor,
    BlockPos pos
  ) => BoxesAt(accessor, pos, 0f);

  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor accessor,
    BlockPos pos
  ) => BoxesAt(accessor, pos, BandHeight);

  #endregion

  #region Break safety

  /// <summary>Always empty: the furnace holds the charge.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1
  ) => [];

  /// <summary>A shovel digs one band out of the column at this height and drops it; the pile stays
  /// standing. Any other tool or an empty hand does nothing to a pile the furnace owns. An orphan pile
  /// breaks out like any block.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntityChargePile { BelongsToFurnace: true } pile
    ) {
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
      return;
    }

    if (world.Side != EnumAppSide.Server)
      return;

    if (!ShovelDig.IsShovel(byPlayer?.InventoryManager?.ActiveHotbarSlot))
      return;
    if (BlockBreak.Refused(this, world, pos, byPlayer, dropQuantityMultiplier))
      return;
    if (pile.TryDig(out Vec3d at) is not { } dug)
      return;

    world.SpawnItemEntity(dug, at);
    pile.ResyncOwner();
  }

  #endregion

  #region Placement

  /// <summary>Refuses hand placement outside a shaft whose core owns the cell.</summary>
  public override bool CanPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    // The shaft test runs before the base check.
    if (
      BlockEntityMultiblockStructure.FindAnchorOwning<BlockEntityFurnaceCore>(
        world,
        blockSel.Position,
        BlockEntityFurnaceCore.ComponentScanHorizontal,
        BlockEntityFurnaceCore.ComponentScanBelow,
        BlockEntityFurnaceCore.ComponentScanAbove
      )
        is not { } core
      || core.ChargeColumnAt(blockSel.Position, out _) == null
    ) {
      failureCode = "iiex-chargepile-notinshaft";
      return false;
    }

    return base.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode);
  }

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  public BlockChargePile() =>
    _clicks = new ClickPipeline().Rule("pile", Swallow);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  private static ClickAnswer Swallow(StructureClick click) {
    if (
      click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      )
      is not BlockEntityChargePile
    )
      return ClickAnswer.Pass;
    return click.Held?.Collectible is { Tool: EnumTool.Shovel }
      ? ClickAnswer.Refused("iiex-chargepile-shovel")
      : ClickAnswer.Taken;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var help = new List<WorldInteraction>
    {
      new()
      {
        ActionLangCode = IiexLang.ChargepileHelpDig,
        MouseButton = EnumMouseButton.Left,
        Itemstacks = ObjectCacheUtil.GetToolStacks(world.Api, EnumTool.Shovel),
      },
    };
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is BlockEntityChargePile pile
      && pile.ResolveOwningAnchor() is { StructureComplete: false }
    )
      help.AddRange(BlockBehaviorMultiblockStructure.ProjectionHelp(this));
    return [.. help];
  }

  #endregion
}
