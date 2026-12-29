using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Storage.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Storage.Blocks;

/// <summary>
/// A wooden rack: a row of cells that holds stock by its length, declared per store in
/// <c>config/bayoccupancy/</c>.
/// </summary>
[BlockRegister]
public partial class BlockStorageRack
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IExBlockDefProvider,
    IClickPipelineHost {
  /// <summary>The block, asked before the item held while sneaking, so a piece goes into it and not onto the ground
  /// on top of it.</summary>
  public BlockStorageRack() {
    PlacedPriorityInteract = true;
    _clicks = new ClickPipeline().Rule("stock", Stock);
  }

  private readonly ClickPipeline _clicks;

  /// <summary>A held stack laid on the rack, or an empty hand taking one back.</summary>
  public ClickPipeline Clicks => _clicks;

  /// <summary>The catalogue key this rack's occupancy rules are declared under.</summary>
  public const string StoreKey = "storagerack";

  #region Code-first definition

  /// <summary>Three bays running -Z from the anchor; every cell allows attachment for the rack
  /// above to land on.</summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      // One XZ floor plan at y=0; rows run +Z from the top-left, principal last.
      f.Origin(0, -2)
        .Layer(
          0,
          """
          +
          +
          O
          """
        )
    );

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "storage-rack", "storage/storagerack")
        .HiddenInHand()
        .Class<BlockStorageRack>()
        .EntityClass<BlockEntityStorageRack>()
        .Behavior("ExOrientable")
        .SideVariant()
        .CreativeCommon("*-n")
        .ShapeSpunPerOrientation("iiex:storage/storagerack")
        .Material(EnumBlockMaterial.Wood)
        .Resistance(3f)
        .MaterialDensity(600)
        .FillerOffsets(Footprint)
        .Sound("walk", "game:walk/wood")
        .Sound("place", "game:block/planks")
        .SoundByTool(EnumTool.Axe, "game:block/chop", "game:block/chop")
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion

  #region Cells

  /// <summary>This rack's cells in its own frame, principal first, outward along the footprint's
  /// axis; empty when the block has no footprint.</summary>
  public IReadOnlyList<Vec3i> LocalCells =>
    _localCells ??= OrderedCells(StructureFillers.ReadOffsets(FillerOffsets));

  private IReadOnlyList<Vec3i>? _localCells;

  /// <summary>How many stacks-worth of length this rack holds.</summary>
  public int Cells => LocalCells.Count;

  /// <summary>The principal plus <paramref name="fillers"/>, sorted along the one horizontal axis
  /// they vary on; a footprint varying on both yields the principal alone.</summary>
  private static IReadOnlyList<Vec3i> OrderedCells(
    IReadOnlyList<FillerOffset> fillers
  ) {
    var cells = new List<Vec3i> { new(0, 0, 0) };
    foreach (FillerOffset cell in fillers)
      cells.Add(cell.Offset);

    bool variesX = cells.Any(c => c.X != 0);
    bool variesZ = cells.Any(c => c.Z != 0);
    if (cells.Any(c => c.Y != 0) || (variesX && variesZ))
      return [new Vec3i(0, 0, 0)];

    // Sorted by distance from the principal; cell 0 is always the anchor.
    return
    [
      .. cells.OrderBy(c =>
        variesX ? System.Math.Abs(c.X) : System.Math.Abs(c.Z)
      ),
    ];
  }

  /// <summary>Which cell of this rack <paramref name="clicked"/> is, or null when it is not one;
  /// the world offset is rotated back into the rack's own frame first.</summary>
  public int? CellAt(BlockPos principal, BlockPos clicked) {
    Vec3i world = new(
      clicked.X - principal.X,
      clicked.Y - principal.Y,
      clicked.Z - principal.Z
    );
    Vec3i local = ExOrientation.RotateOffset(world, -StructureAngle);

    for (int i = 0; i < LocalCells.Count; i++)
      if (LocalCells[i].Equals(local))
        return i;
    return null;
  }

  #endregion

  #region Interaction

  /// <inheritdoc/>
  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => false;

  /// <inheritdoc/>
  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) { }

  // A sneaking click with a block on the principal's own cell is the block's placement.
  private ClickAnswer Stock(StructureClick click) {
    BlockPos principal = click.PrincipalSelection.Position;
    if (
      click.ClickedCell.Equals(principal)
      && StationClick.PlacesBlock(click.Player)
    )
      return ClickAnswer.Pass;
    return Worked(click.World, click.Player, principal, click.ClickedCell)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;
  }

  /// <summary>One click on one cell: a held stack goes on, an empty hand takes back whatever
  /// covers that cell; laying is not gated to the clicked cell.</summary>
  private bool Worked(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos principal,
    BlockPos clicked
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principal)
      is not BlockEntityStorageRack rack
    )
      return false;
    if (CellAt(principal, clicked) is not { } cell)
      return false;

    ItemSlot? held = byPlayer.InventoryManager?.ActiveHotbarSlot;
    if (held?.Itemstack != null) {
      bool laid = rack.TryLay(held, world.Side == EnumAppSide.Server);
      if (laid)
        ControlPress.Take(byPlayer, principal);
      return laid;
    }

    ItemStack? taken = rack.TryTake(cell, world.Side == EnumAppSide.Server);
    if (taken == null)
      return false;
    // Spawned at the clicked cell when the player has no room.
    if (world.Side == EnumAppSide.Server)
      world.GiveOrDrop(byPlayer, taken, clicked.ToVec3d().Add(0.5, 0.6, 0.5));
    return true;
  }

  #endregion

  #region Drops

  /// <summary>Spawns what the rack was holding before the block goes; breaking any cell breaks the
  /// whole mega-block.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    if (
      world.Side == EnumAppSide.Server
      && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityStorageRack rack
    )
      foreach (ItemStack stack in rack.TakeAll())
        world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));

    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
  }

  #endregion

  #region Interaction help

  /// <inheritdoc/>
  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, selection, forPlayer);

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      new WorldInteraction
      {
        ActionLangCode = "iiex:blockhelp-rack-lay",
        MouseButton = EnumMouseButton.Right,
        ShouldApply = (wi, bs, es) => !forPlayer.Entity.RightHandItemSlot.Empty,
      },
      new WorldInteraction
      {
        ActionLangCode = "iiex:blockhelp-rack-take",
        MouseButton = EnumMouseButton.Right,
        ShouldApply = (wi, bs, es) => forPlayer.Entity.RightHandItemSlot.Empty,
      },
    ];

  #endregion
}
