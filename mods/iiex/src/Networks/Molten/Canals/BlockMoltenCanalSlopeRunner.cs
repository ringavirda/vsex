using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Canals;

/// <summary>The slope runner megablock: nine slope steps and the drop in ten cells, set whole against a level canal
/// cell and carrying its metal one block down into the canal start under the drop's lip, or holding it until one stands there, each cell's metal in a hosted
/// <see cref="BEBehaviorMoltenCell"/>.</summary>
[BlockRegister]
public partial class BlockMoltenCanalSlopeRunner
  : BlockFilledMegastructure,
    IMegablockPlacement,
    IFillerInteractionTarget,
    IFillerLightSource,
    IExBlockDefProvider,
    IHandAssemblyPart,
    ISurfaceSource,
    IClickPipelineHost {
  /// <summary>The number of cells of a runner: nine steps and the drop.</summary>
  public const int Cells = 10;

  // Region stepN of the surface file is step N, 1 the highest; step10 is the drop.
  private static string Step(int step) => $"step{step}";

  /// <summary>The surface of step <paramref name="step"/> (1 to <see cref="Cells"/>) as the shape's surface file
  /// gives it, in the principal's north frame.</summary>
  internal SurfaceRegion StepSurface(int step) =>
    MoltenSurfaces.Of(Shape.Base, Step(step));

  /// <inheritdoc/>
  public IEnumerable<SurfaceUse> SurfaceUses() {
    yield return MoltenSurfaces.Use(
      Shape.Base,
      [.. Enumerable.Range(1, Cells).Select(Step)]
    );
  }

  #region Code-first definition

  private static readonly FillerBehaviorSpec StepCell =
    FillerBehaviorSpec.Of<BEBehaviorMoltenCell>();

  /// <summary>The runner in each brick of the canal skin, one variant a side.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    foreach (BlockMoltenCanal.CanalSkin skin in BlockMoltenCanal.CanalSkins) {
      var def = ExBlockDef
        .Create(domain, "molten-canal", $"molten/{skin.Folder}/sloperunner")
        .Class<BlockMoltenCanalSlopeRunner>()
        .EntityClass<BlockEntityMoltenCanalSlopeRunner>()
        .Behavior("ExOrientable")
        .Material(skin.Material)
        .Resistance(2f)
        .Sound("place", "game:block/ceramicplace")
        .Sound("walk", "game:walk/stone")
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .MaxStackSize(8)
        .CreativeCommon("*-slope-*-n")
        .Handbook("molten-canal-slope-*")
        .VariantGroup("type", "slope");
      skin.Variants(def);
      def.SideVariant();
      skin.Texture(def);
      yield return def.ShapeSpunPerOrientation("iiex:molten/canal/sloperunner")
        .HiddenInHand()
        .Layout("iiex:molten/canal/sloperunner")
        .FillerOffsets(Footprint())
        .EntityBehavior<BEBehaviorMoltenCell>()
        .Attribute(
          MoltenSpout.AttributeKey,
          new {
            lip = new[] { 8d, 1.83d, 152.5d },
            landing = -1.6d,
            width = 2f,
            depth = 1f,
            hole = new[] { 8d, 1.83d, 152d },
          }
        )
        .SideSolid(false)
        .SideOpaque(false)
        .LightAbsorption(0)
        .HandLaid(BlockMoltenCanal.LayingTool);
    }
  }

  // The cells steps 2 to 9 and the drop take along +z from step 1 in the north frame, each holding its step's metal.
  private static IReadOnlyList<FillerCellSpec> Footprint() =>
    Enumerable
      .Range(1, Cells - 1)
      .Select(k => new FillerCellSpec(0, 0, k, Behaviors: [StepCell]))
      .ToList();

  #endregion

  /// <summary>The face of the principal its metal comes in by, toward the level canal cell: the runner's side.</summary>
  public BlockFacing InletFace => BlockFacing.FromFirstLetter(Variant["side"]);

  /// <summary>The world positions of the runner's cells for a principal at <paramref name="pos"/>, step 1
  /// first and the drop last; a new list each call.</summary>
  public List<BlockPos> CellPositions(BlockPos pos) {
    Vec3i run = InletFace.Opposite.Normali;
    return
    [
      .. Enumerable
        .Range(0, Cells)
        .Select(k => pos.AddCopy(run.X * k, 0, run.Z * k)),
    ];
  }

  /// <summary>The cell under the drop's lip, where the canal start stands, for a principal at
  /// <paramref name="pos"/>.</summary>
  public BlockPos StartPos(BlockPos pos) => CellPositions(pos)[^1].DownCopy();

  #region Placement

  /// <summary>Whether the canal cell across <paramref name="face"/> opens toward <paramref name="pos"/>.</summary>
  private static bool LevelAt(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockFacing face
  ) =>
    accessor.GetBlock(pos.AddCopy(face)) is BlockMoltenCanal canal
    && canal.HasConnectorAt(face.Opposite);

  /// <summary>The variant that runs away from the player, its inlet toward them.</summary>
  public override Block? PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    world.GetBlock(
      this.WithVariants(
        ["side"],
        [SuggestedHVOrientation(byPlayer, blockSel)[0].Opposite.Code[..1]]
      )
    );

  /// <summary>Refuses with <c>iiex-slopeneedsrun</c> where no level cell opens toward the placing cell. Null where
  /// only another side has one: <see cref="CanPlaceBlock"/> refuses that turn.</summary>
  public string? SiteRefusal(IWorldAccessor world, BlockSelection selection) =>
    BlockFacing.HORIZONTALS.Any(face =>
      LevelAt(world.BlockAccessor, selection.Position, face)
    )
      ? null
      : "iiex-slopeneedsrun";

  /// <summary>Refuses a turn whose inlet meets no level cell while another side's would with
  /// <c>exlib-handassembly-notoffered</c>; else as <see cref="BlockFilledMegastructure.CanPlaceBlock"/>.</summary>
  public override bool CanPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    if (
      !LevelAt(world.BlockAccessor, blockSel.Position, InletFace)
      && SiteRefusal(world, blockSel) == null
    ) {
      failureCode = "exlib-handassembly-notoffered";
      return false;
    }
    return base.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode);
  }

  /// <summary>Accepts every placement <see cref="CanPlaceBlock"/> lets stand.</summary>
  public bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode = null;
    return true;
  }

  /// <summary>Ranks the runner whose inlet meets the aimed level cell first.</summary>
  public int CandidateRank(
    IWorldAccessor world,
    BlockSelection selection,
    Block candidate
  ) =>
    candidate is BlockMoltenCanalSlopeRunner runner
    && runner.InletFace == selection.Face.Opposite
    && LevelAt(
      world.BlockAccessor,
      HandAssemblyTarget
        .Resolve(world.BlockAccessor, selection, candidate)
        .Cell,
      runner.InletFace
    )
      ? 0
      : 1;

  /// <summary>Whether a canal start stands under the drop's lip of a runner whose principal is at
  /// <paramref name="pos"/>.</summary>
  public bool HasStart(IBlockAccessor accessor, BlockPos pos) =>
    accessor.GetBlock(StartPos(pos)) is BlockMoltenCanalStart;

  /// <summary>Marks the cell under the drop's lip, open while no canal start stands there.</summary>
  public IEnumerable<(BlockPos Cell, bool Open)> CellMarks(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate
  ) =>
    candidate is BlockMoltenCanalSlopeRunner runner
      ? [(runner.StartPos(pos), !runner.HasStart(world.BlockAccessor, pos))]
      : [];

  #endregion

  #region Light

  /// <summary>The runner's glow at its drop cell, where the stream falls; every other cell stays dark.</summary>
  public byte[] GetFillerLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos principalPos,
    BlockPos fillerPos,
    ItemStack? stack
  ) {
    if (
      blockAccessor.GetBlockEntity(principalPos)
        is BlockEntityMoltenCanalSlopeRunner { LitGlow: > 0 and var glow }
      && fillerPos.Equals(CellPositions(principalPos)[^1])
    )
      return [8, 7, glow];
    return base.GetLightHsv(blockAccessor, principalPos, stack);
  }

  #endregion

  #region Interaction (crowbar and chisel on any cell)

  private readonly ClickPipeline _clicks;

  public BlockMoltenCanalSlopeRunner() =>
    _clicks = new ClickPipeline()
      .Before("crowbar", Crowbar)
      .Rule("chisel", ChipOut);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    MoltenBar.IsHeldBy(byPlayer)
      ? MoltenBar.Step(secondsUsed, world, byPlayer, blockSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (MoltenBar.IsHeldBy(byPlayer))
      MoltenBar.Stop(secondsUsed, world, byPlayer, blockSel);
    base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  private static ClickAnswer Crowbar(StructureClick click) =>
    MoltenBar.Start(click.World, click.Player, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static ClickAnswer ChipOut(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityMoltenCanalSlopeRunner runner
    && MoltenChisel.TryChisel(
      click.World,
      click.Player,
      click.ClickedCell,
      runner,
      ExSounds.StoneCrush
    ) != ChiselOutcome.NotChiseling
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

  /// <summary>The chisel and crowbar help while the runner holds set metal.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
      is not IChiselableMolten { HasChiselableContent: true }
    )
      return baseHelp;
    return
    [
      MoltenChisel.ChiselHelp(world, "iiex:blockhelp-canal-clearsolidified"),
      .. MoltenBar.Help(world, selection.Position),
      .. baseHelp,
    ];
  }

  #endregion

  #region Break and drops

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var spills = MoltenSpill.LiquidAt(world, CellPositions(pos));
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    MoltenSpill.Land(world, spills, byPlayer?.PlayerUID ?? "");
  }

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    ItemStack[] drops = base.GetDrops(
      world,
      pos,
      byPlayer,
      dropQuantityMultiplier
    );
    return
      world.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityMoltenCanalSlopeRunner runner
      ? [.. drops, .. runner.SetMetalDrops()]
      : drops;
  }

  #endregion
}
