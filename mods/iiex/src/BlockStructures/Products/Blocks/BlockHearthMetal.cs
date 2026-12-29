using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Products.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Products.Blocks;

/// <summary>
/// One block of a shaft furnace's hearth pool (<c>iiex:hearthmetal-{pigiron|castiron}</c>), drawn as a window onto
/// the <see cref="HearthPool"/> its furnace owns. A renderer, not a container: no save, no cells. A crowbar breaks
/// one use of the set layers out at a time.
/// </summary>
[BlockRegister]
public partial class BlockHearthMetal
  : Block,
    IExBlockDefProvider,
    ICrowbarVerb,
    IClickPipelineHost {
  /// <summary>One blocktype, two metals, distinguished by texture.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "hearthmetal")
        .VariantGroup("metal", "pigiron", "castiron")
        .Class<BlockHearthMetal>()
        .EntityClass<BlockEntityHearthMetal>()
        .Material(EnumBlockMaterial.Metal)
        .Shape("game:block/basic/cube")
        // Bright sheet for the blast furnace's pig, dull tarnish for the cupola's cast iron.
        .TextureByType("*-pigiron", "all", "game:block/metal/sheet-plain/iron5")
        .TextureByType("*-castiron", "all", "game:block/metal/tarnished/iron")
        .TextureByType(
          "*-pigiron",
          SetIronKey,
          "game:block/metal/sheet-plain/iron5"
        )
        .TextureByType(
          "*-castiron",
          SetIronKey,
          "game:block/metal/tarnished/iron"
        )
        .TextureByType(
          "*-pigiron",
          LiquidIronKey,
          "game:block/metal/tarnished/iron"
        )
        .TextureByType("*-castiron", LiquidIronKey, "iiex:block/metal/castiron")
        .Texture(SandKey, GreenSandItemDefinitions.Texture)
        .Texture(LiquidSlagKey, SlagItemDefinitions.Texture)
        .Texture(SetSlagKey, SlagItemDefinitions.Texture)
        .Texture(CokeKey, "game:block/coal/coke")
        .Texture(CharcoalKey, "game:block/coal/charcoal")
        .NonSolid()
        .LightAbsorption(0)
        .Resistance(20f)
        .MaxStackSize(8)
        .MiningTier(5)
        .SingleCollisionBox(0f, 0f, 0f, 1f, 0f, 1f)
        .SingleSelectionBox(0f, 0f, 0f, 1f, 0f, 1f)
        .MetalSounds(),
    ];

  #region Band geometry

  /// <summary>Texture key of the sand bottom.</summary>
  public const string SandKey = "sand";

  /// <summary>Texture key of liquid iron.</summary>
  public const string LiquidIronKey = "liquidiron";

  /// <summary>Texture key of liquid slag.</summary>
  public const string LiquidSlagKey = "liquidslag";

  /// <summary>Texture key of set iron.</summary>
  public const string SetIronKey = "setiron";

  /// <summary>Texture key of set slag.</summary>
  public const string SetSlagKey = "setslag";

  /// <summary>Texture key of a coke bed.</summary>
  public const string CokeKey = "coke";

  /// <summary>Texture key of a charcoal bed.</summary>
  public const string CharcoalKey = "charcoal";

  /// <summary>Block-local height of one band, as a fraction of a block.</summary>
  public const float BandHeight = 1f / ChargeColumn.BandsPerBlock;

  /// <summary>
  /// A drawn stripe of the pool in block-local units, 0 the block floor and 1 its ceiling.
  /// </summary>
  /// <param name="Layer">What the stripe is.</param>
  /// <param name="FromY">Bottom of the stripe.</param>
  /// <param name="ToY">Top of the stripe.</param>
  /// <param name="Band">Heat band of the stripe, see <see cref="HeatGlow.Band(float)"/>; 0 draws it cold, as
  /// the sand bottom always is.</param>
  public readonly record struct HearthSlab(
    PoolLayer Layer,
    float FromY,
    float ToY,
    byte Band = 0
  );

  /// <summary>The heat <paramref name="slab"/> is drawn with, by the fuel rule for a bed.</summary>
  public static HeatShape HeatOfSlab(in HearthSlab slab) =>
    BlockChargePile.HeatOfBand(slab.Band, IsBed(slab.Layer), metal: false);

  /// <summary>Whether <paramref name="layer"/> is liquid metal or slag.</summary>
  public static bool IsLiquid(PoolLayer layer) =>
    layer is PoolLayer.LiquidIron or PoolLayer.LiquidSlag;

  /// <summary>The texture key a stripe of <paramref name="layer"/> is drawn in.</summary>
  public static string TextureKeyOf(PoolLayer layer) =>
    layer switch {
      PoolLayer.Sand => SandKey,
      PoolLayer.LiquidIron => LiquidIronKey,
      PoolLayer.LiquidSlag => LiquidSlagKey,
      PoolLayer.SetIron => SetIronKey,
      PoolLayer.Coke => CokeKey,
      PoolLayer.Charcoal => CharcoalKey,
      _ => SetSlagKey,
    };

  /// <summary>The stripes <paramref name="runs"/> draw, bottom-first and touching, cut off at the top of the block.</summary>
  /// <param name="runs">The pool's runs, floor first; null for none.</param>
  /// <param name="bed">The fuel layer the column over the pool stands on, which fills the block from the top of the
  /// last pool stripe to its ceiling; null for no bed. Nothing is drawn of it once the pool reaches the ceiling.</param>
  /// <param name="bedBand">Heat band of the bed stripe.</param>
  public static List<HearthSlab> SlabsOf(
    IReadOnlyList<PoolBandRun>? runs,
    PoolLayer? bed = null,
    byte bedBand = 0
  ) {
    var slabs = new List<HearthSlab>();
    if (runs == null)
      return slabs;

    double band = 0;
    foreach (PoolBandRun run in runs) {
      double top = Math.Min(band + run.Bands, ChargeColumn.BandsPerBlock);
      if (run.Bands <= 0 || top <= band)
        continue;
      slabs.Add(
        new HearthSlab(
          run.Layer,
          (float)(band * BandHeight),
          (float)(top * BandHeight),
          (byte)HeatGlow.Band(run.Temperature)
        )
      );
      band = top;
    }
    if (bed is { } fuel && band < ChargeColumn.BandsPerBlock)
      slabs.Add(new HearthSlab(fuel, (float)(band * BandHeight), 1f, bedBand));
    return slabs;
  }

  /// <summary>Whether <paramref name="layer"/> is a fuel bed over the pool rather than the pool itself.</summary>
  public static bool IsBed(PoolLayer layer) =>
    layer is PoolLayer.Coke or PoolLayer.Charcoal;

  /// <summary>How far up the block the pool stands, 0..1; the bed does not count.</summary>
  public static float HeightOf(IReadOnlyList<HearthSlab> slabs) {
    float height = 0f;
    foreach (HearthSlab slab in slabs)
      if (!IsBed(slab.Layer))
        height = slab.ToY;
    return height;
  }

  /// <summary>How far up the block the set layers stand, 0..1: the top of the last set stripe under any liquid; the
  /// sand bottom does not count.</summary>
  public static float SolidHeightOf(IReadOnlyList<HearthSlab> slabs) {
    float height = 0f;
    foreach (HearthSlab slab in slabs) {
      if (slab.Layer is PoolLayer.LiquidIron or PoolLayer.LiquidSlag)
        break;
      if (slab.Layer != PoolLayer.Sand && !IsBed(slab.Layer))
        height = slab.ToY;
    }
    return height;
  }

  /// <summary>Incandescent block light off the hottest layer of the pool.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos) is BlockEntityHearthMetal window
    ) {
      byte val = window.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  #endregion

  #region Collision and selection

  private static readonly Cuboidf[] Nothing = [];

  // The selection box keeps the sand bottom even with nothing else drawn.
  private static Cuboidf[] BoxesAt(
    IBlockAccessor accessor,
    BlockPos pos,
    bool solid
  ) {
    float height = accessor.GetBlockEntity(pos) is BlockEntityHearthMetal window
      ? (solid ? window.SolidHeight : window.FillHeight)
      : 0f;
    return height <= 0f ? Nothing : [new Cuboidf(0f, 0f, 0f, 1f, height, 1f)];
  }

  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor accessor,
    BlockPos pos
  ) => BoxesAt(accessor, pos, solid: true);

  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor accessor,
    BlockPos pos
  ) => BoxesAt(accessor, pos, solid: false);

  #endregion

  private readonly ClickPipeline _clicks;

  public BlockHearthMetal() =>
    _clicks = new ClickPipeline()
      .Before("crowbar", Crowbar)
      .Rule("chisel", ChipOut);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  /// <summary>A crowbar or a chisel with a hammer breaks the set metal out of this hearth block; the chisel
  /// takes it only once the pool is hardened, and wears no tool.</summary>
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
      is BlockEntityHearthMetal be
    && ExInteraction
      .Of(click.World, click.Player, click.PrincipalSelection)
      .HeldIs(EnumTool.Chisel)
    && MoltenChisel.TryChisel(
      click.World,
      click.Player,
      click.PrincipalSelection.Position,
      be,
      ExSounds.AnvilHit,
      damageChisel: false,
      yOffset: 0.5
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
  ) {
    var help = new List<WorldInteraction>(
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? []
    );
    help.AddRange(MoltenBar.Help(world, selection.Position));
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
      is IChiselableMolten { CanChiselOut: true }
    )
      help.Add(
        MoltenChisel.ChiselHelp(world, "iiex:blockhelp-hearthmetal-chisel")
      );
    return [.. help];
  }

  /// <summary>Prints nothing: the pool breaks out by crowbar or chisel, not by the tool tier vanilla's line names.</summary>
  public override void AddMiningTierInfo(
    StringBuilder sb,
    IWorldAccessor world,
    BlockPos pos
  ) { }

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

  /// <summary>A shovel digs the charge column under the window, one band a break. A window a furnace owns otherwise
  /// spills its share of the liquid pool onto an iron floor, its cell clear for the puddle until the furnace redraws
  /// the windows; with no liquid, a completed break is one break-out use of the set layers, its recovery dropped at
  /// the cell. An ordinary break with liquid in the pool is refused by <see cref="MoltenBreakGuard"/> first.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntityHearthMetal { Furnace: { } furnace } window
    ) {
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
      return;
    }

    if (
      byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible is { Tool: EnumTool.Shovel }
    ) {
      if (world.Side != EnumAppSide.Server)
        return;
      ItemStack? dug = window.TryDig(out Vec3d at, out bool taken);
      if (dug != null)
        world.SpawnItemEntity(dug, at);
      if (taken)
        return;
    }

    List<BlockEntityShaftFurnace.PoolShare> shares = furnace.SplicePoolShare();
    if (shares.Count == 0) {
      if (
        window is IChiselableMolten { CanBreakOut: true } set
        && set.ChiselOut() is { } drop
      )
        world.SpawnItemEntity(drop, pos.ToVec3d().Add(0.5, 0.5, 0.5));
      furnace.SyncPool();
      return;
    }

    world.BlockAccessor.SetBlock(0, pos);
    foreach (BlockEntityShaftFurnace.PoolShare share in shares)
      MoltenSpill.Land(
        world,
        pos,
        share.MetalCode,
        share.Layer.Temperature,
        share.Layer.Units
      );
    furnace.SyncPool();
  }

  /// <summary>Always empty: the furnace holds the pool.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [];
}
