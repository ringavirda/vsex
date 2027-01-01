using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Heating;

/// <summary>The reheat furnace's hearth bed: three rows wide and two cells deep. Five of its
/// six cells are fillers; the clicked cell picks the row.</summary>
[BlockRegister]
public partial class BlockHeatingHearth
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IExBlockDefProvider,
    IClickPipelineHost {
  /// <summary>The block, asked before the item held while sneaking, so a piece goes into it and not onto the ground
  /// on top of it.</summary>
  public BlockHeatingHearth() {
    PlacedPriorityInteract = true;
    _clicks = new ClickPipeline().Rule("rows", Rows);
  }

  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(
          domain,
          BlockFurnaceCoreBase.FurnaceCode,
          "furnace/heatinghearth"
        )
        .HiddenInHand()
        .Class<BlockHeatingHearth>()
        .EntityClass<BlockEntityHeatingHearth>()
        .Material(EnumBlockMaterial.Ceramic)
        .MaxStackSize(1)
        .Behavior("MultiblockStructure")
        .Behavior("ExOrientable")
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "heatinghearth")
        .SideVariant()
        .ShapeByTypePerOrientation("iiex:furnace/heatinghearth", 0)
        // The un-placed shape (held item, creative icon) draws the whole tree; only the placed block
        // gets its own pruning. Fillings/* is excluded: it is stock the player charges in.
        .ShapeSelectiveElements("Base/*", "BaseExtension/*", "Bed/*")
        .CreativeCommon("*-n")
        // 3 wide x 2 deep: the far row is depth for a slab that does not fit in one cell.
        .FillerOffsets(
          StructureFootprint.Layout(f =>
            f.Origin(-1, -1)
              .Layer(
                0,
                """
                ###
                #0#
                """
              )
              .Layer(
                1,
                """
                +++
                +++
                """
              )
          )
        )
        // The piles are ore.
        .Attribute(
          "heatGlow",
          new
          {
            groups = new
            {
              Fillings = new { surfaceTextures = new[] { "hematite" } },
            },
          }
        )
        .Replaceable(400)
        .Resistance(2.2f)
        .LightAbsorption(0)
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .SolidNonOpaque(),
    ];

  #endregion

  #region Interaction

  // The footprint turns with the block; a clicked offset rotates back into the hearth's own frame.
  private HearthRows.Row? RowAt(BlockPos principal, BlockPos clicked) {
    Vec3i world = new(
      clicked.X - principal.X,
      clicked.Y - principal.Y,
      clicked.Z - principal.Z
    );
    Vec3i local = ExOrientation.RotateOffset(world, -StructureAngle);
    return HearthRows.FromLocalOffset(new Vec3i(local.X, local.Y, 0));
  }

  private readonly ClickPipeline _clicks;

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  // A sneak with a block in hand on the principal's own cell is left to the placement, an empty-handed build-outline
  // gesture to the structure.
  private ClickAnswer Rows(StructureClick click) {
    BlockPos principal = click.PrincipalSelection.Position;
    IWorldAccessor world = click.World;
    if (
      (
        click.ClickedCell.Equals(principal)
        && StationClick.PlacesBlock(click.Player)
      )
      || click is { Shift: true, Ctrl: true, Held: null }
      || world.BlockAccessor.GetBlockEntity(principal)
        is not BlockEntityHeatingHearth be
    )
      return ClickAnswer.Pass;
    if (
      world.Side != EnumAppSide.Server
      || RowAt(principal, click.ClickedCell) is not { } row
    )
      return ClickAnswer.Taken;

    ItemSlot? active = click.Player.InventoryManager?.ActiveHotbarSlot;

    // Empty hand draws a piece out; a held piece lays one in.
    if (active == null || active.Empty) {
      if (be.TryTake(row) is { } taken) {
        world.GiveOrDrop(
          click.Player,
          taken,
          principal.ToVec3d().Add(0.5, 1.0, 0.5)
        );
      } else if (be.StockIn(row) != null)
        return ClickAnswer.Refused("iiex-hearth-centreblocks");
      return ClickAnswer.Taken;
    }

    if (be.TryLoad(row, active))
      return ClickAnswer.Taken;
    return ClickAnswer.Refused(
      be.StockIn(row) != null ? "iiex-hearth-rowfull" : "iiex-hearth-notstock"
    );
  }

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => false;

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) { }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => HearthHelp();

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) => HearthHelp();

  private WorldInteraction[] HearthHelp() =>
    [
      new()
      {
        ActionLangCode = IiexLang.HeatinghearthHelpLoad,
        MouseButton = EnumMouseButton.Right,
      },
      new()
      {
        ActionLangCode = IiexLang.HeatinghearthHelpTake,
        MouseButton = EnumMouseButton.Right,
      },
    ];

  #endregion
}
