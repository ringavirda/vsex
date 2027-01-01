using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;

/// <summary>
/// Keeps one iron paid for each course that wears it when bricks or the part round them are set or broken: a course
/// that falls apart keeps its iron on the largest piece, and courses that become one, or are gone, drop what is over. Tunnel doors and the cupola's
/// own courses answer for their iron themselves.
/// </summary>
internal static class PaidIron {
  /// <summary>The cells of one course that hold one kind of iron.</summary>
  internal sealed record Course(CourseIron Iron, List<BlockPos> Cells);

  private sealed class Blast {
    public readonly List<Course> Courses = [];
    public readonly List<(
      Block Block,
      BlockPos At,
      List<BlockPos> Cells
    )> Parts = [];
  }

  private static readonly ConditionalWeakTable<IWorldAccessor, Blast> Blasts =
    new();

  /// <summary>The courses the crowbar would turn back from <paramref name="seeds"/>, each kind of iron apart.</summary>
  internal static List<Course> Read(
    IWorldAccessor world,
    IEnumerable<BlockPos> seeds
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    List<Course> read = [];
    foreach (BlockPos seed in seeds) {
      CourseIron iron = Held(world, seed);
      if (
        iron == CourseIron.None
        || CourseIrons.At(blocks, seed)
          is BlockEntityTunnelDoor
            or BlockEntityCupolaFurnace
        || read.Any(c => c.Iron == iron && c.Cells.Contains(seed))
      )
        continue;
      List<BlockPos> cells =
      [
        .. BrickUnhoop
          .Cells(blocks, seed)
          .Where(p =>
            BrickUnhoop.Worn(blocks, p) == iron
            || iron == CourseIron.Band && BrickUnhoop.IsPlain(blocks, p)
          ),
      ];
      if (cells.Count == 0)
        cells =
          BrickCourse.Find(
            seed,
            p => blocks.GetBlock(p).Id == blocks.GetBlock(seed).Id
          ) ?? [];
      if (cells.Count > 0)
        read.Add(new Course(iron, [.. cells.Select(p => p.Copy())]));
    }
    return read;
  }

  /// <summary>Runs <paramref name="remove"/>, which breaks the block at <paramref name="pos"/>, and settles the courses
  /// round it; on the client it only runs it.</summary>
  /// <param name="byPlayer">Who breaks it, or null; a creative player gets no iron.</param>
  /// <param name="round">Cells of further courses the block holds together.</param>
  /// <param name="stripped">Cells that go bare once the block is gone.</param>
  internal static void Break(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    Action remove,
    IEnumerable<BlockPos>? round = null,
    IEnumerable<BlockPos>? stripped = null
  ) {
    if (world.Side != EnumAppSide.Server) {
      remove();
      return;
    }
    BlockPos at = pos.Copy();
    Block block = world.BlockAccessor.GetBlock(at);
    List<BlockPos> bare = [.. stripped ?? []];
    List<Course> before = Around(world, at, [.. round ?? [], .. bare]);
    if (Blasts.TryGetValue(world, out Blast? blast))
      before.RemoveAll(c => IsIn(blast, c));
    remove();
    if (BlockBreak.Stands(block, world, at))
      return;
    Strip(world, bare);
    Settle(world, before, at, Drops(byPlayer));
  }

  /// <summary>Runs <paramref name="place"/>, which sets a block at <paramref name="pos"/>, and settles the courses it
  /// joins: they keep one iron and drop the others. On the client it only runs it.</summary>
  /// <param name="byPlayer">Who sets it, or null; a creative player gets no iron.</param>
  /// <param name="place">Returns whether the block was set; nothing is settled when it was not.</param>
  /// <param name="round">Cells of further courses the block holds together.</param>
  /// <returns>What <paramref name="place"/> returned.</returns>
  internal static bool Place(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    Func<bool> place,
    IEnumerable<BlockPos>? round = null
  ) {
    if (world.Side != EnumAppSide.Server)
      return place();
    BlockPos at = pos.Copy();
    List<Course> before = Around(world, at, round ?? []);
    if (!place())
      return false;
    Settle(world, before, at, Drops(byPlayer));
    return true;
  }

  /// <summary>As <see cref="Break"/> for a block a blast takes. The blast writes its cells after every block has
  /// answered, so the courses settle on the next tick; the iron always drops. A block that stands then, as a reinforced
  /// one, leaves its courses as they were.</summary>
  internal static void Explode(
    IWorldAccessor world,
    BlockPos pos,
    IEnumerable<BlockPos>? round = null,
    IEnumerable<BlockPos>? stripped = null
  ) {
    if (world.Side != EnumAppSide.Server)
      return;
    BlockPos at = pos.Copy();
    if (!Blasts.TryGetValue(world, out Blast? blast)) {
      blast = new Blast();
      Blasts.Add(world, blast);
      Blast due = blast;
      world.RegisterCallback(
        _ => {
          Blasts.Remove(world);
          foreach (var part in due.Parts)
            if (!BlockBreak.Stands(part.Block, world, part.At))
              Strip(world, part.Cells);
          Settle(world, due.Courses, at, true);
        },
        0
      );
    }
    List<BlockPos> bare = [.. stripped ?? []];
    blast.Courses.AddRange(
      Around(world, at, [.. round ?? [], .. bare]).Where(c => !IsIn(blast, c))
    );
    if (bare.Count > 0)
      blast.Parts.Add((world.BlockAccessor.GetBlock(at), at, bare));
  }

  /// <summary>Pays for <paramref name="iron"/> laid by <paramref name="lay"/> on the course of <paramref name="cells"/>:
  /// one from <paramref name="slot"/>, or none when the course wears that iron already, and what two paid courses it
  /// joins have too many drops at <paramref name="pos"/>. A course that covered bricks would leave in pieces takes the
  /// banded plain brick there.</summary>
  /// <param name="free">Nothing is taken and nothing drops.</param>
  internal static void Lay(
    IWorldAccessor world,
    ItemSlot slot,
    BlockPos pos,
    CourseIron iron,
    IReadOnlyCollection<BlockPos> cells,
    bool free,
    Action lay
  ) {
    int Count() => Read(world, cells).Count(c => c.Iron == iron);
    int before = Count();
    lay();
    int owed = CourseIrons.At(world.BlockAccessor, pos)
      is BlockEntityTunnelDoor
        or BlockEntityCupolaFurnace
      ? 1
      : Count() - before;
    if (owed > 1 && iron == CourseIron.Band) {
      foreach (BlockPos at in cells)
        Cover(world, at);
      owed = Count() - before;
    }
    if (free)
      return;
    if (owed > 0)
      slot.TakeOut(1);
    Drop(world, iron, -owed, pos);
  }

  private static void Cover(IWorldAccessor world, BlockPos at) {
    IBlockAccessor blocks = world.BlockAccessor;
    if (
      blocks.GetBlock(at) is not (BlockBandedBrick or BlockHoopedBrick)
      && BandedBrick.BrickOf(BandedBrick.VanillaPath(blocks.GetBlock(at)))
        is { } brick
      && world.GetBlock(
        new AssetLocation(BandedBrick.Code(BandedBrick.Plain, brick, "n"))
      )
        is { } plain
    ) {
      blocks.ExchangeBlock(plain.BlockId, at);
      blocks.MarkBlockDirty(at);
    }
  }

  /// <summary>Drops <paramref name="count"/> of <paramref name="iron"/> at <paramref name="at"/>.</summary>
  internal static void Drop(
    IWorldAccessor world,
    CourseIron iron,
    int count,
    BlockPos at
  ) {
    if (
      count > 0
      && world.GetItem(new AssetLocation(CourseIrons.ItemCode(iron)!))
        is { } item
    )
      world.SpawnItemEntity(new ItemStack(item, count), at);
  }

  private static bool IsIn(Blast blast, Course course) =>
    blast.Courses.Any(c =>
      c.Iron == course.Iron && c.Cells.Any(course.Cells.Contains)
    );

  // A plain banded brick holds the band of the course it stands in, and none where no cell of that course wears one.
  private static CourseIron Held(IWorldAccessor world, BlockPos pos) =>
    BrickUnhoop.IsPlain(world.BlockAccessor, pos)
    && BrickUnhoop.WearsBand(world.BlockAccessor, pos)
      ? CourseIron.Band
      : BrickUnhoop.Worn(world.BlockAccessor, pos);

  // The course of the block and of the cells beside it, and every other iron worn in them.
  internal static List<Course> Around(
    IWorldAccessor world,
    BlockPos pos,
    IEnumerable<BlockPos> round
  ) =>
    Read(
      world,
      [
        .. BlockFacing
          .HORIZONTALS.Select(f => pos.AddCopy(f))
          .Append(pos)
          .Concat(round)
          .SelectMany(p =>
            (IEnumerable<BlockPos>)
              [p, .. BrickUnhoop.Cells(world.BlockAccessor, p)]
          )
          .Distinct(),
      ]
    );

  private static void Strip(IWorldAccessor world, List<BlockPos> cells) {
    List<BlockPos> bared = [];
    HashSet<BlockPos> held =
    [
      .. cells.Where(p => Held(world, p) != CourseIron.None),
    ];
    foreach (BlockPos at in cells)
      if (CourseIrons.At(world.BlockAccessor, at) is { } part) {
        if (part.IronAt(at) == CourseIron.None)
          continue;
        part.Set(at, CourseIron.None);
        bared.Add(at);
      } else if (held.Contains(at) && BrickUnhoop.Bare(world, at))
        bared.Add(at);
    foreach (BlockPos at in bared)
      world.BlockAccessor.TriggerNeighbourBlockUpdate(at);
  }

  /// <summary>Whether what <paramref name="player"/> breaks drops: anyone but a player in creative mode, null included.</summary>
  internal static bool Drops(IPlayer? player) =>
    player?.WorldData.CurrentGameMode != EnumGameMode.Creative;

  /// <summary>Settles the courses read before a break against what stands now: pieces beyond the irons paid go bare, the
  /// smallest first, and irons with no course left drop at <paramref name="at"/> when <paramref name="drops"/>.</summary>
  internal static void Settle(
    IWorldAccessor world,
    List<Course> before,
    BlockPos at,
    bool drops
  ) {
    // A brick the break opened takes its strap before the pieces are read: a piece with no strap holds no band.
    foreach (
      BlockPos cell in before
        .Where(c => c.Iron == CourseIron.Band)
        .SelectMany(c => c.Cells)
    )
      if (
        world.BlockAccessor.GetBlock(cell) is BlockBandedBrick {
          Kind: BandedBrick.Plain
        } plain
      )
        plain.Settle(world, cell, paid: true);
    foreach (IGrouping<CourseIron, Course> kind in before.GroupBy(c => c.Iron)) {
      List<Course> were = [.. kind];
      List<Course> left =
      [
        .. Read(world, were.SelectMany(c => c.Cells))
          .Where(c => c.Iron == kind.Key)
          .OrderByDescending(c => c.Cells.Count),
      ];
      while (were.Count > 0) {
        List<Course> old = [were[0]];
        List<Course> now = [];
        were.RemoveAt(0);
        for (bool grown = true; grown;) {
          int count = old.Count + now.Count;
          now.AddRange(Take(left, old));
          old.AddRange(Take(were, now));
          grown = old.Count + now.Count > count;
        }
        if (drops)
          Drop(world, kind.Key, old.Count - now.Count, at);
        foreach (
          Course piece in now.OrderByDescending(c => c.Cells.Count)
            .Skip(old.Count)
        )
          Strip(world, piece.Cells);
      }
    }
  }

  // Moves the courses that share a cell with any of the given ones out of the list.
  private static List<Course> Take(List<Course> from, List<Course> touching) {
    List<Course> taken =
    [
      .. from.Where(c => touching.Any(t => t.Cells.Any(c.Cells.Contains))),
    ];
    from.RemoveAll(taken.Contains);
    return taken;
  }
}
