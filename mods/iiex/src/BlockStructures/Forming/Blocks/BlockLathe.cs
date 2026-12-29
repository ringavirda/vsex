using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The lathe: a 21-cell megablock on the period 48 in bed, laid from its diagram at the workbench and built in four
/// stages. Its drive cell carries the one main-size <c>mpshaft</c> node, on the drive end's face: east on the
/// north-facing drawn hand, west on the mirrored one. The simulation lives in <see cref="BlockEntityLathe"/>.
/// </summary>
[BlockRegister]
public partial class BlockLathe
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IHandbookOperatingHelp,
    IRestPose,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    [HiddenPortLip(this)];

  /// <inheritdoc/>
  public IReadOnlyList<string> UndrawnAtRest => [.. LatheTools.Except(null)];

  /// <inheritdoc/>
  public IReadOnlyList<string> RestClips => [LathePose.Idle];

  /// <summary>The control that feeds the cut: the turret's handle, held.</summary>
  public const string TurretControl = "turret";

  /// <summary>The handwheel, the turret's hold control on a second box.</summary>
  public const string TailstockControl = "tailstock";

  /// <summary>The cutter cell: a click fits or swaps the cutter.</summary>
  public const string CutterControl = "cutter";

  /// <summary>The chuck window: a click mounts the held piece; an empty hand takes the work out.</summary>
  public const string ChuckControl = "chuck";

  /// <summary>The bed under the carriage: a click takes the chips lying on it, and a hold that slips onto it ends.</summary>
  public const string BedControl = "bed";

  #region Code-first definition

  /// <summary>Pinions the spindle group draws: the spindle's.</summary>
  public const int SpindlePinions = 1;

  /// <summary>Iron plates the spindle group draws: the carrier's clamp.</summary>
  public const int SpindlePlates = 1;

  /// <summary>Iron rods the spindle group draws: the carrier's tail and screw, the two dogs, the dead centre's barrel,
  /// its screw and its clamp stud.</summary>
  public const int SpindleRods = 7;

  /// <summary>Bolts the spindle group draws, counted by nuts: the two dogs' and the dead centre's stud.</summary>
  public const int SpindleBoltsDrawn = 3;

  /// <summary>Pinions the gear group draws, on the drive shaft and the back shaft; its one spur is on the back shaft.</summary>
  public const int GearPinions = 2;

  /// <summary>Shaft keys the gear group draws: the coupling box's key.</summary>
  public const int GearKeys = 1;

  /// <summary>Feed screws the turret group draws: the guide screw's six lengths and the cross slide's top screw.</summary>
  public const int TurretFeedScrews = 7;

  /// <summary>Change wheels the turret group draws: the guide screw's, the swing plate's stud and the apron crank's.</summary>
  public const int TurretPinions = 3;

  /// <summary>Iron plates the turret group draws: the tool box's roof and two walls.</summary>
  public const int TurretPlates = 3;

  /// <summary>Iron rods the turret group draws: the handle stub, the crank shaft, two tool screws, four bracket
  /// studs and the swing plate's stud.</summary>
  public const int TurretRods = 9;

  /// <summary>Rack bars the turret group draws.</summary>
  public const int TurretRackBars = 5;

  /// <summary>Crank handles the turret group draws: the top crank and the apron crank.</summary>
  public const int TurretCrankHandles = 2;

  /// <summary>Levers the turret group draws: the nut lever.</summary>
  public const int TurretLevers = 1;

  /// <summary>Bolts the turret group draws, counted by nuts: the four bracket studs and the saddle feed
  /// and apron nuts.</summary>
  public const int TurretBoltsDrawn = 7;

  private static readonly FillerBehaviorSpec ShaftEast = ShaftPort("east");

  private static readonly FillerBehaviorSpec ShaftWest = ShaftPort("west");

  /// <summary>The <c>type</c> state of the drawn hand, its drive on the east side of the north-facing frame.</summary>
  private const string DrawnType = "lathe";

  /// <summary>The <c>type</c> state of the mirrored hand, its drive on the west side.</summary>
  private const string MirrorType = DrawnType + "mirror";

  /// <summary>The drive cell's x in the north-facing frame, cells.</summary>
  internal int DriveOffsetX => Variant?["type"] == MirrorType ? -1 : 1;

  private static FillerBehaviorSpec ShaftPort(string face) =>
    FillerBehaviorSpec.Of<BEBehaviorFlushPortMember>(
      face,
      new { networkType = "mpshaft", flushPort = true }
    );

  /// <summary>The lip group the drive port of <paramref name="block"/> hides: the port, east on the drawn hand and
  /// west on the mirrored one, shows the half <see cref="ShaftEnds.Lip"/> picks for the world face it turns to and
  /// leaves the other to the shaft cell there.</summary>
  /// <param name="block">A lathe blocktype, read for its shape rotation and its hand.</param>
  /// <returns><c>CouplingELipN</c> or <c>CouplingELipS</c>.</returns>
  internal static string HiddenPortLip(Block block) =>
    "CouplingE"
    + ShaftEnds.Other(
      ShaftEnds.Lip(
        block.Variant?["type"] == MirrorType
          ? ShaftEnds.NorthFace(block).GetCW()
          : ShaftEnds.NorthFace(block).GetCCW()
      )
    );

  // The drawn hand stays first.
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hand(domain, mirrored: false), Hand(domain, mirrored: true)];

  private static ExBlockDef Hand(string domain, bool mirrored) {
    string type = mirrored ? MirrorType : DrawnType;
    string shape = "iiex:forming/" + type;
    ExBlockDef def = ExBlockDef
      .Create(domain, "forming", "forming/" + type)
      .HiddenInHand()
      .Class<BlockLathe>()
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/anvil")
      .MaxStackSize(1)
      .HandbookPage("iiex-lathe")
      .Handbook("forming-lathe-*")
      .VariantGroup("type", type)
      // The RCC scatters the construction materials.
      .NoDrops()
      // The apron, on the drawing's north side, is where the turner stands.
      .Attribute("placed", new { front = "north", worked = true })
      .Behavior(
        "ExSideChoice",
        new {
          key = "type",
          drawn = DrawnType,
          mirror = MirrorType,
          face = "east",
        }
      )
      .Behavior("BlockEntityInteract")
      .Behavior("ExOrientable")
      .SideVariant()
      .ShapeSpunPerOrientation(shape)
      .ShapeSelectiveElements("Base/*")
      .Layout(shape)
      .EntityClass<BlockEntityLathe>()
      .Construction(c =>
        c.Stage("frame", _ => { })
          .Stage(
            "spindle",
            s =>
              s.Require(
                  $"{domain}:{LatheSetItemDefinitions.SpindleSetCode}",
                  1,
                  $"{domain}:rcc-ingredient-lathespindleset"
                )
                .Require(
                  $"{domain}:{LatheBenchItemDefinitions.FaceplateCode}",
                  1,
                  $"{domain}:rcc-ingredient-lathefaceplate"
                )
                .Require(
                  $"{domain}:{LatheBenchItemDefinitions.PoppetCode}",
                  1,
                  $"{domain}:rcc-ingredient-lathepoppet"
                )
                .Require(
                  $"{domain}:{PinionItemDefinitions.Code}",
                  SpindlePinions,
                  $"{domain}:rcc-ingredient-lathespindlepinion"
                )
                .RequireIronPlate(domain, SpindlePlates)
                .RequireIronRod(domain, SpindleRods)
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(SpindleBoltsDrawn),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "gears",
            s =>
              s.Require(
                  $"{domain}:mpenergy-shaft-main-ns",
                  1,
                  $"{domain}:rcc-ingredient-lathedriveshaft",
                  type: "block"
                )
                .Require(
                  $"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}",
                  1,
                  $"{domain}:rcc-ingredient-lathebackshaft"
                )
                .Require(
                  $"{domain}:{PinionItemDefinitions.Code}",
                  GearPinions,
                  $"{domain}:rcc-ingredient-lathegearpinion"
                )
                .Require(
                  $"{domain}:{SpurGearItemDefinitions.Code}",
                  1,
                  $"{domain}:rcc-ingredient-lathegearspur"
                )
                .Require(
                  $"{domain}:{FastenerItemDefinitions.ShaftKeyCode}",
                  GearKeys,
                  $"{domain}:rcc-ingredient-shaftkey"
                )
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "turret",
            s =>
              s.Require(
                  $"{domain}:{LatheBenchItemDefinitions.SaddleCode}",
                  1,
                  $"{domain}:rcc-ingredient-lathesaddle"
                )
                .Require(
                  $"{domain}:{LatheBenchItemDefinitions.CrossSlideCode}",
                  1,
                  $"{domain}:rcc-ingredient-lathecrossslide"
                )
                .Require(
                  $"{domain}:{LatheBenchItemDefinitions.BracketsCode}",
                  1,
                  $"{domain}:rcc-ingredient-lathebrackets"
                )
                .Require(
                  $"{domain}:{LatheSetItemDefinitions.FeedScrewCode}",
                  TurretFeedScrews,
                  $"{domain}:rcc-ingredient-lathefeedscrew"
                )
                .Require(
                  $"{domain}:{PinionItemDefinitions.Code}",
                  TurretPinions,
                  $"{domain}:rcc-ingredient-lathechangepinion"
                )
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(TurretBoltsDrawn),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "fittings",
            s =>
              s.RequireIronPlate(domain, TurretPlates)
                .RequireIronRod(domain, TurretRods)
                .Require(
                  $"{domain}:{ForgedPartItemDefinitions.RackBarCode}",
                  TurretRackBars,
                  $"{domain}:rcc-ingredient-rackbar"
                )
                .Require(
                  $"{domain}:{ForgedPartItemDefinitions.CrankHandleCode}",
                  TurretCrankHandles,
                  $"{domain}:rcc-ingredient-crankhandle"
                )
                .Require(
                  $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                  TurretLevers,
                  $"{domain}:rcc-ingredient-lever"
                )
                .Tool(StageTools.Hammer)
          )
      )
      .FillerOffsets([
        new FillerCellSpec(
          mirrored ? -1 : 1,
          0,
          0,
          AllowAttach: true,
          Behaviors: [mirrored ? ShaftWest : ShaftEast]
        ),
      ])
      .LightAbsorption(0)
      .SolidNonOpaque();
    return mirrored ? def : def.CreativeCommon("*-n");
  }

  #endregion

  #region Interaction

  /// <summary>The lathe block, routing a click to the control it hit.</summary>
  public BlockLathe() {
    Clicks = new ClickPipeline().Controls(
      new ControlRouter()
        .Verb(TurretControl, Hold)
        .Verb(TailstockControl, UseTailstock)
        .Verb(CutterControl, UseCutter)
        .Verb(ChuckControl, UseChuck)
        .Verb(BedControl, UseBed)
    );
  }

  /// <summary>The turret and the handwheel feed the cut while held, the cutter cell fits the cutter and the chuck
  /// window mounts and takes back the work. Until the last stage is paid the click is the construction's.</summary>
  public ClickPipeline Clicks { get; }

  private static BlockEntityLathe? Lathe(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos) as BlockEntityLathe;

  private static BlockEntityLathe? Built(IWorldAccessor world, BlockPos pos) =>
    Lathe(world, pos) is { IsConstructed: true } lathe ? lathe : null;

  private static bool IsBuilt(IWorldAccessor world, BlockPos pos) =>
    Built(world, pos) != null;

  private static ClickAnswer Hold(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } lathe)
      return ClickAnswer.Pass;
    if (click.World.Side == EnumAppSide.Server)
      lathe.Hold(click.Player.PlayerUID);
    return ClickAnswer.Taken;
  }

  /// <summary>Error: a machine tool of another kind than a cutter offered to the tool post.</summary>
  public const string NeedsCutterError = "iiex-toolpost-needscutter";

  private static bool IsCutter(ItemStack? stack) =>
    MachineTool.KindOf(stack) == MachineCutterItemDefinitions.Kind;

  private static bool TakesAtToolPost(StructureClick click) =>
    MachineTool.IsTool(click.Held)
    || (click.Held == null && click.Player.Entity?.Controls.ShiftKey == true);

  private static ClickAnswer UseCutter(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } lathe)
      return ClickAnswer.Pass;
    if (!TakesAtToolPost(click))
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    ItemSlot? slot = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (MachineTool.IsTool(click.Held) && !IsCutter(click.Held))
      return ClickAnswer.Refused(NeedsCutterError, click.Held!.GetName());
    if (IsCutter(click.Held)) {
      lathe.FitCutter(slot!.TakeOut(1), out ItemStack? previous);
      slot.MarkDirty();
      Give(click, previous);
      return ClickAnswer.Taken;
    }
    lathe.FitCutter(null, out ItemStack? taken);
    Give(click, taken);
    return ClickAnswer.Taken;
  }

  private static ClickAnswer UseChuck(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } lathe)
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (click.Held == null) {
      Give(click, lathe.TakeFromChuck());
      return ClickAnswer.Taken;
    }
    return Refuse(
      click,
      lathe.Mount(click.Player.InventoryManager!.ActiveHotbarSlot)
    );
  }

  private static ClickAnswer Refuse(StructureClick click, LatheRefusal why) {
    string? code = why switch {
      LatheRefusal.Occupied => "iiex-lathe-occupied",
      LatheRefusal.SetFirst => "iiex-lathe-setfirst",
      LatheRefusal.NoJob => BenchWork.Refusal(
        click.World,
        click.Held,
        "iiex-lathe-nojob"
      ),
      _ => null,
    };
    return code is null
      ? ClickAnswer.Taken
      : ClickAnswer.Refused(code, click.Held?.GetName() ?? "");
  }

  // Players whose press on the handwheel was a set, mount or home click, so its hold never feeds.
  private readonly HashSet<string> _clicked = [];

  private ClickAnswer UseTailstock(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } lathe)
      return ClickAnswer.Pass;
    string uid = click.Player.PlayerUID;
    bool homing =
      click.Held == null && click.Player.Entity?.Controls.ShiftKey == true;
    if (Mounted(lathe) && !homing) {
      _clicked.Remove(uid);
      return Hold(click);
    }
    if (
      click.Held == null
      && !(homing && (Mounted(lathe) || lathe.SetFor != null))
    )
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    _clicked.Add(uid);
    if (click.Held == null) {
      return lathe.SendHome() == LatheRefusal.None
        ? ClickAnswer.Taken
        : ClickAnswer.Refused("iiex-lathe-homemounted");
    }
    ItemSlot slot = click.Player.InventoryManager!.ActiveHotbarSlot;
    return Refuse(
      click,
      lathe.MountsAtTailstock(click.Held)
        ? lathe.Mount(slot)
        : lathe.SetPose(click.Held)
    );
  }

  private static ClickAnswer UseBed(StructureClick click) {
    if (
      Built(click.World, click.PrincipalSelection.Position)
      is not { HasChips: true } lathe
    )
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (lathe.TakeChips() is not { } chips)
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

  private bool HeldControl(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel
  ) =>
    ControlHold.Latched(world, byPlayer, principalSel) switch {
      TurretControl => true,
      TailstockControl => Lathe(world, principalSel.Position) is { } lathe
        && Mounted(lathe)
        && !_clicked.Contains(byPlayer.PlayerUID),
      _ => false,
    }
    && ControlHold.Keeps(
      this,
      world,
      principalSel.Position,
      byPlayer,
      principalSel
    );

  /// <summary>Refreshes the hold while the turret or the handwheel is held; until the last stage is paid the
  /// construction takes the hold.</summary>
  /// <returns>False once the control under the click is any other.</returns>
  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (!IsBuilt(world, principalSel.Position))
      return base.OnBlockInteractStep(
        secondsUsed,
        world,
        byPlayer,
        principalSel
      );
    if (!HeldControl(world, byPlayer, principalSel))
      return false;
    if (
      world.Side == EnumAppSide.Server
      && Lathe(world, principalSel.Position) is { } lathe
    )
      lathe.Hold(byPlayer.PlayerUID);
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
    )
    || (
      IsBuilt(world, blockSel.Position)
      && base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel)
    );

  /// <summary>Ends the player's hold; the cut stops where it is. Until the last stage is paid the construction's hold
  /// ends instead.</summary>
  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    ControlPress.End(byPlayer);
    if (!IsBuilt(world, principalSel.Position)) {
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
      return;
    }
    _clicked.Remove(byPlayer.PlayerUID);
    if (
      world.Side == EnumAppSide.Server
      && Lathe(world, principalSel.Position) is { } lathe
    )
      lathe.Release(byPlayer.PlayerUID);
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

  /// <summary>Refuses the game's cancel of a feed whose aim only crossed into another cell of the carriage; any other
  /// cancel of a built lathe ends the player's hold at once on the server. Until the last stage is paid the
  /// construction's cancel answers.</summary>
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
    if (!IsBuilt(world, blockSel.Position))
      return true;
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
    _clicked.Remove(byPlayer.PlayerUID);
    if (
      world.Side == EnumAppSide.Server
      && Lathe(world, blockSel.Position) is { } lathe
    )
      lathe.Release(byPlayer.PlayerUID);
    return true;
  }

  /// <summary>The help of the control the player looks at, each line only while its action can do something now; an
  /// unbuilt lathe shows the next stage's.</summary>
  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    if (!IsBuilt(world, principalSel.Position))
      return base.GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);
    HelpLine[] lines = ControlHit
      .Of(
        this,
        world.BlockAccessor.GetBlockEntity(principalSel.Position),
        principalSel
      )
      .Id switch {
        TurretControl => TurretHelp,
        TailstockControl => TailstockHelp,
        CutterControl => CutterHelp,
        ChuckControl => ChuckHelp,
        BedControl => BedHelp,
        _ => [],
      };
    return Lathe(world, principalSel.Position) is { } lathe
      ? [.. lines.Where(l => l.When(lathe, forPlayer)).Select(l => l.Line)]
      : [];
  }

  private sealed record HelpLine(
    WorldInteraction Line,
    System.Func<BlockEntityLathe, IPlayer, bool> When
  );

  private static bool Mounted(BlockEntityLathe lathe) =>
    lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack is not null;

  private static ItemStack? InHand(IPlayer player) =>
    player.InventoryManager?.ActiveHotbarSlot?.Itemstack;

  private static readonly HelpLine[] TurretHelp =
  [
    new(Help("iiex:lathe-help-feed"), (lathe, _) => Mounted(lathe)),
    new(
      Help("iiex:lathe-help-diagram"),
      (lathe, _) => Mounted(lathe) && lathe.DiagramsNeeded().Count > 0
    ),
  ];

  private static readonly HelpLine[] TailstockHelp =
  [
    new(
      Help("iiex:lathe-help-setpose"),
      (lathe, player) =>
        !Mounted(lathe)
        && InHand(player) is { } held
        && lathe.PoseKey(held.Collectible.Code?.ToString()) is not null
        && !lathe.MountsAtTailstock(held)
    ),
    new(
      Help("iiex:lathe-help-mount"),
      (lathe, player) => CanMount(lathe, player)
    ),
    new(
      Help("iiex:lathe-help-home", sneak: true, empty: true),
      (lathe, _) => !Mounted(lathe) && lathe.SetFor is not null
    ),
    .. TurretHelp,
  ];

  private static bool CanMount(BlockEntityLathe lathe, IPlayer player) =>
    !Mounted(lathe)
    && InHand(player) is { } held
    && lathe.MountsAtTailstock(held);

  private static readonly HelpLine[] CutterHelp =
  [
    new(
      Help("iiex:lathe-help-cutter"),
      (_, player) => IsCutter(InHand(player))
    ),
    new(
      Help("iiex:lathe-help-takecutter", sneak: true, empty: true),
      (lathe, _) =>
        lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack is not null
    ),
  ];

  private static readonly HelpLine[] ChuckHelp =
  [
    new(Help("iiex:lathe-help-mount"), CanMount),
    new(
      Help("iiex:lathe-help-takework", empty: true),
      (lathe, _) => Mounted(lathe)
    ),
  ];

  private static readonly HelpLine[] BedHelp =
  [
    new(Help("iiex:lathe-help-takechips"), (lathe, _) => lathe.HasChips),
  ];

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new("iiex:handbook-control-lathe-turret", Lines(TurretHelp)),
      new("iiex:handbook-control-lathe-tailstock", Lines(TailstockHelp)),
      new("iiex:handbook-control-lathe-toolholder", Lines(CutterHelp)),
      new("iiex:handbook-control-lathe-chuckwindow", Lines(ChuckHelp)),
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
