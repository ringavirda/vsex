using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Shared;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>
/// The 2x5 sand casting long flask: stock in lanes, long and large parts in a 28 x 76 bed of sand.
/// </summary>
[BlockRegister]
public partial class BlockSandCastingLongFlask
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IFillerNeighbourTarget,
    IExBlockDefProvider,
    IHandbookOperatingHelp,
    IClickPipelineHost,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) => [];

  /// <inheritdoc/>
  public IReadOnlyList<string> UndrawnAtRest =>
    [CastingCellLogic.CrampDrivenPose];

  #region Code-first definition

  /// <summary>Capacity in units of a cell that has been rammed but not yet impressed.</summary>
  private const int UnimpressedCapacity = 3400;

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [LongFlask(domain)];

  /// <summary>The block's <c>sandStation</c> attribute: the station, the canal's choice of cell on the principal's face, and the launder face on the far end cell of the drag facing north, opposite the principal's own. Both faces are in the course below the principal's, the course a canal laid on the ground beside the sunk drag stands in.</summary>
  internal static readonly object SandStationAttribute = new {
    station = "longflask",
    feedSides = true,
    launderCourse = -1,
    launderFaces = new[] { new { z = LongFlaskLayout.Rows - 1, turns = 2 } },
  };

  /// <summary>Sand blocks the diagram click pays for the bed.</summary>
  public const int BedSand = 1;

  /// <summary>The control id of a drag cell's sand surface.</summary>
  public const string SandControl = "sand";

  /// <summary>The control id of the cope: its top when closed, its open face when thrown back.</summary>
  public const string CopeControl = "cope";

  /// <summary>The control id of the cramp on the north anchor plate.</summary>
  public const string Cramp1Control = "cramp1";

  /// <summary>The control id of the cramp on the south anchor plate.</summary>
  public const string Cramp2Control = "cramp2";

  /// <summary>The name of the construction stage that hangs the cope's gear and claims the 15 cope
  /// cells.</summary>
  public const string CopeStage = LongflaskLayout.Stages.Gear;

  /// <summary>The name of the construction stage that pays the cope's castings.</summary>
  internal const string CopeCastingsStage = LongflaskLayout.Stages.Cope;

  // The shape's body groups, in the stages that raise them: the sand bed, the bars, the sides and the ends; the
  // cope's gear is a later stage's.
  private static readonly string[] FloorGroups = ["Bed"];

  private static ExBlockDef LongFlask(string domain) =>
    ExBlockDef
      .Create(domain, "casting-longflask", "casting/longflask")
      .HiddenInHand()
      .Class<BlockSandCastingLongFlask>()
      .EntityClass<BlockEntitySandCastingLongFlask>()
      .HandbookPage("iiex-sandcasting")
      .HandbookExclude()
      .Material(EnumBlockMaterial.Ceramic)
      .MiningTier(0)
      .Resistance(3.5f)
      .MaxStackSize(8)
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .Attribute("sandStation", SandStationAttribute)
      .Attribute("structureTurn", 180)
      .AttributeByType(
        "pitByType",
        "*-longflask-fire-*",
        FlaskPits.Attribute(domain, "molten-smallflask", BedSand, "longflask")
      )
      .Attribute(
        MoltenSpout.AttributeKey,
        BlockEntitySandCastingCell.StationSpout(
          BlockEntitySandCastingLongFlask.TapCut
        )
      )
      .Layout("iiex:casting/longflask")
      .EntityBehavior<BEBehaviorMoltenCell>(
        new JObject {
          ["capacity"] = UnimpressedCapacity,
          ["drainFitting"] = true,
        }
      )
      .VariantGroup(
        "brick",
        "fire",
        "black",
        "brown",
        "cream",
        "gray",
        "orange",
        "red",
        "tan"
      )
      .SideVariant()
      .ShapeSpunPerOrientation("iiex:casting/sandcastinglongflask")
      .Texture(
        "fire1",
        "game:block/clay/brick/four/running/cream1",
        "game:block/clay/brick/four/running/{brick}1"
      )
      .Texture("burned", "game:block/clay/vessel/sides/burned")
      .Texture("andesite", GreenSandItemDefinitions.Texture)
      .Texture("sand", GreenSandItemDefinitions.Texture)
      .EntityBehavior("Motion")
      .ShapeSelectiveElements([.. FloorGroups.Select(g => $"{g}/*")])
      .Construction(c =>
        c.GatesProduction(false)
          .PlacedKey("rock")
          .Stage(
            "bed",
            s =>
              s.Require(
                "game:sand-*",
                BedSand,
                "iiex:rcc-ingredient-sand",
                type: "block",
                storeWildCard: "rock"
              )
          )
          .Stage(
            "bars",
            s => PayCastings(s, domain, DragCastItemDefinitions.BarStage)
          )
          .Stage("sidew", s => SideStage(s, domain))
          .Stage("sidee", s => SideStage(s, domain))
          .Stage(
            "endn",
            s => EndStage(s, domain, DragCastItemDefinitions.EndNorthStage)
          )
          .Stage(
            "ends",
            s => EndStage(s, domain, DragCastItemDefinitions.EndSouthStage)
          )
          .Stage(
            "cope",
            s => {
              foreach ((string part, int count) in CopeCastItemDefinitions.Bill)
                s.Require(
                  $"{domain}:{CopeCastItemDefinitions.CastPath(part)}",
                  count
                );
            }
          )
          .Stage(
            "gear",
            s =>
              s.Require(
                  $"{domain}:{FastenerItemDefinitions.BoltCode}",
                  BoltBundles.Of(CopeCastItemDefinitions.BoltsDrawn)
                )
                .RequireIronRod(domain, CopeCastItemDefinitions.RodCount)
          )
      )
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false)
      .Sound("place", "game:block/ceramicplace")
      .Sound("break", "game:block/ceramicbreak")
      .Sound("hit", "game:block/ceramichit")
      .Sound("walk", "game:walk/stone");

  #endregion

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    TurnedFootprint.Check(this, api.Logger);
  }

  private static ConstructionStage PayCastings(
    ConstructionStage s,
    string domain,
    IReadOnlyList<(string Part, int Count)> castings
  ) {
    foreach ((string part, int count) in castings)
      s.Require($"{domain}:{DragCastItemDefinitions.CastPath(part)}", count);
    return s;
  }

  private static void SideStage(ConstructionStage s, string domain) =>
    PayCastings(s, domain, DragCastItemDefinitions.SideStage)
      .Require(
        $"{domain}:{FastenerItemDefinitions.BoltCode}",
        BoltBundles.Of(DragCastItemDefinitions.SideBoltsDrawn)
      );

  private static void EndStage(
    ConstructionStage s,
    string domain,
    IReadOnlyList<(string Part, int Count)> castings
  ) =>
    PayCastings(s, domain, castings)
      .Require(
        $"{domain}:{FastenerItemDefinitions.BoltCode}",
        BoltBundles.Of(DragCastItemDefinitions.EndBoltsDrawn)
      );

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var spills = MoltenSpill.LiquidAt(
      world,
      [pos, .. FootprintCells(pos).Select(c => c.Pos)]
    );
    ItemStack[] castings =
      (
        world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySandCastingCell
      )?.BreakHarvest() ?? [];
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    foreach (ItemStack stack in castings)
      world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));
    int lowest = FootprintCells(pos).Min(c => c.Pos.Y);
    MoltenSpill.Land(
      world,
      spills.Select(s =>
        (new BlockPos(s.Pos.X, lowest, s.Pos.Z, s.Pos.dimension), s.Charge)
      ),
      byPlayer?.PlayerUID ?? ""
    );
  }

  #region Structure

  /// <inheritdoc/>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    if (world.Side == EnumAppSide.Server)
      BreakWithoutPit(world, pos);
  }

  void IFillerNeighbourTarget.OnFillerNeighbourChanged(
    IWorldAccessor world,
    BlockPos principalPos,
    BlockPos fillerPos,
    BlockPos neighbourPos
  ) => BreakWithoutPit(world, principalPos);

  // Breaks the flask as a break by no player when its sunk course no longer stands in a pit: a block opened beside
  // it, or a canal open into it off a launder face.
  private void BreakWithoutPit(IWorldAccessor world, BlockPos pos) {
    if (
      !PitCheck.Fits(
        world.BlockAccessor,
        pos,
        LongFlaskLayout.PitCells,
        StructureAngle,
        requireClear: false,
        BlockEntitySandCastingCell.LaunderFacesOf(this)
      )
    )
      world.BlockAccessor.BreakBlock(pos, null);
  }

  /// <summary>The flask drops only the sand, castings and fasteners its construction returns, never itself.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [];

  #endregion

  #region Incandescent block light

  /// <summary>Emits the glow of the metal in the cavity at the principal's cell.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos? pos,
    ItemStack? stack = null
  ) =>
    BlockEntitySandCastingCell.GlowHsv(blockAccessor, pos)
    ?? base.GetLightHsv(blockAccessor, pos, stack);

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  /// <summary>The long flask block, routing a click to the sand, the cope, a cramp or the body.</summary>
  public BlockSandCastingLongFlask() {
    ControlRouter controls = new ControlRouter()
      .Verb(SandControl, HoldsCopePart, FitCope)
      .Verb(SandControl, Drag)
      .Verb(CopeControl, c => Work(c, CopeBox.Cope))
      .Verb(Cramp1Control, c => Work(c, CopeBox.Cramp, 1))
      .Verb(Cramp2Control, c => Work(c, CopeBox.Cramp, 2))
      .Body(c => HoldsCopePart(c.Held) ? FitCope(c) : Drag(c));
    _clicks = new ClickPipeline()
      .WorksFrom(LongflaskLayout.Stages.Ends)
      .Controls(controls);
  }

  /// <summary>The flask's controls once the drag is built, the cope and its gear fitted by their parts; until
  /// then, the construction.</summary>
  public ClickPipeline Clicks => _clicks;

  private static BlockEntitySandCastingLongFlask? Cell(
    IWorldAccessor world,
    BlockPos pos
  ) =>
    world.BlockAccessor.GetBlockEntity(pos) as BlockEntitySandCastingLongFlask;

  private bool HoldsCopePart(ItemStack? held) =>
    held?.Collectible?.Code is { } code
    && CopeCastItemDefinitions.IsCopePart(Code.Domain, code);

  // A position with no flask entity counts as a built drag.
  private static bool DragBuilt(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos) is not { } flask
    || StructureStanding.Of(flask).Reached(LongflaskLayout.Stages.Ends);

  // A built drag the sand has no use for pays the cope's castings from the hotbar, whatever is in hand.
  private ClickAnswer Drag(StructureClick click) {
    if (
      !DragBuilt(click.World, click.PrincipalSelection.Position)
      || Cell(click.World, click.PrincipalSelection.Position) is not { } cell
    )
      return ClickAnswer.Pass;
    if (cell.OnInteract(click.Player))
      return ClickAnswer.Taken;
    return
      cell.CopeCastingsNext
      && cell.GetBehavior<ExRightClickConstructable>()
        ?.HotbarPaysNextStage(click.Player) == true
      ? _clicks.Construct(click)
      : ClickAnswer.Pass;
  }

  private ClickAnswer Work(StructureClick click, CopeBox box, int cramp = 0) =>
    Cell(click.World, click.PrincipalSelection.Position)
      ?.OnCopeInteract(click.Player, click.Held, box, cramp) == true
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  // The world positions of the drag's fillers; the filler offsets are in the north frame, rotated like the fillers.
  private HashSet<BlockPos> DragPositions(BlockPos pos) =>
    [
      .. StructureFillers
        .ReadOffsets(FillerOffsets)
        .Where(f => LongFlaskLayout.IsDragCell(f.Offset.X, f.Offset.Y))
        .Select(f =>
        {
          Vec3i at = ExOrientation.RotateOffset(f.Offset, StructureAngle);
          return pos.AddCopy(at.X, at.Y, at.Z);
        }),
    ];

  private List<FillerCell> CopeCells(IWorldAccessor world, BlockPos pos) {
    HashSet<BlockPos> drag = DragPositions(pos);
    return [.. FootprintCells(pos).Where(c => !drag.Contains(c.Pos))];
  }

  /// <summary>The drag's cells with the sunk course, plus the cope's 15 once it is fitted.</summary>
  protected override List<FillerCell> ReservedCells(
    IWorldAccessor world,
    BlockPos pos
  ) {
    if (Cell(world, pos) is { CopeFitted: true })
      return FootprintCells(pos);
    HashSet<BlockPos> drag = DragPositions(pos);
    return [.. FootprintCells(pos).Where(c => drag.Contains(c.Pos))];
  }

  private ClickAnswer FitCope(StructureClick click) {
    IWorldAccessor world = click.World;
    BlockPos pos = click.PrincipalSelection.Position;
    if (Cell(world, pos) is not { CopeFitted: false } cell)
      return Drag(click);

    List<FillerCell> cells = CopeCells(world, pos);
    if (cell.CopeStageNext && CellClaims.Refuse(world, click.Player, cells))
      return ClickAnswer.Taken;
    bool cellsFree =
      !cell.CopeStageNext
      || StructureFillers.CanPlace(world, cells, click.Player);
    if (cell.RefusesFit(click.Player, cellsFree))
      return ClickAnswer.Taken;

    ClickAnswer paid = _clicks.Construct(click);
    if (cell.CopeStagePaid) {
      cell.FitCope();
      StructureFillers.PlaceFillers(world, pos, cells);
    }
    return paid;
  }

  // Rerouted to the principal, which owns the single impression spanning all ten cells.
  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);

  /// <summary>Help for the box looked at: the cope, a cramp, or the sand and body.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    if (Cell(world, selection.Position) is not { } cell)
      return baseHelp;

    string? id = ControlHit
      .Of(
        this,
        world.BlockAccessor.GetBlockEntity(selection.Position),
        selection
      )
      .Id;
    int cramp = id switch {
      Cramp1Control => 1,
      Cramp2Control => 2,
      _ => 0,
    };
    CopeBox box = id switch {
      CopeControl => CopeBox.Cope,
      Cramp1Control or Cramp2Control => CopeBox.Cramp,
      _ => CopeBox.Cell,
    };
    if (box == CopeBox.Cell && !DragBuilt(world, selection.Position))
      return baseHelp;
    WorldInteraction[] help = StateHelp(world, cell, box, cramp);
    return [.. help, .. baseHelp];
  }

  private readonly FlaskHelp _help = new("iiex:longflask");

  private static readonly HeldKind[] HeldInOrder =
  [
    HeldKind.Sand,
    HeldKind.OpenPattern,
    HeldKind.ClosedPattern,
    HeldKind.Hammer,
    HeldKind.Empty,
  ];

  // One line per verb the box would do for what the hand could hold, with the items that do it; the open and
  // the closed patterns share the press line.
  private WorldInteraction[] StateHelp(
    IWorldAccessor world,
    BlockEntitySandCastingLongFlask cell,
    CopeBox box,
    int cramp
  ) {
    if (cell.Kind is not { } kind)
      return [];
    CopeState state = cell.HelpState(cramp);
    var lines = new List<(string Verb, List<ItemStack> Items)>();
    foreach (HeldKind held in HeldInOrder) {
      CopeAction action = CopeLogic.Decide(state, held, box);
      if (VerbOf(action) is not { } verb)
        continue;
      ItemStack[] items = ItemsFor(world, kind, held);
      if (lines.FindIndex(l => l.Verb == verb) is var at and >= 0)
        lines[at].Items.AddRange(items);
      else
        lines.Add((verb, [.. items]));
    }
    WorldInteraction? core =
      box == CopeBox.Cell && cell is not { CopeFitted: true, CopeOpen: false }
        ? _help.Core(world, cell)
        : null;
    return
    [
      .. lines.Select(l =>
        _help.Line(l.Verb, l.Items.Count == 0 ? null : [.. l.Items])
      ),
      .. core is null ? [] : new[] { core },
    ];
  }

  private ItemStack[] ItemsFor(
    IWorldAccessor world,
    CastingStationKind kind,
    HeldKind held
  ) =>
    held switch {
      HeldKind.Sand => _help.Sand(world, kind),
      HeldKind.OpenPattern or HeldKind.ClosedPattern => _help.Patterns(
        world,
        kind,
        held == HeldKind.ClosedPattern ? MouldKind.Closed : MouldKind.Open
      ),
      HeldKind.Hammer => ObjectCacheUtil.GetToolStacks(
        world.Api,
        EnumTool.Hammer
      ),
      _ => [],
    };

  private static string? VerbOf(CopeAction action) =>
    action switch {
      CopeAction.RamSand => "ramdrag",
      CopeAction.Imprint or CopeAction.Press => "press",
      CopeAction.Harvest => "shakeout",
      CopeAction.Close => "close",
      CopeAction.Lift => "lift",
      CopeAction.RamCope => "ramcope",
      CopeAction.Wedge => "wedge",
      CopeAction.Unwedge => "unwedge",
      _ => null,
    };

  private WorldInteraction Help(string verb) => _help.Line(verb, null);

  private WorldInteraction HammerHelp(IWorldAccessor world, string verb) =>
    _help.Line(verb, ObjectCacheUtil.GetToolStacks(world.Api, EnumTool.Hammer));

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new(
        "iiex:handbook-control-longflask-drag",
        [
          Help("fit"),
          Help("ramdrag"),
          Help("press"),
          Help("core"),
          Help("shakeout"),
        ]
      ),
      new(
        "iiex:handbook-control-longflask-cope",
        [Help("lift"), Help("close"), Help("ramcope")]
      ),
      new(
        "iiex:handbook-control-longflask-cramp",
        [HammerHelp(capi.World, "wedge"), HammerHelp(capi.World, "unwedge")]
      ),
    ];

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

  #endregion
}
