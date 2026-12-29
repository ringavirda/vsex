using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Machines.Later;

/// <summary>
/// The steam hammer: shingles puddled balls and blister bars under a flat die, and stamps blanks and
/// plates under a stamp die. A pipe machine, steam pressure driven, deriving from
/// <see cref="BlockPipe"/>. Placement only; the hammer's processes are not built yet.
/// </summary>
[BlockRegister]
public partial class BlockSteamHammer
  : BlockPipe,
    IExBlockDefProvider,
    IFillerHost,
    IMegablockFootprint,
    IMegablockPlacement {
  #region Code-first definition

  /// <summary>The hammer's footprint, transcribed from machines.txt.</summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Port('P', BlockFacing.WEST, "pipe")
        .Slab('|', BlockFacing.EAST)
        .Slab('-', BlockFacing.WEST)
        .Solid('i')
        .Origin(-1, 3)
        .Face(
          0,
          """
          . # .
          . P .
          | # -
          i O #
          """
        )
    );

  public static new IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "forming/steamhammer")
        .HiddenInHand()
        .Class<BlockSteamHammer>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .Handbook("forming-steamhammer-*")
        .VariantGroup("type", "steamhammer")
        .VariantGroup("orientation", "n", "e", "s", "w")
        .Attribute("placed", new { front = "north", worked = true })
        .NetworkOriented()
        .ShapeByType("*-n", "iiex:forming/steamhammer", rotateY: 0)
        .ShapeByType("*-e", "iiex:forming/steamhammer", rotateY: 270)
        .ShapeByType("*-s", "iiex:forming/steamhammer", rotateY: 180)
        .ShapeByType("*-w", "iiex:forming/steamhammer", rotateY: 90)
        .CreativeCommon("*-n")
        .FillerOffsets(Footprint)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion

  #region Footprint

  public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

  public int StructureAngle =>
    Variant?["orientation"] switch {
      "e" => 270,
      "s" => 180,
      "w" => 90,
      _ => 0,
    };

  private List<FillerCell> FootprintCells(BlockPos pos) =>
    StructureFillers.FootprintCells(this, pos, StructureAngle);

  Block? IMegablockFootprint.PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => ((IMegablockPlacement)this).PlacedBlock(world, byPlayer, blockSel);

  /// <inheritdoc/>
  public List<FillerCell> ReservedCellsAt(IWorldAccessor world, BlockPos pos) =>
    FootprintCells(pos);

  /// <inheritdoc/>
  public bool HasRoomAt(IWorldAccessor world, BlockPos pos) =>
    StructureFillers.CanPlace(world, FootprintCells(pos));

  /// <inheritdoc/>
  public bool PreviewsPlacedShape => true;

  public override bool CanPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    if (!base.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode))
      return false;

    List<FillerCell> cells = FootprintCells(blockSel.Position);
    if (CellClaims.Refuse(world, byPlayer, cells)) {
      failureCode = "claimed";
      return false;
    }
    if (!StructureFillers.CanPlace(world, cells, byPlayer)) {
      failureCode = "notenoughspace";
      return false;
    }
    if (
      StructureFillers.EntityInTheWay(world, this, blockSel.Position, cells)
      != null
    ) {
      failureCode = "entityintersecting";
      return false;
    }
    return true;
  }

  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ItemStack? byItemStack = null
  ) {
    base.OnBlockPlaced(world, blockPos, byItemStack);
    StructureFillers.PlaceFillers(world, blockPos, FootprintCells(blockPos));
  }

  public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
    StructureFillers.RemoveFillers(world, pos, FootprintCells(pos));
    base.OnBlockRemoved(world, pos);
  }

  #endregion
}
