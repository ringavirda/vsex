using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Engine;

/// <summary>
/// Shared base for the steam engine mega-blocks. In north orientation it exposes pipe
/// connectors on south (steam intake) and east (condensed water out), both rotating with the block.
/// </summary>
public abstract class BlockEngine
  : BlockFilledMegastructure,
    INetworkConnector,
    IFillerInteractionTarget,
    IClickPipelineHost {
  protected BlockEngine() {
    Clicks = new ClickPipeline().Rule("repair", RepairClick);
  }

  /// <inheritdoc />
  public ClickPipeline Clicks { get; }

  // Pipe ports in north orientation, rotated to the placed orientation at runtime.
  protected virtual BlockFacing[] BaseConnectorFaces =>
    [
      BlockFacing.SOUTH, // steam intake
      BlockFacing.EAST, // condensed water out
    ];

  // Raw side angle (north 0, west 90, south 180, east 270).
  protected int Angle => ExOrientation.AngleFromSide(Variant["side"]) % 360;

  // rotateYByType turns the mesh 180 degrees off local +z; everything aligned with the visible body
  // lives in this body frame, the structure's turn.
  protected int BodyAngle => StructureAngle;

  public string NetworkType => "pipe";

  public bool HasConnectorAt(BlockFacing face) {
    foreach (var baseFace in BaseConnectorFaces) {
      if (ExOrientation.RotateFacing(baseFace, Angle) == face)
        return true;
    }
    return false;
  }

  /// <summary>The rotated facing the steam intake sits on (local-south).</summary>
  public virtual BlockFacing SteamInletFace =>
    ExOrientation.RotateFacing(BlockFacing.SOUTH, Angle);

  /// <summary>World cell the steam intake couples from - the engine's own cell unless overridden.</summary>
  public virtual BlockPos SteamInletPos(BlockPos enginePos) => enginePos;

  /// <summary>The rotated facing the condensed water exits through (local-east).</summary>
  public BlockFacing WaterOutletFace =>
    ExOrientation.RotateFacing(BlockFacing.EAST, Angle);

  // Nullable: the Default*Offset values below apply when the block carries no attributes.
  public JsonObject? GearHousingOffset => Attributes?["gearHousingOffset"];

  /// <summary>Default gear-housing cell (local {0,3,1}) when <c>gearHousingOffset</c> is unset.</summary>
  private static readonly Vec3i DefaultGearHousingOffset = new(0, 3, 1);

  /// <summary>World cell of the gear housing atop the engine (<c>gearHousingOffset</c> JSON
  /// attribute), where the running machine emits its gear hum.</summary>
  public BlockPos GearHousingPos(BlockPos enginePos) =>
    ExOrientation.WorldPosFromAttr(
      enginePos,
      ((IEngineGeometry)this).GearHousingOffset,
      DefaultGearHousingOffset,
      BodyAngle
    );

  /// <summary>Default cylinder-vent point (master-cell frame): the top of the piston cylinder.</summary>
  private static readonly Vec3d DefaultCylinderVent = new(0.5, 1.5, 0.5);

  /// <summary>World point at the top of the piston cylinder, where spent steam puffs while running.</summary>
  public Vec3d CylinderVentPos(BlockPos enginePos) {
    Vec3d off = ReadVentOffset();
    float x = (float)off.X;
    float z = (float)off.Z;
    ExOrientation.RotateAroundCenter(ref x, ref z, BodyAngle);
    return new Vec3d(enginePos.X + x, enginePos.Y + off.Y, enginePos.Z + z);
  }

  private Vec3d ReadVentOffset() => DefaultCylinderVent;

  #region Code-first definition

  /// <summary>Block-definition surface of a beam steam-engine mega-block; the def adds its shape's
  /// selective elements, footprint, cell boxes and construction.</summary>
  protected static ExBlockDef EngineShell(ExBlockDef def, string shapeBase) =>
    def.Material(EnumBlockMaterial.Metal)
      .MetalSounds()
      .MiningTier(3)
      .Resistance(45.0f)
      .MaxStackSize(1)
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .EntityBehavior("Animatable")
      .Attribute("structureTurn", 180)
      .Attribute(
        "gearHousingOffset",
        new {
          x = 0,
          y = 3,
          z = 1,
        }
      )
      .SideVariant()
      .CreativeCommon("*-n")
      .ShapeSpunPerOrientation(shapeBase, 180)
      .LightAbsorption(0)
      .NonSolid();

  #endregion

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    TurnedFootprint.Check(this, api.Logger);
  }

  #region Repair

  /// <summary>A material a broken engine needs to be repaired: any of <see cref="Codes"/>
  /// (vanilla item code paths, matched by path and named by their <c>game:item-</c> lang keys) and a
  /// required <see cref="Quantity"/>.</summary>
  protected readonly record struct RepairItem(string[] Codes, int Quantity);

  /// <summary>Materials a wrench-repair of this engine consumes (steel-only for Cornish; iron or steel for Watt).</summary>
  protected abstract RepairItem[] RepairItems { get; }

  /// <summary>The repair materials in the language <paramref name="languageCode"/> names, such as
  /// <c>4x Iron plate / Steel plate, 2x Iron rod / Steel rod</c>; a language without the item names
  /// falls back to the default locale.</summary>
  public string RepairDescription(string languageCode) =>
    string.Join(
      ", ",
      RepairItems.Select(r =>
        $"{r.Quantity}x "
        + string.Join(
          " / ",
          r.Codes.Select(c => Lang.GetL(languageCode, "game:item-" + c))
        )
      )
    );

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    return RepairInteractionHelp(
      world,
      selection.Position,
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer)
    );
  }

  /// <summary>Appends the wrench-repair action to <paramref name="baseHelp"/> when the engine is
  /// broken.</summary>
  private WorldInteraction[] RepairInteractionHelp(
    IWorldAccessor world,
    BlockPos enginePos,
    WorldInteraction[]? baseHelp
  ) {
    baseHelp ??= [];

    // Only a broken engine is repairable.
    if (
      world.BlockAccessor.GetBlockEntity(enginePos) is not BlockEntityEngine be
      || !be.IsBroken
    )
      return baseHelp;

    var repairHelp = new WorldInteraction {
      ActionLangCode = "iiex:blockhelp-engine-repair",
      MouseButton = EnumMouseButton.Right,
      Itemstacks = ExItems.WrenchStacks(world),
    };
    return [.. baseHelp, repairHelp];
  }

  #region IFillerInteractionTarget

  // Forwarding uses the vanilla base help, never the virtual GetPlacedBlockInteractionHelp.

  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);

  public virtual WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) =>
    RepairInteractionHelp(
      world,
      principalSel.Position,
      base.GetPlacedBlockInteractionHelp(world, principalSel, forPlayer)
    );

  #endregion

  private ClickAnswer RepairClick(StructureClick click) {
    // A held placeable block that is not a liquid container is building against the engine (a
    // pipe on the steam inlet or water outlet); vanilla places it on the clicked face.
    if (
      click.Held?.Block != null
      && click.Held.Collectible is not BlockLiquidContainerBase
    )
      return ClickAnswer.Pass;

    // A broken engine only responds to a wrench repair until it is fixed.
    if (
      click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      )
      is not BlockEntityEngine { IsBroken: true } be
    )
      return ClickAnswer.Pass;
    if (click.World.Side == EnumAppSide.Server)
      TryRepair(click.World, click.Player, be);
    return ClickAnswer.Taken;
  }

  /// <summary>Server-side: with a wrench in hand and the materials in inventory, fixes the engine.</summary>
  private void TryRepair(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityEngine be
  ) {
    var player = byPlayer as IServerPlayer;
    ItemSlot? slot = byPlayer.InventoryManager?.ActiveHotbarSlot;

    if (slot?.Itemstack?.Collectible?.Code?.Path?.Contains("wrench") != true) {
      player?.SendIngameError("iiex-engine-repair-wrench");
      PrintRepairMaterials(player);
      return;
    }

    // Creative players repair instantly with the wrench - no materials needed or consumed.
    bool creative =
      byPlayer.WorldData?.CurrentGameMode == EnumGameMode.Creative;
    if (!creative) {
      bool hasAll = RepairItems.All(r =>
        ExInventory.Count(byPlayer, stack => Matches(stack, r.Codes))
        >= r.Quantity
      );
      if (!hasAll) {
        // The requirements go to the chat rather than the interaction help.
        PrintRepairMaterials(player);
        return;
      }

      foreach (var r in RepairItems)
        ExInventory.Take(
          byPlayer,
          stack => Matches(stack, r.Codes),
          r.Quantity
        );
    }

    be.Repair();
    ExSounds.PlayAt(world, be.Pos, ExSounds.HeavyMetalHit);
    player?.SendLocalisedMessage(
      GlobalConstants.CurrentChatGroup,
      "iiex:engine-repaired"
    );
  }

  /// <summary>Prints the wrench + material requirements for a repair to the player's chat.</summary>
  private void PrintRepairMaterials(IServerPlayer? player) =>
    player?.SendLocalisedMessage(
      GlobalConstants.CurrentChatGroup,
      "iiex:engine-repair-materials",
      RepairDescription(player.LanguageCode)
    );

  private static bool Matches(ItemStack stack, string[] codes) =>
    stack.Collectible?.Code != null
    && codes.Contains(stack.Collectible.Code.Path);

  #endregion
}
