using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>The cells a block's refits add to its footprint and the ports they open and shut on it.</summary>
/// <remarks>A refit's cells are the machine's from its first paid stage; every port it changes changes at its
/// last. A port is a cell's <c>portFace</c>, <c>portNetwork</c> and hosted behaviours, opened and shut
/// together.</remarks>
internal static class RefitCells {
  private sealed record Table(
    ExRefit[] Refits,
    JsonObject? Rows,
    IReadOnlyList<string[]> Owners
  ) {
    internal bool Empty =>
      Rows == null
      && Refits.All(r =>
        r.OpensPortsAt.Length == 0 && r.ClosesPortsAt.Length == 0
      );
  }

  private static readonly ConditionalWeakTable<Block, Table> Tables = new();

  private static Table Of(Block block) =>
    Tables.GetValue(
      block,
      static b => {
        (JsonObject? rows, IReadOnlyList<string[]> owners) =
          BlockLayouts.RefitCells(b);
        return new Table(
          b.BlockEntityBehaviors?.FirstOrDefault(x =>
              x.Name == nameof(ExRightClickConstructable)
            )
            ?.properties?["refits"].AsObject<ExRefit[]>(null)
            ?? [],
          rows,
          owners
        );
      }
    );

  /// <summary>Whether no refit of <paramref name="block"/> changes a cell or a port.</summary>
  internal static bool None(Block block) => Of(block).Empty;

  /// <summary>Every cell a refit of <paramref name="block"/> adds, built or not, each with the names of the
  /// refits that add it; its ports as declared.</summary>
  internal static List<(FillerCell Cell, string[] Owners)> All(
    Block block,
    BlockPos principal
  ) {
    Table table = Of(block);
    return table.Rows == null
      ? []
      :
      [
        .. StructureFillers
          .FootprintCells(table.Rows, principal, AngleOf(block))
          .Zip(table.Owners),
      ];
  }

  /// <summary>The north-frame offsets of the refit cells the machine of <paramref name="entity"/> does not
  /// hold; every one for a null entity.</summary>
  internal static IEnumerable<(int, int, int)> Vacant(
    Block block,
    BlockEntity? entity
  ) {
    Table table = Of(block);
    if (table.Rows == null)
      return [];
    var construction = entity?.GetBehavior<ExRightClickConstructable>();
    return StructureFillers
      .Offsets(table.Rows)
      .Zip(table.Owners)
      .Where(c =>
        construction == null || !c.Second.Any(o => Stands(construction, o))
      )
      .Select(c => (c.First.Offset.X, c.First.Offset.Y, c.First.Offset.Z));
  }

  /// <summary>The cells the refit <paramref name="name"/> adds that no refit begun before it holds.</summary>
  internal static List<FillerCell> Wanted(
    Block block,
    ExRightClickConstructable construction,
    BlockPos principal,
    string name
  ) =>
    [
      .. All(block, principal)
        .Where(c =>
          c.Owners.Contains(name)
          && !c.Owners.Any(o => o != name && Stands(construction, o))
        )
        .Select(c => c.Cell),
    ];

  /// <summary><paramref name="footprint"/> as the refits of the machine at <paramref name="principal"/> leave
  /// it: their cells added from the first paid stage, each port open or shut by the refits complete.</summary>
  /// <returns><paramref name="footprint"/> itself for a block with no refit that changes a cell.</returns>
  internal static List<FillerCell> Stand(
    IWorldAccessor world,
    Block block,
    BlockPos principal,
    List<FillerCell> footprint
  ) {
    Table table = Of(block);
    if (table.Empty)
      return footprint;
    ExRightClickConstructable? construction = world
      .BlockAccessor.GetBlockEntity(principal)
      ?.GetBehavior<ExRightClickConstructable>();
    bool Complete(string name) =>
      construction?.RefitStates.GetValueOrDefault(name)
      == ExRefitState.Complete;
    int angle = AngleOf(block);
    HashSet<BlockPos> At(System.Func<ExRefit, Vec3i[]> cells, bool complete) =>
      [
        .. table
          .Refits.Where(r => !complete || Complete(r.Name))
          .SelectMany(cells)
          .Select(c =>
          {
            Vec3i turned = ExOrientation.RotateOffset(c, angle);
            return principal.AddCopy(turned.X, turned.Y, turned.Z);
          }),
      ];
    HashSet<BlockPos> opened = At(r => r.OpensPortsAt, true);
    HashSet<BlockPos> shut =
    [
      .. At(r => r.OpensPortsAt, false).Where(c => !opened.Contains(c)),
      .. At(r => r.ClosesPortsAt, true),
    ];
    var standing = new List<FillerCell>();
    foreach (FillerCell cell in footprint)
      standing.Add(shut.Contains(cell.Pos) ? Shut(cell) : cell);
    foreach ((FillerCell cell, string[] owners) in All(block, principal))
      if (construction != null && owners.Any(o => Stands(construction, o)))
        standing.Add(
          owners.Any(Complete) && !shut.Contains(cell.Pos) ? cell : Shut(cell)
        );
    return standing;
  }

  /// <summary>Lays the cells of the machine at <paramref name="principal"/> as its refits stand now: missing
  /// cells of theirs filled where the place is free and in no claim that shuts <paramref name="player"/> out, those
  /// of no begun refit cleared, ports opened and shut. Server only; on the client it does nothing.</summary>
  /// <param name="player">The player who changes the refit; null asks no claim.</param>
  internal static void Lay(
    IWorldAccessor world,
    Block block,
    BlockPos principal,
    IPlayer? player
  ) {
    if (
      world.Side != EnumAppSide.Server
      || block is not IFillerHost host
      || None(block)
    )
      return;
    List<FillerCell> reserved = Held(world, block, host, principal);
    HashSet<BlockPos> held = [.. reserved.Select(c => c.Pos)];
    List<FillerCell> added = [.. All(block, principal).Select(c => c.Cell)];
    HashSet<BlockPos> theirs = [.. added.Select(c => c.Pos)];

    StructureFillers.RemoveFillers(
      world,
      principal,
      added.Where(c => !held.Contains(c.Pos))
    );
    List<FillerCell> missing = [];
    foreach (FillerCell cell in reserved)
      if (
        world.BlockAccessor.GetBlockEntity(cell.Pos)
          is BlockEntityStructureFiller { Principal: { } of } standing
        && of.Equals(principal)
      ) {
        if (StructureFillers.Lay(standing, cell))
          world.BlockAccessor.TriggerNeighbourBlockUpdate(cell.Pos);
      } else if (
          theirs.Contains(cell.Pos)
          && StructureFillers.CanPlace(world, [cell], player)
        )
        missing.Add(cell);
    StructureFillers.PlaceFillers(world, principal, missing);
  }

  /// <summary>Tells the neighbours of every cell of the machine at <paramref name="principal"/>, and of every
  /// cell a refit adds to it, that a refit was completed or is complete no longer: what the machine joins may
  /// have changed at any of them, port or not. Server only; on the client it does nothing.</summary>
  internal static void Tell(
    IWorldAccessor world,
    Block block,
    BlockPos principal
  ) {
    if (world.Side != EnumAppSide.Server)
      return;
    HashSet<BlockPos> cells =
    [
      principal.Copy(),
      .. All(block, principal).Select(c => c.Cell.Pos),
    ];
    if (block is IFillerHost host)
      cells.UnionWith(Held(world, block, host, principal).Select(c => c.Pos));
    foreach (BlockPos cell in cells)
      world.BlockAccessor.TriggerNeighbourBlockUpdate(cell);
  }

  private static List<FillerCell> Held(
    IWorldAccessor world,
    Block block,
    IFillerHost host,
    BlockPos principal
  ) =>
    MegablockFootprint.Of(block)?.ReservedCellsAt(world, principal)
    ?? Stand(
      world,
      block,
      principal,
      StructureFillers.FootprintCells(host, principal, host.StructureAngle)
    );

  private static bool Stands(
    ExRightClickConstructable construction,
    string name
  ) =>
    construction.RefitStates.GetValueOrDefault(name)
      is ExRefitState.Begun
        or ExRefitState.Complete;

  private static FillerCell Shut(FillerCell cell) =>
    cell with {
      PortFace = null,
      PortNetworkType = null,
      Behaviors = null,
    };

  private static int AngleOf(Block block) =>
    block is IFillerHost host ? host.StructureAngle : 0;
}
