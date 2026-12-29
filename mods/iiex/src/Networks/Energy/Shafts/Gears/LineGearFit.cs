using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Networks.Energy.Shafts.Gears;

/// <summary>The rules for fitting a line gear to a cast main shaft cell: the refusals, the ring a 21 wheel holds and the
/// fit itself. A wheel's partner is a fitted line gear of the wheel it meshes with in one of the four side cells across
/// the shaft: an L16 with an L16, an L21 with an L11.</summary>
internal static class LineGearFit {
  private const string Prefix = "iiex-linegear-";

  /// <summary>The four cells beside the shaft cell across its axis, the ones a partner stands in.</summary>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="orientation">The shaft's orientation, <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  internal static IEnumerable<BlockPos> SideCells(
    BlockPos pos,
    string orientation
  ) =>
    BEBehaviorPulley
      .RingCells(pos, orientation)
      .Where(cell => Offsets(pos, cell) == 1);

  /// <summary>The wheel a wheel of <paramref name="wheel"/> meshes with.</summary>
  /// <param name="wheel">16, 21 or 11.</param>
  internal static int PartnerWheel(int wheel) =>
    wheel switch {
      21 => 11,
      11 => 21,
      _ => 16,
    };

  /// <summary>The side cells of <paramref name="pos"/> that hold a fitted partner of a wheel of <paramref name="wheel"/>.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="wheel">16, 21 or 11, the wheel fitted or being fitted at <paramref name="pos"/>.</param>
  /// <param name="orientation">The shaft's orientation.</param>
  /// <returns>The partner cells; empty when none stands beside the cell.</returns>
  internal static List<BlockPos> Partners(
    IBlockAccessor accessor,
    BlockPos pos,
    int wheel,
    string orientation
  ) =>
    [
      .. SideCells(pos, orientation)
        .Where(cell =>
          accessor.GetBlock(cell) is BlockCastIronLineGearShaft gear
          && gear.Orientation == orientation
          && gear.Wheel == PartnerWheel(wheel)
        ),
    ];

  /// <summary>The cells a 21 wheel holds, each with the rim box clipped to it; the partner's cells and the corner cells
  /// another 21 wheel's ring already holds are left out.</summary>
  /// <param name="accessor">The accessor the partner cells are read through.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="orientation">The shaft's orientation.</param>
  /// <returns>The ring cells to fill; empty for a wheel that is not a 21.</returns>
  internal static List<FillerCell> Ring(
    IBlockAccessor accessor,
    BlockPos pos,
    int wheel,
    string orientation
  ) {
    if (wheel != 21)
      return [];
    List<BlockPos> partners = Partners(accessor, pos, wheel, orientation);
    return
    [
      .. BEBehaviorPulley
        .RingCells(pos, orientation)
        .Where(cell =>
          !partners.Contains(cell)
          && !SharesCorner(accessor, pos, cell, orientation)
        )
        .Select(cell => new FillerCell(
          cell,
          false,
          ShaftFittings.Ring(
            "linegear21",
            orientation,
            new Vec3i(cell.X - pos.X, cell.Y - pos.Y, cell.Z - pos.Z)
          )
        )),
    ];
  }

  /// <summary>The placement failure code that bars a wheel of <paramref name="wheel"/> from the shaft cell, checked in
  /// the order fitted, sheared, unsupported, claimed, ring, tips, first.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="wheel">16, 21 or 11.</param>
  /// <returns>A code of the form <c>iiex-linegear-fitted</c>, <c>-sheared</c>, <c>-unsupported</c>, <c>-ring</c>,
  /// <c>-tips</c> or <c>-first</c>, or <c>entityintersecting</c> when an entity stands in the 21 wheel's ring; null
  /// when the wheel fits.</returns>
  internal static string? Refusal(
    IBlockAccessor accessor,
    BlockPos pos,
    int wheel
  ) => Check(accessor, pos, wheel, null, out _);

  /// <summary>The refusal of <see cref="Refusal"/> with the block that causes it, in the form the hand assembly shows:
  /// the code, then <c>|</c> and the block's name for <c>-ring</c>, <c>-tips</c> and <c>-first</c>; <c>-ring</c> and
  /// <c>-tips</c> add <c>|</c> and the side of the shaft cell the block stands on.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="wheel">16, 21 or 11.</param>
  /// <param name="player">The player fitting, whom the land claims over a 21 wheel's ring are asked for; null asks
  /// none.</param>
  /// <returns>The failure, <see cref="CellClaims.Code"/> for a claimed ring; null when the wheel fits.</returns>
  internal static string? Failure(
    IBlockAccessor accessor,
    BlockPos pos,
    int wheel,
    IPlayer? player = null
  ) {
    string? code = Check(accessor, pos, wheel, player, out BlockPos? at);
    if (code == null || at == null)
      return code;
    return code == Prefix + "first"
      ? code + "|" + Name(accessor, pos, at)
      : code + "|" + Blocker(accessor, pos, at);
  }

  /// <summary>The name of the block at <paramref name="at"/> and the side of <paramref name="pos"/> it stands on, as
  /// <c>name|side</c>, in the language of the server.</summary>
  /// <param name="accessor">The accessor the cells are read through.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="at">The cell of the blocking block, within one cell of <paramref name="pos"/> on each axis.</param>
  internal static string Blocker(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockPos at
  ) => Name(accessor, pos, at) + "|" + Side(pos, at);

  private static string Name(IBlockAccessor accessor, BlockPos pos, BlockPos at) {
    Block block = accessor.GetBlock(at);
    IWorldAccessor? world = accessor.GetBlockEntity(pos)?.Api?.World;
    return world != null
      ? block.GetPlacedBlockName(world, at)
      : block.Code.ToShortString();
  }

  /// <summary>The words for the side of <paramref name="pos"/> that <paramref name="at"/> stands on, in the language of the server.</summary>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="at">A cell within one cell of <paramref name="pos"/> on each axis.</param>
  internal static string Side(BlockPos pos, BlockPos at) {
    List<string> words = [];
    int dx = at.X - pos.X;
    int dy = at.Y - pos.Y;
    int dz = at.Z - pos.Z;
    if (dz != 0)
      words.Add(dz < 0 ? "north" : "south");
    if (dx != 0)
      words.Add(dx > 0 ? "east" : "west");
    if (dy != 0)
      words.Add(dy > 0 ? "up" : "down");
    return string.Join(
      Lang.Get("iiex:linegear-side-and"),
      words.Select(word => Lang.Get("iiex:linegear-side-" + word))
    );
  }

  private static string? Check(
    IBlockAccessor accessor,
    BlockPos pos,
    int wheel,
    IPlayer? player,
    out BlockPos? at
  ) {
    at = null;
    Block block = accessor.GetBlock(pos);
    BlockEntity? entity = accessor.GetBlockEntity(pos);
    if (
      block is BlockCastIronLineGearShaft or BlockCastIronPulleyShaft
      || entity?.GetBehavior<BEBehaviorPulley>() is { Fitted: true }
    )
      return Prefix + "fitted";
    if (entity is BlockEntityCastIronShaft { Sheared: true })
      return Prefix + "sheared";
    if (
      block is not BlockCastIronShaft shaft
      || !ShaftSupports.IsMember(block)
      || shaft.Orientation is not { } orientation
    )
      return Prefix + "unsupported";
    BlockFacing north = ShaftEnds.NorthFace(block);
    if (
      !ShaftSupports.Supported(accessor, pos)
      && !ShaftSupports.Supported(accessor, pos.AddCopy(north))
      && !ShaftSupports.Supported(accessor, pos.AddCopy(north.Opposite))
    )
      return Prefix + "unsupported";

    List<BlockPos> partners = Partners(accessor, pos, wheel, orientation);
    if (wheel == 21) {
      List<FillerCell> ring = Ring(accessor, pos, wheel, orientation);
      List<FillerCell> open =
      [
        .. ring.Where(c =>
          !(
            IsBareParallel(accessor, c.Pos, orientation)
            && Offsets(pos, c.Pos) == 1
          )
        ),
      ];
      if (
        entity?.Api?.World is { } land
        && StructureFillers.ClaimedCells(land, ring, player).Count > 0
      )
        return CellClaims.Code;
      if (
        entity?.Api?.World is { } world
        && StructureFillers.RefusingCells(world, open) is { Count: > 0 } blocked
      ) {
        at = blocked[0];
        return Prefix + "ring";
      }
      if (
        entity?.Api?.World is { } standing
        && StructureFillers.EntityInTheWay(standing, block, pos, open) != null
      )
        return "entityintersecting";
    }
    if (wheel == 16)
      foreach (BlockPos side in SideCells(pos, orientation))
        if (
          accessor.GetBlock(side) is { Id: not 0 } beside
          && (
            beside.SideSolid.Any
            || beside is BlockCastIronLineGearShaft { Wheel: 21 }
          )
        ) {
          at = side;
          return Prefix + "tips";
        }
    if (
      wheel == 21
      && SideCells(pos, orientation)
        .FirstOrDefault(cell => IsBareParallel(accessor, cell, orientation))
        is { } bare
    ) {
      at = bare;
      return Prefix + "first";
    }
    return null;
  }

  /// <summary>Fits the line gear held in <paramref name="slot"/> as a creative click does, spending nothing, and tells
  /// the player why a fit is refused. Server side.</summary>
  /// <param name="world">The world.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="player">The player fitting.</param>
  /// <param name="slot">The slot holding the wheel.</param>
  /// <returns>True when the wheel was fitted.</returns>
  internal static bool TryFit(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer player,
    ItemSlot slot
  ) {
    if (!LineGearItemDefinitions.TryRead(slot.Itemstack, out int wheel, out _))
      return false;
    string? failure = Fit(world, pos, slot, wheel, spend: false, player);
    if (failure == null)
      return true;
    if (failure == CellClaims.Code)
      return false;
    string[] parts = failure.Split('|');
    (player as IServerPlayer)?.SendIngameError(
      parts[0],
      Lang.Get("game:placefailure-" + parts[0], parts[1..])
    );
    return false;
  }

  /// <summary>Swaps the cell to the line gear shaft of <paramref name="wheel"/> and fills a 21 wheel's ring. The key and
  /// the hammer's wear are the hand assembly's. Server side.</summary>
  /// <param name="world">The world.</param>
  /// <param name="pos">The shaft cell.</param>
  /// <param name="held">The slot holding the wheel.</param>
  /// <param name="wheel">16, 21 or 11.</param>
  /// <param name="spend">True to take the wheel out of <paramref name="held"/>.</param>
  /// <param name="player">The player fitting, told the owner of a claimed ring; null for the server itself, which no
  /// claim binds.</param>
  /// <returns>Null when the wheel was fitted; the failure of <see cref="Failure"/> otherwise.</returns>
  internal static string? Fit(
    IWorldAccessor world,
    BlockPos pos,
    ItemSlot held,
    int wheel,
    bool spend,
    IPlayer? player = null
  ) {
    if (Failure(world.BlockAccessor, pos, wheel, player) is { } failure) {
      if (
        failure == CellClaims.Code
        && world.BlockAccessor.GetBlock(pos)
          is BlockCastIronShaft { Orientation: { } axis }
      )
        CellClaims.Refuse(
          world,
          player,
          Ring(world.BlockAccessor, pos, wheel, axis)
        );
      return failure;
    }
    if (
      world.BlockAccessor.GetBlock(pos) is not BlockCastIronShaft shaft
      || shaft.Orientation is not { } orientation
      || world.GetBlock(
        shaft.CodeWithPath($"mpenergy-shaft-linegear{wheel}-{orientation}")
      )
        is not { } fitted
    )
      return Prefix + "unsupported";
    List<FillerCell> ring = Ring(world.BlockAccessor, pos, wheel, orientation);
    float strain = ShaftStrain.Read(held.Itemstack);
    world.BlockAccessor.ExchangeBlock(fitted.BlockId, pos);
    StructureFillers.PlaceFillers(world, pos, ring);
    if (spend) {
      held.TakeOut(1);
      held.MarkDirty();
    }
    BlockEntity? entity = world.BlockAccessor.GetBlockEntity(pos);
    if (entity?.GetBehavior<BEBehaviorLineGear>() is { } gear) {
      gear.Keep(strain);
      gear.Mesh();
    }
    entity?.MarkDirty(true);
    return null;
  }

  /// <summary>Whether <paramref name="cell"/>, a corner of the ring of the 21 wheel at <paramref name="pos"/>, is held
  /// by another 21 wheel's ring of which it is a corner too. Two wheels two cells apart on parallel shafts share such
  /// cells; their rims enter them at opposite edges and never touch.</summary>
  /// <param name="accessor">The accessor the cell is read through.</param>
  /// <param name="pos">The 21 wheel's shaft cell.</param>
  /// <param name="cell">The ring cell.</param>
  /// <param name="orientation">The wheel shaft's orientation.</param>
  internal static bool SharesCorner(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockPos cell,
    string orientation
  ) =>
    Offsets(pos, cell) == 2
    && accessor.GetBlockEntity(cell)
      is BlockEntityStructureFiller { Principal: { } holder }
    && !holder.Equals(pos)
    && accessor.GetBlock(holder)
      is BlockCastIronLineGearShaft { Wheel: 21 } gear
    && gear.Orientation == orientation
    && Offsets(holder, cell) == 2
    && BEBehaviorPulley.RingCells(holder, orientation).Any(c => c.Equals(cell));

  /// <summary>Fills again, for the 21 wheels beside it, the corner cells a 21 wheel at <paramref name="pos"/> held and
  /// cleared that another 21 wheel's ring also holds. Server side.</summary>
  /// <param name="world">The world.</param>
  /// <param name="pos">The shaft cell of the wheel whose ring was cleared.</param>
  /// <param name="orientation">The wheel shaft's orientation.</param>
  internal static void KeepSharedCorners(
    IWorldAccessor world,
    BlockPos pos,
    string orientation
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    foreach (
      BlockPos cell in BEBehaviorPulley
        .RingCells(pos, orientation)
        .Where(c => Offsets(pos, c) == 2 && accessor.GetBlock(c).Id == 0)
    )
      foreach (
        BlockPos other in BEBehaviorPulley
          .RingCells(cell, orientation)
          .Where(o => Offsets(cell, o) == 2 && !o.Equals(pos))
      ) {
        if (
          accessor.GetBlock(other)
            is not BlockCastIronLineGearShaft { Wheel: 21 } gear
          || gear.Orientation != orientation
        )
          continue;
        StructureFillers.PlaceFillers(
          world,
          other,
          [
            new FillerCell(
            cell,
            false,
            ShaftFittings.Ring(
              "linegear21",
              orientation,
              new Vec3i(cell.X - other.X, cell.Y - other.Y, cell.Z - other.Z)
            )
          ),
          ]
        );
        break;
      }
  }

  private static bool IsBareParallel(
    IBlockAccessor accessor,
    BlockPos cell,
    string orientation
  ) => IsBareParallel(accessor.GetBlock(cell), orientation);

  private static bool IsBareParallel(Block beside, string orientation) =>
    beside is BlockCastIronShaft { } shaft
    && ShaftSupports.IsMember(shaft)
    && shaft is not BlockCastIronPulleyShaft and not BlockCastIronLineGearShaft
    && shaft.Orientation == orientation;

  /// <summary>Whether <paramref name="block"/> may be laid in <paramref name="cell"/>, a ring cell of the 21 wheel at
  /// <paramref name="pos"/>, in place of its filler: a bare main shaft parallel to the wheel's, in one of the four side
  /// cells, never a corner.</summary>
  /// <param name="pos">The 21 wheel's shaft cell.</param>
  /// <param name="orientation">The wheel shaft's orientation.</param>
  /// <param name="cell">The ring cell.</param>
  /// <param name="block">The block that would stand there.</param>
  internal static bool TakesRingShaft(
    BlockPos pos,
    string orientation,
    BlockPos cell,
    Block block
  ) =>
    IsBareParallel(block, orientation)
    && SideCells(pos, orientation).Any(side => side.Equals(cell));

  private static int Offsets(BlockPos pos, BlockPos cell) =>
    (cell.X != pos.X ? 1 : 0)
    + (cell.Y != pos.Y ? 1 : 0)
    + (cell.Z != pos.Z ? 1 : 0);
}
