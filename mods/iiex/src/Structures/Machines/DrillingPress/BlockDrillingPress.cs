using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Items.Stock;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Machines.DrillingPress;

/// <summary>
/// The drilling press: drills holes, canals and small removals in items too complex for a single
/// stamped shape. The bed mounts, turns over and takes back the piece, the spindle's cell fits the bit, the lever feeds the drill
/// while held and the sole plate gives the chips; the simulation lives in <see cref="BlockEntityDrillingPress"/>.
/// </summary>
[BlockRegister]
public partial class BlockDrillingPress
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IHandbookOperatingHelp,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    [HiddenPortLip(this)];

  /// <inheritdoc/>
  public IReadOnlyList<string> UndrawnAtRest =>
    BlockEntityDrillingPress.FittedElements;

  #region Code-first definition

  public const string BedControl = "bed";
  public const string BitControl = "bit";
  public const string HoldControl = "hold";
  public const string FootControl = "foot";

  /// <summary>Bolts the column's foot draws: <c>ColumnBolt1</c> to <c>ColumnBolt4</c>.</summary>
  public const int ColumnBoltsDrawn = 4;

  /// <summary>Bolts the tie draws on the shaft support's pedestal: <c>Cube448</c>, <c>Cube449</c>, <c>Cube454</c> and
  /// <c>Cube457</c>.</summary>
  public const int TieBoltsDrawn = 4;

  /// <summary>Bolts the head stage draws: the head's four on the column's capital, the upper bearing's four and the
  /// head frame's four nuts.</summary>
  public const int HeadBoltsDrawn = 12;

  /// <summary>Iron rods the brackets stage draws: the height screw.</summary>
  public const int BracketRods = 1;

  /// <summary>Iron plates the table stage draws: the knee's four nuts.</summary>
  public const int TablePlates = 1;

  /// <summary>Iron rods the sleeve stage draws: the capstan handle.</summary>
  public const int HandleRods = 1;

  /// <summary>The frame, stage 1: the sole plate and its four holding-down bolts.</summary>
  private static readonly string[] FrameElements =
  [
    "Base/Cube2/Cube54/Cube54Body",
  ];

  /// <summary>The drive cell's one main-size <c>mpshaft</c> node, on the north face.</summary>
  private static readonly FillerBehaviorSpec ShaftNorth =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "north",
      new { networkType = "mpshaft" }
    );

  /// <summary>The lip group the drive port of <paramref name="block"/> hides: the drawing's north port shows the half
  /// <see cref="ShaftEnds.Lip"/> picks for the world face it turns to and leaves the other to the shaft cell
  /// there.</summary>
  /// <param name="block">A drilling machine blocktype, read for its shape rotation.</param>
  /// <returns><c>CouplingNLipN</c> or <c>CouplingNLipS</c>.</returns>
  internal static string HiddenPortLip(Block block) =>
    "CouplingN"
    + ShaftEnds.Other(ShaftEnds.Lip(ShaftEnds.NorthFace(block).Opposite));

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "forming/drillingpress")
        .HiddenInHand()
        .Class<BlockDrillingPress>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .HandbookPage("iiex-machinetools")
        .Handbook("forming-drillingpress-*")
        .VariantGroup("type", "drillingpress")
        .Behavior("ExOrientable")
        .SideVariant()
        .Attribute("placed", new { front = "south", worked = true })
        .ShapeSpunPerOrientation("iiex:forming/drillingpress")
        .NoDrops() // the RCC scatters the construction materials
        .ShapeSelectiveElements([.. FrameElements.Select(e => e + "/*")])
        .Layout("iiex:forming/drillingpress")
        .Behavior("BlockEntityInteract")
        .EntityClass<BlockEntityDrillingPress>()
        .Construction(c =>
          c.Stage("frame", _ => { })
            .Stage(
              "column",
              s =>
                s.Require(
                    $"{domain}:{DrillPartItemDefinitions.ColumnCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillcolumn"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(ColumnBoltsDrawn),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "brackets",
              s =>
                s.Require(
                    $"{domain}:{DrillPartItemDefinitions.BracketsCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillbrackets"
                  )
                  .RequireIronRod(domain, BracketRods)
                  .Tool(StageTools.Hammer)
            )
            .Stage(
              "table",
              s =>
                s.Require(
                    $"{domain}:{DrillPartItemDefinitions.TableCode}",
                    1,
                    $"{domain}:rcc-ingredient-drilltable"
                  )
                  .RequireIronPlate(domain, TablePlates)
                  .Tool(StageTools.Hammer)
            )
            .Stage(
              "ties",
              s =>
                s.Require(
                    $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}",
                    1,
                    $"{domain}:rcc-ingredient-drillbearing"
                  )
                  .Require(
                    $"{domain}:cast-drillpress-tie",
                    1,
                    $"{domain}:rcc-ingredient-drilltie"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(TieBoltsDrawn),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "drive",
              s =>
                s.Require(
                    $"{domain}:mpenergy-shaft-main-ns",
                    1,
                    $"{domain}:rcc-ingredient-drilldriveshaft",
                    type: "block"
                  )
                  .Require(
                    $"{domain}:{DrillPartItemDefinitions.BaseConeCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillbasecone"
                  )
            )
            .Stage(
              "head",
              s =>
                s.Require(
                    $"{domain}:{DrillPartItemDefinitions.HeadCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillhead"
                  )
                  .Require(
                    $"{domain}:{DrillPartItemDefinitions.HeadFittingsCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillheadfittings"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(HeadBoltsDrawn),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "head-shaft",
              s =>
                s.Require(
                    $"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillheadshaft"
                  )
                  .Require(
                    $"{domain}:{DrillPartItemDefinitions.HeadConeCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillheadcone"
                  )
            )
            .Stage(
              "spindle",
              s =>
                s.Require(
                    $"{domain}:{DrillSetItemDefinitions.SpindleSetCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillspindleset"
                  )
                  .Require(
                    $"{domain}:{DrillPartItemDefinitions.SleeveCode}",
                    1,
                    $"{domain}:rcc-ingredient-drillsleeve"
                  )
                  .Require(
                    $"{domain}:{PinionItemDefinitions.Code}",
                    1,
                    $"{domain}:rcc-ingredient-drillpinion"
                  )
                  .RequireIronRod(domain, HandleRods)
                  .Tool(StageTools.Hammer)
            )
            .Stage(
              "belt",
              s =>
                s.Require(
                  $"{domain}:{BeltItemDefinitions.Code}",
                  1,
                  $"{domain}:rcc-ingredient-drillbelt"
                )
            )
        )
        .CreativeCommon("*-n")
        .FillerOffsets([
          new FillerCellSpec(
            0,
            0,
            -1,
            AllowAttach: true,
            Behaviors: [ShaftNorth]
          ),
        ])
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion

  #region Interaction

  /// <summary>The drilling press block, routing a click to the control it hit.</summary>
  public BlockDrillingPress() {
    Clicks = new ClickPipeline().Controls(
      new ControlRouter()
        .Verb(HoldControl, Hold)
        .Verb(BitControl, UseBit)
        .Verb(BedControl, UseBed)
        .Verb(FootControl, UseFoot)
    );
  }

  /// <summary>The lever feeds the drill while held, the spindle cell fits the bit, the bed mounts, turns over and takes
  /// back the work and the sole plate gives the chips. Until the last stage is paid the click is the
  /// construction's.</summary>
  public ClickPipeline Clicks { get; }

  private static BlockEntityDrillingPress? Press(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntityDrillingPress;

  private static BlockEntityDrillingPress? Built(
    IWorldAccessor world,
    BlockPos pos
  ) => Press(world, pos) is { IsConstructed: true } press ? press : null;

  private static ClickAnswer Hold(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } press)
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (press.IsStopped)
      press.Raise();
    else
      press.Hold(click.Player.PlayerUID);
    return ClickAnswer.Taken;
  }

  /// <summary>Error: a machine tool of another kind than a drill bit offered to the spindle.</summary>
  public const string NeedsBitError = "iiex-drillpress-needsbit";

  private static ClickAnswer UseBit(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } press)
      return ClickAnswer.Pass;
    if (!TakesAtSpindle(click))
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    ItemSlot? slot = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (MachineTool.IsTool(click.Held) && !IsBit(click.Held))
      return ClickAnswer.Refused(NeedsBitError, click.Held!.GetName());
    if (IsBit(click.Held)) {
      press.FitTool(slot!.TakeOut(1), out ItemStack? previous);
      slot.MarkDirty();
      Give(click, previous);
      return ClickAnswer.Taken;
    }
    press.FitTool(null, out ItemStack? taken);
    Give(click, taken);
    return ClickAnswer.Taken;
  }

  private static bool TakesAtSpindle(StructureClick click) =>
    MachineTool.IsTool(click.Held)
    || (click.Held == null && click.Player.Entity?.Controls.ShiftKey == true);

  private static bool IsBit(ItemStack? stack) =>
    MachineTool.KindOf(stack) == MachineDrillItemDefinitions.Kind;

  private static ClickAnswer UseBed(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } press)
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (press.IsTurning)
      return ClickAnswer.Taken;
    if (press.AwaitsTurn) {
      return press.TurnOver()
        ? ClickAnswer.Taken
        : ClickAnswer.Refused("iiex-drillpress-raiseturn");
    }
    if (click.Held == null) {
      if (press.AwaitsRaise)
        (click.Player as IServerPlayer)?.SendIngameError(
          "iiex-drillpress-raise",
          null
        );
      Give(click, press.TakePiece());
      return ClickAnswer.Taken;
    }
    return Refuse(
      click,
      press.Mount(click.Player.InventoryManager!.ActiveHotbarSlot)
    );
  }

  private static ClickAnswer Refuse(StructureClick click, HeldToolRefusal why) {
    string? code = why switch {
      HeldToolRefusal.Occupied => "iiex-drillpress-occupied",
      HeldToolRefusal.NoJob => BenchWork.Refusal(
        click.World,
        click.Held,
        "iiex-drillpress-nojob"
      ),
      HeldToolRefusal.Unbuilt => "iiex-drillpress-unbuilt",
      _ => null,
    };
    return code is null
      ? ClickAnswer.Taken
      : ClickAnswer.Refused(code, click.Held?.GetName() ?? "");
  }

  private static ClickAnswer UseFoot(StructureClick click) {
    if (
      Built(click.World, click.PrincipalSelection.Position)
      is not { HasChips: true } press
    )
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (press.TakeChips() is not { } chips)
      return ClickAnswer.Taken;
    Vec3d at = click.PrincipalSelection.Position.ToVec3d().Add(0.5, 0.5, 0.5);
    if (click.PrincipalSelection.Face is { } face)
      at.Add(face.Normalf.X * 0.6, face.Normalf.Y * 0.6, face.Normalf.Z * 0.6);
    click.World.GiveOrDrop(click.Player, chips, at);
    return ClickAnswer.Taken;
  }

  private static void Give(StructureClick click, ItemStack? stack) {
    click.World.GiveOrDrop(click.Player, stack, click.Player.Entity.Pos.XYZ);
  }

  private static bool HeldControl(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockDrillingPress block
  ) =>
    ControlHold.Latched(world, byPlayer, principalSel) == HoldControl
    && ControlHold.Keeps(
      block,
      world,
      principalSel.Position,
      byPlayer,
      principalSel
    );

  /// <summary>Refreshes the hold while the lever is held; until the last stage is paid the construction takes the
  /// hold.</summary>
  /// <returns>False once the control under the click is any other.</returns>
  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (ControlPress.Holds(byPlayer, principalSel.Position))
      return true;
    if (Built(world, principalSel.Position) == null)
      return base.OnBlockInteractStep(
        secondsUsed,
        world,
        byPlayer,
        principalSel
      );
    if (!HeldControl(world, byPlayer, principalSel, this))
      return false;
    if (
      world.Side == EnumAppSide.Server
      && Press(world, principalSel.Position) is { IsStopped: false } press
    )
      press.Hold(byPlayer.PlayerUID);
    return true;
  }

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    OnFillerInteractStep(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      blockSel.Position
    );

  /// <summary>Ends the player's hold, the construction's until the last stage is paid; the cut stops where it
  /// is.</summary>
  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    ControlPress.End(byPlayer);
    if (Built(world, principalSel.Position) == null)
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
    if (
      world.Side == EnumAppSide.Server
      && Press(world, principalSel.Position) is { } press
    )
      press.Release(byPlayer.PlayerUID);
  }

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    OnFillerInteractStop(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      blockSel.Position
    );

  /// <summary>Refuses the game's cancel of a hold whose aim only crossed into another cell of the lever; any other
  /// cancel ends the player's hold at once on the server.</summary>
  /// <returns>False while the hold goes on; true once it ends.</returns>
  public override bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    EnumItemUseCancelReason cancelReason
  ) {
    if (
      !base.OnBlockInteractCancel(
        secondsUsed,
        world,
        byPlayer,
        blockSel,
        cancelReason
      )
    )
      return false;
    if (
      ControlHold.Relatch(
        this,
        world,
        byPlayer,
        blockSel.Position,
        blockSel,
        cancelReason
      )
    )
      return false;
    if (
      world.Side == EnumAppSide.Server
      && Press(world, blockSel.Position) is { } press
    )
      press.Release(byPlayer.PlayerUID);
    return true;
  }

  /// <summary>The help of the control the player looks at, each line only while its action can do something now; an
  /// unbuilt machine shows the next stage's.</summary>
  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    if (Built(world, principalSel.Position) is not { } press)
      return base.GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);
    HelpLine[] lines = ControlHit.Of(this, press, principalSel).Id switch {
      HoldControl => HoldHelp,
      BedControl => BedHelp,
      BitControl => BitHelp,
      FootControl => FootHelp,
      _ => [],
    };
    return [.. lines.Where(l => l.When(press, forPlayer)).Select(l => l.Line)];
  }

  private sealed record HelpLine(
    WorldInteraction Line,
    System.Func<BlockEntityDrillingPress, IPlayer, bool> When
  );

  private static bool Mounted(BlockEntityDrillingPress press) =>
    press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack is not null;

  private static ItemStack? InHand(IPlayer player) =>
    player.InventoryManager?.ActiveHotbarSlot?.Itemstack;

  private static readonly HelpLine[] HoldHelp =
  [
    new(
      Help("iiex:drillpress-help-feed"),
      (press, _) => Mounted(press) && !press.IsStopped
    ),
    new(Help("iiex:drillpress-help-raise"), (press, _) => press.AwaitsRaise),
  ];

  private static readonly HelpLine[] BedHelp =
  [
    new(
      Help("iiex:drillpress-help-mount"),
      (press, player) => !Mounted(press) && press.Takes(InHand(player))
    ),
    new(
      Help("iiex:drillpress-help-takework", empty: true),
      (press, _) => Mounted(press) && !press.AwaitsRaise && !press.AwaitsTurn
    ),
    new(
      Help("iiex:drillpress-help-turn"),
      (press, _) => press.AwaitsTurn && !press.AwaitsRaise
    ),
  ];

  private static readonly HelpLine[] BitHelp =
  [
    new(Help("iiex:drillpress-help-bit"), (_, player) => IsBit(InHand(player))),
    new(
      Help("iiex:drillpress-help-takebit", sneak: true, empty: true),
      (press, _) =>
        press.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack is not null
    ),
  ];

  private static readonly HelpLine[] FootHelp =
  [
    new(Help("iiex:drillpress-help-takechips"), (press, _) => press.HasChips),
  ];

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new("iiex:handbook-control-drillpress-lever", Lines(HoldHelp)),
      new("iiex:handbook-control-drillpress-bed", Lines(BedHelp)),
      new("iiex:handbook-control-drillpress-spindle", Lines(BitHelp)),
      new("iiex:handbook-control-drillpress-foot", Lines(FootHelp)),
    ];

  private static WorldInteraction[] Lines(HelpLine[] lines) =>
    [.. lines.Select(l => l.Line)];

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    GetFillerInteractionHelp(world, selection, forPlayer, selection.Position);

  private static WorldInteraction Help(
    string lang,
    bool sneak = false,
    bool empty = false
  ) =>
    new() {
      ActionLangCode = lang,
      MouseButton = EnumMouseButton.Right,
      HotKeyCode = sneak ? "shift" : null,
      Itemstacks = empty ? [] : null,
    };

  #endregion
}
