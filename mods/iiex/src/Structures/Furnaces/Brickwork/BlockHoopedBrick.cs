using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// A brick of the hooped family, with no block entity. Its kind and side follow its place in an
/// <see cref="ICourseRingOwner"/>'s ring, else the hooped and banded bricks beside it; the lined kind stays
/// as placed, a stepped or tapered one too outside a ring. It drops the plain brick it is made of, the lined kind a tier 1 refractory brick too.
/// </summary>
[BlockRegister]
public class BlockHoopedBrick : Block, ICrowbarVerb, IClickPipelineHost {
  private static readonly (BlockFacing Face, string Side)[] Faces =
  [
    (BlockFacing.NORTH, "n"),
    (BlockFacing.WEST, "w"),
    (BlockFacing.SOUTH, "s"),
    (BlockFacing.EAST, "e"),
  ];

  /// <summary>The kind of this block, an element of <see cref="HoopedBrick.Kinds"/> or <see cref="HoopedBrick.LinedKinds"/>.</summary>
  public string Kind => Code.Path.Split('-')[1];

  /// <summary>The brick of this block, an element of <see cref="HoopedBrick.Bricks"/>.</summary>
  public string Brick => Code.Path.Split('-')[2];

  private readonly ConcurrentDictionary<
    (MeshData Source, int Sides),
    MeshData
  > _corners = new();

  /// <summary>Closes the lining at a corner of its course, see <see cref="LiningCornerMesh.Draw"/>, and draws the
  /// ledges of a lined brick, see <see cref="LiningLedgeMesh"/>.</summary>
  public override void OnJsonTesselation(
    ref MeshData sourceMesh,
    ref int[] lightRgbsByCorner,
    BlockPos pos,
    Block[] chunkExtBlocks,
    int extIndex3d
  ) {
    base.OnJsonTesselation(
      ref sourceMesh,
      ref lightRgbsByCorner,
      pos,
      chunkExtBlocks,
      extIndex3d
    );
    if (Kind != HoopedBrick.LinedFace)
      LiningCornerMesh.Draw(
        api,
        Brick,
        ref sourceMesh,
        pos,
        chunkExtBlocks,
        extIndex3d,
        _corners
      );
    else
      LiningLedgeMesh.Draw(
        api,
        ref sourceMesh,
        BandedBrick.LiningSides(Kind, Code.Path.Split('-')[3]),
        chunkExtBlocks,
        extIndex3d,
        _corners
      );
  }

  /// <summary>The kind and side a cell at <paramref name="pos"/> takes from the hooped and banded bricks beside it in its plane.</summary>
  /// <param name="thin">Whether the cell holds a thin-stack brick.</param>
  /// <param name="inside">The bounding rectangle of the course the cell belongs to; a face toward a cell in it is never hooped. Null when the course is wider than <see cref="BrickCourse.Reach"/>.</param>
  /// <returns>The picked kind and side letter; a plain kind when no hooped shape fits the cell's open faces, a face being open when its neighbour lies outside <paramref name="inside"/> and is neither a hooped nor a banded brick.</returns>
  public static (string Kind, string Side) Pick(
    IBlockAccessor blocks,
    BlockPos pos,
    bool thin,
    CourseRect? inside = null
  ) {
    List<string> open = [];
    foreach ((BlockFacing face, string side) in Faces)
      if (IsOpen(blocks, pos.AddCopy(face), inside))
        open.Add(side);
    return HoopedBrick.Look(open, thin);
  }

  /// <summary>Whether a face toward <paramref name="neighbour"/> is open for a hoop, see <see cref="Pick"/>.</summary>
  internal static bool IsOpen(
    IBlockAccessor blocks,
    BlockPos neighbour,
    CourseRect? inside
  ) =>
    !(inside?.Contains(neighbour) ?? false)
    && blocks.GetBlock(neighbour) is not (BlockHoopedBrick or BlockBandedBrick);

  /// <summary>The bounding rectangle of the course of hooped and banded bricks holding <paramref name="pos"/>, or null when the course is wider than <see cref="BrickCourse.Reach"/>.</summary>
  internal static CourseRect? CourseAt(IBlockAccessor blocks, BlockPos pos) {
    List<BlockPos>? course = CourseOf(
      blocks,
      pos,
      p =>
        blocks.GetBlock(p) is BlockHoopedBrick or BlockBandedBrick
        && CourseRing.Owned(blocks, p) == null
    );
    return course == null || course.Count == 0
      ? null
      : new CourseRect(
        course.Min(p => p.X),
        course.Min(p => p.Z),
        course.Max(p => p.X),
        course.Max(p => p.Z)
      );
  }

  /// <summary>The connected course holding <paramref name="start"/>: the cells <paramref name="brick"/> accepts and the fitting cells (<see cref="IsFittingCell"/>) between them. A door or door filler outside the bounding rectangle of the course's other cells belongs to another part of the structure and is left out.</summary>
  /// <param name="brick">Whether the cell at a position is a brick of the course.</param>
  /// <param name="foreign">Whether the cell at a position belongs to another course, fitting cells included; null for none.</param>
  /// <returns>The cells; empty when <paramref name="start"/> is no member; null when the course is wider than <see cref="BrickCourse.Reach"/>.</returns>
  internal static List<BlockPos>? CourseOf(
    IBlockAccessor blocks,
    BlockPos start,
    System.Func<BlockPos, bool> brick,
    System.Func<BlockPos, bool>? foreign = null
  ) {
    bool Member(BlockPos p) =>
      (brick(p) || IsFittingCell(blocks, p)) && foreign?.Invoke(p) != true;
    List<BlockPos>? course = BrickCourse.Find(start, Member);
    if (course == null)
      return null;
    List<BlockPos> solid = [.. course.Where(p => !IsFittingPart(blocks, p))];
    if (solid.Count == 0 || solid.Count == course.Count)
      return course;
    CourseRect box = new(
      solid.Min(p => p.X),
      solid.Min(p => p.Z),
      solid.Max(p => p.X),
      solid.Max(p => p.Z)
    );
    return BrickCourse.Find(
      start,
      p => Member(p) && (box.Contains(p) || !IsFittingPart(blocks, p))
    );
  }

  private static bool IsFittingPart(IBlockAccessor blocks, BlockPos pos) =>
    blocks.GetBlock(pos) is BlockChargeDoor
    || (
      blocks.GetBlock(pos) is BlockStructureFiller && IsDoorCell(blocks, pos)
    );

  /// <summary>Whether the cell at <paramref name="pos"/> is a fitting set in a course: a door cell (<see cref="IsDoorCell"/>), a cell of a part whose course iron joins the bricks (<see cref="CourseIrons.JoinsBricks"/>) or a pipe passthrough. A hoop leaves such a cell as it is and a course passes through it.</summary>
  internal static bool IsFittingCell(IBlockAccessor blocks, BlockPos pos) =>
    IsDoorCell(blocks, pos)
    || blocks.GetBlock(pos) is BlockPipePassthrough
    || CourseIrons.JoinsBricks(blocks, pos);

  /// <summary>Whether the cell at <paramref name="pos"/> belongs to a structure's door or its banded ring: the door block, a filler whose principal is a door, or a banded corner made for a door's side. A hoop leaves such a cell as it is and a course's outline may hold it.</summary>
  internal static bool IsDoorCell(IBlockAccessor blocks, BlockPos pos) =>
    blocks.GetBlock(pos) switch {
      BlockChargeDoor => true,
      BlockBandedBrick {
        Kind: BandedBrick.CornerLeft or BandedBrick.CornerRight,
      } => true,
      BlockStructureFiller => blocks.GetBlockEntity(pos)
        is BlockEntityStructureFiller { Principal: { } principal }
        && blocks.GetBlock(principal) is BlockChargeDoor,
      _ => false,
    };

  /// <summary>The brick of the hooped or plain brick at <paramref name="pos"/>, or null.</summary>
  internal static string? BrickAt(IBlockAccessor blocks, BlockPos pos) =>
    blocks.GetBlock(pos) is BlockHoopedBrick hooped
      ? hooped.Brick
      : HoopedBrick.BrickOf(BandedBrick.VanillaPath(blocks.GetBlock(pos)));

  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ItemStack? byItemStack = null
  ) {
    base.OnBlockPlaced(world, blockPos, byItemStack);
    SettleCourse(world, blockPos);
  }

  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    Settle(world, pos);
    if (Kind == HoopedBrick.LinedFace)
      LiningAct.CloseCorner(world, neibpos);
  }

  private static void SettleCourse(IWorldAccessor world, BlockPos pos) {
    IBlockAccessor blocks = world.BlockAccessor;
    List<BlockPos>? course = CourseOf(
      blocks,
      pos,
      p => blocks.GetBlock(p) is BlockHoopedBrick or BlockBandedBrick
    );
    foreach (BlockPos at in course ?? [pos])
      if (blocks.GetBlock(at) is BlockHoopedBrick brick)
        brick.Settle(world, at);
  }

  /// <summary>Exchanges this block for the brick of the kind and side its place in an owner's ring gives, else its neighbours pick; server only.</summary>
  internal void Settle(IWorldAccessor world, BlockPos pos) {
    bool joint = HoopedBrick.JoinKinds.Contains(Kind);
    if (
      world.Side != EnumAppSide.Server
      || !(joint || HoopedBrick.IsPicked(Kind))
    )
      return;
    bool thin = HoopedBrick.IsThin(Kind);
    CourseRing? ring = CourseRing.Owned(world.BlockAccessor, pos);
    if (ring == null ? joint : thin && CourseJoins.Draw(world, pos))
      return;
    (string kind, string side) =
      ring?.Wears(pos, thin)
      ?? Pick(
        world.BlockAccessor,
        pos,
        thin,
        CourseAt(world.BlockAccessor, pos)
      );
    Block? next = world.GetBlock(
      new AssetLocation(HoopedBrick.Code(kind, Brick, side))
    );
    if (next == null || next.BlockId == BlockId)
      return;
    world.BlockAccessor.ExchangeBlock(next.BlockId, pos);
    world.BlockAccessor.MarkBlockDirty(pos);
  }

  private static readonly ClickPipeline BrickClicks =
    new ClickPipeline().Before("unhoop", Unhoop);

  /// <summary>A crowbar held on the brick starts the unhoop hold, see <see cref="BrickUnhoop"/>; any other use is
  /// the behaviours'.</summary>
  public ClickPipeline Clicks => BrickClicks;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private static ClickAnswer Unhoop(StructureClick click) =>
    BrickUnhoop.Start(click.World, click.Player, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>Continues the crowbar hold; any other use is the base's.</summary>
  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    CrowbarHold.IsHeldBy(byPlayer)
      ? BrickUnhoop.Step(secondsUsed, world, byPlayer, blockSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  /// <summary>Ends the crowbar hold, turning the course back and returning the hoop; any other use is the base's.</summary>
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

  /// <summary>Whether the crowbar would turn the course back.</summary>
  public bool CrowbarActs(IBlockAccessor blocks, BlockPos pos) =>
    BrickUnhoop.Cells(blocks, pos).Count > 0;

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      .. BrickUnhoop.Help(world, selection.Position),
    ];

  /// <summary>The plain brick this block is made of; with it, for the lined kind, one tier 1 refractory brick.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    Kind == HoopedBrick.LinedFace
      ? [BaseStack(world), BlockBandedBrick.LiningDrop(world, 1)]
      : [BaseStack(world)];

  /// <summary>Breaks the brick; its course keeps one iron or drops it, see <see cref="PaidIron"/>.</summary>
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
      () => base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier)
    );

  /// <summary>Takes the brick in a blast; its course keeps one iron or drops it on the next tick.</summary>
  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    string ignitedByPlayerUid
  ) {
    PaidIron.Explode(world, pos);
    base.OnBlockExploded(
      world,
      pos,
      explosionCenter,
      blastType,
      ignitedByPlayerUid
    );
  }

  /// <summary>The first stack of <see cref="GetDrops"/>.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    BaseStack(world);

  /// <summary>The hooped brick's own name, not that of the stack <see cref="OnPickBlock"/> hands out.</summary>
  public override string GetPlacedBlockName(
    IWorldAccessor world,
    BlockPos pos
  ) => new ItemStack(this).GetName();

  private ItemStack BaseStack(IWorldAccessor world) =>
    new(world.GetBlock(new AssetLocation(BandedBrick.PlacedCode(Brick))));
}
