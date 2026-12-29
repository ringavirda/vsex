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
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The crop shear: a 4x1x2 megablock built in three stages and an mpshaft consumer that turns stock at a named stage
/// into one product plus the remainder. The simulation lives in <see cref="BlockEntityShear"/>.
/// </summary>
[BlockRegister]
public partial class BlockShear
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

  /// <inheritdoc/>
  public IReadOnlyList<string> UndrawnAtRest => BlockEntityShear.BladeElements;

  /// <summary>The block, asked before the item held while sneaking, so a piece goes into it and not onto the ground
  /// on top of it.</summary>
  public BlockShear() {
    PlacedPriorityInteract = true;
    Clicks = new ClickPipeline().Controls(new ControlRouter().Body(Work));
  }

  /// <summary>Error: a machine tool of another kind than a blade set offered to the nest.</summary>
  public const string NeedsBladesError = "iiex-shear-needsblades";

  public override string NetworkType => "mpshaft";

  /// <summary>The construction stage at which the blade nest and the blades take clicks: the cutter's.</summary>
  public const string CutterStage = ShearLayout.Stages.Cutter;

  /// <summary>Bolts the shaft stage draws: one cap bolt and nut at each drive bearing, two at each crank bearing.</summary>
  public const int ShaftBolts = 6;

  /// <summary>Bolts the cutter stage draws: the five that hold the cutter mass.</summary>
  public const int CutterBolts = 5;

  #region Code-first definition

  /// <summary>The <c>type</c> state of the drawn hand, the nest and the bed west of the shaft.</summary>
  internal const string Drawn = "shear";

  /// <summary>The <c>type</c> state of the mirrored hand, the nest and the bed east of the shaft.</summary>
  internal const string Mirror = Drawn + "mirror";

  /// <summary>The two hands' blocktypes, each with four horizontal orientations named for the face the stock is fed
  /// from, the shaft running along that face's axis, built in three stages: the frame, the shafts and the
  /// cutter.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hand(domain, false), Hand(domain, true)];

  private static ExBlockDef Hand(string domain, bool mirrored) {
    string type = mirrored ? Mirror : Drawn;
    string shape = "iiex:forming/" + type;
    ExBlockDef def = ExBlockDef
      .Create(domain, "forming", "forming/" + type)
      .HiddenInHand()
      .Class<BlockShear>()
      .EntityClass<BlockEntityShear>()
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/anvil")
      .MaxStackSize(1)
      .HandbookPage("iiex-formingshop")
      .Handbook("forming-shear-*")
      .Behavior("BlockEntityInteract")
      .Behavior("ExMegablock")
      .VariantGroup("type", type)
      .VariantGroup("orientation", "n", "e", "s", "w")
      .Behavior(
        "ExSideChoice",
        new {
          key = "type",
          drawn = Drawn,
          mirror = Mirror,
          face = "east",
        }
      )
      .Attribute("placed", new { front = "north", worked = true })
      .NetworkOriented()
      .ShapeByType("*-n", shape, rotateY: 0)
      .ShapeByType("*-w", shape, rotateY: 90)
      .ShapeByType("*-s", shape, rotateY: 180)
      .ShapeByType("*-e", shape, rotateY: 270)
      .Layout(shape)
      .Construction(c =>
        c.Stage("frame", _ => { })
          .Stage(
            "shafts",
            s =>
              s.Require(
                  $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}",
                  4,
                  $"{domain}:rcc-ingredient-shearbearing"
                )
                .Require(
                  $"{domain}:mpenergy-shaft-main-ns",
                  1,
                  $"{domain}:rcc-ingredient-shearshaft",
                  type: "block"
                )
                .Require(
                  $"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}",
                  1,
                  $"{domain}:rcc-ingredient-shearcrank"
                )
                .Require(
                  $"{domain}:{SpurGearItemDefinitions.Code}",
                  1,
                  $"{domain}:rcc-ingredient-transmissiongears"
                )
                .Require(
                  $"{domain}:{PinionItemDefinitions.Code}",
                  1,
                  $"{domain}:rcc-ingredient-transmissionpinion"
                )
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(ShaftBolts),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
                .OpensPorts()
          )
          .Stage(
            "cutter",
            s =>
              s.RequireIronRod(domain, 2)
                .Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(CutterBolts),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
      )
      .ShapeSelectiveElements("Base/*")
      .LightAbsorption(0)
      // The guillotine overhangs its cell; the placed cell is solid but must not cull neighbour faces.
      .SolidNonOpaque();
    return mirrored ? def : def.CreativeCommon("*-n");
  }

  /// <summary>Whether the shaft port on the drawing's <paramref name="local"/> face of <paramref name="block"/> shows
  /// its <c>LipN</c> half: the world face it turns to is the N face of a main shaft along that axis.</summary>
  /// <param name="block">A shear blocktype, read for its shape rotation.</param>
  /// <param name="local">The port's face in the drawing, <see cref="BlockFacing.NORTH"/> or <see cref="BlockFacing.SOUTH"/>.</param>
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
    BlockFacing face = local == BlockFacing.SOUTH ? south : south.Opposite;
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
  /// <param name="block">A shear blocktype.</param>
  /// <param name="world">The world the main shaft blocktypes are registered in.</param>
  /// <returns>Element names. A port whose axis has no main shaft blocktype hides none.</returns>
  internal static string[] HiddenLips(Block block, IWorldAccessor world) =>
    [
      .. ShaftEnds.HiddenHalf(
        "CouplingN",
        PortShowsLipN(block, BlockFacing.NORTH, world)
      ),
      .. ShaftEnds.HiddenHalf(
        "CouplingS",
        PortShowsLipN(block, BlockFacing.SOUTH, world)
      ),
    ];

  #endregion

  #region Footprint

  /// <summary>Whether this is the mirrored hand, its nest and bed east of the shaft in the <c>n</c> frame.</summary>
  public bool IsMirrored => Variant?["type"] == Mirror;

  /// <summary>The blade-nest cell, in the <c>n</c> frame - where the player feeds stock and swaps
  /// blades.</summary>
  private Vec3i NestOffset => new(IsMirrored ? 1 : -1, 0, 0);

  /// <summary>The bed cell past the nest, the other cell the fixed blade's edge runs over, in the <c>n</c>
  /// frame.</summary>
  private Vec3i FarEndOffset => new(IsMirrored ? 2 : -2, 0, 0);

  /// <summary>The layout's cells, read by the shared helper.</summary>
  public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

  /// <summary>The orientation token the shape and footprint are authored in: the stock side north, the shaft along
  /// Z.</summary>
  internal const string AuthoredToken = "n";

  /// <summary>Rotation in degrees applied to the authored footprint to reach the placed orientation, matching the
  /// per-orientation shape rotations: <c>n</c> 0, then 90 for each quarter turn toward the west, south and east.</summary>
  public int StructureAngle =>
    FacingAxis.Angle(Variant?["orientation"], AuthoredToken);

  /// <summary>The world position of the blade nest for a shear at <paramref name="pos"/>, rotated into the
  /// placed orientation.</summary>
  public BlockPos NestCell(BlockPos pos) {
    Vec3i r = ExpandedLib.Helpers.ExOrientation.RotateOffset(
      NestOffset,
      StructureAngle
    );
    return pos.AddCopy(r.X, r.Y, r.Z);
  }

  /// <summary>Whether <paramref name="cell"/> is one the fixed blade's edge runs over, the nest or the far end of the
  /// bed, for a shear at <paramref name="pos"/>: stock is offered at either.</summary>
  public bool UnderBlade(BlockPos pos, BlockPos cell) {
    Vec3i far = ExpandedLib.Helpers.ExOrientation.RotateOffset(
      FarEndOffset,
      StructureAngle
    );
    return cell.Equals(NestCell(pos))
      || cell.Equals(pos.AddCopy(far.X, far.Y, far.Z));
  }

  private BlockFacing? _positiveEnd;
  private int _positiveAngle;

  /// <summary>The face the shaft's positive end points to: south in the <c>n</c> frame, rotated into the placed
  /// orientation.</summary>
  public BlockFacing ShaftPositiveEnd {
    get {
      // Read every drawn frame: the offset is made again only when the angle differs.
      int angle = StructureAngle;
      if (_positiveEnd != null && angle == _positiveAngle)
        return _positiveEnd;
      Vec3i end = ExpandedLib.Helpers.ExOrientation.RotateOffset(
        0,
        0,
        1,
        angle
      );
      _positiveAngle = angle;
      return _positiveEnd = BlockFacing.FromNormal(end);
    }
  }

  /// <summary>The shaft's two ends, on the axis of the face the stock is fed from.</summary>
  public override bool HasConnectorAt(BlockFacing face) =>
    FacingAxis.AlongFacing(Orientation)?.Contains(face) == true;

  /// <summary>The shaft's two ends, joined to the run only once the shaft stage is paid.</summary>
  public override bool HasConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    world.GetBlockEntity(pos) is BlockEntityShear { ShaftFitted: true }
    && HasConnectorAt(face);

  /// <summary>The shaft's two ends as drawn, so a neighbour orients toward them while the stage is unpaid.</summary>
  protected override bool ShapeConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => HasConnectorAt(face);

  /// <inheritdoc/>
  public override BlockFacing[]? GetConnectorFaces() =>
    FacingAxis.AlongFacing(Orientation);

  /// <summary>The orientations whose shaft ends meet the shaft neighbours of the cell.</summary>
  protected override string[] ComputeValidOrientations(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    string type,
    string? currentOrientation
  ) =>
    FacingAxis.Fitting(this, blockAccessor, pos, type, FacingAxis.AlongFacing);

  #endregion

  #region Interaction

  /// <summary>A built shear lets a wrench free a held piece, a blade set fit itself, stock on the nest crop, and
  /// sneaking empty-handed take the blades back. Until the last stage is paid the click is the
  /// construction's.</summary>
  public ClickPipeline Clicks { get; }

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer Work(StructureClick click) {
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    BlockSelection sel = click.PrincipalSelection;
    BlockPos clickedCell = click.ClickedCell;
    if (
      world.BlockAccessor.GetBlockEntity(sel.Position)
      is not BlockEntityShear { IsConstructed: true } shear
    )
      return ClickAnswer.Pass;

    ItemSlot? slot = byPlayer.InventoryManager?.ActiveHotbarSlot;
    ItemStack? held = click.Held;

    if (IsWrench(held) && (shear.IsStroking || shear.IsWaiting))
      return Answered(FreeStuckPiece(world, byPlayer, shear));
    if (
      shear.IsWaiting
      && UnderBlade(sel.Position, clickedCell)
      && !ShearBladeItemDefinitions.IsBladeSet(held)
      && !MachineTool.IsTool(held)
      && !(held == null && click.Shift)
    ) {
      if (world.Side == EnumAppSide.Server)
        shear.BeginNextStroke();
      return ClickAnswer.Taken;
    }
    if (ShearBladeItemDefinitions.IsBladeSet(held))
      return Answered(FitBlades(world, byPlayer, shear, slot!));
    if (MachineTool.IsTool(held)) {
      if (world.Side == EnumAppSide.Server)
        (byPlayer as IServerPlayer)?.SendIngameError(
          NeedsBladesError,
          null,
          held!.GetName()
        );
      return ClickAnswer.Taken;
    }
    if (held == null)
      return Answered(click.Shift && TakeBlades(world, byPlayer, shear));

    return Answered(
      UnderBlade(sel.Position, clickedCell)
        && Crop(world, byPlayer, shear, held)
    );
  }

  private static ClickAnswer Answered(bool taken) =>
    taken ? ClickAnswer.Taken : ClickAnswer.Pass;

  private static bool IsWrench(ItemStack? stack) =>
    stack?.Collectible?.Code?.FirstCodePart() == "wrench";

  private static bool FreeStuckPiece(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityShear shear
  ) {
    if (world.Side != EnumAppSide.Server)
      return true;

    ItemStack? freed = shear.ReleaseStuckPiece();
    world.GiveOrDrop(byPlayer, freed, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  private static bool FitBlades(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityShear shear,
    ItemSlot slot
  ) {
    ControlPress.Take(byPlayer, shear.Pos);
    if (world.Side != EnumAppSide.Server)
      return true;

    ItemStack offered = slot.TakeOut(1);
    if (!shear.TryFitBlades(offered, out ItemStack? previous)) {
      // Refused with a piece in the shear: the blade goes straight back.
      slot.Itemstack = offered;
      slot.MarkDirty();
      (byPlayer as IServerPlayer)?.SendIngameError(BusyError(shear));
      return true;
    }

    slot.MarkDirty();
    world.GiveOrDrop(byPlayer, previous, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  private static bool TakeBlades(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityShear shear
  ) {
    ControlPress.Take(byPlayer, shear.Pos);
    if (world.Side != EnumAppSide.Server)
      return true;
    if (!shear.TryFitBlades(null, out ItemStack? previous)) {
      (byPlayer as IServerPlayer)?.SendIngameError(BusyError(shear));
      return true;
    }
    if (previous == null) {
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-shear-nobladeset");
      return true;
    }

    world.GiveOrDrop(byPlayer, previous, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  private static bool Crop(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityShear shear,
    ItemStack held
  ) {
    if (
      world.Side != EnumAppSide.Server
      || BlockEntityFastenerBench.RefusePartWorked(held, byPlayer)
    )
      return true;

    ShearDecision decision = shear.TryCrop(held);
    if (!decision.Accepted) {
      Report(byPlayer, decision.Verdict, shear, held);
      return true;
    }

    // Consumed one at a time; the piece under the blades is the machine's now.
    byPlayer.InventoryManager?.ActiveHotbarSlot?.TakeOut(1);
    byPlayer.InventoryManager?.ActiveHotbarSlot?.MarkDirty();
    return true;
  }

  /// <summary>A crop is a single click, so neither hold step matters once the shear stands; until then the
  /// construction takes the hold.</summary>
  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    !IsBuilt(world, principalSel.Position)
    && base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  /// <inheritdoc cref="OnFillerInteractStep"/>
  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (!IsBuilt(world, principalSel.Position))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  private static bool IsBuilt(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityShear { IsConstructed: true };

  /// <summary>The help of the cell looked at: a built shear lists what a click there does now; an unbuilt one hands
  /// it to the construction.</summary>
  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) =>
    !IsBuilt(world, principalSel.Position)
      ? base.GetPlacedBlockInteractionHelp(world, principalSel, forPlayer)
      : BuiltHelp(
        world,
        (BlockEntityShear)
          world.BlockAccessor.GetBlockEntity(principalSel.Position),
        UnderBlade(principalSel.Position, clickedCell),
        HeldStack(forPlayer)
      );

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    IsBuilt(world, selection.Position)
      ? GetFillerInteractionHelp(
        world,
        selection,
        forPlayer,
        selection.Position
      )
      : base.GetPlacedBlockInteractionHelp(world, selection, forPlayer);

  private WorldInteraction[] BuiltHelp(
    IWorldAccessor world,
    BlockEntityShear shear,
    bool nest,
    ItemStack? held
  ) {
    var lines = new List<WorldInteraction>();
    if (nest)
      lines.Add(shear.IsWaiting ? NextStrokeLine : CropLine);
    if (ShearBladeItemDefinitions.IsBladeSet(held))
      lines.Add(FitBladesLine);
    else if (!shear.HasBlades)
      lines.Add(NeedBladesLine(world));
    if (shear.HasBlades)
      lines.Add(TakeBladesLine);
    if (shear.IsStroking || shear.IsWaiting)
      lines.Add(FreeLine(world));
    return [.. lines];
  }

  private static readonly WorldInteraction CropLine = new() {
    ActionLangCode = "iiex:shear-help-crop",
    MouseButton = EnumMouseButton.Right,
  };

  private static readonly WorldInteraction NextStrokeLine = new() {
    ActionLangCode = "iiex:shear-help-nextstroke",
    MouseButton = EnumMouseButton.Right,
  };

  private static readonly WorldInteraction FitBladesLine = new() {
    ActionLangCode = "iiex:shear-help-fitblades",
    MouseButton = EnumMouseButton.Right,
  };

  private WorldInteraction? _needBladesLine;

  // Built once: resolving walks every collectible in the game.
  private WorldInteraction NeedBladesLine(IWorldAccessor world) =>
    _needBladesLine ??= new() {
      ActionLangCode = "iiex:shear-help-needblades",
      MouseButton = EnumMouseButton.Right,
      Itemstacks =
      [
        .. world
          .Collectibles.Select(c => new ItemStack(c))
          .Where(ShearBladeItemDefinitions.IsBladeSet),
      ],
    };

  private static ItemStack? HeldStack(IPlayer? player) =>
    player?.InventoryManager?.ActiveHotbarSlot?.Itemstack;

  private static readonly WorldInteraction TakeBladesLine = new() {
    ActionLangCode = "iiex:shear-help-takeblades",
    MouseButton = EnumMouseButton.Right,
    HotKeyCode = "shift",
  };

  private static WorldInteraction FreeLine(IWorldAccessor world) =>
    new() {
      ActionLangCode = "iiex:shear-help-free",
      MouseButton = EnumMouseButton.Right,
      Itemstacks = ExItems.WrenchStacks(world),
    };

  private static WorldInteraction[] NestHelp(IWorldAccessor world) =>
    [CropLine, FitBladesLine, TakeBladesLine, FreeLine(world)];

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [new("iiex:handbook-control-shear-nest", NestHelp(capi.World))];

  private static string BusyError(BlockEntityShear shear) =>
    shear.StrokeRuns ? "iiex-bench-midstroke" : "iiex-bench-busy";

  /// <summary>Tells the player which refusal they hit: <c>{0}</c> is the piece held, <c>{1}</c> what the shear takes.</summary>
  private static void Report(
    IPlayer byPlayer,
    ShearVerdict verdict,
    BlockEntityShear shear,
    ItemStack held
  ) =>
    (byPlayer as IServerPlayer)?.SendIngameError(
      verdict switch {
        ShearVerdict.NoBladeSet => "iiex-shear-nobladeset",
        ShearVerdict.NoJob => "iiex-shear-nojob",
        ShearVerdict.Spent => "iiex-shear-spent",
        ShearVerdict.BladeTooSoft => "iiex-shear-bladetoosoft",
        _ => BusyError(shear),
      },
      null,
      held.GetName(),
      shear.TakenNames()
    );

  #endregion
}
