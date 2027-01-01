using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Crucible;

/// <summary>The crucible furnace's hearth: four melting holes in one cell, each a clay stand
/// carrying one pot, with coke packed around them.</summary>
[BlockRegister]
public partial class BlockCrucibleHearth : BlockFirebox, IExBlockDefProvider {
  #region Code-first definition

  public static new IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(
          domain,
          BlockFurnaceCoreBase.FurnaceCode,
          "furnace/cruciblehearth"
        )
        .Class<BlockCrucibleHearth>()
        .EntityClass<BlockEntityCrucibleHearth>()
        .EntityBehavior<BEBehaviorFuelBed>()
        .Material(EnumBlockMaterial.Ceramic)
        .MaxStackSize(4)
        // A hearth is a functional cell of a furnace layout, previewed and completed like a firebox or a door.
        .Behavior("MultiblockStructure")
        .Behavior("ExOrientable")
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "cruciblehearth")
        .VariantGroup("tier", "tier1", "tier2", "tier3")
        .SideVariant()
        .ShapeByTypePerOrientation("iiex:furnace/cruciblehearth", 0)
        // Pots, fuel, covers and fillings are drawn by the block entity as the hearth is worked.
        .ShapeSelectiveElements("Base/*")
        .Attribute("heatGlow", BedHeatGlow)
        // The drawn shape names tier3 outright; every furnace part in the mod wears `{tier}`.
        .Texture("front1", "game:block/clay/refractory/{tier}/front1")
        .Texture("burned", "game:block/clay/vessel/sides/burned")
        .Texture("slag1", "iiex:block/slag/slag")
        .Texture("iron5", "game:block/metal/sheet-plain/iron5")
        .Texture("blistersteel", "game:block/metal/ingot/blistersteel")
        // All four fuels are declared, as the firebox declares them.
        .Texture(FuelTexture, "game:block/coal/coke")
        .Texture("bituminous", "game:block/coal/bituminous")
        .Texture("anthracite", "game:block/coal/anthracite")
        .Texture("charcoal", "game:block/coal/charcoal")
        .CreativeCommon("*-tier1-n")
        .Replaceable(400)
        .Resistance(4f)
        // Loose fuel over an open grate; light passes through the bed.
        .LightAbsorption(0)
        .SolidNonOpaque()
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/ceramicplace")
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        ),
    ];

  #endregion

  #region Interaction

  /// <summary>A crucible hearth answering the pot gestures over the fuel bed's own.</summary>
  public BlockCrucibleHearth() =>
    Clicks = new ClickPipeline().Rule("pots", Pots).Rule("fuel", Fuel);

  private static ClickAnswer Pots(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    if (
      click.World.BlockAccessor.GetBlockEntity(pos)
        is not BlockEntityCrucibleHearth hearth
      || !TakesAtHoles(click.Player, hearth)
    )
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;

    ItemSlot? active = click.Player.InventoryManager?.ActiveHotbarSlot;

    if (active is { Empty: false }) {
      if (
        active.Itemstack.Collectible.Code?.Path == BlockSteelCrucible.BurnedCode
      ) {
        if (!hearth.Seat(active.Itemstack))
          return ClickAnswer.Refused("iiex-crucible-holesfull");
        active.TakeOut(1);
        active.MarkDirty();
        return ClickAnswer.Taken;
      }

      if (BlockEntityCrucibleHearth.IsBlister(active.Itemstack)) {
        int taken = hearth.Charge(active.Itemstack);
        if (taken == 0)
          return ClickAnswer.Refused("iiex-crucible-nopot");
        active.TakeOut(taken);
        active.MarkDirty();
        return ClickAnswer.Taken;
      }
    } else if (hearth.Pull() is { } pulled) {
      click.World.GiveOrDrop(
        click.Player,
        pulled,
        pos.ToVec3d().Add(0.5, 1.0, 0.5)
      );
      return ClickAnswer.Taken;
    }

    return ClickAnswer.Pass;
  }

  // Any held item but a flame is taken here or by the fuel bed; an empty hand only with a pot to pull.
  private static bool TakesAtHoles(
    IPlayer byPlayer,
    BlockEntityCrucibleHearth hearth
  ) =>
    byPlayer.InventoryManager?.ActiveHotbarSlot is { Empty: false } slot
      ? !BEBehaviorFuelBed.IsIgniter(slot.Itemstack)
      : hearth.HasPot;

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      new()
      {
        ActionLangCode = IiexLang.CrucibleHelpSeat,
        MouseButton = EnumMouseButton.Right,
      },
      new()
      {
        ActionLangCode = IiexLang.CrucibleHelpPull,
        MouseButton = EnumMouseButton.Right,
      },
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer),
    ];

  #endregion

  #region Break safety

  /// <summary>Drops the pots and their charge, on top of the fuel the bed drops.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1
  ) {
    var hearth =
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityCrucibleHearth;
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    if (hearth != null && world.Side == EnumAppSide.Server)
      foreach (ItemStack stack in hearth.HoleDrops())
        world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.5, 0.5));
  }

  #endregion
}
