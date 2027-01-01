using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.MachineParts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// The rolling mill: a 5x2x3 megablock built in eleven stages and an mpshaft consumer whose principal cell drives a
/// horizontal roll stand. The simulation lives in <see cref="BlockEntityRollingMill"/>.
/// </summary>
[BlockRegister]
public partial class BlockRollingMill
  : BlockNetworkNode,
    IExBlockDefProvider,
    IFillerHost,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IHandbookOperatingHelp,
    IMegablockPlacement,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    HiddenLips(this, world);

  public override string NetworkType => "mpshaft";

  /// <summary>The rolls: a click fits a roll set.</summary>
  public const string RollsControl = "rolls";

  /// <summary>The deck on the mill's north side, which feeds while the run is not reversed.</summary>
  public const string DeckNorthControl = "decknorth";

  /// <summary>The deck on the mill's south side, which feeds while the run is reversed.</summary>
  public const string DeckSouthControl = "decksouth";

  /// <summary>The east screw: a click or a hold moves the top roller.</summary>
  public const string ScrewEastControl = "screweast";

  /// <summary>The west screw: a click or a hold moves the top roller.</summary>
  public const string ScrewWestControl = "screwwest";

  #region Code-first definition

  /// <summary>Foot bolts each standard stands on.</summary>
  public const int FootBolts = 4;

  /// <summary>Bolts each standard's cap is held down by.</summary>
  public const int CapBolts = 2;

  /// <summary>Hanger studs of the top chocks, one to a hanger.</summary>
  public const int HangerBolts = 4;

  /// <summary>Turned shafts of the lower line: the bottom roll's shaft and the top pinion's.</summary>
  public const int LowerShafts = 2;

  /// <summary>Pinions the mill draws: one on the bottom roll's shaft, one on the top pinion shaft.</summary>
  public const int Pinions = 2;

  /// <summary>Whether the shaft port on the drawing's <paramref name="local"/> face of <paramref name="block"/> shows
  /// its <c>LipN</c> half: the world face it turns to is the N face of a main shaft along that axis.</summary>
  /// <param name="block">A rolling mill blocktype, read for its shape rotation.</param>
  /// <param name="local">The port's face in the drawing, <see cref="BlockFacing.EAST"/> or <see cref="BlockFacing.WEST"/>.</param>
  /// <param name="world">The world the main shaft blocktypes of the block's domain are registered in.</param>
  /// <returns>True for <c>LipN</c>, false for <c>LipS</c>; null when no main shaft blocktype along that axis is
  /// registered.</returns>
  internal static bool? PortShowsLipN(
    Block block,
    BlockFacing local,
    IWorldAccessor world
  ) {
    // Where the drawing's south face turns to.
    BlockFacing south = ShaftEnds.NorthFace(block);
    BlockFacing face =
      local == BlockFacing.EAST ? south.GetCCW() : south.GetCW();
    Block? shaft = world.GetBlock(
      new AssetLocation(
        block.Code.Domain,
        "mpenergy-shaft-main-" + (face.Axis == EnumAxis.X ? "we" : "ns")
      )
    );
    return shaft == null ? null : face == ShaftEnds.NorthFace(shaft);
  }

  /// <summary>The lip half each shaft port of <paramref name="block"/> hides, as <see cref="PortShowsLipN"/> picks
  /// it.</summary>
  /// <param name="block">A rolling mill blocktype.</param>
  /// <param name="world">The world the main shaft blocktypes are registered in.</param>
  /// <returns>Element names. A port whose axis has no main shaft blocktype hides none.</returns>
  internal static string[] HiddenLips(Block block, IWorldAccessor world) =>
    [
      .. ShaftEnds.HiddenHalf(
        "CouplingE",
        PortShowsLipN(block, BlockFacing.EAST, world)
      ),
      .. ShaftEnds.HiddenHalf(
        "CouplingW",
        PortShowsLipN(block, BlockFacing.WEST, world)
      ),
    ];

  private static ConstructionStage Standard(
    ConstructionStage stage,
    string domain
  ) =>
    stage
      .Require(
        $"{domain}:{RollingMillBenchItemDefinitions.StandardCode}",
        1,
        $"{domain}:rcc-ingredient-millstandard"
      )
      .Require(
        $"{domain}:{RollingMillPartItemDefinitions.ScrewBoxCode}",
        1,
        $"{domain}:rcc-ingredient-millscrewbox"
      )
      .Require(
        $"{domain}:{FastenerItemDefinitions.BoltCode}",
        BoltBundles.Of(FootBolts + CapBolts),
        $"{domain}:rcc-ingredient-bolt"
      )
      .Tool(StageTools.Wrench);

  private static readonly string[] InfoLineKeys =
  [
    "iiex:rollingmill-info-rolling",
    "iiex:rollingmill-info-welding",
    "iiex:rollingmill-info-stalled",
    "iiex:rollingmill-info-stalled-nodrive",
    "iiex:rollingmill-info-load",
    "iiex:rollingmill-info-set",
    "iiex:rollingmill-info-noset",
    "iiex:rollingmill-info-gap",
    "iiex:rollingmill-info-raised",
    "iiex:rollingmill-info-side",
    "iiex:rollingmill-info-next",
    "iiex:rollingmill-info-nextweld",
    "iiex:rollingmill-info-needs",
    "iiex:rollingmill-info-finished",
    "iiex:rollingmill-notice-finished",
    "iiex:rollingmill-notice-passes",
    "iiex:rollingmill-notice-passesshear",
    "iiex:rollingmill-notice-shear",
  ];

  /// <summary>The mill blocktype: four horizontal orientations named for the face the operator's deck is on, the
  /// axle running across it.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "forming/rollingmill")
        .HiddenInHand()
        .Class<BlockRollingMill>()
        .EntityClass<BlockEntityRollingMill>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .HandbookPage("iiex-formingshop")
        .Handbook("forming-rollingmill-*")
        .VariantGroup("type", "rollingmill")
        .VariantGroup("orientation", "n", "e", "s", "w")
        .Attribute("placed", new { front = "north", worked = true })
        .NetworkOriented()
        .ShapeByType("*-n", "iiex:forming/rollingmill", rotateY: 0)
        .ShapeByType("*-w", "iiex:forming/rollingmill", rotateY: 90)
        .ShapeByType("*-s", "iiex:forming/rollingmill", rotateY: 180)
        .ShapeByType("*-e", "iiex:forming/rollingmill", rotateY: 270)
        // The rollers are drawn by the block entity for the family in the stand.
        .ShapeSelectiveElements("Supports/Bed/*")
        .Layout("iiex:forming/rollingmill")
        .RootKey(
          "shapeInventory",
          new { @base = $"{domain}:forming/rollingmill-held" }
        )
        .Attribute("infoLines", InfoLineKeys)
        .Behavior("BlockEntityInteract")
        .Behavior("ExMegablock")
        .Construction(c =>
        {
          c.Stage("bed", _ => { });
          c.Stage("standard-west", s => Standard(s, domain));
          c.Stage("standard-east", s => Standard(s, domain));
          c.Stage(
            "chocks",
            s =>
              s.Require(
                  $"{domain}:{RollingMillPartItemDefinitions.ChockCode}",
                  2,
                  $"{domain}:rcc-ingredient-millchock"
                )
                .Require(
                  $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                  2,
                  $"{domain}:rcc-ingredient-millbush"
                )
                .Tool(StageTools.Wrench)
          );
          c.Stage(
            "pinion-stand",
            s =>
              s.Require(
                  $"{domain}:{RollingMillBenchItemDefinitions.PinionStandCode}",
                  1,
                  $"{domain}:rcc-ingredient-millpinionstand"
                )
                .Require(
                  $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}",
                  1,
                  $"{domain}:rcc-ingredient-millbearing"
                )
                .Tool(StageTools.Wrench)
          );
          c.Stage(
            "lower-shafts",
            s =>
              s.Require(
                  $"{domain}:mpenergy-shaft-main-ns",
                  LowerShafts,
                  $"{domain}:rcc-ingredient-millshaft",
                  type: "block"
                )
                .Require(
                  $"{domain}:{PinionItemDefinitions.Code}",
                  Pinions,
                  $"{domain}:rcc-ingredient-millpinion"
                )
                .Tool(StageTools.Wrench)
          );
          c.Stage(
            "top-shaft",
            s =>
              s.Require(
                  $"{domain}:mpenergy-shaft-main-ns",
                  1,
                  $"{domain}:rcc-ingredient-milltopshaft",
                  type: "block"
                )
                .Tool(StageTools.Wrench)
          );
          c.Stage(
            "hangers",
            s =>
              s.Require(
                  $"{domain}:{RollingMillPartItemDefinitions.SafetyCapCode}",
                  2,
                  $"{domain}:rcc-ingredient-millsafetycap"
                )
                .Require(
                  $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                  2,
                  $"{domain}:rcc-ingredient-millbush"
                )
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(HangerBolts),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          );
          c.Stage(
            "screws",
            s =>
              s.Require(
                  $"{domain}:{RollingMillPartItemDefinitions.ScrewCode}",
                  2,
                  $"{domain}:rcc-ingredient-millscrew"
                )
                .Require(
                  $"{domain}:{RollingMillPartItemDefinitions.NutPlateCode}",
                  2,
                  $"{domain}:rcc-ingredient-millnutplate"
                )
                .Require(
                  $"{domain}:{RollingMillPartItemDefinitions.ScrewKeyCode}",
                  2,
                  $"{domain}:rcc-ingredient-millscrewkey"
                )
                .Tool(StageTools.Wrench)
          );
          c.Stage(
            "apron-north",
            s =>
              s.Require(
                  $"{domain}:cast-rollingmill-apron",
                  1,
                  $"{domain}:rcc-ingredient-millapron"
                )
                .Tool(StageTools.Wrench)
          );
          c.Stage(
            "apron-south",
            s =>
              s.Require(
                  $"{domain}:cast-rollingmill-apron",
                  1,
                  $"{domain}:rcc-ingredient-millapronback"
                )
                .Tool(StageTools.Wrench)
          );
        })
        .CreativeCommon("*-n")
        .FillerOffsets(
          new[] { -2, -1, 1, 2 }.Select(x => new FillerCellSpec(
            x,
            0,
            0,
            Behaviors: [MpEast, MpWest]
          ))
        )
        .LightAbsorption(0)
        // The stand overhangs its cell; the placed cell is solid but must not cull neighbour faces.
        .SolidNonOpaque(),
    ];

  #endregion

  #region Footprint

  // A hosted membership, not a port: the mill's own principal is the network node.
  // passThrough couples the run through the m cell.
  private static readonly FillerBehaviorSpec MpEast =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "east",
      new { networkType = "mpshaft", passThrough = true }
    );
  private static readonly FillerBehaviorSpec MpWest =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "west",
      new { networkType = "mpshaft", passThrough = true }
    );

  /// <summary>The cells, from the block's layout or its definition, read by the shared helper.</summary>
  public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

  /// <summary>The orientation token the shape and footprint are authored in: the deck north, the axle along X.</summary>
  internal const string AuthoredToken = "n";

  /// <summary>Rotation in degrees applied to the authored footprint to reach the placed orientation, matching the
  /// per-orientation shape rotations: <c>n</c> 0, then 90 for each quarter turn toward the west, south and east.</summary>
  public int StructureAngle =>
    FacingAxis.Angle(Variant?["orientation"], AuthoredToken);

  /// <summary>The axle's two ends, on the axis across the face the deck is on.</summary>
  public override bool HasConnectorAt(BlockFacing face) =>
    FacingAxis.AcrossFacing(Orientation)?.Contains(face) == true;

  /// <inheritdoc/>
  public override BlockFacing[]? GetConnectorFaces() =>
    FacingAxis.AcrossFacing(Orientation);

  /// <summary>The orientations whose axle ends meet the shaft neighbours of the cell.</summary>
  protected override string[] ComputeValidOrientations(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    string type,
    string? currentOrientation
  ) =>
    FacingAxis.Fitting(this, blockAccessor, pos, type, FacingAxis.AcrossFacing);

  /// <summary>The craftable mill, whichever orientation was broken.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [CraftedStack(world)];

  /// <summary>The craftable mill, whichever orientation was picked.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    CraftedStack(world);

  private ItemStack CraftedStack(IWorldAccessor world) =>
    new(
      world.BlockAccessor.GetBlock(
        this.WithVariants(["orientation"], [AuthoredToken])
      ) ?? this
    );

  #endregion

  #region Deck interaction

  // Seconds of holding between two steps of the top roller.
  private const float GapHoldSeconds = 0.4f;

  /// <summary>The rolling mill block, routing a click to the control it hit.</summary>
  public BlockRollingMill() {
    PlacedPriorityInteract = true;
    Clicks = new ClickPipeline().Controls(
      new ControlRouter()
        .Verb(ScrewEastControl, Screw)
        .Verb(ScrewWestControl, Screw)
        .Verb(RollsControl, Rolls)
        .Verb(DeckNorthControl, Deck)
        .Verb(DeckSouthControl, Deck)
        .Body(Body)
    );
  }

  /// <summary>A built mill moves its top roller at a screw, fits or gives up a roll set at the rolls and rides stock
  /// fed onto the input deck through to the output deck. Until the last stage is paid the click is the
  /// construction's.</summary>
  public ClickPipeline Clicks { get; }

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private static Structures.Machines.RollingMill.BlockEntityRollingMill? Mill(
    StructureClick click
  ) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is Structures.Machines.RollingMill.BlockEntityRollingMill {
        IsConstructed: true
      } mill
      ? mill
      : null;

  private static ClickAnswer Answered(bool taken) =>
    taken ? ClickAnswer.Taken : ClickAnswer.Pass;

  private ClickAnswer Screw(StructureClick click) {
    if (Mill(click) is not { } mill)
      return ClickAnswer.Pass;
    if (IsRollSet(click.Held))
      return Answered(RefuseFitAway(click.World, click.Player));
    if (click.Ctrl) {
      // The click spends the whole hold: releasing Ctrl while the button stays down lowers nothing.
      mill.GapHoldApplied[click.Player.PlayerUID] = int.MaxValue;
      return Answered(RaiseToTop(click.World, click.Player, mill));
    }
    mill.GapHoldApplied[click.Player.PlayerUID] = 1;
    MoveGap(click.World, click.Player, mill);
    return ClickAnswer.Taken;
  }

  private ClickAnswer Rolls(StructureClick click) {
    if (Mill(click) is not { } mill)
      return ClickAnswer.Pass;
    if (IsRollSet(click.Held))
      return Answered(
        FitRollSet(
          click.World,
          click.Player,
          mill,
          click.Player.InventoryManager.ActiveHotbarSlot
        )
      );
    if (IsWrench(click.Held))
      return Answered(TakeOffRollSet(click.World, click.Player, mill));
    return Answered(
      click.Held != null
        && RefuseOffDeck(click.World, click.Player, mill, click.Held)
    );
  }

  private ClickAnswer Deck(StructureClick click) {
    if (Mill(click) is not { } mill || click.Held == null)
      return ClickAnswer.Pass;
    if (IsRollSet(click.Held))
      return Answered(RefuseFitAway(click.World, click.Player));
    return Answered(
      mill.FeedsFrom(click.Id!)
        ? Feed(click.World, click.Player, mill, click.Held)
        : RefuseOffDeck(click.World, click.Player, mill, click.Held)
    );
  }

  private ClickAnswer Body(StructureClick click) {
    if (Mill(click) is not { } mill || click.Held == null)
      return ClickAnswer.Pass;
    return Answered(
      IsRollSet(click.Held)
        ? RefuseFitAway(click.World, click.Player)
        : RefuseOffDeck(click.World, click.Player, mill, click.Held)
    );
  }

  /// <summary>A roll set held off the rolls is refused pointing to the rolls. Always true: the click is consumed.</summary>
  private static bool RefuseFitAway(IWorldAccessor world, IPlayer byPlayer) {
    if (world.Side == EnumAppSide.Server)
      (byPlayer as IServerPlayer)?.SendIngameError(
        "iiex-rollingmill-fitatrolls"
      );
    return true;
  }

  /// <summary>Stock held on any box but the input deck's is refused naming the feed side. Always true for stock, so the click is consumed; false for anything else.</summary>
  private static bool RefuseOffDeck(
    IWorldAccessor world,
    IPlayer byPlayer,
    Structures.Machines.RollingMill.BlockEntityRollingMill mill,
    ItemStack held
  ) {
    if (WorkPiece.FromStack(mill.Admit(held)) == null)
      return false;
    if (world.Side == EnumAppSide.Server)
      (byPlayer as IServerPlayer)?.SendIngameError(
        "iiex-rollingmill-offdeck",
        null,
        Lang.Get($"iiex:rollingmill-side-{mill.FeedSide}")
      );
    return true;
  }

  /// <summary>One step of the top roller: down on a plain click, up while sneaking. A raised flat or
  /// grooved set takes only the lowering step. False once the roller cannot move that way.</summary>
  private static bool MoveGap(
    IWorldAccessor world,
    IPlayer byPlayer,
    Structures.Machines.RollingMill.BlockEntityRollingMill mill
  ) {
    if (world.Side != EnumAppSide.Server)
      return true;
    if (!mill.GapAdjustable && !mill.RollsRaised) {
      (byPlayer as IServerPlayer)?.SendIngameError(
        mill.RollSet == null
          ? "iiex-rollingmill-norollset"
          : "iiex-rollingmill-locked"
      );
      return false;
    }
    if (mill.TryMoveRollGap(byPlayer.Entity.Controls.ShiftKey ? 1 : -1))
      return true;
    if (!mill.GapAdjustable)
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-rollingmill-locked");
    return false;
  }

  /// <summary>Lifts the top roll clear on any set and hands a piece held in a stalled bite to the player. Always true: the click is answered.</summary>
  private static bool RaiseToTop(
    IWorldAccessor world,
    IPlayer byPlayer,
    Structures.Machines.RollingMill.BlockEntityRollingMill mill
  ) {
    if (world.Side != EnumAppSide.Server)
      return true;

    if (!mill.TryRaiseToTop(out ItemStack? freed)) {
      (byPlayer as IServerPlayer)?.SendIngameError(
        mill.RollSet == null
          ? "iiex-rollingmill-norollset"
          : "iiex-rollingmill-busy"
      );
      return true;
    }
    world.GiveOrDrop(byPlayer, freed, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  private static bool IsRollSet(ItemStack? stack) =>
    stack?.Collectible?.Attributes?[RollSetSpec.AttributeKey]
      is { Exists: true };

  private static bool IsWrench(ItemStack? stack) =>
    stack?.Collectible?.Code?.FirstCodePart() == "wrench";

  /// <summary>Takes the fitted set into the player's pack, else at their feet. Always true: the click is answered.</summary>
  private static bool TakeOffRollSet(
    IWorldAccessor world,
    IPlayer byPlayer,
    Structures.Machines.RollingMill.BlockEntityRollingMill mill
  ) {
    ControlPress.Take(byPlayer, mill.Pos);
    if (world.Side != EnumAppSide.Server)
      return true;

    if (!mill.HasRollSet) {
      (byPlayer as IServerPlayer)?.SendIngameError(
        "iiex-rollingmill-norollset"
      );
      return true;
    }
    if (!mill.TryFitRollSet(null, out ItemStack? taken)) {
      (byPlayer as IServerPlayer)?.SendIngameError(mill.BusyCode);
      return true;
    }
    world.GiveOrDrop(byPlayer, taken, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  private static bool FitRollSet(
    IWorldAccessor world,
    IPlayer byPlayer,
    Structures.Machines.RollingMill.BlockEntityRollingMill mill,
    ItemSlot slot
  ) {
    ControlPress.Take(byPlayer, mill.Pos);
    if (world.Side != EnumAppSide.Server)
      return true;

    ItemStack fitting = slot.TakeOut(1);
    if (!mill.TryFitRollSet(fitting, out ItemStack? previous)) {
      // Refused while a pass is running: put the set back in the slot.
      slot.Itemstack = fitting;
      slot.MarkDirty();
      (byPlayer as IServerPlayer)?.SendIngameError(mill.BusyCode);
      return true;
    }

    world.GiveOrDrop(byPlayer, previous, byPlayer.Entity.Pos.XYZ);
    slot.MarkDirty();
    return true;
  }

  private static bool Feed(
    IWorldAccessor world,
    IPlayer byPlayer,
    Structures.Machines.RollingMill.BlockEntityRollingMill mill,
    ItemStack held
  ) {
    if (
      world.Side != EnumAppSide.Server
      || Structures.Machines.FastenerBenches.BlockEntityFastenerBench.RefusePartWorked(
        held,
        byPlayer
      )
    )
      return true;

    var serverPlayer = byPlayer as IServerPlayer;
    if (mill.IsRolling) {
      serverPlayer?.SendIngameError(mill.BusyCode);
      return true;
    }

    WorkPiece? offered = WorkPiece.FromStack(mill.Admit(held));
    if (MillFeed.TooWide(mill.RollSet, offered)) {
      serverPlayer?.SendIngameError("iiex-rollingmill-toowide");
      return true;
    }

    int gap = 0;
    float want = 0f;
    float grooveX = MillPieceLayout.BarrelCentreX;
    if (offered != null) {
      FeedPlan plan = mill.PlanFeed(offered);
      switch (plan.Kind) {
        case FeedPlanKind.WrongSet:
          serverPlayer?.SendIngameError(
            "iiex-rollingmill-wrongset",
            null,
            held.GetName(),
            Structures.Machines.RollingMill.BlockEntityRollingMill.SetFullName(
              plan.Needed!
            )
          );
          return true;
        case FeedPlanKind.Finished:
          serverPlayer?.SendIngameError(
            "iiex-rollingmill-finished",
            null,
            Structures.Machines.RollingMill.BlockEntityRollingMill.Gauge(
              plan.LastGauge
            )
          );
          return true;
        case FeedPlanKind.NoRung:
          // The screw's gap is no rung of this piece's route: the rolls either clear it or cannot take the draft.
          serverPlayer?.SendIngameError(
            mill.RollGap >= offered.Thickness
              ? "iiex-rollingmill-noreduction"
              : "iiex-rollingmill-wontbite",
            null,
            Structures.Machines.RollingMill.BlockEntityRollingMill.Gauge(
              plan.Want
            )
          );
          return true;
        case FeedPlanKind.Next:
          gap = plan.Rung;
          want = plan.Want;
          grooveX = plan.GrooveX;
          break;
      }
    }

    // The mill keeps a one-piece clone; TakeOut below takes one piece off the held stack.
    ItemStack fed = held.Clone();
    fed.StackSize = 1;
    FeedDecision decision = mill.TryFeed(fed, gap, grooveX);
    if (decision.Accepted) {
      mill.Fed(byPlayer, held);
      // The mill holds the piece until it drops on the far deck.
      byPlayer.InventoryManager.ActiveHotbarSlot.TakeOut(1);
      byPlayer.InventoryManager.ActiveHotbarSlot.MarkDirty();
      return true;
    }

    serverPlayer?.SendIngameError(
      decision.Verdict switch {
        FeedVerdict.NoRollSet => "iiex-rollingmill-norollset",
        FeedVerdict.WrongForm => "iiex-rollingmill-wrongform",
        FeedVerdict.NoReduction => "iiex-rollingmill-noreduction",
        FeedVerdict.PartCropped => "iiex-rollingmill-partcropped",
        FeedVerdict.WontWeld => "iiex-rollingmill-wontweld",
        FeedVerdict.Raised => "iiex-rollingmill-raised",
        FeedVerdict.Busy => mill.BusyCode,
        _ => "iiex-rollingmill-wontbite",
      },
      null,
      decision.Verdict switch {
        FeedVerdict.WrongForm => new object[]
        {
          held.GetName(),
          mill.TakenNames(),
        },
        FeedVerdict.NoRollSet
        or FeedVerdict.NoReduction
        or FeedVerdict.PartCropped
        or FeedVerdict.WontWeld
        or FeedVerdict.Raised
        or FeedVerdict.Busy => System.Array.Empty<object>(),
        _ => new object[]
        {
          Structures.Machines.RollingMill.BlockEntityRollingMill.Gauge(want),
        },
      }
    );
    return true;
  }

  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not Structures.Machines.RollingMill.BlockEntityRollingMill mill
    )
      return false;
    if (!mill.IsConstructed)
      return base.OnBlockInteractStep(
        secondsUsed,
        world,
        byPlayer,
        principalSel
      );
    if (
      ControlHold.Latched(world, byPlayer, principalSel)
        is not (ScrewEastControl or ScrewWestControl)
      || !ControlHold.Keeps(
        this,
        world,
        principalSel.Position,
        byPlayer,
        principalSel
      )
    )
      return false;
    if (world.Side != EnumAppSide.Server)
      return true;
    if (byPlayer.Entity.Controls.CtrlKey)
      return true;

    int due = 1 + (int)(secondsUsed / GapHoldSeconds);
    string uid = byPlayer.PlayerUID;
    mill.GapHoldApplied.TryGetValue(uid, out int applied);
    while (applied < due) {
      mill.GapHoldApplied[uid] = ++applied;
      if (!MoveGap(world, byPlayer, mill))
        return false;
    }
    return true;
  }

  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not Structures.Machines.RollingMill.BlockEntityRollingMill mill
    )
      return;
    if (mill.IsConstructed)
      mill.GapHoldApplied.Remove(byPlayer.PlayerUID);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  private static readonly WorldInteraction GapRaiseTop = new() {
    ActionLangCode = "iiex:rollingmill-help-gap-raise-top",
    MouseButton = EnumMouseButton.Right,
    HotKeyCode = "ctrl",
  };

  private static readonly WorldInteraction GapLowerTop = new() {
    ActionLangCode = "iiex:rollingmill-help-gap-lower-top",
    MouseButton = EnumMouseButton.Right,
  };

  private static readonly WorldInteraction GapLower = new() {
    ActionLangCode = "iiex:rollingmill-help-gap-lower",
    MouseButton = EnumMouseButton.Right,
  };

  private static readonly WorldInteraction GapRaise = new() {
    ActionLangCode = "iiex:rollingmill-help-gap-raise",
    MouseButton = EnumMouseButton.Right,
    HotKeyCode = "shift",
  };

  private WorldInteraction? _fitRollSetHelp;
  private ItemStack[]? _stockStacks;

  // Built once: resolving walks every collectible in the game.
  private WorldInteraction FitRollSetHelp(IWorldAccessor world) =>
    _fitRollSetHelp ??= new() {
      ActionLangCode = "iiex:rollingmill-help-fit-rollset",
      MouseButton = EnumMouseButton.Right,
      Itemstacks =
      [
        .. world
          .Collectibles.Select(c => new ItemStack(c))
          .Where(s => IsRollSet(s)),
      ],
    };

  private static WorldInteraction TakeOffRollSetHelp(IWorldAccessor world) =>
    new() {
      ActionLangCode = "iiex:rollingmill-help-takeoff-rollset",
      MouseButton = EnumMouseButton.Right,
      Itemstacks = ExItems.WrenchStacks(world),
    };

  private static readonly WorldInteraction FeedHelp = new() {
    ActionLangCode = "iiex:rollingmill-help-feed",
    MouseButton = EnumMouseButton.Right,
  };

  // The stock the fitted set rolls, from the same tests the click makes.
  private WorldInteraction FeedHelpFor(
    IWorldAccessor world,
    Structures.Machines.RollingMill.BlockEntityRollingMill mill
  ) {
    _stockStacks ??=
    [
      .. world
        .Collectibles.Select(c => new ItemStack(c))
        .Where(s => WorkPiece.FromStack(mill.Admit(s)) != null),
    ];
    return new() {
      ActionLangCode = FeedHelp.ActionLangCode,
      MouseButton = EnumMouseButton.Right,
      Itemstacks =
      [
        .. _stockStacks.Where(s =>
          mill.PlanFeed(WorkPiece.FromStack(mill.Admit(s))!).Kind
            is not (
              FeedPlanKind.NoSet
              or FeedPlanKind.Unrollable
              or FeedPlanKind.WrongSet
            )
        ),
      ],
    };
  }

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new(
        "iiex:handbook-control-rollingmill-rolls",
        [FitRollSetHelp(capi.World), TakeOffRollSetHelp(capi.World)]
      ),
      new("iiex:handbook-control-rollingmill-deck", [FeedHelp]),
      new(
        "iiex:handbook-control-rollingmill-screw",
        [GapLower, GapRaise, GapLowerTop, GapRaiseTop]
      ),
    ];

  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not Structures.Machines.RollingMill.BlockEntityRollingMill mill
    )
      return [];

    if (!mill.IsConstructed)
      return base.GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

    string? id = ControlHit.Of(this, mill, principalSel).Id;
    switch (id) {
      case ScrewEastControl or ScrewWestControl:
        if (mill.RollSet == null)
          return [];
        if (mill.RollsRaised)
          return [GapLowerTop, GapRaiseTop];
        return !mill.GapAdjustable
          ? [GapRaiseTop]
          : [GapLower, GapRaise, GapRaiseTop];
      case RollsControl:
        if (mill.IsRolling)
          return [];
        return mill.HasRollSet
          ? [FitRollSetHelp(world), TakeOffRollSetHelp(world)]
          : [FitRollSetHelp(world)];
    }
    return
      mill.FeedsFrom(id)
      && mill.RollSet != null
      && !mill.IsRolling
      && !mill.RollsRaised
      ? [FeedHelpFor(world, mill)]
      : [];
  }

  #endregion
}
