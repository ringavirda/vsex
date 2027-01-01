using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Items.Forgings;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using IronIndustryExpanded.Structures.Machines;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The puddling furnace's hearth and the anchor of its 177-cell layout: a cast-iron bottom plate of
/// two rows of two places under the back wall, the tap front, the door and the heat board, built in twelve stages, fettled with
/// iron oxide and charged with pig through the door.</summary>
[BlockRegister]
public partial class BlockPuddlingHearth
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IFillerLightSource,
    IExBlockDefProvider,
    IHandbookOperatingHelp,
    IClickPipelineHost,
    IFinishedLook,
    ICourseRingOwner {
  /// <inheritdoc/>
  public string[] FinishedElements =>
    [
      .. PuddlingHearthLayout.BareElements,
      PuddlingHearthLayout.TapCanalElement + "/*",
      PuddlingHearthLayout.ClayPlugElement + "/*",
    ];

  /// <summary>The id of the main door leaf's control.</summary>
  public const string MainDoorControl = "maindoor";

  /// <summary>The id of the control of the small working door in the main leaf.</summary>
  public const string SmallDoorControl = "smalldoor";

  /// <summary>The id of the door lever's control, the counterpoised lever the main leaf hangs from.</summary>
  public const string LeverControl = "lever";

  /// <summary>The id of the heat board's box, read and never clicked.</summary>
  public const string BoardControl = "board";

  /// <summary>The id of the cinder tap's control, the tap-hole in the tap front under the door.</summary>
  public const string TapControl = "tap";

  /// <summary>The id of the bed's control, the whole bed and the flame course over it: the main-door actions and the
  /// rabble, each worked on the nearest row with a free place.</summary>
  public const string BedControl = "bed";

  /// <inheritdoc/>
  public CourseRing? RingAt(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell
  ) => PuddlingCourse.RingAt(blocks, principal, cell);

  /// <inheritdoc/>
  public string? Refusal(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    CourseIron iron
  ) => PuddlingCourse.Refusal(blocks, principal, cell, iron);

  /// <summary>At its seat on another standing part of the furnace only that part's side and hand; elsewhere every
  /// one.</summary>
  public override bool StandAllowed(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) => PuddlingSeats.Allows(world, stand, placing.Position);

  /// <summary>Redraws the ring of bricks already standing over the hearth.</summary>
  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ItemStack? byItemStack = null
  ) {
    base.OnBlockPlaced(world, blockPos, byItemStack);
    PuddlingCourse.Redraw(world, blockPos, this);
  }

  /// <summary>Sets the hearth; ironed courses it makes one keep one iron and drop the others, see
  /// <see cref="PaidIron"/>.</summary>
  public override bool DoPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ItemStack byItemStack
  ) =>
    PaidIron.Place(
      world,
      blockSel.Position,
      byPlayer,
      () => base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack),
      PuddlingCourse.Cells(blockSel.Position, this)
    );

  /// <summary>Breaks the hearth; a course over it that falls apart keeps one iron, see <see cref="PaidIron"/>.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    PaidIron.Break(
      world,
      pos,
      byPlayer,
      () => base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier),
      PuddlingCourse.Cells(pos, this)
    );

  /// <summary>As <see cref="OnBlockBroken"/>, in a blast.</summary>
  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    string ignitedByPlayerUid
  ) {
    PaidIron.Explode(world, pos, PuddlingCourse.Cells(pos, this));
    base.OnBlockExploded(
      world,
      pos,
      explosionCenter,
      blastType,
      ignitedByPlayerUid
    );
  }

  /// <summary>Redraws the ring over the hearth as a ring with no hearth under it.</summary>
  public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
    base.OnBlockRemoved(world, pos);
    PuddlingCourse.Redraw(world, pos, this);
  }

  #region Code-first definition

  private static ConstructionStage Courses(
    ConstructionStage s,
    string domain,
    int stage
  ) {
    (int common, int mortar) = PuddlingHearthLayout.Courses[stage];
    return s.RequireCommon(domain, common)
      .Require("game:mortar", mortar, $"{domain}:rcc-ingredient-mortar")
      .Tool(StageTools.Trowel);
  }

  private static ConstructionStage CasingPlates(
    ConstructionStage s,
    string domain,
    int plates
  ) =>
    s.Require(
      $"{domain}:castplate-casing",
      plates,
      $"{domain}:rcc-ingredient-hearthcasing"
    );

  private static ConstructionStage Buckstays(
    ConstructionStage s,
    string domain,
    int count
  ) =>
    s.Require(
      $"{domain}:castbuckstay",
      count,
      $"{domain}:rcc-ingredient-hearthbuckstay"
    );

  // The lining, the cinder and the bath are no metal pieces.
  private static object HearthHeatGlow =>
    new {
      groups = new {
        Pigs = new { },
        Chunks = new { },
        Fettle = new { @as = "surface" },
        TapCanal = new { @as = "surface" },
        Balls = new { },
        Nature = new { @as = "surface" },
        Bath = new { @as = "surface" },
        Boil = new { @as = "surface" },
        Skin = new { @as = "surface" },
      },
    };

  // The drawn hand alone; PuddlingMirrorDefinitions gives the mirrored one.
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hand(domain, mirrored: false)];

  /// <summary>The part's definition in one hand.</summary>
  internal static ExBlockDef Hand(string domain, bool mirrored) {
    string type = PuddlingFrame.TypeOf("puddlinghearth", mirrored);
    ExBlockDef def = ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/" + type)
      .Class<BlockPuddlingHearth>()
      .EntityClass<BlockEntityPuddlingFurnace>()
      .EntityBehavior("Motion")
      .Attribute("heatGlow", HearthHeatGlow)
      .Material(EnumBlockMaterial.Metal)
      .MaxStackSize(1)
      .HiddenInHand()
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable")
      .BothHands("puddlinghearth")
      .Behavior("BlockEntityInteract")
      .NoDrops()
      .Construction(c =>
        c.PaidTexture("common", $"{PartBrick.Key}-{{{PartBrick.Key}}}")
          .Stage("kit", _ => { })
          .Stage(
            "sole-plates",
            s =>
              CasingPlates(
                  s.Require(
                    $"{domain}:{TakeoffItemDefinitions.SoleCode}",
                    PuddlingHearthLayout.SolePlates,
                    $"{domain}:rcc-ingredient-hearthsoleplate"
                  ),
                  domain,
                  PuddlingHearthLayout.StopPlates
                )
                .Tool(StageTools.Hammer)
          )
          .Stage("first-course", s => Courses(s, domain, 2))
          .Stage("second-course", s => Courses(s, domain, 3))
          .Stage("third-course", s => Courses(s, domain, 4))
          .Stage("tap-front", s => Courses(s, domain, 5))
          .Stage(
            "front-casing",
            s =>
              Buckstays(
                  CasingPlates(
                    s,
                    domain,
                    PuddlingHearthLayout.FrontCasingPlates
                  ),
                  domain,
                  1
                )
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(5),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
          .Stage("door-jambs", s => Courses(s, domain, 7))
          .Stage(
            "rails",
            s =>
              CasingPlates(s, domain, PuddlingHearthLayout.RailCasingPlates)
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(12),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
          .Stage(
            "door-irons",
            s =>
              Buckstays(s, domain, 2)
                .RequireIronRod(domain, 2)
                .Require(
                  $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                  1,
                  $"{domain}:rcc-ingredient-lever"
                )
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(4),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
          .Stage(
            "door",
            s =>
              s.RequireIronPlate(domain, 1)
                .Require(
                  $"{domain}:chain-iron",
                  2,
                  $"{domain}:rcc-ingredient-chain"
                )
                .Require(
                  $"{domain}:{ForgedPartItemDefinitions.PullHookCode}",
                  1,
                  $"{domain}:rcc-ingredient-pullhook"
                )
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(2),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
          .Stage(
            "heat-board",
            s =>
              s.RequirePlanks(domain, PuddlingHearthLayout.BoardPlanks)
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(PuddlingHearthLayout.BoardBolts),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
      )
      // `type` names the family member; every furnace part shares the code `iiex:furnace`.
      .VariantGroup("type", type)
      .SideVariant()
      .Attribute("placed", new { front = "south", worked = true })
      .ShapeByTypePerOrientation("iiex:furnace/" + type, 0)
      .Attribute(
        MoltenSpout.AttributeKey,
        new {
          lip = new[] { 8f, 17.25f, 20.5f },
          landing = 0.9f,
          width = 1.5f,
          depth = 1f,
          hole = new[] { 8f, 16.75f, 0f },
        }
      )
      // Courses, irons, fettle, pigs and the bath are drawn by the block entity.
      .ShapeSelectiveElements(PuddlingHearthLayout.StageElements[0]);
    if (mirrored)
      def.Handbook("furnace-puddlinghearth-*");
    else
      def.CreativeCommon("*-n");
    return PartBrick.Textures(
      def.HandbookPage("iiex-puddlingfurnace")
        .Layout("iiex:furnace/" + type)
        // Two cells across the bed, three from the back wall to the tap front, over three courses, with the
        // door's two lintel cells over the front: the principal and 17 fillers.
        .FillerOffsets(
          StructureFootprint
            .Layout(f =>
              f.Origin(0, -2)
                .Layer(
                  0,
                  """
                  # #
                  # #
                  0 #
                  """
                )
                .Layer(
                  1,
                  """
                  # #
                  # #
                  # #
                  """
                )
                .Layer(
                  2,
                  """
                  # #
                  . .
                  # #
                  """
                )
                .Layer(
                  3,
                  """
                  . .
                  . .
                  # #
                  """
                )
            )
            .InHand(mirrored)
        )
        .MultiblockLayout(
          mirrored
            ? PuddlingFurnaceLayout.DrawMirrored
            : PuddlingFurnaceLayout.Draw
        )
        .Attribute(
          "multiblockOutlineVariant",
          new { key = "common", bare = "red" }
        )
        .Replaceable(400)
        .Resistance(20f)
        .LightAbsorption(0)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .SolidNonOpaque()
    );
  }

  #endregion

  /// <summary>The part's drops, and one refractory brick for each lined face of its lined courses.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    [
      .. base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier) ?? [],
      .. BlockBandedBrick.LiningDrops(world, pos),
    ];

  /// <summary>The door's opening and the bed's cells emit the molten bath's glow while a door stands open; the
  /// hearth's own cell and every other cell stay dark.</summary>
  public byte[] GetFillerLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos principalPos,
    BlockPos fillerPos,
    ItemStack? stack
  ) {
    if (
      blockAccessor.GetBlockEntity(principalPos)
        is BlockEntityPuddlingFurnace furnace
      && furnace.LitGlow is var glow and > 0
      && PuddlingHearthLayout
        .GlowCells()
        .Any(c => c.Equals(LocalOf(principalPos, fillerPos)))
    )
      return [8, 7, glow];
    return base.GetLightHsv(blockAccessor, principalPos, stack);
  }

  #region Interaction

  private Vec3i LocalOf(BlockPos principal, BlockPos clicked) =>
    PuddlingFrame.Of(this).Local(principal, clicked);

  /// <summary>Whether a clicked cell is the working door: the opening's cell or the one the leaf lifts into.</summary>
  private bool IsDoorCell(BlockPos principal, BlockPos clicked) =>
    LocalOf(principal, clicked) is { X: 0, Y: 1 or 2, Z: 0 };

  /// <summary>Whether a clicked cell is the door's opening, the one cell that works the bed through the door.</summary>
  private bool IsDoorOpening(BlockPos principal, BlockPos clicked) =>
    LocalOf(principal, clicked) is { X: 0, Y: 1, Z: 0 };

  private readonly ClickPipeline _clicks;

  public BlockPuddlingHearth() {
    _clicks = new ClickPipeline()
      .Before("unbuilt", Unbuilt)
      .Rule("tap", Tap)
      .Rule("doors", Doors)
      .Rule("bed", WorkBed);
  }

  /// <summary>The tap, the doors and the bed of a built hearth; until it is built, the construction, with fettle and
  /// pig refused.</summary>
  public ClickPipeline Clicks => _clicks;

  private static BlockEntityPuddlingFurnace? Furnace(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
    as BlockEntityPuddlingFurnace;

  private ClickAnswer Unbuilt(StructureClick click) {
    AssetLocation? held = click.Held?.Collectible?.Code;
    if (
      Furnace(click) is not { IsConstructed: false }
      || click.PaysStage
      || !(
        Holds(held, FettleItemDefinitions.Code)
        || Holds(held, ItemPig.Code)
        || Holds(held, ItemPig.ChunkCode)
      )
    )
      return ClickAnswer.Pass;
    TakingHold.Begin(click.Player, click.PrincipalSelection.Position);
    TakingHold.Refuse(click.Player);
    return ClickAnswer.Refused("iiex-hearth-unbuilt");
  }

  private ClickAnswer Tap(StructureClick click) =>
    Furnace(click) is { IsConstructed: true } furnace
    && ControlHit.Of(this, furnace, click.PrincipalSelection).Id == TapControl
      ? WorkTap(click, furnace)
      : ClickAnswer.Pass;

  /// <summary>Fire clay stops the tap-hole; the rabble breaks the plug out and, when the bath is ready and a dried
  /// ladle with room stands in front, runs the cinder. Any other held item, and clay on a stopped tap, is left to
  /// act as usual.</summary>
  private ClickAnswer WorkTap(
    StructureClick click,
    BlockEntityPuddlingFurnace furnace
  ) {
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    BlockPos clicked = click.ClickedCell;
    ItemSlot? active = byPlayer.InventoryManager?.ActiveHotbarSlot;
    ItemStack? stack = click.Held;
    bool rabble = Holds(
      stack?.Collectible?.Code,
      PuddlingToolItemDefinitions.RabbleCode
    );
    if (rabble || stack == null) {
      if (!furnace.IsPlugged || world.Side != EnumAppSide.Server)
        return ClickAnswer.Taken;
      if (!rabble)
        return ClickAnswer.Refused("iiex-tap-plugneedsrabble");
      if (furnace.BreakOutRefusal() is { } refusal)
        return ClickAnswer.Refused(refusal);
      furnace.SetPlugged(false, byPlayer.PlayerUID);
      FurnaceTapVerbs.RefundPlugClay(world, byPlayer, clicked);
      ExSounds.PlayAt(world, clicked, ExSounds.StoneCrush, byPlayer);
      return ClickAnswer.Taken;
    }

    if (!FurnaceTapVerbs.IsFireClay(stack) || furnace.IsPlugged)
      return ClickAnswer.Pass;
    if (stack.StackSize < IiexValues.TapPlugClayCost)
      return ClickAnswer.Refused("iiex-tapnotenoughclay");
    if (world.Side == EnumAppSide.Server) {
      furnace.SetPlugged(true);
      if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative) {
        active!.TakeOut(IiexValues.TapPlugClayCost);
        active.MarkDirty();
      }
    }
    ExSounds.PlayAt(world, clicked, ExSounds.Build, byPlayer);
    return ClickAnswer.Taken;
  }

  // A click on the lever or its chain moves the leaf; one on the working door does unless it works the bed
  // through the opening.
  private bool MovesTheLeaf(
    StructureClick click,
    BlockEntityPuddlingFurnace furnace
  ) {
    BlockPos principal = click.PrincipalSelection.Position;
    return HitsLever(furnace, click.PrincipalSelection)
      || IsDoorCell(principal, click.ClickedCell)
        && !(
          IsDoorOpening(principal, click.ClickedCell)
          && WorksThroughDoor(
            click.Player,
            furnace,
            click.Held?.Collectible?.Code
          )
        );
  }

  private ClickAnswer Doors(StructureClick click) {
    if (
      Furnace(click) is not { IsConstructed: true } furnace
      || ControlHit.Of(this, furnace, click.PrincipalSelection).Id
        is TapControl
          or BoardControl
      || !MovesTheLeaf(click, furnace)
    )
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (HitsSmallDoor(furnace, click.PrincipalSelection))
      furnace.ToggleSmall();
    else
      furnace.ToggleMain();
    return ClickAnswer.Taken;
  }

  // A refused piece ends the taking or laying, or a held button is told again every quarter second.
  private ClickAnswer WorkBed(StructureClick click) {
    ClickAnswer answer = Bed(click);
    if (answer.Code != null)
      TakingHold.Refuse(click.Player);
    return answer;
  }

  // Asked after "doors": a door cell that reaches it works the bed through the opening.
  private ClickAnswer Bed(StructureClick click) {
    if (Furnace(click) is not { IsConstructed: true } furnace)
      return ClickAnswer.Pass;
    string? hit = ControlHit.Of(this, furnace, click.PrincipalSelection).Id;
    if (hit is TapControl or BoardControl)
      return ClickAnswer.Pass;

    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    BlockPos principal = click.PrincipalSelection.Position;
    PuddlingHearth be = furnace.Hearth;
    ItemSlot? active = byPlayer.InventoryManager?.ActiveHotbarSlot;
    AssetLocation? held = click.Held?.Collectible?.Code;

    bool bed = hit == BedControl;
    bool door = IsDoorCell(principal, click.ClickedCell);
    // Unhandled on both sides, or the engine never calls the held item's OnHeldInteractStart.
    bool answered =
      (bed || door)
      && (
        WorksTheBed(held)
        || ChiselsTheBath(byPlayer, furnace)
        || CasingFit.IronOf(click.Held) != null
        || HearthPartStages.HoldsBlockToPlace(byPlayer)
      );
    if (held != null && !answered)
      return ClickAnswer.Pass;
    if ((bed || door) && ChiselsTheBath(byPlayer, furnace))
      BeginChiselHold(byPlayer, principal);
    else if (
      Holds(held, FettleItemDefinitions.Code)
      || Holds(held, ItemPig.Code)
      || Holds(held, ItemPig.ChunkCode)
      || (held is null && (bed || door) && be.CanTakeBack)
    )
      TakingHold.Begin(byPlayer, principal);

    if (world.Side != EnumAppSide.Server || (!bed && !door))
      return ClickAnswer.Taken;

    bool mainOpen = furnace.MainDoorOpen;
    int row = be.NearestChargeRow(0);

    // Fettle before pig: a pig charged onto a bare plate welds to it.
    if (Holds(held, FettleItemDefinitions.Code)) {
      if (!mainOpen)
        return ClickAnswer.Refused("iiex-hearth-mainshut");
      if (be.NeedsFettle && active!.StackSize < FettleItemDefinitions.PerBed)
        return ClickAnswer.Refused("iiex-hearth-fettlefew");
      if (!be.TryFettle(HeatOf(world, active!)))
        return ClickAnswer.Refused(
          be.MeltProgress > 0f ? "iiex-hearth-fettleheat"
          : be.IsFettled ? "iiex-hearth-fettled"
          : "iiex-hearth-tapopen"
        );
      active!.TakeOut(FettleItemDefinitions.PerBed);
      return ClickAnswer.Taken;
    }

    bool pig = Holds(held, ItemPig.Code);
    if (pig || Holds(held, ItemPig.ChunkCode)) {
      if (!mainOpen)
        return ClickAnswer.Refused("iiex-hearth-mainshut");
      bool charged = pig
        ? be.TryChargePig(row, HeatOf(world, active!))
        : be.TryChargeChunk(row, HeatOf(world, active!));
      if (!charged)
        return ClickAnswer.Refused(
          be.NeedsFettle
            ? "iiex-hearth-needsfettle"
            : "iiex-hearth-cannotcharge"
        );
      active!.TakeOut(1);
      return ClickAnswer.Taken;
    }

    if (Holds(held, PuddlingToolItemDefinitions.RabbleCode))
      return bed && !mainOpen
        ? ClickAnswer.Refused("iiex-hearth-doorshut")
        : Rabble(world, furnace);

    if (Holds(held, PuddlingToolItemDefinitions.PaddleCode))
      return mainOpen
        ? DrawOut(byPlayer, furnace)
        : ClickAnswer.Refused("iiex-hearth-mainshut");

    if (held is null && be.CanTakeBack) {
      if (!mainOpen)
        return ClickAnswer.Refused("iiex-hearth-mainshut");
      TakeBack(world, byPlayer, furnace);
      return ClickAnswer.Taken;
    }

    if (ChiselsTheBath(byPlayer, furnace))
      BreakOut(world, byPlayer, furnace, byPlayer as IServerPlayer);
    else if (held is null && be.IsFrozen)
      return ClickAnswer.Refused("iiex-hearth-bathfrozen");

    return ClickAnswer.Taken;
  }

  private void TakeBack(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace
  ) {
    if (furnace.Hearth.TryTakeBack(out float heat) is { } taken)
      Give(world, byPlayer, furnace, taken, 1, heat);
  }

  // Takes piece after piece into an empty hand, or lays fettle and pig out of a full one. The press is spent once the
  // hand has turned or a piece is refused, or when the bed has nothing to give an empty one.
  private void StepTaking(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    bool taking = byPlayer.InventoryManager?.ActiveHotbarSlot?.Empty != false;
    if (
      TakingHold.Refused(byPlayer)
      || TakingHold.Turned(byPlayer)
      || (taking && !(furnace.MainDoorOpen && furnace.Hearth.CanTakeBack))
    ) {
      ControlPress.Take(byPlayer, furnace.Pos);
      return;
    }
    if (
      world.Side != EnumAppSide.Server
      || !TakingHold.Due(byPlayer, secondsUsed)
    )
      return;
    if (taking) {
      TakeBack(world, byPlayer, furnace);
      return;
    }
    // The click begins the hold anew, its next piece counted from the start of the press.
    Clicks.Run(world, byPlayer, principalSel, clickedCell);
    TakingHold.Wait(byPlayer, secondsUsed);
  }

  private bool WorksTheBed(AssetLocation? held) =>
    Holds(held, PuddlingToolItemDefinitions.RabbleCode)
    || Holds(held, PuddlingToolItemDefinitions.PaddleCode)
    || Holds(held, FettleItemDefinitions.Code)
    || Holds(held, ItemPig.Code)
    || Holds(held, ItemPig.ChunkCode);

  /// <summary>Whether a click on the door works the bed through it rather than moving it: never while sneaking;
  /// the rabble through either open door; the fettle, pig, chunk and paddle, chisel and hammer over a bath, and the
  /// empty hand with a charge to take back or over a set bath, through the open main door.</summary>
  private bool WorksThroughDoor(
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace,
    AssetLocation? held
  ) {
    if (byPlayer.Entity?.Controls.ShiftKey == true)
      return false;
    if (!furnace.MainDoorOpen && !furnace.SmallDoorOpen)
      return false;
    if (Holds(held, PuddlingToolItemDefinitions.RabbleCode))
      return true;
    if (!furnace.MainDoorOpen)
      return false;
    return Holds(held, PuddlingToolItemDefinitions.PaddleCode)
      || Holds(held, FettleItemDefinitions.Code)
      || Holds(held, ItemPig.Code)
      || Holds(held, ItemPig.ChunkCode)
      || ChiselsTheBath(byPlayer, furnace)
      || (
        held is null && (furnace.Hearth.CanTakeBack || furnace.Hearth.IsFrozen)
      );
  }

  /// <summary>Whether the player holds chisel and hammer over a bath, live or set.</summary>
  private static bool ChiselsTheBath(
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace
  ) => furnace.Hearth.HasBath && MoltenChisel.HasChiselAndHammer(byPlayer);

  /// <summary>One hit of the chisel, through the open main door: one piece of a set bath, and the tap cinder with
  /// the last. A hit inside the wait after the one before does nothing.</summary>
  private void BreakOut(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace,
    IServerPlayer? player
  ) {
    PuddlingHearth be = furnace.Hearth;
    string? refusal =
      !furnace.MainDoorOpen ? "iiex-hearth-mainshut"
      : be.BallsOnBed > 0 ? "iiex-hearth-ballstodraw"
      : !be.IsFrozen ? "iiex-hearth-bathlive"
      : null;
    if (refusal != null) {
      player?.SendIngameError(refusal);
      return;
    }
    if (!be.HitReady || !be.TryBreakOut(world.Rand, out string? piece))
      return;
    be.MarkHit();
    if (piece != null)
      Give(world, byPlayer, furnace, piece, 1, furnace.BathTemperature);
    if (!be.HasBath)
      Give(
        world,
        byPlayer,
        furnace,
        FettleItemDefinitions.TapCinderCode,
        IiexValues.PuddlingCinderPerHeat
      );
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      slot.Itemstack?.Collectible.DamageItem(world, byPlayer.Entity, slot, 1);
      slot.MarkDirty();
    }
    ExSounds.Play(world.Api, furnace.Pos, ExSounds.AnvilHit, 0.8f);
  }

  /// <summary>The heat of the stack in <paramref name="slot"/>, degrees C.</summary>
  private static float HeatOf(IWorldAccessor world, ItemSlot slot) =>
    slot.Itemstack!.Collectible.GetTemperature(world, slot.Itemstack);

  private void Give(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace be,
    string path,
    int count,
    float heatC = PuddlingHearth.ColdC
  ) {
    if (count <= 0)
      return;
    Item? item = world.GetItem(new AssetLocation(Code.Domain, path));
    if (item == null)
      return;
    var stack = new ItemStack(item, count);
    if (heatC > PuddlingHearth.ColdC)
      stack.Collectible.SetTemperature(world, stack, heatC);
    world.GiveOrDrop(byPlayer, stack, be.Pos.ToVec3d().Add(0.5, 1.0, 0.5));
  }

  /// <summary>Whether the held item is <paramref name="path"/> in this hearth's own domain.</summary>
  private bool Holds(AssetLocation? held, string path) =>
    held is not null && held.Domain == Code.Domain && held.Path == path;

  private static readonly AssetLocation Squish = new(
    "game:sounds/effect/squish1"
  );

  /// <summary>One rabbling stroke, through the small working door or the open main door.</summary>
  private static ClickAnswer Rabble(
    IWorldAccessor world,
    BlockEntityPuddlingFurnace furnace
  ) {
    PuddlingHearth be = furnace.Hearth;
    if (!furnace.SmallDoorOpen && !furnace.MainDoorOpen)
      return ClickAnswer.Refused("iiex-hearth-doorshut");
    if (!be.StrokeReady) {
      furnace.HoldWork(drawingOut: false);
      return ClickAnswer.Refused("iiex-hearth-toosoon");
    }
    if (furnace.GatherRefusal() is { } cold) {
      furnace.ReleaseWork();
      return ClickAnswer.Refused(cold);
    }
    bool gathers = be.AtNature;
    if (!be.TryRabble()) {
      furnace.ReleaseWork();
      return ClickAnswer.Refused(
        !be.HasBath ? "iiex-hearth-nobath"
        : be.IsFrozen ? "iiex-hearth-bathfrozen"
        : "iiex-hearth-workedout"
      );
    }
    be.MarkStroke();
    furnace.HoldWork(drawingOut: false);
    furnace.PlayWorkingStroke(drawingOut: false);
    ExSounds.Play(world.Api, furnace.Pos, ExSounds.Sizzle, 0.6f);
    if (gathers) {
      ExSounds.Play(world.Api, furnace.Pos, Squish, 0.8f);
      furnace.ThrowSparks();
    }
    return ClickAnswer.Taken;
  }

  /// <summary>Starts drawing one gathered ball out on the paddle, through the open main door the caller has checked.
  /// The ball comes when the hold has run the clip out (<see cref="StepPaddle"/>).</summary>
  private static ClickAnswer DrawOut(
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace
  ) {
    if (furnace.Hearth.BallsOnBed == 0)
      return ClickAnswer.Refused("iiex-hearth-noball");
    return furnace.BeginDraw(byPlayer.PlayerUID)
      ? ClickAnswer.Taken
      : ClickAnswer.Refused("iiex-hearth-toosoon");
  }

  /// <summary>One step of the held paddle: the ball at the end of the clip, at the bath's heat. Nothing more comes until
  /// the button is released and pressed again.</summary>
  private void StepPaddle(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace
  ) {
    if (
      furnace.MainDoorOpen
      && furnace.StepDraw(byPlayer.PlayerUID)
      && furnace.Hearth.TryDrawBall()
    )
      Give(
        world,
        byPlayer,
        furnace,
        WroughtBallItemDefinitions.Code,
        1,
        furnace.BathTemperature
      );
  }

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => InteractStep(secondsUsed, world, byPlayer, principalSel, clickedCell);

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => InteractStep(secondsUsed, world, byPlayer, blockSel, blockSel.Position);

  private bool InteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (ControlPress.Holds(byPlayer, principalSel.Position))
      return true;
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not BlockEntityPuddlingFurnace furnace
    )
      return false;
    if (!furnace.IsConstructed) {
      if (
        TakingHold.Runs(byPlayer, principalSel.Position)
        && TakingHold.Refused(byPlayer)
      ) {
        ControlPress.Take(byPlayer, principalSel.Position);
        return true;
      }
      return base.OnBlockInteractStep(
        secondsUsed,
        world,
        byPlayer,
        principalSel
      );
    }
    AssetLocation? held = byPlayer
      .InventoryManager
      ?.ActiveHotbarSlot
      ?.Itemstack
      ?.Collectible
      ?.Code;
    if (MoltenChisel.HasChiselAndHammer(byPlayer))
      return StepChisel(world, byPlayer, furnace, principalSel, clickedCell);
    if (LostChiselHold(byPlayer, principalSel.Position)) {
      // A declining step starts the interaction again, and on the door that click would move the leaf.
      ControlPress.Take(byPlayer, principalSel.Position);
      return true;
    }
    if (TakingHold.Runs(byPlayer, principalSel.Position)) {
      StepTaking(
        secondsUsed,
        world,
        byPlayer,
        furnace,
        principalSel,
        clickedCell
      );
      return true;
    }
    bool rabble = Holds(held, PuddlingToolItemDefinitions.RabbleCode);
    if (!rabble && !Holds(held, PuddlingToolItemDefinitions.PaddleCode))
      return false;

    // The client goes on while the server's answer is on its way, a second at most; with the paddle it goes on until
    // the release, or the game would press again by itself and draw the next ball.
    if (world.Side == EnumAppSide.Client) {
      if (furnace.Working)
        HeldFeed.Hold(Environment.TickCount64);
      return furnace.Working || !rabble || secondsUsed < 1f;
    }
    if (!rabble) {
      StepPaddle(world, byPlayer, furnace);
      return true;
    }
    if (furnace.Hearth.StrokeReady)
      Clicks.Run(world, byPlayer, principalSel, clickedCell);
    else if (furnace.Working)
      furnace.HoldWork(drawingOut: false);
    return furnace.Working;
  }

  private sealed record ChiselHold(BlockPos Principal, int Slot);

  // Kept per player entity, so the client's and the server's are apart.
  private static readonly ConditionalWeakTable<
    EntityPlayer,
    ChiselHold
  > ChiselHolds = new();

  private static void BeginChiselHold(IPlayer player, BlockPos principal) {
    if (player.Entity is not { } entity)
      return;
    ChiselHolds.AddOrUpdate(
      entity,
      new ChiselHold(
        principal.Copy(),
        player.InventoryManager.ActiveHotbarSlotNumber
      )
    );
  }

  // Whether a hold begun with chisel and hammer on this hearth goes on without one of them: a tool broke or left
  // its hand, the hotbar slot unchanged.
  private static bool LostChiselHold(IPlayer player, BlockPos principal) =>
    player.Entity is { } entity
    && ChiselHolds.TryGetValue(entity, out ChiselHold? hold)
    && hold.Principal.Equals(principal)
    && hold.Slot == player.InventoryManager?.ActiveHotbarSlotNumber;

  // Held on the bed or the door cells only: a hold begun on the tap or the board takes nothing.
  private bool StepChisel(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityPuddlingFurnace furnace,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    string? hit = ControlHit.Of(this, furnace, principalSel).Id;
    if (
      hit is TapControl or BoardControl
      || (hit != BedControl && !IsDoorCell(principalSel.Position, clickedCell))
    )
      return false;
    if (!furnace.Hearth.HasBath) {
      // A declining step starts the interaction again, and on the door this chisel would then move the leaf.
      ControlPress.Take(byPlayer, principalSel.Position);
      return true;
    }
    if (!furnace.MainDoorOpen || !furnace.Hearth.CanCleanOut)
      return false;
    if (world.Side == EnumAppSide.Server)
      BreakOut(world, byPlayer, furnace, byPlayer as IServerPlayer);
    return true;
  }

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => InteractStop(secondsUsed, world, byPlayer, blockSel);

  public override bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    EnumItemUseCancelReason cancelReason
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(blockSel.Position)
      is BlockEntityPuddlingFurnace { IsConstructed: true }
    ) {
      InteractStop(secondsUsed, world, byPlayer, blockSel);
      return true;
    }
    return base.OnBlockInteractCancel(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      cancelReason
    );
  }

  private void InteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel
  ) {
    ControlPress.End(byPlayer);
    TakingHold.End(byPlayer);
    if (byPlayer.Entity is { } entity)
      ChiselHolds.Remove(entity);
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not BlockEntityPuddlingFurnace furnace
    )
      return;
    if (!furnace.IsConstructed) {
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
      return;
    }
    if (world.Side == EnumAppSide.Client)
      HeldFeed.Release();
    else if (!furnace.DrawnByOther(byPlayer.PlayerUID))
      furnace.ReleaseWork();
  }

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    InteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) =>
    [
      .. VerbsAt(world, principalSel, clickedCell),
      .. HearthPartStages.ProjectionHelp(this, world, principalSel.Position),
    ];

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. VerbsAt(world, selection, selection.Position),
      .. HearthPartStages.ProjectionHelp(this, world, selection.Position),
    ];

  /// <summary>The verbs at <paramref name="clicked"/>: the door's on its cells and the bed's beside them
  /// at the opening, the cinder tap's on its control, none on a cell of no row, and the next stage's materials
  /// while the hearth is unfinished. A bed verb stands only while its click acts.</summary>
  private WorldInteraction[] VerbsAt(
    IWorldAccessor world,
    BlockSelection principalSel,
    BlockPos clicked
  ) {
    BlockPos principal = principalSel.Position;
    if (
      world.BlockAccessor.GetBlockEntity(principal)
      is not BlockEntityPuddlingFurnace furnace
    )
      return [];
    if (!furnace.IsConstructed)
      return furnace.ConstructionHelp ?? [];
    if (IsDoorOpening(principal, clicked))
      return
      [
        .. DoorVerbs(furnace, principalSel, EmptyHandWorksTheBed(furnace)),
        .. BedVerbs(furnace, furnace.Hearth.NearestChargeRow(0)),
      ];
    if (IsDoorCell(principal, clicked) || HitsLever(furnace, principalSel))
      return DoorVerbs(furnace, principalSel);
    if (ControlHit.Of(this, furnace, principalSel).Id == TapControl)
      return TapVerbs(world, furnace);
    return ControlHit.Of(this, furnace, principalSel).Id == BedControl
      ? BedVerbs(furnace, furnace.Hearth.NearestChargeRow(0))
      : [];
  }

  /// <summary>Whether the selection landed on the small working door's box rather than on the main leaf.</summary>
  private bool HitsSmallDoor(
    BlockEntityPuddlingFurnace furnace,
    BlockSelection principalSel
  ) => ControlHit.Of(this, furnace, principalSel).Id == SmallDoorControl;

  /// <summary>Whether the selection landed on the door's lever, its post or its chain.</summary>
  private bool HitsLever(
    BlockEntityPuddlingFurnace furnace,
    BlockSelection principalSel
  ) => ControlHit.Of(this, furnace, principalSel).Id == LeverControl;

  private static bool EmptyHandWorksTheBed(
    BlockEntityPuddlingFurnace furnace
  ) =>
    furnace.MainDoorOpen
    && (furnace.Hearth.CanTakeBack || furnace.Hearth.IsFrozen);

  // sneak: the leaf moves only for a sneaking click here.
  private WorldInteraction[] DoorVerbs(
    BlockEntityPuddlingFurnace furnace,
    BlockSelection principalSel,
    bool sneak = false
  ) =>
    [
      new()
      {
        ActionLangCode = HitsSmallDoor(furnace, principalSel)
          ? (
            furnace.SmallDoorOpen
              ? IiexLang.ChargedoorHelpSmallshut
              : IiexLang.ChargedoorHelpSmallopen
          )
          : (
            furnace.MainDoorOpen
              ? IiexLang.ChargedoorHelpShut
              : IiexLang.ChargedoorHelpOpen
          ),
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = sneak ? "shift" : null,
      },
    ];

  private WorldInteraction[] TapVerbs(
    IWorldAccessor world,
    BlockEntityPuddlingFurnace furnace
  ) =>
    !furnace.IsPlugged
      ?
      [
        new()
        {
          ActionLangCode = IiexLang.BlockhelpPuddlingtapStop,
          MouseButton = EnumMouseButton.Right,
          Itemstacks = FurnaceTapVerbs.FireClayStacks(world),
        },
      ]
    : furnace.BreakOutRefusal() is null
      ?
      [
        new()
        {
          ActionLangCode = IiexLang.BlockhelpPuddlingtapBreakout,
          MouseButton = EnumMouseButton.Right,
          Itemstacks = StackOf(PuddlingToolItemDefinitions.RabbleCode),
        },
      ]
    : [];

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [new("iiex:handbook-control-puddlinghearth-bed", Verbs())];

  /// <summary>The bed verbs whose click acts on <paramref name="row"/> now: the fettle, charge, take-back, paddle and chisel
  /// through the open main door, the rabble through either door, in the order of <see cref="Verbs"/>.</summary>
  private WorldInteraction[] BedVerbs(
    BlockEntityPuddlingFurnace furnace,
    int row
  ) {
    PuddlingHearth bed = furnace.Hearth;
    bool main = furnace.MainDoorOpen;
    bool[] acts =
    [
      main && bed.CanFettle,
      main && bed.CanTakeCharge(row),
      main && bed.CanTakeBack,
      (main || furnace.SmallDoorOpen)
        && bed.CanRabble
        && furnace.GatherRefusal() is null,
      main && bed.BallsOnBed > 0,
      main && bed.CanCleanOut,
    ];
    return [.. Verbs().Where((_, i) => acts[i])];
  }

  private WorldInteraction[] Verbs() =>
    [
      new()
      {
        ActionLangCode = IiexLang.HearthHelpFettle,
        MouseButton = EnumMouseButton.Right,
        Itemstacks = StackOf(FettleItemDefinitions.Code),
      },
      new()
      {
        ActionLangCode = IiexLang.HearthHelpCharge,
        MouseButton = EnumMouseButton.Right,
        Itemstacks = [.. StackOf(ItemPig.Code), .. StackOf(ItemPig.ChunkCode)],
      },
      new()
      {
        ActionLangCode = IiexLang.HearthHelpTake,
        MouseButton = EnumMouseButton.Right,
      },
      new()
      {
        ActionLangCode = IiexLang.HearthHelpRabble,
        MouseButton = EnumMouseButton.Right,
        Itemstacks = StackOf(PuddlingToolItemDefinitions.RabbleCode),
      },
      new()
      {
        ActionLangCode = IiexLang.HearthHelpDraw,
        MouseButton = EnumMouseButton.Right,
        Itemstacks = StackOf(PuddlingToolItemDefinitions.PaddleCode),
      },
      MoltenChisel.ChiselHelp(api.World, IiexLang.HearthHelpClean),
    ];

  private ItemStack[] StackOf(string path) {
    Item? item = api.World.GetItem(new AssetLocation(Code.Domain, path));
    return item == null ? [] : [new ItemStack(item)];
  }

  #endregion
}
