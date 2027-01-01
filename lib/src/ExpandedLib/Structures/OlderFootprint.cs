using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ExpandedLib.Structures;

/// <summary>Gives a machine back the filler cells exlib 0.9.0 cleared, which reckoned the footprint of an
/// <see cref="OlderFillerHost"/> at the turn of its side instead of its own.</summary>
internal static class OlderFootprint {
  /// <summary>Whether 0.9.0 may have cleared cells of <paramref name="block"/>: an <see cref="OlderFillerHost"/>,
  /// or a block of a mod with saves from before 0.9.0, marked <see cref="ExPublishedSaveKeysAttribute"/>.</summary>
  internal static bool MayHaveLostCells(Block block) =>
    OlderFillerHost.Is(block)
    || block.GetType().Assembly.IsDefined(typeof(ExPublishedSaveKeysAttribute));

  /// <summary>Lays the free footprint cells of the machine at <paramref name="principal"/> again, as its own block
  /// lays them at placing, and brings the fillers left standing to the same. A cell that holds anything else is
  /// left, and so is a whole machine that has every cell, that 0.9.0 took none from, or that has no filler where
  /// 0.9.0 left some. One line is logged for a machine that is mended or refused.</summary>
  /// <param name="api">The server.</param>
  /// <param name="block">The machine's block, one of <see cref="MayHaveLostCells"/>.</param>
  /// <param name="principal">The machine's cell.</param>
  /// <returns>False when a footprint cell is not loaded yet and nothing was done.</returns>
  internal static bool Heal(ICoreServerAPI api, Block block, BlockPos principal) {
    int side = IFillerHost.AngleOf(block);
    int turn = OlderFillerHost.Is(block)
      ? OlderFillerHost.TurnOf(block) ?? side
      : ((IFillerHost)block).StructureAngle;
    if (turn == side)
      return true;
    IWorldAccessor world = api.World;
    IBlockAccessor ba = world.BlockAccessor;
    if (world.GetBlock(StructureFillers.FillerCode) is not { } filler)
      return true;

    HashSet<BlockPos> own = Cells(block, principal, turn);
    if (own.Any(at => ba.GetChunkAtBlockPos(at) == null))
      return false;
    HashSet<BlockPos> free = [.. own.Where(at => IsFree(ba, at, filler))];
    if (free.Count == 0)
      return true;

    HashSet<BlockPos> reckoned = Cells(block, principal, side);
    if (
      own.Overlaps(reckoned)
      && !own.Any(at => StandingAt(ba, at, principal) != null)
    )
      return true;

    List<FillerCell>? laid = reckoned.Any(at =>
      !own.Contains(at)
      && StandingAt(ba, at, principal) is { Principal: not null }
    )
      ? null
      : Placing.Of(world, block, principal, filler);
    if (laid == null || !own.SetEquals(laid.Select(c => c.Pos))) {
      api.Logger.Notification(
        "[exlib] {0} at {1}: {2} of its filler cells are gone and its footprint is not certain; left as it is.",
        block.Code,
        principal,
        free.Count
      );
      return true;
    }

    foreach (FillerCell cell in laid) {
      if (
        free.Contains(cell.Pos)
        || StandingAt(ba, cell.Pos, principal) is not { } be
      )
        continue;
      if (be.Principal == null) {
        be.Principal = principal.Copy();
        be.LinkIsRelative = true;
        be.MarkDirty(true);
      }
      StructureFillers.Lay(be, cell);
    }
    // Last, so that a free cell marks the machine until the rest is done.
    StructureFillers.PlaceFillers(
      world,
      principal,
      laid.Where(c => free.Contains(c.Pos))
    );
    api.Logger.Notification(
      "[exlib] {0} at {1}: {2} of its {3} filler cells were gone and are laid again.",
      block.Code,
      principal,
      free.Count,
      own.Count
    );
    return true;
  }

  private static HashSet<BlockPos> Cells(
    Block block,
    BlockPos principal,
    int angle
  ) =>
    [
      .. StructureFillers
        .FootprintCells((IFillerHost)block, principal, angle)
        .Select(c => c.Pos),
    ];

  // Air, or what a placing machine would take: snow, grass.
  private static bool IsFree(IBlockAccessor ba, BlockPos at, Block filler) =>
    ba.GetBlock(at) is var there
    && (
      there.Id == 0
      || there.Id != filler.Id
        && there.IsReplacableBy(filler)
        && ba.GetBlockEntity(at) == null
    );

  // The filler at a cell when it names the machine, or no machine: 0.8.4 cannot read the link 0.9.0 saves.
  private static BlockEntityStructureFiller? StandingAt(
    IBlockAccessor ba,
    BlockPos at,
    BlockPos principal
  ) =>
    ba.GetBlockEntity(at) is BlockEntityStructureFiller be
    && (be.Principal == null || be.Principal.Equals(principal))
      ? be
      : null;

  /// <summary>Runs a block's own <c>OnBlockPlaced</c> against a stand-in world that keeps the fillers it lays,
  /// drops every other write made through it and has no other block entity.</summary>
  private static class Placing {
    /// <summary>The cells <paramref name="block"/> lays at <paramref name="principal"/>, with the ports its own code
    /// marks.</summary>
    /// <returns>Null when its code fails on the stand-in world.</returns>
    internal static List<FillerCell>? Of(
      IWorldAccessor world,
      Block block,
      BlockPos principal,
      Block filler
    ) {
      var accessor = DispatchProxy.Create<IBlockAccessor, StandInAccessor>();
      var cells = (StandInAccessor)(object)accessor;
      cells.Real = world.BlockAccessor;
      cells.Filler = filler;
      IWorldAccessor stand = DispatchProxy.Create<
        IWorldAccessor,
        StandInWorld
      >();
      ((StandInWorld)(object)stand).Real = world;
      ((StandInWorld)(object)stand).Accessor = accessor;
      try {
        block.OnBlockPlaced(stand, principal.Copy(), null);
      } catch (Exception e) {
        world.Logger.Warning(
          "[exlib] {0} at {1}: {2}",
          block.Code,
          principal,
          e
        );
        return null;
      }
      return
      [
        .. cells.Laid.Values.Select(be => new FillerCell(
          be.Pos,
          be.AllowAttach,
          be.CollisionBoxes,
          be.HostedBehaviors,
          be.PortFace,
          be.PortNetworkType
        )
        {
          AttachFaces = be.AttachFaces,
        }),
      ];
    }
  }

  private static object? Nothing(MethodInfo method) =>
    method.ReturnType.IsValueType && method.ReturnType != typeof(void)
      ? Activator.CreateInstance(method.ReturnType)
      : null;

  // DispatchProxy derives from both, so neither may be sealed or private.
  internal class StandInWorld : DispatchProxy {
    internal IWorldAccessor Real = null!;
    internal IBlockAccessor Accessor = null!;

    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
      method!.Name switch {
        "get_BlockAccessor" => Accessor,
        "get_BulkBlockAccessor" => null,
        string name when name.StartsWith("GetBlockAccessor") => null,
        string name when name.StartsWith("get_") || name.StartsWith("Get") =>
          method.Invoke(Real, args),
        _ => Nothing(method),
      };
  }

  internal class StandInAccessor : DispatchProxy {
    internal IBlockAccessor Real = null!;
    internal Block Filler = null!;
    internal readonly Dictionary<BlockPos, BlockEntityStructureFiller> Laid =
    [];

    protected override object? Invoke(MethodInfo? method, object?[]? args) {
      string name = method!.Name;
      if (name == nameof(IBlockAccessor.SetBlock)) {
        if (args is [int id, BlockPos at, ..]) {
          Laid.Remove(at);
          if (id == Filler.Id)
            Laid[at.Copy()] = new BlockEntityStructureFiller {
              Pos = at.Copy(),
              Block = Filler,
            };
        }
        return null;
      }
      BlockEntityStructureFiller? be = args is [BlockPos cell, ..]
        ? Laid.GetValueOrDefault(cell)
        : null;
      if (name == nameof(IBlockAccessor.GetBlockEntity))
        return method.ReturnType.IsInstanceOfType(be) ? be : null;
      if (be != null) {
        if (name == nameof(IBlockAccessor.GetBlock))
          return Filler;
        if (name == nameof(IBlockAccessor.GetBlockId))
          return Filler.Id;
      }
      return
        name.StartsWith("get_")
        || name.StartsWith("Get")
        || name.StartsWith("Is")
        ? method.Invoke(Real, args)
        : Nothing(method);
    }
  }
}
