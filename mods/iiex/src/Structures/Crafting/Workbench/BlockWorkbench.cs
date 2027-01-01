using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>The workbench: a two-cell bench for assemblies too large for the player's own grid, built in
/// two stages on a placed frame, with a face vice fitted at any time after. Right-click opens <see cref="BlockEntityWorkbench"/>'s bench window; the
/// face vice's own box opens and closes the vice. With a sequenced bill laid and the
/// step's tools in hand, a click on the top works the step.</summary>
[BlockRegister]
public partial class BlockWorkbench
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    IFillerInteractionTarget,
    IClickPipelineHost {
  #region Code-first definition

  /// <summary>The control id of the face vice's screw and bar.</summary>
  public const string ViceControl = "vice";

  /// <summary>The workbench blocktype.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "crafting-workbench", "crafting/workbench")
        .HiddenInHand()
        .Class<BlockWorkbench>()
        .EntityClass<BlockEntityWorkbench>()
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .SideVariant()
        .Attribute("placed", new { front = "south", worked = true })
        .CreativeCommon("*-n")
        .ShapeSpunPerOrientation("iiex:crafting/workbench")
        .Material(EnumBlockMaterial.Wood)
        .MaxStackSize(1)
        .Resistance(3f)
        .Sound("walk", "game:walk/wood")
        .Sound("place", "game:block/planks")
        .MaterialDensity(600)
        .ShapeSelectiveElements("Frame/*")
        .HandbookPage("iiex-fitting")
        .EntityBehavior("ClipActions")
        .ClipAction(
          new ClipAction("open")
          {
            State = ViceState,
            Pose = ClipPose.Frame,
            Range = (-BenchDrawing.ViceFrameAngle, BenchDrawing.ViceMaxAngle),
            By =
            [
              $"{domain}:blockhelp-vice-open",
              $"{domain}:blockhelp-vice-close",
            ],
            Seconds = (BenchDrawing.ViceClipFrames - 1) / 32f,
          }
        )
        .Layout("iiex:crafting/workbench")
        .Construction(c =>
          c.Stage("frame", _ => { })
            .Stage(
              "top",
              s =>
                s.RequirePlanks(domain, 5)
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    1,
                    $"{domain}:rcc-ingredient-bolt"
                  )
            )
            .Stage(
              "vices",
              s =>
                s.Require(
                    $"{domain}:{ViceItemDefinitions.LegViceCode}",
                    1,
                    $"{domain}:rcc-ingredient-legvice"
                  )
                  .Optional()
            )
        )
        // The bench stands open under its top; the placed cell must not cull the faces around it.
        .LightAbsorption(0)
        .SolidNonOpaque()
        .Attribute(RecipeDiagram.StationAttribute, true),
    ];

  /// <summary>The synced state key of the face vice: the angle of its moving leg, in degrees.</summary>
  public const string ViceState = "viceJaw";

  #endregion

  #region Footprint

  /// <summary>The error code shown when a block stands in a cell the vice would claim.</summary>
  public const string ViceBlockedCode = "iiex-workbench-viceblocked";

  private List<FillerCell> ViceCells(BlockPos pos) {
    BlockPos top = TopCell(pos);
    return FootprintCells(pos).FindAll(c => !c.Pos.Equals(top));
  }

  private BlockPos TopCell(BlockPos pos) {
    Vec3i far = ExOrientation.RotateOffset(new Vec3i(1, 0, 0), StructureAngle);
    return pos.AddCopy(far.X, far.Y, far.Z);
  }

  /// <summary>The bench's own cells, plus the vice's three once it is fitted, plus the two above the top while a
  /// piece lies on it.</summary>
  protected override List<FillerCell> ReservedCells(
    IWorldAccessor world,
    BlockPos pos
  ) {
    List<FillerCell> cells = BaseCells(world, pos);
    if (Bench(world, pos) is { TopLaid: true })
      cells.AddRange(AboveTopCells(pos, cells, null));
    return cells;
  }

  private List<FillerCell> BaseCells(IWorldAccessor world, BlockPos pos) =>
    Bench(world, pos) is { ViceFitted: true }
      ? FootprintCells(pos)
      : FootprintCells(pos).FindAll(c => c.Pos.Equals(TopCell(pos)));

  private static readonly Vec3i[] AboveTop = [new(0, 1, 0), new(1, 1, 0)];

  private BlockPos CellAt(BlockPos pos, Vec3i north) {
    Vec3i turned = ExOrientation.RotateOffset(north, StructureAngle);
    return pos.AddCopy(turned.X, turned.Y, turned.Z);
  }

  // The cells above the top that the bench does not already claim, each with the part of the piece's box inside it
  // turned to the placed frame; a cell the box does not enter is left out when a box is given.
  private List<FillerCell> AboveTopCells(
    BlockPos pos,
    List<FillerCell> claimed,
    Cuboidf? box
  ) {
    var cells = new List<FillerCell>();
    foreach (Vec3i north in AboveTop) {
      BlockPos at = CellAt(pos, north);
      if (claimed.Exists(c => c.Pos.Equals(at)))
        continue;
      Cuboidf? part = box == null ? null : BenchDrawing.InCell(box, north);
      if (box != null && part == null)
        continue;
      cells.Add(
        new FillerCell(
          at,
          false,
          part == null
            ? null
            : ExOrientation.RotateBoxes([part], StructureAngle)
        )
      );
    }
    return cells;
  }

  /// <summary>The cells above the top that a piece of this box claims, each with its part of the box.</summary>
  /// <param name="world">The world the bench stands in.</param>
  /// <param name="pos">The bench's principal cell.</param>
  /// <param name="box">The box <see cref="BenchDrawing.LaidBox"/> gives the piece.</param>
  /// <returns>The cells the bench does not already claim and the box enters, with the part of the box inside
  /// each in the placed frame as its boxes.</returns>
  public List<FillerCell> PieceCells(
    IWorldAccessor world,
    BlockPos pos,
    Cuboidf box
  ) => AboveTopCells(pos, BaseCells(world, pos), box);

  /// <summary>Whether every cell a piece's box enters that the bench does not hold is air or replaceable and in
  /// no land claim that shuts the player out: the cells above the top and, for a piece longer or wider than the
  /// slab, the ones past its ends and sides.</summary>
  /// <param name="world">The world the bench stands in.</param>
  /// <param name="pos">The bench's principal cell.</param>
  /// <param name="box">The box <see cref="BenchDrawing.LaidBox"/> gives the piece.</param>
  /// <param name="player">The player laying the piece; null for the server itself, which no claim binds.</param>
  public bool RoomForPiece(
    IWorldAccessor world,
    BlockPos pos,
    Cuboidf box,
    IPlayer? player
  ) {
    List<FillerCell> own = BaseCells(world, pos);
    return StructureFillers.CanPlace(
      world,
      BenchDrawing
        .CellsOf(box)
        .Select(c => CellAt(pos, c))
        .Where(p => !p.Equals(pos) && !own.Exists(c => c.Pos.Equals(p)))
        .Select(p => new FillerCell(p, false, null)),
      player
    );
  }

  /// <summary>Whether an interactable entity stands where a piece laid on the bench would put the boxes of the
  /// cells it claims.</summary>
  /// <param name="world">The world the bench stands in.</param>
  /// <param name="pos">The bench's principal cell.</param>
  /// <param name="box">The box <see cref="BenchDrawing.LaidBox"/> gives the piece.</param>
  public bool EntityWherePieceLies(
    IWorldAccessor world,
    BlockPos pos,
    Cuboidf box
  ) =>
    StructureFillers.EntityInTheWay(
      world,
      this,
      pos,
      PieceCells(world, pos, box)
    ) != null;

  /// <summary>Claims the cells above the top that a piece's box enters, or boxes them again when the piece
  /// changed. A cell that is neither air nor replaceable and not already the bench's is left alone. Server-side.</summary>
  /// <param name="world">The world the bench stands in.</param>
  /// <param name="pos">The bench's principal cell.</param>
  /// <param name="box">The box <see cref="BenchDrawing.LaidBox"/> gives the piece.</param>
  public void ClaimPiece(IWorldAccessor world, BlockPos pos, Cuboidf box) {
    List<FillerCell> fresh = [];
    List<FillerCell> wanted = PieceCells(world, pos, box);
    foreach (FillerCell cell in wanted)
      if (
        world.BlockAccessor.GetBlockEntity(cell.Pos)
          is BlockEntityStructureFiller { Principal: { } owner } own
        && owner.Equals(pos)
      ) {
        own.CollisionBoxes = cell.CollisionBoxes;
        own.MarkDirty(true);
      } else if (StructureFillers.CanPlace(world, [cell], player: null))
        fresh.Add(cell);
    StructureFillers.PlaceFillers(world, pos, fresh);
    ReleaseCells(
      world,
      pos,
      AboveTopCells(pos, BaseCells(world, pos), null)
        .FindAll(c => !wanted.Exists(w => w.Pos.Equals(c.Pos)))
    );
  }

  /// <summary>Gives back the cells above the top that a piece claimed. Server-side.</summary>
  /// <param name="world">The world the bench stands in.</param>
  /// <param name="pos">The bench's principal cell.</param>
  public void ReleasePiece(IWorldAccessor world, BlockPos pos) =>
    ReleaseCells(world, pos, AboveTopCells(pos, BaseCells(world, pos), null));

  private static void ReleaseCells(
    IWorldAccessor world,
    BlockPos pos,
    List<FillerCell> cells
  ) => StructureFillers.RemoveFillers(world, pos, cells);

  #endregion

  #region Interaction

  private readonly ControlRouter _controls;
  private readonly ClickPipeline _clicks;

  /// <summary>The workbench block, routing a click to the vice or the bench window.</summary>
  public BlockWorkbench() {
    PlacedPriorityInteract = true;
    _controls = new ControlRouter()
      .Verb(ViceControl, ToggleVice)
      .Body(OpenBench);
    _clicks = new ClickPipeline()
      .Rule("fit", OnBuilt(FitHeldVice))
      .Rule("pull", OnBuilt(PullByproducts))
      .Rule("vice", OnBuilt(WorkAtVice))
      .Rule("bench", OnBuilt(RouteControls));
  }

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  // A verb of the bench answers only on a built bench, and never a click that places a held block.
  private static System.Func<StructureClick, ClickAnswer> OnBuilt(
    System.Func<StructureClick, BlockEntityWorkbench, ClickAnswer> verb
  ) =>
    click =>
      Bench(click.World, click.PrincipalSelection.Position)
        is { IsConstructed: true } bench
      && !StationClick.PlacesBlock(click.Player)
        ? verb(click, bench)
        : ClickAnswer.Pass;

  private static BlockEntityWorkbench? Bench(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntityWorkbench;

  private static ClickAnswer ToggleVice(StructureClick click) {
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (
      click.World.Side == EnumAppSide.Server
      && Bench(click.World, click.PrincipalSelection.Position) is { } bench
    ) {
      bench.EndWork();
      bench.SetViceOpen(!bench.ViceOpen);
    }
    return ClickAnswer.Taken;
  }

  private static ClickAnswer OpenBench(StructureClick click) {
    if (Bench(click.World, click.PrincipalSelection.Position) is not { } bench)
      return ClickAnswer.Pass;
    if (
      !bench.TopLaid
      && !click.Player.Entity.Controls.ShiftKey
      && bench.LaysOnTop(click.Held)
      && !bench.NeedsPick(click.Held)
    )
      LastItem.Take(click.Player, bench.Pos);
    if (bench.AtTop(click.Player) || bench.BeginWork(click.Player))
      return ClickAnswer.Taken;
    if (bench.ViceLoaded && !click.Player.Entity.Controls.ShiftKey)
      return ClickAnswer.Taken;
    bench.OnInteract(click.Player);
    return ClickAnswer.Taken;
  }

  private ClickAnswer FitHeldVice(
    StructureClick click,
    BlockEntityWorkbench bench
  ) {
    if (bench.ViceFitted || !HoldsVice(click.Player))
      return ClickAnswer.Pass;
    if (bench.TopLaid) {
      bench.TellViceUnderPiece(click.Player);
      return ClickAnswer.Taken;
    }
    return FitVice(click, bench);
  }

  private static ClickAnswer PullByproducts(
    StructureClick click,
    BlockEntityWorkbench bench
  ) {
    if (
      !bench.ByproductsLeft
      || click.Player.Entity.Controls.ShiftKey
      || click.Player.Entity.RightHandItemSlot?.Itemstack != null
    )
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, bench.Pos);
    bench.Pull(click.Player);
    return ClickAnswer.Taken;
  }

  private ClickAnswer WorkAtVice(
    StructureClick click,
    BlockEntityWorkbench bench
  ) =>
    bench.ViceFitted
    && !click.Player.Entity.Controls.ShiftKey
    && OnVice(click.World, click.PrincipalSelection, click.ClickedCell, bench)
    && AtVice(click.Player, bench)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private ClickAnswer RouteControls(
    StructureClick click,
    BlockEntityWorkbench bench
  ) =>
    _controls.Route(
      click.World,
      click.Player,
      click.PrincipalSelection,
      click.ClickedCell
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  // The vice's control box, the box of the piece in the vice, or any of the cells the vice claims: the jaws, the
  // moving jaw and its leg.
  private bool OnVice(
    IWorldAccessor world,
    BlockSelection principalSel,
    BlockPos clicked,
    BlockEntityWorkbench bench
  ) =>
    ControlHit.Of(this, bench, principalSel).Ids.Contains(ViceControl)
    || (
      !bench.TopLaid
      && principalSel.SelectionBoxId == BlockEntityWorkbench.PieceControl
    )
    || ViceCells(principalSel.Position).Exists(c => c.Pos.Equals(clicked));

  // A blank in hand is seated; a loaded vice is emptied by an empty hand and worked by a tool.
  private static bool AtVice(IPlayer byPlayer, BlockEntityWorkbench bench) {
    ItemStack? held = byPlayer.Entity?.RightHandItemSlot?.Itemstack;
    if (bench.TopLaid)
      return false;
    if (!bench.ViceLoaded) {
      if (bench.IsRoll(held)) {
        bench.TellRoll(byPlayer);
        return true;
      }
      if (!bench.TakesBlank(held))
        return false;
      if (bench.LaysOnTop(held))
        bench.TellTop(byPlayer);
      else if (
        bench.Api != null
        && ViceRoutes.Offered(bench.Api.World, held) is { Count: > 1 } routes
      ) {
        if (bench.Api.Side == EnumAppSide.Client)
          bench.OpenPicker(held!, routes);
      } else {
        LastItem.Take(byPlayer, bench.Pos);
        bench.Seat(byPlayer);
      }
      return true;
    }
    if (held == null) {
      ControlPress.Take(byPlayer, bench.Pos);
      bench.Pull(byPlayer);
    } else
      bench.BeginWork(byPlayer);
    return true;
  }

  private bool HoldsVice(IPlayer byPlayer) =>
    byPlayer.Entity?.RightHandItemSlot?.Itemstack?.Collectible?.Code
    == new AssetLocation(Code.Domain, ViceItemDefinitions.LegViceCode);

  private ClickAnswer FitVice(StructureClick click, BlockEntityWorkbench bench) {
    IWorldAccessor world = click.World;
    BlockPos pos = click.PrincipalSelection.Position;
    List<FillerCell> cells = ViceCells(pos)
      .FindAll(c =>
        world.BlockAccessor.GetBlockEntity(c.Pos)
          is not BlockEntityStructureFiller { Principal: { } owner }
        || !owner.Equals(pos)
      );
    if (CellClaims.Refuse(world, click.Player, cells))
      return ClickAnswer.Taken;
    if (!StructureFillers.CanPlace(world, cells, click.Player))
      return ClickAnswer.Refused(ViceBlockedCode);
    if (
      StructureFillers.EntityInTheWay(world, this, pos, cells, built: true)
      != null
    ) {
      if (click.Player is IServerPlayer server)
        server.SendIngameError(
          "entityintersecting",
          Lang.GetL(server.LanguageCode, "game:placefailure-entityintersecting")
        );
      return ClickAnswer.Taken;
    }
    ClickAnswer paid = _clicks.Construct(click);
    if (bench.ViceFitted)
      StructureFillers.PlaceFillers(world, pos, cells);
    return paid;
  }

  private bool Step(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection sel
  ) =>
    ControlPress.Holds(byPlayer, sel.Position) ? true
    : Bench(world, sel.Position) is { } bench
      ? bench.Work(secondsUsed, byPlayer)
    : base.OnBlockInteractStep(secondsUsed, world, byPlayer, sel);

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => Step(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => Stop(secondsUsed, world, byPlayer, principalSel);

  private void Stop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection sel
  ) {
    Bench(world, sel.Position)?.EndWork(byPlayer);
    base.OnBlockInteractStop(secondsUsed, world, byPlayer, sel);
  }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Step(secondsUsed, world, byPlayer, blockSel);

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Stop(secondsUsed, world, byPlayer, blockSel);

  public override bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    EnumItemUseCancelReason cancelReason
  ) {
    if (blockSel != null)
      Bench(world, blockSel.Position)?.EndWork(byPlayer);
    return blockSel == null
      || base.OnBlockInteractCancel(
        secondsUsed,
        world,
        byPlayer,
        blockSel,
        cancelReason
      );
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    if (Bench(world, selection.Position) is not { IsConstructed: true } bench)
      return baseHelp;

    var help = baseHelp;
    bool stepOffered = false;
    if (bench.StepHelp(forPlayer) is { } stepHelp) {
      help = [.. help, stepHelp];
      stepOffered = true;
    }

    bool onVice =
      ControlHit.LookedAt(this, world, selection.Position, forPlayer).Id
      == ViceControl;
    return
    [
      .. help,
      .. !bench.ViceFitted && HoldsVice(forPlayer)
        ? new[]
        {
          new WorldInteraction
          {
            ActionLangCode = "iiex:blockhelp-workbench-fitvice",
            MouseButton = EnumMouseButton.Right,
          },
        }
        : [],
      new WorldInteraction
      {
        ActionLangCode = onVice
          ? bench.ViceOpen
            ? "iiex:blockhelp-vice-close"
            : "iiex:blockhelp-vice-open"
          : "iiex:blockhelp-workbench-open",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode =
          (stepOffered || bench.ViceLoaded) && !onVice ? "shift" : null,
      },
      .. bench.TopLaid
        ? new[]
        {
          new WorldInteraction
          {
            ActionLangCode = "iiex:blockhelp-workbench-takeback",
            MouseButton = EnumMouseButton.Right,
          },
        }
        : [],
    ];
  }

  #endregion
}
