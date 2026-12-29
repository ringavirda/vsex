using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.Supports;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>One support a main shaft cell draws.</summary>
/// <param name="Shape">The shape under <c>mpenergy</c>, drawn in the frame of the shaft at <c>ns</c>.</param>
/// <param name="ExtraRotateY">Degrees the shape is turned about y in that frame before the block's own rotation.</param>
/// <param name="Face">The face of the cell the support stands against, in the world.</param>
/// <param name="Rotation">Degrees about x, y and z the shape is turned in the game's order, replacing the block's own rotation and <paramref name="ExtraRotateY"/>; null to turn it with the block.</param>
internal readonly record struct ShaftSupport(
  string Shape,
  int ExtraRotateY,
  BlockFacing Face,
  (int X, int Y, int Z)? Rotation = null
);

/// <summary>Works out which cells of a run of main shaft draw a support: a wall box beside a solid wall, a pedestal on a solid floor, a hanger under a solid ceiling, none against a face something passes through, and none where a port, a bevel arm or a wall box already carries the cell. A vertical shaft draws wall boxes only. A cell decides once, when it is placed, and keeps the decision until its own support face goes or it is refilled.</summary>
internal static class ShaftSupports {
  /// <summary>Cells in a row, at most, that a settling pass takes in each direction.</summary>
  private const int SegmentReach = 64;

  /// <summary>Cells along the line from a drawing cell, each way, that draw no support.</summary>
  private const int Gap = 2;

  /// <summary>Free cells, at most, in a row between two supported cells of a line.</summary>
  internal const int MaxSpan = 4;

  /// <summary>Free cells, at most, in a row past the last supported cell of a line.</summary>
  internal const int MaxOverhang = 2;

  /// <summary>Carrying points a line needs to stay up: a standing cell is one, a cell a port or bevel arm carries is two.</summary>
  internal const int MinPoints = 1;

  private static readonly ShaftSupport[] HorizontalFrame =
  [
    new("shaftsupportwall", 0, BlockFacing.WEST),
    new("shaftsupportwall", 180, BlockFacing.EAST),
    new("shaftsupportpedestal", 0, BlockFacing.DOWN),
    new("shaftsupporthanger", 0, BlockFacing.UP),
  ];

  private static readonly ShaftSupport[] UpDownFrame =
  [
    new("shaftsupportwall", 0, BlockFacing.NORTH, (90, 0, 90)),
    new("shaftsupportwall", 0, BlockFacing.EAST, (90, 0, 180)),
    new("shaftsupportwall", 0, BlockFacing.SOUTH, (90, 0, 270)),
    new("shaftsupportwall", 0, BlockFacing.WEST, (90, 0, 0)),
  ];

  /// <summary>Whether the neighbour across <paramref name="face"/> of the cell at <paramref name="pos"/> takes a support: its face toward the cell is solid and nothing passes through it.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The cell the support would be drawn in.</param>
  /// <param name="face">The face of that cell the support would stand against.</param>
  internal static bool Wall(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockFacing face
  ) {
    BlockPos beside = pos.AddCopy(face);
    return FillerFaces.Solid(accessor, beside, face.Opposite)
      && !FillerFaces.Passes(accessor, beside, face.Opposite);
  }

  /// <summary>What the cell at <paramref name="pos"/> says to a rule that reads supports cell by cell.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">A position.</param>
  /// <param name="asIf">The block to read at <paramref name="pos"/> instead of the one standing there; null to read the world.</param>
  /// <returns><c>Stands</c>: the cell has a <see cref="Wall"/> to stand against, so it could draw a support, whether or not the run draws one there (a pulley cell never stands). <c>Carried</c>: a port, a bevel arm or a wall box at an end that is not a shaft cell carries it. A cell that is not a main shaft cell answers (false, false).</returns>
  internal static (bool Stands, bool Carried) Cell(
    IBlockAccessor accessor,
    BlockPos pos,
    Block? asIf = null
  ) {
    if (!IsMember(asIf ?? accessor.GetBlock(pos)))
      return (false, false);
    return (
      PickAt(accessor, pos, asIf) != null,
      CarriedByPort(accessor, pos, Joined(accessor, pos, asIf), asIf)
    );
  }

  /// <summary>The carrying points the main shaft cell at <paramref name="pos"/> gives its line.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">A position.</param>
  /// <param name="asIf">The block to read at <paramref name="pos"/> instead of the one standing there; null to read the world.</param>
  /// <returns>2 for a cell <see cref="Cell"/> answers <c>Carried</c>, a port counting as a pair of bearings; 1 for a cell that only <c>Stands</c>; 0 for an unsupported cell and for a cell that is not a main shaft cell.</returns>
  internal static int Points(
    IBlockAccessor accessor,
    BlockPos pos,
    Block? asIf = null
  ) {
    (bool stands, bool carried) = Cell(accessor, pos, asIf);
    return carried ? 2
      : stands ? 1
      : 0;
  }

  /// <summary>Whether the main shaft cell at <paramref name="pos"/> stands or is carried.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">A position.</param>
  /// <returns>True when <see cref="Cell"/> answers <c>Stands</c> or <c>Carried</c>. False for a cell that is not a main shaft cell (air, a wall box, a bevel, any other block) and for a floating shaft cell.</returns>
  internal static bool Supported(
    IBlockAccessor accessor,
    BlockPos pos,
    Block? asIf = null
  ) {
    (bool stands, bool carried) = Cell(accessor, pos, asIf);
    return stands || carried;
  }

  /// <summary>Whether a bevel gear fits the main shaft cell at <paramref name="pos"/>: the cell or a shaft cell joined to it along the shaft is supported.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The cell the gear would be fitted to.</param>
  /// <returns>True when <see cref="Supported"/> holds for the cell or for either neighbour it is joined to; false for a cell that is not a main shaft cell.</returns>
  internal static bool BevelFits(IBlockAccessor accessor, BlockPos pos) =>
    Supported(accessor, pos)
    || Joined(accessor, pos).Any(beside => Supported(accessor, beside));

  /// <summary>Whether <paramref name="length"/> free cells in a row fit between supported cells.</summary>
  /// <param name="length">The cells in the gap, 1 or more.</param>
  /// <param name="supportedSides">How many ends of the gap meet a supported cell: 2 for an interior gap, 1 for an end gap, 0 for a bare line.</param>
  /// <returns>True when a gap of two sides is at most <see cref="MaxSpan"/> cells or a gap of one side at most <see cref="MaxOverhang"/>; false for a bare line.</returns>
  internal static bool SpanFits(int length, int supportedSides) =>
    supportedSides switch {
      2 => length <= MaxSpan,
      1 => length <= MaxOverhang,
      _ => false,
    };

  /// <summary>The refusal a shaft block at <paramref name="pos"/> draws for the line it would stand in.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The cell the block would stand in.</param>
  /// <param name="asIf">The block to read at <paramref name="pos"/>: a main shaft variant about to be placed, or the pulley shaft a fit makes. Nothing is written to the world.</param>
  /// <returns>Null when <paramref name="asIf"/> is not a main shaft cell, when the cell is itself supported as that block, or when the line the cell joins holds <see cref="MinPoints"/> carrying points and the gap that holds it passes <see cref="SpanFits"/>. Otherwise the failure code of the first check that fails, with its counts each after a <c>|</c>: <c>supports</c> (points the line holds, <see cref="MinPoints"/>; <c>supports-junction</c> when a bevel junction with no through gear ends the line and carries nothing), <c>span</c> (cells between two supports, <see cref="MaxSpan"/>), <c>overhang</c> (cells past the last support, <see cref="MaxOverhang"/>); prefixed <c>iiex-pulley-</c> for a pulley shaft and <c>iiex-shaft-</c> for any other.</returns>
  internal static string? SpanRefusal(
    IBlockAccessor accessor,
    BlockPos pos,
    Block asIf
  ) {
    if (!IsMember(asIf) || Supported(accessor, pos, asIf))
      return null;
    List<BlockPos> line = Line(accessor, pos, asIf);
    int at = line.FindIndex(c => c.Equals(pos));
    bool Free(int i) => i == at || !Supported(accessor, line[i]);
    int first = at;
    while (first > 0 && Free(first - 1))
      first--;
    int last = at;
    while (last < line.Count - 1 && Free(last + 1))
      last++;
    int sides = (first > 0 ? 1 : 0) + (last < line.Count - 1 ? 1 : 0);
    int points = line.Where((_, i) => i != at).Sum(c => Points(accessor, c));
    int length = last - first + 1;
    string prefix =
      asIf is BlockCastIronPulleyShaft ? "iiex-pulley-" : "iiex-shaft-";
    if (points < MinPoints)
      return $"{prefix}{(CarriesNothing(accessor, line, at, asIf) ? "supports-junction" : "supports")}|{points}|{MinPoints}";
    if (sides == 2 && length > MaxSpan)
      return $"{prefix}span|{length}|{MaxSpan}";
    if (!SpanFits(length, sides))
      return $"{prefix}overhang|{length}|{MaxOverhang}";
    return null;
  }

  private static bool CarriesNothing(
    IBlockAccessor accessor,
    List<BlockPos> line,
    int at,
    Block asIf
  ) {
    foreach (int end in new[] { 0, line.Count - 1 }) {
      BlockPos cell = line[end];
      BlockFacing north = ShaftEnds.NorthFace(
        end == at ? asIf : accessor.GetBlock(cell)
      );
      foreach (BlockFacing face in new[] { north, north.Opposite }) {
        BlockPos beside = cell.AddCopy(face);
        if (
          !line.Contains(beside)
          && accessor.GetBlock(beside) is BlockCastIronBevel
          && !BevelCarries(accessor, beside, face)
        )
          return true;
      }
    }
    return false;
  }

  /// <summary>The cells of a line that stand past the limits of <see cref="SpanFits"/> and fall.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="line">The main shaft cells of one line, joined end to end and sorted along the axis.</param>
  /// <returns>Every cell of a line with fewer than <see cref="MinPoints"/> carrying points, a bare line included; otherwise for each gap between two supported cells, all but <see cref="MaxOverhang"/> cells from each side, and for each gap at an end, all but <see cref="MaxOverhang"/> cells from its supported side. Empty when all fit.</returns>
  internal static List<BlockPos> Overspan(
    IBlockAccessor accessor,
    IReadOnlyList<BlockPos> line
  ) {
    bool[] supported = [.. line.Select(c => Supported(accessor, c))];
    if (line.Sum(c => Points(accessor, c)) < MinPoints)
      return [.. line];
    var falling = new List<BlockPos>();
    for (int i = 0; i < line.Count;) {
      if (supported[i]) {
        i++;
        continue;
      }
      int end = i;
      while (end + 1 < line.Count && !supported[end + 1])
        end++;
      bool left = i > 0;
      bool right = end < line.Count - 1;
      int length = end - i + 1;
      if (!SpanFits(length, (left ? 1 : 0) + (right ? 1 : 0))) {
        int from = left ? i + MaxOverhang : i;
        int to = right ? end - MaxOverhang : end;
        for (int k = from; k <= to; k++)
          falling.Add(line[k]);
      }
      i = end + 1;
    }
    return falling;
  }

  private static List<BlockPos> Line(
    IBlockAccessor accessor,
    BlockPos pos,
    Block? asIf
  ) {
    var cells = new List<BlockPos> { pos.Copy() };
    foreach (BlockPos first in Joined(accessor, pos, asIf)) {
      BlockPos prev = pos;
      BlockPos? cur = first;
      for (
        int i = 0;
        i < SegmentReach
          && cur != null
          && IsMember(accessor.GetBlock(cur))
          && !cells.Contains(cur);
        i++
      ) {
        cells.Add(cur);
        BlockPos before = cur;
        cur = Joined(accessor, cur).FirstOrDefault(p => !p.Equals(prev));
        prev = before;
      }
    }
    return [.. cells.OrderBy(c => c.X).ThenBy(c => c.Y).ThenBy(c => c.Z)];
  }

  /// <summary>The support the cell at <paramref name="pos"/> draws.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">A position.</param>
  /// <returns>The pick of the cell when it is a main shaft cell whose saved state is a drawn face, as <see cref="PickAt"/> reads it now; null when it is undecided, draws none, has no <see cref="Wall"/> left, or is not a main shaft cell.</returns>
  internal static ShaftSupport? Drawn(IBlockAccessor accessor, BlockPos pos) =>
    IsDrawnState(StateOf(accessor, pos)) ? PickAt(accessor, pos) : null;

  /// <summary>Whether the bevel junction at <paramref name="pos"/> draws its nest part: neither shaft cell beside it on its through axis draws a support.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The bevel's position.</param>
  /// <param name="orientation">The bevel's orientation: <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  /// <returns>False when a joined shaft cell on either through face has a <see cref="Drawn"/> support; true otherwise, including when there is no shaft beside it.</returns>
  internal static bool DrawsNest(
    IBlockAccessor accessor,
    BlockPos pos,
    string? orientation
  ) {
    BlockFacing positive = BevelJunction.Positive(
      BevelJunction.AxisOf(orientation)
    );
    foreach (BlockFacing face in new[] { positive, positive.Opposite }) {
      BlockPos beside = pos.AddCopy(face);
      if (
        accessor.GetBlock(beside) is BlockCastIronShaft shaft
        && shaft.HasConnectorAt(face.Opposite)
        && Drawn(accessor, beside) != null
      )
        return false;
    }
    return true;
  }

  /// <summary>Decides the undecided cells of the segment around <paramref name="pos"/>, lowest (x, y, z) first, each against the supports already kept and those decided earlier in the pass. Cells that are already decided are not touched. Does nothing on a client, when <paramref name="pos"/> is not an undecided main shaft cell, or when a cell has no block entity.</summary>
  /// <param name="world">The world; its block accessor is read and written through.</param>
  /// <param name="pos">An undecided main shaft cell.</param>
  internal static void Decide(IWorldAccessor world, BlockPos pos) {
    if (world.Side != EnumAppSide.Server)
      return;
    IBlockAccessor accessor = world.BlockAccessor;
    if (StateOf(accessor, pos) != BlockEntityCastIronShaft.Undecided)
      return;
    Settle(
      accessor,
      Segment(accessor, pos, s => s == BlockEntityCastIronShaft.Undecided)
    );
  }

  /// <summary>Decides again the cells of the gap around <paramref name="pos"/>, lowest (x, y, z) first: the contiguous joined cells that draw no support, bounded by a drawn cell, a bevel, an end or a segment limit. A drawn cell is never touched. Does nothing on a client or when <paramref name="pos"/> is not a main shaft cell or is itself drawn.</summary>
  /// <param name="world">The world; its block accessor is read and written through.</param>
  /// <param name="pos">A main shaft cell inside the gap.</param>
  internal static void Refill(IWorldAccessor world, BlockPos pos) {
    if (world.Side != EnumAppSide.Server)
      return;
    IBlockAccessor accessor = world.BlockAccessor;
    if (IsDrawnState(StateOf(accessor, pos)))
      return;
    Settle(accessor, Segment(accessor, pos, s => !IsDrawnState(s)));
  }

  /// <summary>Moves a cell whose saved support stands against a face something passes through: onto the cell's present pick, else to drawing none with its gap refilled. Does nothing on a client, for any other saved state, or when the neighbour is not loaded.</summary>
  /// <param name="world">The world; its block accessor is read and written through.</param>
  /// <param name="pos">A main shaft cell.</param>
  internal static void Reseat(IWorldAccessor world, BlockPos pos) {
    if (world.Side != EnumAppSide.Server)
      return;
    IBlockAccessor accessor = world.BlockAccessor;
    int state = StateOf(accessor, pos);
    if (!IsDrawnState(state))
      return;
    BlockFacing face = BlockFacing.ALLFACES[state];
    BlockPos beside = pos.AddCopy(face);
    // Passes throws for some non-solid mechanical power blocks.
    if (
      !FillerFaces.Solid(accessor, beside, face.Opposite)
      || !FillerFaces.Passes(accessor, beside, face.Opposite)
    )
      return;
    var shaft = (BlockEntityCastIronShaft)accessor.GetBlockEntity(pos);
    if (PickAt(accessor, pos) is { } pick) {
      shaft.SetSupport(pick.Face.Index);
      return;
    }
    shaft.SetSupport(BlockEntityCastIronShaft.DrawsNone);
    Refill(world, pos);
  }

  /// <summary>Whether <paramref name="other"/> is a main shaft cell joined end to end to the cell at <paramref name="pos"/>.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">A main shaft cell.</param>
  /// <param name="other">A position.</param>
  /// <returns>False when <paramref name="pos"/> is not a main shaft cell.</returns>
  internal static bool JoinedTo(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockPos other
  ) =>
    IsMember(accessor.GetBlock(pos))
    && IsMember(accessor.GetBlock(other))
    && Joined(accessor, pos).Contains(other);

  private static bool IsDrawnState(int state) => state is >= 0 and <= 5;

  private static int StateOf(IBlockAccessor accessor, BlockPos pos) =>
    IsMember(accessor.GetBlock(pos))
    && accessor.GetBlockEntity(pos) is BlockEntityCastIronShaft shaft
      ? shaft.Support
      : BlockEntityCastIronShaft.Undecided;

  private static List<BlockPos> Segment(
    IBlockAccessor accessor,
    BlockPos pos,
    System.Func<int, bool> takes
  ) {
    var cells = new List<BlockPos> { pos.Copy() };
    foreach (BlockPos first in Joined(accessor, pos)) {
      BlockPos prev = pos;
      BlockPos? cur = first;
      for (
        int i = 0;
        i < SegmentReach
          && cur != null
          && IsMember(accessor.GetBlock(cur))
          && takes(StateOf(accessor, cur))
          && !cells.Contains(cur);
        i++
      ) {
        cells.Add(cur);
        BlockPos before = cur;
        cur = Joined(accessor, cur).FirstOrDefault(p => !p.Equals(prev));
        prev = before;
      }
    }
    return [.. cells.OrderBy(c => c.X).ThenBy(c => c.Y).ThenBy(c => c.Z)];
  }

  private static void Settle(IBlockAccessor accessor, List<BlockPos> cells) {
    foreach (BlockPos cell in cells) {
      if (accessor.GetBlockEntity(cell) is not BlockEntityCastIronShaft shaft)
        continue;
      shaft.SetSupport(
        CanDraw(accessor, cell) && PickAt(accessor, cell) is { } pick
          ? pick.Face.Index
          : BlockEntityCastIronShaft.DrawsNone
      );
    }
  }

  private static bool CanDraw(IBlockAccessor accessor, BlockPos pos) {
    if (PickAt(accessor, pos) == null || Cell(accessor, pos).Carried)
      return false;
    BlockFacing north = ShaftEnds.NorthFace(accessor.GetBlock(pos));
    foreach (BlockFacing face in new[] { north, north.Opposite }) {
      BlockPos cur = pos;
      for (int d = 1; d <= Gap; d++) {
        BlockPos next = cur.AddCopy(face);
        if (ThroughBevels(accessor, cur).Contains(next))
          return false;
        if (!Joined(accessor, cur).Contains(next))
          break;
        if (IsDrawnState(StateOf(accessor, next)))
          return false;
        cur = next;
      }
    }
    return true;
  }

  /// <summary>The bevel junctions beside the cell at <paramref name="pos"/> on its through axis whose arm is drawn.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">A position.</param>
  /// <returns>The bevels' positions; empty when none nests or the block is not a shaft cell.</returns>
  internal static List<BlockPos> ThroughBevels(
    IBlockAccessor accessor,
    BlockPos pos
  ) {
    var bevels = new List<BlockPos>(2);
    if (accessor.GetBlock(pos) is not BlockCastIronShaft shaft)
      return bevels;
    BlockFacing north = ShaftEnds.NorthFace(shaft);
    foreach (BlockFacing face in new[] { north, north.Opposite }) {
      BlockPos beside = pos.AddCopy(face);
      if (
        accessor.GetBlock(beside) is BlockCastIronBevel
        && accessor.GetBlockEntity(beside) is BlockEntityCastIronBevel bevel
        && BevelJunction.AxisOf(bevel.Orientation) == face.Axis
        && BevelJunction
          .Plan(
            accessor,
            beside,
            bevel.Orientation,
            bevel.ThroughEnd,
            bevel.BranchGears
          )
          .Arm != null
      )
        bevels.Add(beside);
    }
    return bevels;
  }

  internal static bool IsMember(Block block) =>
    block is BlockCastIronShaft && block is not BlockShaftWallBox;

  private static ShaftSupport? PickAt(
    IBlockAccessor accessor,
    BlockPos pos,
    Block? asIf = null
  ) {
    Block block = asIf ?? accessor.GetBlock(pos);
    if (
      block is BlockCastIronPulleyShaft
      || block is BlockCastIronLineGearShaft { Wheel: not 11 }
    )
      return null;
    ShaftSupport[] frame =
      block.Variant["orientation"] == "ud" ? UpDownFrame : HorizontalFrame;
    ShaftSupport? best = null;
    int rank = int.MaxValue;
    foreach (ShaftSupport support in frame) {
      BlockFacing face =
        support.Rotation == null
          ? CastPipeSupports.Turn(support.Face, block.Shape)
          : support.Face;
      Block beside = accessor.GetBlock(pos.AddCopy(face));
      if (
        !Wall(accessor, pos, face)
        || (
          block is BlockCastIronLineGearShaft
          && beside is BlockCastIronLineGearShaft
        )
        || IsRingFiller(accessor, pos.AddCopy(face))
      )
        continue;
      if (Priority(face) < rank) {
        best = support with { Face = face };
        rank = Priority(face);
      }
    }
    return best;
  }

  private static bool IsRingFiller(IBlockAccessor accessor, BlockPos pos) =>
    accessor.GetBlockEntity(pos)
      is BlockEntityStructureFiller { Principal: { } principal }
    && accessor.GetBlock(principal) is BlockCastIronLineGearShaft;

  private static int Priority(BlockFacing face) =>
    face == BlockFacing.NORTH ? 0
    : face == BlockFacing.EAST ? 1
    : face == BlockFacing.SOUTH ? 2
    : face == BlockFacing.WEST ? 3
    : face == BlockFacing.DOWN ? 4
    : 5;

  private static List<BlockPos> Joined(
    IBlockAccessor accessor,
    BlockPos pos,
    Block? asIf = null
  ) {
    var joined = new List<BlockPos>(2);
    BlockFacing north = ShaftEnds.NorthFace(asIf ?? accessor.GetBlock(pos));
    foreach (BlockFacing face in new[] { north, north.Opposite })
      if (
        asIf == null
          ? ShaftEnds.Kind(accessor, pos, face) == EndKind.Joined
          : accessor.GetBlock(pos.AddCopy(face)) is BlockCastIronShaft beside
            && IsMember(beside)
            && beside.HasConnectorAt(face.Opposite)
      )
        joined.Add(pos.AddCopy(face));
    return joined;
  }

  private static bool CarriedByPort(
    IBlockAccessor accessor,
    BlockPos pos,
    IReadOnlyList<BlockPos> joined,
    Block? asIf = null
  ) {
    BlockFacing north = ShaftEnds.NorthFace(asIf ?? accessor.GetBlock(pos));
    foreach (BlockFacing face in new[] { north, north.Opposite }) {
      BlockPos beside = pos.AddCopy(face);
      if (joined.Contains(beside))
        continue;
      if (accessor.GetBlock(beside) is BlockCastIronBevel) {
        if (BevelCarries(accessor, beside, face))
          return true;
        continue;
      }
      if (ShaftEnds.Kind(accessor, pos, face) is EndKind.Port or EndKind.Box)
        return true;
    }
    return false;
  }

  // A junction carries the shaft on its main axis while its through gear is fitted, whatever its branches; a shaft
  // joined across a cross face is carried while the housing is hung from a solid neighbour.
  private static bool BevelCarries(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockFacing face
  ) =>
    accessor.GetBlock(pos) is BlockCastIronBevel block
    && accessor.GetBlockEntity(pos) is BlockEntityCastIronBevel bevel
    && (
      BevelJunction.AxisOf(block.Orientation) == face.Axis
        ? bevel.ThroughEnd != null
        : BevelJunction
          .Plan(
            accessor,
            pos,
            bevel.Orientation,
            bevel.ThroughEnd,
            bevel.BranchGears
          )
          .Arm != null
    );
}
