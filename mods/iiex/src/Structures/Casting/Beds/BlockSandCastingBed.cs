using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>
/// The sand casting bed mega-block: a 4x1x6 footprint, built through right-click construction, that
/// casts poured molten pig iron into solid pigs.
/// </summary>
[BlockRegister]
public partial class BlockSandCastingBed
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IFillerNeighbourTarget,
    IFillerLightSource,
    IExBlockDefProvider,
    IMegablockPlacement,
    IClickPipelineHost,
    IFinishedLook {
  /// <inheritdoc/>
  public string[] FinishedElements =>
    SandBedLayout.Compose(ExRightClickConstructable.Staged(this), null, true);

  #region Code-first definition

  private static readonly FillerBehaviorSpec MainCell =
    FillerBehaviorSpec.Of<BEBehaviorMoltenCell>(
      properties: new {
        capacity = SandBedLayout.MainCapacity,
        exposure = SandBedLayout.MainSurfaceOverVolume,
        contact = "sand",
      }
    );

  // A row keeps its sow's and furrows' metal in one cell; a drain fitting takes what the main channel holds
  // until it is full.
  private static readonly FillerBehaviorSpec RowCell =
    FillerBehaviorSpec.Of<BEBehaviorMoltenCell>(
      properties: new {
        capacity = SandBedLayout.RowCapacity,
        exposure = SandBedLayout.RowSurfaceOverVolume,
        contact = "sand",
        drainFitting = true,
      }
    );

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Bed(domain)];

  private static ExBlockDef Bed(string domain) =>
    ExBlockDef
      .Create(domain, "casting-sandbed", "casting/sandbed")
      .HiddenInHand()
      .Class<BlockSandCastingBed>()
      .EntityClass<BlockEntitySandCastingBed>()
      .HandbookExclude()
      .HandbookPage("iiex-sandcasting")
      .Material(EnumBlockMaterial.Sand)
      .Attribute("reinforcable", true)
      .Attribute("structureTurn", 180)
      .Attribute(
        "pit",
        FlaskPits.Attribute(domain, "molten-sandbed", SandPaid, "sandbed")
      )
      .MiningTier(0)
      .Resistance(3.5f)
      .MaxStackSize(1)
      .NoDrops()
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .Layout("iiex:casting/sandbed")
      .FillerOffsets(HomeCells())
      // The pour basin lives on the principal itself and is the internal flow's source.
      .EntityBehavior<BEBehaviorMoltenCell>(
        new JObject {
          ["capacity"] = SandBedLayout.BasinCapacity,
          ["exposure"] = SandBedLayout.MainSurfaceOverVolume,
          ["contact"] = "sand",
          ["flowSource"] = true,
        }
      )
      .Construction(Stages)
      .SideVariant()
      // Selective-element matching drops an unknown element name silently; must stay
      // `iiex:casting/sandcastingbed`, the shape carrying SandBedLayout's per-slot elements.
      .ShapeSpunPerOrientation("iiex:casting/sandcastingbed")
      .ShapeSelectiveElements([.. BuiltElements.Select(e => e + "/*")])
      .Texture("burned", "game:block/clay/vessel/sides/burned")
      .Texture("andesite", GreenSandItemDefinitions.Texture)
      .SingleSelectionBox(0f, 0f, 0f, 1f, 1f, 1f)
      .SingleCollisionBox(0f, 0f, 0f, 1f, 1f, 1f)
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false)
      .Sound("place", "game:block/ceramicplace")
      .Sound("break", "game:block/ceramicbreak")
      .Sound("hit", "game:block/ceramichit")
      .Sound("walk", "game:walk/stone");

  /// <summary>Sand blocks the diagram click pays for the whole bed: one for each cell of the pit.</summary>
  public const int SandPaid =
    SandBedLayout.CellsPerRow * (SandBedLayout.Rows + 1);

  private static readonly string[] BuiltElements =
  [
    "Base",
    .. Enumerable
      .Range(1, SandBedLayout.Rows + 1)
      .Select(row => $"BaseRow{row}"),
    SandBedLayout.RunnersGroup,
  ];

  private static void Stages(ConstructionStages c) {
    c.PlacedKey("rock")
      .Stage(
        "bed",
        s =>
          s.Require(
            "game:sand-*",
            SandPaid,
            "iiex:rcc-ingredient-sand",
            type: "block",
            storeWildCard: "rock"
          )
      );
  }

  // The north-orientation cells that hold each slot's metal, the main channel first.
  private static IReadOnlyList<FillerCellSpec> HomeCells() =>
    [
      .. SandBedLayout.Slots.Select(slot =>
      {
        (int dx, int dz) = SandBedLayout.HomeOf(slot);
        return new FillerCellSpec(
          dx,
          0,
          dz,
          Behaviors: [slot.IsMain ? MainCell : RowCell]
        );
      }),
    ];

  /// <summary>The world position of the cell that holds each slot's metal, for a bed at
  /// <paramref name="pos"/>. The rotated home offsets are built once per block; each call only adds
  /// <paramref name="pos"/> to them, so the positions are built per call and the returned map belongs to the
  /// caller.</summary>
  /// <param name="pos">The bed's principal position.</param>
  /// <returns>A new map from world position to slot; callers may keep it.</returns>
  public IReadOnlyDictionary<BlockPos, BedSlot> SlotCells(BlockPos pos) {
    var map = new Dictionary<BlockPos, BedSlot>();

    foreach ((Vec3i offset, BedSlot slot) in SlotOffsets)
      map[pos.AddCopy(offset.X, offset.Y, offset.Z)] = slot;

    return map;
  }

  /// <summary>The slots' home cells with their offsets already rotated by <see cref="StructureAngle"/>, cached
  /// on first read; the block's variant does not change after it loads.</summary>
  private IReadOnlyList<(Vec3i Offset, BedSlot Slot)> SlotOffsets =>
    _slotOffsets ??= ReadSlotOffsets();

  private IReadOnlyList<(Vec3i Offset, BedSlot Slot)>? _slotOffsets;

  private IReadOnlyList<(Vec3i Offset, BedSlot Slot)> ReadSlotOffsets() =>
    [
      .. SandBedLayout.Slots.Select(slot =>
        (Turned(SandBedLayout.HomeOf(slot)), slot)
      ),
    ];

  private Vec3i Turned((int Dx, int Dz) home) =>
    ExOrientation.RotateOffset(new Vec3i(home.Dx, 0, home.Dz), StructureAngle);

  #endregion

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    TurnedFootprint.Check(this, api.Logger);
  }

  /// <summary>The world position of the one cell that gives the bed's light, for a bed at
  /// <paramref name="pos"/>: the cell at <see cref="SandBedLayout.LightHome"/>. The principal stands at a corner
  /// of the pit, so it is never the light cell.</summary>
  /// <param name="pos">The bed's principal position.</param>
  /// <returns>A new position.</returns>
  public BlockPos LightCell(BlockPos pos) {
    Vec3i at = Turned(SandBedLayout.LightHome);
    return pos.AddCopy(at.X, at.Y, at.Z);
  }

  /// <summary>The bed's glow at <see cref="LightCell"/>; every other cell of the bed stays dark.</summary>
  public byte[] GetFillerLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos principalPos,
    BlockPos fillerPos,
    ItemStack? stack
  ) {
    if (
      blockAccessor.GetBlockEntity(principalPos)
        is BlockEntitySandCastingBed { LitGlow: > 0 and var glow }
      && fillerPos.Equals(LightCell(principalPos))
    )
      return [8, 7, glow];
    return base.GetLightHsv(blockAccessor, principalPos, stack);
  }

  /// <summary>The world positions of the cells that hold the slots' metal, for the block entity's flow and
  /// surface loops; the principal's own cell is not among them.</summary>
  public IReadOnlyList<BlockPos> FootprintPositions(BlockPos pos) =>
    SlotOffsets
      .Select(s => pos.AddCopy(s.Offset.X, s.Offset.Y, s.Offset.Z))
      .ToList();

  /// <summary>The footprint cells in the north frame: the principal's and every filler's, read from the
  /// layout.</summary>
  internal IReadOnlyCollection<Vec3i> PitCells =>
    _pitCells ??= [
      .. BlockLayouts
        .Of(this)!
        .Cells.Keys.Select(k => new Vec3i(k.X, k.Y, k.Z)),
    ];

  private IReadOnlyCollection<Vec3i>? _pitCells;

  /// <summary>Refuses a site with no dug pit under the bed with <c>iiex-castingbed-needpit</c>.</summary>
  public string? SiteRefusal(IWorldAccessor world, BlockSelection selection) =>
    PitCheck.Fits(
      world.BlockAccessor,
      selection.Position,
      PitCells,
      StructureAngle,
      requireClear: true
    )
      ? null
      : "iiex-castingbed-needpit";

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

  // Breaks the bed as a break by no player: its paid sand scatters at the salvage ratio and its metal is lost.
  private void BreakWithoutPit(IWorldAccessor world, BlockPos pos) {
    if (
      !PitCheck.Fits(
        world.BlockAccessor,
        pos,
        PitCells,
        StructureAngle,
        requireClear: false
      )
    )
      world.BlockAccessor.BreakBlock(pos, null);
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var spills = MoltenSpill.LiquidAt(world, [pos, .. FootprintPositions(pos)]);
    List<(ItemStack Stack, BlockPos Cell)> castings =
      (
        world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySandCastingBed
      )?.BreakHarvest() ?? [];
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    foreach ((ItemStack stack, BlockPos cell) in castings)
      world.SpawnItemEntity(stack, cell.ToVec3d().Add(0.5, 0.6, 0.5));
    MoltenSpill.Land(world, spills, byPlayer?.PlayerUID ?? "");
  }

  #region Drops

  // The bed drops only the construction materials the RCC behaviour returns, never itself.
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [];

  #endregion

  #region Interaction (harvest a hardened mold, else fall through to construction)

  private static BlockEntitySandCastingBed? Bed(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySandCastingBed;

  private static readonly WorldInteraction CarveHelp = new() {
    ActionLangCode = "iiex:sandbed-help-carve",
    MouseButton = EnumMouseButton.Right,
  };

  private static readonly WorldInteraction HarvestHelp = new() {
    ActionLangCode = "iiex:sandbed-help-harvest",
    MouseButton = EnumMouseButton.Right,
  };

  /// <summary>Help for the control looked at: carve a plain sand slot of a finished bed, collect a hardened
  /// casting, each with an empty hand; nothing for a slot the click would refuse.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    if (Bed(world, selection.Position) is not { } bed)
      return baseHelp;

    string? id = ControlHit
      .Of(
        this,
        world.BlockAccessor.GetBlockEntity(selection.Position),
        selection
      )
      .Id;
    if (SandBedLayout.SlotOfControl(id) is not { } slot)
      return baseHelp;
    if (bed.CanHarvest(slot))
      return [HarvestHelp, .. baseHelp];
    return bed.CanCarve(slot) ? [CarveHelp, .. baseHelp] : baseHelp;
  }

  bool IFillerInteractionTarget.UsesPlainClick(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    Bed(world, principalSel.Position) is { } bed
    && SandBedLayout.SlotOfControl(ControlHit.Of(this, bed, principalSel).Id)
      is { } slot
    && (bed.CanHarvest(slot) || bed.CanCarve(slot));

  private readonly ClickPipeline _clicks = new ClickPipeline().Rule(
    "slot",
    Slot
  );

  /// <summary>The verb of the slot whose control was hit; until the bed is built, the construction.</summary>
  public ClickPipeline Clicks => _clicks;

  private static ClickAnswer Slot(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    if (Bed(click.World, pos) is not { } bed)
      return ClickAnswer.Pass;
    ClickAnswer answer = bed.ControlAnswer(
      ControlHit
        .Of(
          click.World.BlockAccessor.GetBlock(pos),
          bed,
          click.PrincipalSelection
        )
        .Id,
      click.Player
    );
    if (answer.Handled)
      ControlPress.Take(click.Player, pos);
    return answer;
  }

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

  #endregion
}
