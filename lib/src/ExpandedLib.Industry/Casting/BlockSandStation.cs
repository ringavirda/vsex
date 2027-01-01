using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Casting;

/// <summary>A sand station block of one cell or, by its layout or <c>fillerOffsets</c>, of many: a right-click on any
/// cell goes to its <see cref="BlockEntitySandStation"/>; broken, it shakes out a set casting and spills liquid metal
/// at its lowest course. It names its station in <c>sandStation.station</c> and declares a
/// <c>BEBehaviorMoltenCell</c> for the cavity.</summary>
/// <remarks>
/// A block with the attribute <c>pit</c> is sunk: it is placed only where <see cref="PitCheck"/> finds its pit,
/// and breaks when the pit opens. Broken or blown up, one with sand recorded by <see cref="FirstSand"/> drops no
/// block of itself and gives back the <c>pit.sand</c> blocks a click paid; one with none recorded drops as any
/// other block. One whose <c>ExRightClickConstructable</c> is not complete takes clicks for its
/// construction alone; a built one leaves a click its station has no use for to the held item.
/// </remarks>
[BlockRegister]
public class BlockSandStation
  : BlockFilledMegastructure,
    IFillerInteractionTarget,
    IFillerNeighbourTarget,
    IMegablockPlacement,
    IClickPipelineHost {
  /// <summary>The failure code of a placement outside its pit.</summary>
  public const string BadPitCode = "exlib-sandstation-badpit";

  private FlaskHelp? _help;

  private IReadOnlyList<Vec3i>? _pitCells;

  private readonly ClickPipeline _clicks = new ClickPipeline().Rule(
    "station",
    Work
  );

  /// <summary>The built station's verbs; until it is built, the construction.</summary>
  public ClickPipeline Clicks => _clicks;

  private static ClickAnswer Work(StructureClick click) =>
    Built(click.World, click.PrincipalSelection.Position)?.Answer(click.Player)
    ?? ClickAnswer.Pass;

  /// <inheritdoc/>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    BlockPos[] cells = [pos, .. FootprintCells(pos).Select(c => c.Pos)];
    var spills = MoltenSpill.LiquidAt(world, cells);
    ItemStack[] castings = Station(world, pos)?.BreakHarvest() ?? [];
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    foreach (ItemStack stack in castings)
      world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));
    int lowest = cells.Min(c => c.Y);
    MoltenSpill.Land(
      world,
      spills.Select(s =>
        (new BlockPos(s.Pos.X, lowest, s.Pos.Z, s.Pos.dimension), s.Charge)
      ),
      byPlayer?.PlayerUID ?? ""
    );
  }

  /// <summary>Emits the glow of the metal in the cavity at the principal's cell.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos? pos,
    ItemStack? stack = null
  ) =>
    BlockEntitySandStation.GlowHsv(blockAccessor, pos)
    ?? base.GetLightHsv(blockAccessor, pos, stack);

  #region Pit

  internal JsonObject? Pit =>
    Attributes?["pit"] is { Exists: true } pit ? pit : null;

  private bool StandsInPit(
    IWorldAccessor world,
    BlockPos pos,
    bool requireClear
  ) =>
    PitCheck.Fits(
      world.BlockAccessor,
      pos,
      _pitCells ??= PitCheck.CellsOf([
        new Vec3i(0, 0, 0),
        .. StructureFillers.ReadOffsets(FillerOffsets).Select(f => f.Offset),
      ]),
      StructureAngle,
      requireClear,
      BlockEntitySandStation.LaunderFacesOf(this)
    );

  /// <summary>Refuses a site where the block's <c>pit</c> is not dug and clear.</summary>
  /// <param name="world">The world the placement is in; read only.</param>
  /// <param name="selection">The placement selection; its position is the principal's cell.</param>
  /// <returns><see cref="BadPitCode"/> there; null for a block with no <c>pit</c> or in a good one.</returns>
  public virtual string? SiteRefusal(
    IWorldAccessor world,
    BlockSelection selection
  ) =>
    Pit != null && !StandsInPit(world, selection.Position, requireClear: true)
      ? BadPitCode
      : null;

  /// <inheritdoc/>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    if (world.Side == EnumAppSide.Server)
      BreakWithoutPit(world, pos);
  }

  void IFillerNeighbourTarget.OnFillerNeighbourChanged(
    IWorldAccessor world,
    BlockPos principalPos,
    BlockPos fillerPos,
    BlockPos neighbourPos
  ) => BreakWithoutPit(world, principalPos);

  private void BreakWithoutPit(IWorldAccessor world, BlockPos pos) {
    if (Pit != null && !StandsInPit(world, pos, requireClear: false))
      world.BlockAccessor.BreakBlock(pos, null);
  }

  /// <summary>The block's own drops; none for a block with a <c>pit</c> whose station has sand recorded by
  /// <see cref="FirstSand"/>.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    Pit != null
    && Station(world, pos) is { } station
    && FirstSand.IsRecorded(station)
      ? []
      : base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier);

  #endregion

  #region Interaction

  /// <summary>The lang keys of the help lines before <c>-help-</c>, with their domain.</summary>
  protected virtual string HelpFamily => "exlib:sandstation";

  private static BlockEntitySandStation? Station(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySandStation;

  // The station once its construction, if it has one, is complete.
  private static BlockEntitySandStation? Built(
    IWorldAccessor world,
    BlockPos pos
  ) =>
    Station(world, pos) is { } station
    && station.GetBehavior<ExRightClickConstructable>()?.IsComplete != false
      ? station
      : null;

  /// <summary>The block's own help after a line for each action the built station takes now: ram, imprint or press,
  /// core, shake out.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    return Built(world, selection.Position) is { } station
      ?
      [
        .. (_help ??= new FlaskHelp(HelpFamily)).Drag(world, station),
        .. baseHelp,
      ]
      : baseHelp;
  }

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

  // Moulding sand may be a block, which a filler would else leave to be placed.
  bool IFillerInteractionTarget.TakesHeldBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos clickedCell
  ) =>
    world.BlockAccessor.GetBlockEntity(clickedCell)
      is BlockEntityStructureFiller { Principal: { } principal }
    && Built(world, principal)?.Kind is { } kind
    && kind.Matches(
      byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.Code?.ToString()
    );

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

  #endregion
}
