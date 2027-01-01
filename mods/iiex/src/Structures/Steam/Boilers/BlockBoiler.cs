using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Steam.Boilers;

/// <summary>Shared base for the boiler mega-blocks: one grid cell rendered across a multi-cell filler footprint.</summary>
public abstract class BlockBoiler
  : BlockFilledMegastructure,
    INetworkConnector,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IBoilerGeometry {
  // Geometry offsets, read at runtime from the block's own attributes.
  public JsonObject? FuelOffset => Attributes?["fuelOffset"];
  public JsonObject? ExhaustOutletOffset => Attributes?["exhaustOutletOffset"];
  public JsonObject? MainHatchOffset => Attributes?["mainHatchOffset"];
  public JsonObject? ManHatchOffset => Attributes?["manHatchOffset"];
  public JsonObject? SteamConnectorOffset =>
    Attributes?["steamConnectorOffset"];
  public JsonObject? LightSampleOffset => Attributes?["lightSampleOffset"];
  public JsonObject? ExplosionCenterOffset =>
    Attributes?["explosionCenterOffset"];
  public JsonObject? SafetyValveOffset => Attributes?["safetyValveOffset"];
  public JsonObject? WaterRendererBox => Attributes?["waterRendererBox"];
  public JsonObject? FeedwaterOffset => Attributes?["feedwaterOffset"];
  public string? FeedwaterFace => Attributes?["feedwaterFace"].AsString();

  // The principal answers as a connector only while the feedwater couples on its own face.
  public string NetworkType => "pipe";

  /// <summary>Whether the feedwater couples at a footprint cell rather than on the principal.</summary>
  private bool FeedsAtFootprintCell => Geo.FeedwaterOffset is { Exists: true };

  /// <summary>World face the feedwater pipe couples to: the feed cell's own declared port face when
  /// <see cref="IBoilerGeometry.FeedwaterOffset"/> names one, else the principal's declared
  /// <see cref="IBoilerGeometry.FeedwaterFace"/>; either turned into the placed orientation.</summary>
  public BlockFacing FeedwaterWorldFace =>
    (FeedsAtFootprintCell ? PortWorldFaceAt(Geo.FeedwaterOffset) : null)
    ?? ExOrientation.RotateFacing(
      ExOrientation.FacingFromSide(Geo.FeedwaterFace) ?? BlockFacing.DOWN,
      StructureAngle
    );

  /// <summary>World face the exhaust outlet cell's port faces, or null when that cell declares no port.</summary>
  public BlockFacing? ExhaustWorldFace =>
    PortWorldFaceAt(Geo.ExhaustOutletOffset);

  /// <summary>World face the steam connector cell's port faces, or null when that cell declares no port.</summary>
  public BlockFacing? SteamWorldFace =>
    PortWorldFaceAt(Geo.SteamConnectorOffset);

  private BlockFacing? PortWorldFaceAt(JsonObject? offsetNode) {
    Vec3i want = ExOrientation.ReadOffset(offsetNode, Vec3i.Zero);
    foreach (FillerOffset cell in StructureFillers.ReadOffsets(FillerOffsets)) {
      if (
        cell.Offset.X != want.X
        || cell.Offset.Y != want.Y
        || cell.Offset.Z != want.Z
        || cell.PortFace == null
      )
        continue;
      return ExOrientation.FacingFromSide(cell.PortFace) is { } face
        ? ExOrientation.RotateFacing(face, StructureAngle)
        : null;
    }
    return null;
  }

  public bool HasConnectorAt(BlockFacing face) =>
    !FeedsAtFootprintCell && face == FeedwaterWorldFace;

  /// <summary>This boiler's geometry offsets.</summary>
  private IBoilerGeometry Geo => this;

  /// <summary>The code-first surface shared by both boiler variants; <paramref name="spinOffset"/> turns the shape; a leaf whose spin is not 0 sets <c>structureTurn</c> to it, which turns the footprint, the geometry offsets and the connector faces.</summary>
  protected static ExBlockDef BoilerShell(
    ExBlockDef def,
    string shapeBase,
    int spinOffset
  ) =>
    def.Material(EnumBlockMaterial.Metal)
      .MetalSounds()
      .Resistance(45f)
      .MaxStackSize(1)
      .NoDrops()
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .EntityBehavior("Animatable")
      .SideVariant()
      .CreativeCommon("*-n")
      .ShapeSpunPerOrientation(shapeBase, spinOffset)
      .LightAbsorption(0)
      .NonSolid();

  // A missing offset attribute resolves to the origin.
  private BlockPos OffsetWorldPos(BlockPos boilerPos, JsonObject? offsetNode) =>
    ExOrientation.WorldPosFromAttr(
      boilerPos,
      offsetNode,
      Vec3i.Zero,
      StructureAngle
    );

  /// <summary>World cell of the firebox slot.</summary>
  public BlockPos FuelWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.FuelOffset);

  /// <summary>World cell the feedwater pipe couples at, across <see cref="FeedwaterWorldFace"/>: the
  /// feed port cell, or the principal when the block names none.</summary>
  public BlockPos FeedwaterWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.FeedwaterOffset);

  /// <summary>World cell of the exhaust gas outlet.</summary>
  public BlockPos ExhaustOutletWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.ExhaustOutletOffset);

  /// <summary>World cell of the main (firing) hatch: where the bed is charged, lit and shut in.</summary>
  public BlockPos MainHatchWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.MainHatchOffset);

  /// <summary>World cell of the man hatch: bucket fill and drain, and the emergency steam vent.</summary>
  public BlockPos ManHatchWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.ManHatchOffset);

  /// <summary>
  /// World cell of the steam connector (the port filler on the body); the steam pipe attaches in the
  /// cell across that port's <see cref="SteamWorldFace"/>.
  /// </summary>
  public BlockPos SteamPipeWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.SteamConnectorOffset);

  /// <summary>World cell the animated vessel mesh is lit from.</summary>
  public BlockPos LightSampleWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.LightSampleOffset);

  /// <summary>World cell at the footprint centre where the burst explosion is centred.</summary>
  public BlockPos ExplosionCenterPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.ExplosionCenterOffset);

  /// <summary>Whether the footprint declares a safety valve seat; a boiler without one takes no valve.</summary>
  public bool HasSafetyValve => Geo.SafetyValveOffset is { Exists: true };

  /// <summary>World cell of the safety valve's seat: where the plume rises.</summary>
  public BlockPos SafetyValveWorldPos(BlockPos boilerPos) =>
    OffsetWorldPos(boilerPos, Geo.SafetyValveOffset);

  /// <summary>Removes the boiler's reserved filler footprint (used by the explosion path).</summary>
  public void RemoveStructure(IWorldAccessor world, BlockPos pos) =>
    StructureFillers.RemoveFillers(world, pos, FootprintCells(pos));

  // BlockFilledMegastructure handles placement and filler removal; each footprint declares its own port cells.

  #region Hatch interactions

  // Interactions arrive on the boiler's own cell or forwarded from a filler; a start goes through the pipeline,
  // the step and the stop through the Handle* helpers.

  /// <summary>Hold duration (seconds) required to swing a hatch, or to light a charged bed.</summary>
  private const float HatchHoldSeconds = 0.5f;

  private readonly ClickPipeline _clicks;

  /// <summary>A boiler answering its clicks through one pipeline.</summary>
  protected BlockBoiler() =>
    // A rule, not a control's verb: it is asked whatever box was hit, and with a block held under shift, as
    // a water bucket is.
    _clicks = new ClickPipeline().Rule("hatches", Hatches);

  /// <summary>The construction until built; then the safety valve's seat and the two hatches, each by the cell
  /// clicked.</summary>
  public ClickPipeline Clicks => _clicks;

  /// <summary>Answers a click on a finished boiler by the cell clicked; passes any other.</summary>
  private ClickAnswer Hatches(StructureClick click) {
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    BlockSelection sel = click.PrincipalSelection;
    BlockPos clickedCell = click.ClickedCell;
    if (
      world.BlockAccessor.GetBlockEntity(sel.Position)
      is not BlockEntityBoiler { IsConstructed: true } be
    )
      return ClickAnswer.Pass;

    ItemSlot? slot = byPlayer.InventoryManager?.ActiveHotbarSlot;
    bool server = world.Side == EnumAppSide.Server;

    if (HasSafetyValve && clickedCell.Equals(SafetyValveWorldPos(sel.Position))) {
      if (SafetyValveVerb(be, byPlayer, slot) is not { } verb)
        return ClickAnswer.Pass;
      if (server)
        verb();
      return ClickAnswer.Taken;
    }

    if (be.Bed != null && clickedCell.Equals(MainHatchWorldPos(sel.Position))) {
      if (be.MainHatchOpen && slot is { Empty: false }) {
        if (server)
          be.TryChargeBed(byPlayer, slot);
        return ClickAnswer.Taken;
      }
      // Empty hands begins the hold; the step loop swings or lights past the threshold.
      if (slot?.Empty != false) {
        be.MainHatchToggled = false;
        return ClickAnswer.Taken;
      }
      return ClickAnswer.Pass;
    }

    if (!clickedCell.Equals(ManHatchWorldPos(sel.Position)))
      return ClickAnswer.Pass;

    if (be.ManHatchOpen && IsWaterContainer(slot?.Itemstack)) {
      if (server && slot != null)
        be.TryManualFill(byPlayer, slot);
      return ClickAnswer.Taken;
    }

    if (be.ManHatchOpen && IsEmptyLiquidContainer(slot?.Itemstack)) {
      if (server && slot != null)
        be.TryManualDrain(byPlayer, slot);
      return ClickAnswer.Taken;
    }

    // Empty hands begins the hold; the step loop toggles past the threshold.
    if (slot?.Empty != false) {
      be.ManHatchToggled = false;
      return ClickAnswer.Taken;
    }

    return ClickAnswer.Pass;
  }

  /// <summary>The action a click on the valve's cell performs with what <paramref name="byPlayer"/> holds, or null when the click is none of the valve's.</summary>
  private static System.Action? SafetyValveVerb(
    BlockEntityBoiler be,
    IPlayer byPlayer,
    ItemSlot? slot
  ) {
    if (slot?.Empty != false)
      return be.SafetyValveFitted
        ? () =>
          be.TryMoveSafetyValveNotch(
            byPlayer,
            outward: byPlayer.Entity?.Controls.ShiftKey != true
          )
        : null;
    string? path = slot.Itemstack.Collectible?.Code?.Path;
    if (
      SafetyValveItemDefinitions.IsValve(slot.Itemstack)
      && !be.SafetyValveFitted
    )
      return () => be.TryFitSafetyValve(byPlayer, slot);
    if (path?.Contains("wrench") == true && be.SafetyValveFitted)
      return () => be.TryRemoveSafetyValve(byPlayer);
    return null;
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var boiler = world.BlockAccessor.GetBlockEntity(pos) as BlockEntityBoiler;
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    if (world.Side == EnumAppSide.Server)
      boiler?.DropSafetyValve();
  }

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    HandleInteractStep(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      blockSel.Position
    ) ?? base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    HandleInteractStep(secondsUsed, world, byPlayer, principalSel, clickedCell)
    ?? base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  private bool? HandleInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection sel,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(sel.Position)
        is not BlockEntityBoiler be
      || !be.IsConstructed
    )
      return null;

    bool main =
      be.Bed != null && clickedCell.Equals(MainHatchWorldPos(sel.Position));
    if (!main && !clickedCell.Equals(ManHatchWorldPos(sel.Position)))
      return null;

    // Only the empty-handed hold uses the step loop; a held item ends the interaction at once.
    if (byPlayer.InventoryManager?.ActiveHotbarSlot?.Empty != true)
      return false;

    // Must keep returning true past the threshold until release, or the engine restarts the interaction.
    bool held = main ? be.MainHatchToggled : be.ManHatchToggled;
    if (secondsUsed >= HatchHoldSeconds && !held) {
      if (main)
        be.MainHatchToggled = true;
      else
        be.ManHatchToggled = true;
      if (world.Side == EnumAppSide.Server) {
        // An open door over a fuelled, unlit bed is the firing gesture; anything else swings it.
        if (main && be.CanLightBed)
          be.LightBed();
        else if (main)
          be.ToggleMainHatch();
        else
          be.ToggleManHatch();
      }
    }

    return true;
  }

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (!HandleInteractStop(world, byPlayer, blockSel))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (!HandleInteractStop(world, byPlayer, principalSel))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  private bool HandleInteractStop(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection sel
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(sel.Position)
        is not BlockEntityBoiler be
      || !be.IsConstructed
    )
      return false;

    be.MainHatchToggled = false;
    be.ManHatchToggled = false;
    return true;
  }

  private static bool IsWaterContainer(ItemStack? stack) {
    if (stack?.Collectible is not BlockLiquidContainerBase cont)
      return false;
    ItemStack? content = cont.GetContent(stack);
    return content?.Collectible?.Code?.Path?.Contains("water") == true;
  }

  /// <summary>An empty liquid container, the tool for bailing water out.</summary>
  private static bool IsEmptyLiquidContainer(ItemStack? stack) {
    if (stack?.Collectible is not BlockLiquidContainerBase cont)
      return false;
    return cont.GetContent(stack) == null;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    return HandleInteractionHelp(
      world,
      selection,
      forPlayer,
      selection.Position
    );
  }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => HandleInteractionHelp(world, principalSel, forPlayer, clickedCell);

  private WorldInteraction[] HandleInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    var help = new List<WorldInteraction>(
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? []
    );

    // The hatch hints only show on a finished vessel, and each cell advertises its own.
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
      is not BlockEntityBoiler { IsConstructed: true } be
    )
      return help.ToArray();

    if (
      HasSafetyValve
      && clickedCell.Equals(SafetyValveWorldPos(selection.Position))
    ) {
      AddSafetyValveHelp(world, be, help);
      return help.ToArray();
    }

    if (
      be.Bed != null
      && clickedCell.Equals(MainHatchWorldPos(selection.Position))
    ) {
      // Only one of the two hints shows: whichever the next hold performs.
      help.Add(
        new WorldInteraction {
          ActionLangCode =
            be.CanLightBed ? "iiex:blockhelp-boiler-ignite"
            : be.MainHatchOpen ? "iiex:blockhelp-boiler-mainhatchshut"
            : "iiex:blockhelp-boiler-mainhatchopen",
          MouseButton = EnumMouseButton.Right,
          RequireFreeHand = true,
        }
      );
      // Advertised only while the firing door is open.
      if (be.MainHatchOpen)
        help.Add(
          new WorldInteraction {
            ActionLangCode = "iiex:blockhelp-boiler-charge",
            MouseButton = EnumMouseButton.Right,
          }
        );
      return help.ToArray();
    }

    if (!clickedCell.Equals(ManHatchWorldPos(selection.Position)))
      return help.ToArray();

    help.Add(
      new WorldInteraction {
        ActionLangCode = be.ManHatchOpen
          ? "iiex:blockhelp-boiler-manhatchshut"
          : "iiex:blockhelp-boiler-manhatchopen",
        MouseButton = EnumMouseButton.Right,
        RequireFreeHand = true,
      }
    );

    // Advertised only while the man hatch is open.
    if (be.ManHatchOpen) {
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-boiler-fill",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = WaterContainerStacks(world),
        }
      );
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-boiler-drain",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = EmptyContainerStacks(world),
        }
      );
    }

    return help.ToArray();
  }

  private static void AddSafetyValveHelp(
    IWorldAccessor world,
    BlockEntityBoiler be,
    List<WorldInteraction> help
  ) {
    if (!be.SafetyValveFitted) {
      Item? valve = world.GetItem(
        new AssetLocation("iiex:" + SafetyValveItemDefinitions.Code)
      );
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:blockhelp-boiler-valvefit",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = valve == null ? null : [new ItemStack(valve)],
        }
      );
      return;
    }
    help.Add(
      new WorldInteraction {
        ActionLangCode = "iiex:blockhelp-boiler-valveout",
        MouseButton = EnumMouseButton.Right,
        RequireFreeHand = true,
      }
    );
    help.Add(
      new WorldInteraction {
        ActionLangCode = "iiex:blockhelp-boiler-valvein",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
        RequireFreeHand = true,
      }
    );
    help.Add(
      new WorldInteraction {
        ActionLangCode = "iiex:blockhelp-boiler-valveoff",
        MouseButton = EnumMouseButton.Right,
        Itemstacks = ExItems.WrenchStacks(world),
      }
    );
  }

  // Matches the vanilla wood-bucket family by code path; those blocks carry no keying attribute.
  private static bool IsWoodBucket(Block? block) =>
    block?.Code != null && block.Code.Path.Contains("woodbucket");

  /// <summary>Water-filled liquid containers shown on the manual-fill interaction hint, resolved once.</summary>
  private static ItemStack[]? _waterContainerStacks;

  private static ItemStack[] WaterContainerStacks(IWorldAccessor world) {
    if (_waterContainerStacks != null)
      return _waterContainerStacks;

    var waterStack = new ItemStack(
      world.GetItem(new AssetLocation("game:waterportion"))
    );
    var list = new List<ItemStack>();
    foreach (var block in world.Blocks) {
      if (block is not BlockLiquidContainerBase cont || !IsWoodBucket(block))
        continue;
      var bucket = new ItemStack(block);
      cont.SetContent(bucket, waterStack);
      list.Add(bucket);
    }
    if (list.Count == 0 && waterStack.Collectible != null)
      list.Add(waterStack);

    return _waterContainerStacks = list.ToArray();
  }

  /// <summary>Empty liquid containers shown on the manual-drain interaction hint, resolved once.</summary>
  private static ItemStack[]? _emptyContainerStacks;

  private static ItemStack[] EmptyContainerStacks(IWorldAccessor world) {
    if (_emptyContainerStacks != null)
      return _emptyContainerStacks;

    var list = new List<ItemStack>();
    foreach (var block in world.Blocks) {
      if (block is not BlockLiquidContainerBase || !IsWoodBucket(block))
        continue;
      list.Add(new ItemStack(block));
    }

    return _emptyContainerStacks = list.ToArray();
  }

  #endregion
}
