using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// A brick of the banded family, with no block entity. Its kind and side follow its place in an
/// <see cref="ICourseRingOwner"/>'s ring, else its open faces; door corners and lined kinds stay as placed,
/// thin kinds too outside a ring. It drops its plain brick, a door corner itself, a lined kind its lining too.
/// </summary>
[BlockRegister]
public partial class BlockBandedBrick : Block, ICrowbarVerb, IClickPipelineHost {
  private static readonly (BlockFacing Face, string Side)[] Faces =
  [
    (BlockFacing.NORTH, "n"),
    (BlockFacing.WEST, "w"),
    (BlockFacing.SOUTH, "s"),
    (BlockFacing.EAST, "e"),
  ];

  /// <summary>The kind of this block: <c>face</c>, <c>plain</c> and the rest of <see cref="BandedBrick"/>'s names.</summary>
  public string Kind => Code.Path.Split('-')[1];

  /// <summary>The brick of this block, an element of <see cref="BandedBrick.Bricks"/>.</summary>
  public string Brick => Code.Path.Split('-')[2];

  /// <summary>The kind and side a cell at <paramref name="pos"/> takes from its neighbours.</summary>
  /// <param name="inside">The rectangle of the course the cell belongs to; a face toward a cell in it is never open. Null when the course is no rectangle.</param>
  /// <returns>The picked kind and side letter, as <see cref="BandedBrick.Look"/>.</returns>
  public static (string Kind, string Side) Pick(
    IBlockAccessor blocks,
    BlockPos pos,
    CourseRect? inside = null
  ) {
    List<string> open = [];
    foreach ((BlockFacing face, string side) in Faces)
      if (IsOpen(blocks, pos, face, inside))
        open.Add(side);
    return BandedBrick.Look(open);
  }

  /// <summary>Whether <paramref name="face"/> of the brick at <paramref name="pos"/> is open to the outside: the neighbour on it lies outside <paramref name="inside"/> and holds no block solid on its side toward the brick. Blocks further out never close it.</summary>
  internal static bool IsOpen(
    IBlockAccessor blocks,
    BlockPos pos,
    BlockFacing face,
    CourseRect? inside = null
  ) =>
    !(inside?.Contains(pos.AddCopy(face)) ?? false)
    && IsClear(blocks, pos, face);

  /// <summary>The rectangle of the course of banded and hooped bricks holding <paramref name="pos"/>, or null when it is no rectangle.</summary>
  internal static CourseRect? CourseAt(IBlockAccessor blocks, BlockPos pos) =>
    BrickCourse.RectOf(
      pos,
      p =>
        blocks.GetBlock(p) is BlockBandedBrick or BlockHoopedBrick
        && CourseRing.Owned(blocks, p) == null
    );

  private static bool IsClear(
    IBlockAccessor blocks,
    BlockPos pos,
    BlockFacing face
  ) => IsClear(blocks.GetBlock(pos.AddCopy(face)), face);

  // Whether a block on the face side of a brick leaves that face of it open.
  private static bool IsClear(Block neighbour, BlockFacing face) =>
    neighbour.BlockId == 0 || !neighbour.SideSolid[face.Opposite.Index];

  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ItemStack? byItemStack = null
  ) {
    base.OnBlockPlaced(world, blockPos, byItemStack);
    Settle(world, blockPos);
  }

  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    Settle(world, pos);
    if (BandedBrick.IsLined(Kind))
      LiningAct.CloseCorner(world, neibpos);
  }

  /// <summary>Exchanges this block for the brick of the kind and side its place in an owner's ring gives, else its neighbours pick; server only. A plain brick on a lining corner stays plain.</summary>
  internal void Settle(IWorldAccessor world, BlockPos pos) {
    bool thin = Kind is BandedBrick.Thin or BandedBrick.ThinCorner;
    if (
      world.Side != EnumAppSide.Server
      || !(thin || BandedBrick.IsPicked(Kind))
      // The trowel's plain brick on a lining corner takes no band.
      || Kind == BandedBrick.Plain
        && LiningCourse.CornerAt(world.Side, pos) != null
    )
      return;
    CourseRing? ring = CourseRing.Owned(world.BlockAccessor, pos);
    if (ring == null && thin)
      return;
    (string kind, string side) =
      ring?.Wears(pos, thin)
      ?? Pick(world.BlockAccessor, pos, CourseAt(world.BlockAccessor, pos));
    Block? next = world.GetBlock(
      new AssetLocation(BandedBrick.Code(kind, Brick, side))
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

  /// <summary>Ends the crowbar hold, turning the course back and returning the band; any other use is the base's.</summary>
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

  /// <summary>The plain brick this block is made of, or the door corner itself, facing north; with it, for a lined kind, three tier 1 refractory bricks for <see cref="BandedBrick.LinedCorner"/> and one for the others.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    BandedBrick.IsLined(Kind)
      ?
      [
        BaseStack(world),
        LiningDrop(world, Kind == BandedBrick.LinedCorner ? 3 : 1),
      ]
      : [BaseStack(world)];

  /// <summary>The first stack of <see cref="GetDrops"/>.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    BaseStack(world);

  /// <summary>The banded brick's own name, not that of the stack <see cref="OnPickBlock"/> hands out.</summary>
  public override string GetPlacedBlockName(
    IWorldAccessor world,
    BlockPos pos
  ) => new ItemStack(this).GetName();

  internal static ItemStack LiningDrop(IWorldAccessor world, int count) =>
    new(
      world.GetItem(new AssetLocation("game:refractorybrick-fired-tier1")),
      count
    );

  /// <summary>One refractory brick for each lined face of the part whose principal stands at
  /// <paramref name="pos"/>.</summary>
  /// <returns>One stack; empty for a part with no course lined and a cell of no <see cref="ILinedPart"/>.</returns>
  internal static ItemStack[] LiningDrops(IWorldAccessor world, BlockPos pos) {
    int faces = world.BlockAccessor.GetBlockEntity(pos) is ILinedPart part
      ? part
        .Lining.Levels.Where(part.IsLined)
        .Sum(y => part.Lining.CellsOf(y).Sum(c => c.Faces))
      : 0;
    return faces > 0 ? [LiningDrop(world, faces)] : [];
  }

  private ItemStack BaseStack(IWorldAccessor world) =>
    new(
      world.GetBlock(
        new AssetLocation(
          Kind is BandedBrick.CornerLeft or BandedBrick.CornerRight
            ? BandedBrick.Code(Kind, Brick, "n")
            : BandedBrick.PlacedCode(Brick)
        )
      )
    );
}
