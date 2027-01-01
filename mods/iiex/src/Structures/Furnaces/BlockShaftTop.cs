using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>The top part of a shaft furnace: a brick ring round the shaft with the charging door in one face. The
/// shutter works only once the part is built; the frame takes the charge.</summary>
public abstract class BlockShaftTop
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IHandbookOperatingHelp {
  /// <summary>The handbook control key the door's verb is listed under.</summary>
  protected abstract string DoorHandbookKey { get; }

  /// <summary>The blocktype of a shaft top: the tunnel door's entity and clips, up to the layout and construction.</summary>
  /// <param name="domain">The mod domain.</param>
  /// <param name="shape">The shape's path under the domain's shapes, which carries the door's clips.</param>
  protected static ExBlockDef DoorBlock<T>(string domain, string shape)
    where T : BlockShaftTop =>
    ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, shape)
      .Class<T>()
      .EntityClass<BlockEntityTunnelDoor>()
      .EntityBehavior("Motion")
      .Attribute("ignoreServerReplaceableTest", true);

  /// <summary>The face the charging door opens to in the drawing, before the part's turn.</summary>
  protected abstract BlockFacing DrawnDoorFace { get; }

  /// <summary>The world face the charging door opens to: <see cref="DrawnDoorFace"/> at this block's turn.</summary>
  public BlockFacing DoorFace =>
    ExOrientation.RotateFacing(DrawnDoorFace, StructureAngle);

  /// <summary>The code path of the hearth part the top stands on without its side segment, for example
  /// <c>furnace-coldblasthearth</c>.</summary>
  protected abstract string HearthPath { get; }

  /// <summary>The offset from the hearth's principal to this part's principal when the top stands north-turned. The
  /// top turns freely about the throat above the hearth's principal: turned to a side, its principal stands at this
  /// offset turned to that side.</summary>
  protected abstract Vec3i HearthToTop { get; }

  #region Frame

  /// <summary>The part's own cells of the course holding <paramref name="cell"/>, when the part's principal stands
  /// at <paramref name="principal"/>.</summary>
  /// <param name="principal">The principal cell, in world coordinates.</param>
  /// <param name="cell">A cell of the part, in world coordinates.</param>
  /// <returns>World positions; empty where the part has no course, as here.</returns>
  protected internal virtual IReadOnlyList<BlockPos> CourseCells(
    BlockPos principal,
    BlockPos cell
  ) => [];

  /// <summary>Whether the course of <paramref name="part"/> holding <paramref name="cell"/> takes
  /// <paramref name="iron"/>, and what it costs; changes nothing.</summary>
  /// <returns>The answer; a refusal here.</returns>
  protected internal virtual CourseAnswer Takes(
    BlockEntityTunnelDoor part,
    BlockPos cell,
    CourseIron iron
  ) => new(ItemBand.NothingToBandCode);

  /// <summary>The filler cells a part standing from an older footprint claims, at their world positions. Each is a
  /// cell of the block's declared footprint.</summary>
  /// <returns>The cells; empty when there is none to claim, as here.</returns>
  protected internal virtual IReadOnlyList<FillerCell> FurtherCells(
    BlockEntityTunnelDoor part
  ) => [];

  /// <summary>The mesh the chunk draws for <paramref name="part"/> beyond its construction stages. Asked on the
  /// tesselation thread.</summary>
  /// <param name="tesselator">The tesselator of the calling thread.</param>
  /// <returns>The mesh at the principal's cell; null for none, as here.</returns>
  protected internal virtual MeshData? ExtraMesh(
    BlockEntityTunnelDoor part,
    ITesselatorAPI tesselator
  ) => null;

  /// <summary>The code of the cap item a capped part gives back when it is broken.</summary>
  /// <returns>The code with its domain; null for a part that takes no cap, as here.</returns>
  protected internal virtual string? CapCode => null;

  /// <summary>The cells over the chimney as drawn that further courses and the cap take, at their world
  /// positions.</summary>
  /// <param name="part">The part asked.</param>
  /// <param name="courses">Further courses, from 0; a cell's boxes follow whether it is of the topmost.</param>
  /// <param name="capped">Whether the cap's cells are given too.</param>
  /// <returns>The courses' cells from the lowest up, the cap's after them and its one over the mouth last;
  /// empty for a part whose chimney takes neither, as here.</returns>
  protected internal virtual IReadOnlyList<FillerCell> StackCells(
    BlockEntityTunnelDoor part,
    int courses,
    bool capped
  ) => [];

  /// <summary>The cells a capped part holds for its cap, at their world positions, the one over the mouth
  /// last.</summary>
  /// <returns>The cells; empty for a part that takes no cap.</returns>
  internal IReadOnlyList<FillerCell> CapCells(BlockEntityTunnelDoor part) =>
    [
      .. StackCells(part, part.ChimneyCourses, true)
        .Skip(StackCells(part, part.ChimneyCourses, false).Count),
    ];

  /// <summary>The cell over the mouth that a capped part holds for its cap, at its world position.</summary>
  /// <returns>The cell; null for a part that takes no cap.</returns>
  internal FillerCell? CapCell(BlockEntityTunnelDoor part) =>
    CapCells(part) is [.., var cap] ? cap : null;

  /// <summary>Whether <paramref name="part"/> takes a further chimney course with <paramref name="iron"/>, and what
  /// the course costs besides the iron; changes nothing.</summary>
  /// <param name="part">The part asked.</param>
  /// <param name="iron">The iron the course is bound with.</param>
  /// <param name="player">The player asking, whose land claims bind; null asks none.</param>
  /// <returns>The answer; a refusal here.</returns>
  protected internal virtual CourseAnswer TakesCourse(
    BlockEntityTunnelDoor part,
    CourseIron iron,
    IPlayer? player
  ) => new(ItemBand.NothingToBandCode);

  /// <summary>What one further chimney course of <paramref name="part"/> gives back, its iron included.</summary>
  /// <returns>Item codes with their domain and how many of each; empty where there is no such course, as
  /// here.</returns>
  protected internal virtual IReadOnlyList<(
    string Code,
    int Count
  )> CourseReturns(BlockEntityTunnelDoor part) => [];

  /// <summary>Whether <paramref name="cell"/> is one of the head of <paramref name="part"/>, where the cap and the
  /// further courses go on and come off.</summary>
  /// <param name="cell">A cell of the part, in world coordinates.</param>
  /// <returns>False for a part that takes no cap, as here.</returns>
  protected internal virtual bool IsHead(
    BlockEntityTunnelDoor part,
    BlockPos cell
  ) => false;

  /// <summary>The state of a control whose boxes follow the finish of a course of <paramref name="part"/>.</summary>
  /// <param name="part">The part asked.</param>
  /// <param name="controlId">The control's id in the block's layout.</param>
  /// <returns>Null for an id no course answers; every id, as here.</returns>
  protected internal virtual ControlState? CourseState(
    BlockEntityTunnelDoor part,
    string controlId
  ) => null;

  /// <summary>The shape's element names <paramref name="part"/> does not draw now, see
  /// <see cref="MotionSetup.Hidden"/>.</summary>
  /// <returns>The names; empty when all are drawn, as here.</returns>
  protected internal virtual string[] HiddenGroups(
    BlockEntityTunnelDoor part
  ) => [];

  /// <summary>The tree key and the item code of the brick that tell a part saved before its brick kind was
  /// recorded.</summary>
  /// <returns>The pair; null where no such part exists, as here.</returns>
  protected internal virtual (string Key, string Code)? OldBrick => null;

  /// <summary>The iron a set bit of the part's saved masks stands for.</summary>
  /// <param name="course">Courses above the principal, from 0.</param>
  /// <param name="hooped">True for the hoop mask, false for the band mask.</param>
  /// <returns><see cref="CourseIron.None"/> where the course takes no iron of that sort, as here.</returns>
  protected internal virtual CourseIron IronReturns(int course, bool hooped) =>
    CourseIron.None;

  /// <summary>Why the crowbar may not take the iron off the course of <paramref name="part"/> holding
  /// <paramref name="cell"/>.</summary>
  /// <returns>The refusal code, resolved through <c>placefailure-</c>; null when it may, as here.</returns>
  protected internal virtual string? KeepsIron(
    BlockEntityTunnelDoor part,
    BlockPos cell
  ) => null;

  /// <summary>What the crowbar gives back for the course of <paramref name="part"/> holding
  /// <paramref name="cell"/> besides its iron, see <see cref="ICourseIron.Returns"/>.</summary>
  /// <returns>Empty where the course cost nothing but its iron, as here.</returns>
  protected internal virtual IReadOnlyList<(string Code, int Count)> Returns(
    BlockEntityTunnelDoor part,
    BlockPos cell
  ) => [];

  /// <summary>The block info line naming the courses of <paramref name="part"/> that still want an iron.</summary>
  /// <returns>The line, localised; null where there is nothing to name, as here.</returns>
  protected internal virtual string? IronInfo(BlockEntityTunnelDoor part) =>
    null;

  /// <summary>The courses the part keeps a lining on, turned as the part stands.</summary>
  /// <returns>The row; one of no course where the part takes no lining, as here.</returns>
  internal virtual LiningFurnace Lining => LiningFurnace.None;

  #endregion

  #region Placement

  /// <summary>Over a hearth, aimed at the door cell of a side, the top with its door to that side; else the top
  /// with its door to the player.</summary>
  public override Block? PlacedBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (Throat(world, blockSel.Position) is { } throat)
      foreach (string side in Sides) {
        BlockPos door = DoorCell(throat, side);
        if (door.X == blockSel.Position.X && door.Z == blockSel.Position.Z)
          return world.BlockAccessor.GetBlock(CodeWithVariant("side", side));
      }
    return base.PlacedBlock(world, byPlayer, blockSel);
  }

  /// <summary>Over a hearth the door cell of <paramref name="stand"/>'s side, so the throat of the hearth is under
  /// the part's middle; elsewhere the aimed cell.</summary>
  public override BlockPos PlacingCell(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) =>
    Throat(world, placing.Position) is { } throat
      ? DoorCell(throat, stand.Variant["side"])
      : placing.Position.Copy();

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  private BlockPos DoorCell(BlockPos throat, string side) {
    Vec3i off = ExOrientation.RotateOffset(
      HearthToTop.X,
      0,
      HearthToTop.Z,
      ExOrientation.AngleFromSide(side)
    );
    return throat.AddCopy(off.X, 0, off.Z);
  }

  // The cell the part's middle takes over a hearth, where the aimed cell is one of the 3x3 round it or the mouth
  // of the shaft one course below it.
  private BlockPos? Throat(IWorldAccessor world, BlockPos aimed) {
    for (int dx = -1; dx <= 1; dx++)
      for (int dz = -1; dz <= 1; dz++)
        if (OverHearth(world, aimed.AddCopy(dx, 0, dz)))
          return aimed.AddCopy(dx, 0, dz);
    return OverHearth(world, aimed.UpCopy()) ? aimed.UpCopy() : null;
  }

  private bool OverHearth(IWorldAccessor world, BlockPos throat) {
    AssetLocation code = world
      .BlockAccessor.GetBlock(throat.DownCopy(HearthToTop.Y))
      .Code;
    return code.Domain == Code.Domain && code.Path.StartsWith($"{HearthPath}-");
  }

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  /// <summary>A shaft top answering its clicks through one pipeline.</summary>
  protected BlockShaftTop() =>
    _clicks = new ClickPipeline()
      .Before("cap", CapClick.Set)
      .Before("uncap", CapClick.Start)
      .Before("course", HeldPress.Once(CourseClick.Raise))
      .Before("band", HeldPress.Once(PartIronClick.Iron))
      .Before("unhoop", PartIronClick.Unhoop)
      .Controls(
        new ControlRouter()
          .Verb(TunnelDoorVerbs.DoorControl, TunnelDoorVerbs.Door)
          .Body(TunnelDoorVerbs.Brick)
      )
      .TakesBlocks();

  /// <summary>A held cap, band or hoop and the crowbar on the head, a held band or hoop and the crowbar on a course, then the shutter and the brick of a built top, a held
  /// block included; until it is built, the construction.</summary>
  public ClickPipeline Clicks => _clicks;

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    CrowbarHold.IsHeldBy(byPlayer)
      ? BrickUnhoop.Step(secondsUsed, world, byPlayer, blockSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (CrowbarHold.IsHeldBy(byPlayer))
      BrickUnhoop.Stop(secondsUsed, world, byPlayer, blockSel);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  private static bool Building(
    IWorldAccessor world,
    BlockSelection principalSel
  ) =>
    world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is BlockEntityTunnelDoor { IsConstructed: false };

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    CrowbarHold.IsHeldBy(byPlayer)
      ? CapClick.Fitted(world, principalSel.Position, clickedCell) != null
        ? CrowbarHold.Holding(secondsUsed, byPlayer)
        : BrickUnhoop.Step(
          secondsUsed,
          world,
          byPlayer,
          PartIronClick.CellSel(principalSel, clickedCell)
        )
      : Building(world, principalSel)
        && base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (
      CrowbarHold.IsHeldBy(byPlayer)
      && CapClick.Fitted(world, principalSel.Position, clickedCell) is { } part
    )
      CapClick.Stop(
        secondsUsed,
        world,
        byPlayer,
        part,
        PartIronClick.CellSel(principalSel, clickedCell)
      );
    else if (CrowbarHold.IsHeldBy(byPlayer))
      BrickUnhoop.Stop(
        secondsUsed,
        world,
        byPlayer,
        PartIronClick.CellSel(principalSel, clickedCell)
      );
    else if (Building(world, principalSel))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => Help(world, principalSel, forPlayer, clickedCell);

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) => Help(world, selection, forPlayer);

  // What each furnace kind charges, one stack per registered item; resolved once per kind.
  private readonly Dictionary<System.Type, ItemStack[]> _chargeStacks = [];

  /// <summary>The next stage's materials while the part is unfinished; once built, the shutter's
  /// verbs where the player looks, the charge's elsewhere on the door cell.</summary>
  private WorldInteraction[] Help(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer? player,
    BlockPos? clickedCell = null
  ) {
    BlockPos principal = selection.Position;
    if (
      world.BlockAccessor.GetBlockEntity(principal)
      is not BlockEntityTunnelDoor be
    )
      return [];
    if (!be.IsConstructed)
      return be.ConstructionHelp ?? [];

    ControlHit hit = ControlHit.Of(this, be, selection);
    List<WorldInteraction> help =
      hit.Id == TunnelDoorVerbs.DoorControl
        ?
        [
          new WorldInteraction
          {
            ActionLangCode = be.IsOpen
              ? IiexLang.ChargedoorHelpShut
              : IiexLang.ChargedoorHelpOpen,
            MouseButton = EnumMouseButton.Right,
          },
          .. be.InteractionHelp(world, _chargeStacks).Where(_ => be.IsOpen),
        ]
        : [];

    help.AddRange(BrickUnhoop.Help(world, clickedCell ?? selection.Position));
    help.AddRange(
      CapClick.Help(world, principal, clickedCell ?? selection.Position, player)
    );
    help.AddRange(
      CourseClick.Help(
        world,
        principal,
        clickedCell ?? selection.Position,
        player
      )
    );
    if (be.ResolveOwningAnchor() is { StructureComplete: false })
      help.AddRange(BlockBehaviorMultiblockStructure.ProjectionHelp(this));
    return [.. help];
  }

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new(
        DoorHandbookKey,
        [
          new()
          {
            ActionLangCode = IiexLang.ChargedoorHelpOpen,
            MouseButton = EnumMouseButton.Right,
          },
          new()
          {
            ActionLangCode = IiexLang.ChargedoorHelpShut,
            MouseButton = EnumMouseButton.Right,
          },
        ]
      ),
    ];

  #endregion
}
