using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Pipes.Pumps;

/// <summary>
/// The hand-cranked fluid pump: a two-cell-tall, horizontally orientable pipe connector, not a
/// network node. All work lives in <see cref="BlockEntityManualFluidPump"/>; this block exposes the
/// connectors, manages the filler footprint and forwards the crank interaction.
/// </summary>
[BlockRegister]
public partial class BlockManualFluidPump
  : Block,
    INetworkConnector,
    IFillerInteractionTarget,
    IFillerHost,
    IExBlockDefProvider,
    IClickPipelineHost {
  public BlockManualFluidPump() =>
    _clicks = new ClickPipeline().Rule("crank", Crank);

  private readonly ClickPipeline _clicks;

  /// <summary>An empty hand begins cranking.</summary>
  public ClickPipeline Clicks => _clicks;

  public string NetworkType => "pipe";

  #region Code-first definition

  // The single-cell filler footprint (the crank cell above).
  public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

  /// <summary>The hand-cranked fluid pump blocktype: a two-cell-tall horizontally orientable pipe
  /// connector with an invisible filler reserving the crank cell above.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "manualfluidpump")
        .HiddenInHand()
        .Class<BlockManualFluidPump>()
        .EntityClass<BlockEntityManualFluidPump>()
        .Behavior("ExOrientable")
        .EntityBehavior("Animatable")
        .Material(EnumBlockMaterial.Metal)
        .SideVariant()
        .CreativeCommon("*-n")
        .FillerOffsets([new FillerCellSpec(0, 1, 0)])
        .ShapeByTypePerOrientation("iiex:manualfluidpump", 0)
        .LightAbsorption(0)
        .NonSolid(),
    ];

  #endregion

  /// <summary>Horizontal placement angle (north 0, west 90, south 180, east 270).</summary>
  public int StructureAngle => ExOrientation.AngleFromSide(Variant["side"]);

  /// <summary>The input (water source) connector face - south in the north orientation.</summary>
  private BlockFacing InputFace =>
    ExOrientation.RotateFacing(BlockFacing.SOUTH, StructureAngle);

  /// <summary>The output (delivery) connector face - north in the north orientation.</summary>
  private BlockFacing OutputFace =>
    ExOrientation.RotateFacing(BlockFacing.NORTH, StructureAngle);

  public bool HasConnectorAt(BlockFacing face) =>
    face == InputFace || face == OutputFace;

  #region Filler footprint (the cell above)

  public override bool CanPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    if (!base.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode))
      return false;

    var cells = StructureFillers.FootprintCells(
      this,
      blockSel.Position,
      StructureAngle
    );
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
    StructureFillers.PlaceFillers(
      world,
      blockPos,
      StructureFillers.FootprintCells(this, blockPos, StructureAngle)
    );
  }

  public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
    // Runs on every removal path (break, explosion, worldedit delete); the crank cell above must
    // never be left behind as an orphan solid cell.
    StructureFillers.RemoveFillers(
      world,
      pos,
      StructureFillers.FootprintCells(this, pos, StructureAngle)
    );
    base.OnBlockRemoved(world, pos);
  }

  #endregion

  #region Crank interaction (own cell + forwarded from the top filler)

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer Crank(StructureClick click) {
    if (click.Player.InventoryManager?.ActiveHotbarSlot?.Empty != true)
      return ClickAnswer.Pass;
    if (
      click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      )
      is not BlockEntityManualFluidPump be
    )
      return ClickAnswer.Pass;

    be.OnPumpStart();
    return ClickAnswer.Taken;
  }

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => HandleStep(world, byPlayer, blockSel.Position);

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => HandleStep(world, byPlayer, principalSel.Position);

  private bool HandleStep(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pumpPos
  ) {
    // Keep cranking only while the hand stays empty; a held item ends the hold.
    if (byPlayer.InventoryManager?.ActiveHotbarSlot?.Empty != true)
      return false;
    if (
      world.BlockAccessor.GetBlockEntity(pumpPos)
      is not BlockEntityManualFluidPump be
    )
      return false;

    be.OnPumpStep();
    return true;
  }

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => HandleStop(world, blockSel.Position);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => HandleStop(world, principalSel.Position);

  private static void HandleStop(IWorldAccessor world, BlockPos pumpPos) {
    if (
      world.BlockAccessor.GetBlockEntity(pumpPos)
      is BlockEntityManualFluidPump be
    )
      be.OnPumpStop();
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) => InteractionHelp(world, selection, forPlayer);

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => InteractionHelp(world, principalSel, forPlayer);

  private WorldInteraction[] InteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var help = new List<WorldInteraction>(
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? []
    );
    help.Add(
      new WorldInteraction {
        ActionLangCode = "iiex:blockhelp-manualfluidpump-crank",
        MouseButton = EnumMouseButton.Right,
        RequireFreeHand = true,
      }
    );
    return help.ToArray();
  }

  #endregion
}
