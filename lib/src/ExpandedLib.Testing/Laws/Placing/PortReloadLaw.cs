using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>A port a footprint cell hosts is on the network of the member stood at it after its chunk loads back,
/// whichever of the two initializes first and whether or not the graph still holds them.</summary>
public static class PortReloadLaw {
  internal const string Name = "port reload";

  /// <summary>Stands every variant of each block of <paramref name="domain"/> that lists footprint cells, built,
  /// and loads each port its hosted members couple through back beside a member stood against it.</summary>
  /// <remarks>A port is a face on which a network member hosted by a filler cell couples out of the structure.
  /// The chunks of both sides are unloaded and loaded back four times: the member initialized before the
  /// structure's cells and after them, each with the graph kept and with it emptied, the network of whichever
  /// came first rebuilt from its root before the other initializes. A finding is a port the member never joins,
  /// a port left off the member's network by a load, and a load that throws; a port is judged no further after
  /// its first finding. A variant whose placement throws or logs is <see cref="InfoLaw"/>'s finding and is
  /// skipped. A mechanical-power port of the vanilla network hosts no member and is not judged. The law empties
  /// the graph of <paramref name="world"/>.</remarks>
  /// <param name="world">A world holding every variant of the blocks judged, exlib's structure filler and the
  /// network types their ports name (<see cref="BlockLaws.Run"/> stands one).</param>
  /// <param name="domain">The domain whose blocks are judged.</param>
  /// <returns>The law's blocktypes with a hosted port, port faces stood and findings, each keyed by the
  /// variant's code.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    var findings = new List<string>();
    var sites = new BlockLaws.Sites();
    Block solid = BlockLaws.Solid(world);
    int blocks = 0,
      cases = 0;
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      bool ported = false;
      foreach (Block block in type) {
        if (!BlockLaws.Signals(world, block).Footprint.Any())
          continue;
        BlockPos at = sites.Next();
        if (BuiltStructure.Stand(world, block, at, solid) == null)
          continue;
        // Each port stands on a site of its own, the first on the one just read.
        bool fresh = true;
        foreach ((Vec3i offset, BlockFacing face) in Ports(world, at)) {
          ported = true;
          cases++;
          BlockPos site = at;
          if (!fresh) {
            site = sites.Next();
            if (BuiltStructure.Stand(world, block, site, solid) == null)
              continue;
          }
          fresh = false;
          if (Judge(world, site, offset, face) is { } fault)
            findings.Add(
              $"{block.Code} port on the {face.Code} face of its cell "
                + $"({offset.X}, {offset.Y}, {offset.Z}) {fault}"
            );
        }
      }
      if (ported)
        blocks++;
    }
    return new BlockLaws.Law(Name, blocks, cases, findings);
  }

  /// <summary>The faces on which the hosted members of the structure at <paramref name="at"/> couple out of it,
  /// each as its cell's offset from <paramref name="at"/>.</summary>
  private static List<(Vec3i Cell, BlockFacing Face)> Ports(
    TestWorld world,
    BlockPos at
  ) {
    BlockPos[] fillers = BlockLaws.FillersOf(world, at);
    return
    [
      .. from cell in fillers
      from face in BlockFacing.ALLFACES
      let across = cell.AddCopy(face)
      where !across.Equals(at) && !fillers.Any(across.Equals)
      where
        NetworkMembership
          .MembersOf(world.GetBlockEntity(cell))
          .Any(m => m.HasConnectorAt(world.Accessor, cell, face))
      select (new Vec3i(cell.X - at.X, cell.Y - at.Y, cell.Z - at.Z), face),
    ];
  }

  private static string? Judge(
    TestWorld world,
    BlockPos at,
    Vec3i offset,
    BlockFacing face
  ) {
    BlockPos port = at.AddCopy(offset.X, offset.Y, offset.Z);
    BlockPos across = port.AddCopy(face);
    BlockEntity filler = world.GetBlockEntity(port)!;
    string networkType = NetworkMembership
      .MembersOf(filler)
      .First(m => m.HasConnectorAt(world.Accessor, port, face))
      .NetworkType;
    BlockPos[] cells =
    [
      .. new[] { at }
        .Concat(BlockLaws.FillersOf(world, at))
        .Where(cell => world.GetBlockEntity(cell) != null),
    ];
    try {
      StandMember(world, across, networkType, face.Opposite);
      if (!Joined(world, port, across))
        return $"never joins the {networkType} member stood against it";
      foreach (bool emptied in new[] { false, true })
        foreach (bool memberFirst in new[] { true, false }) {
          BlockPos[] order = memberFirst
            ? [across, .. cells]
            : [.. cells, across];
          BlockPos first = memberFirst ? across : cells[^1];
          BlockPos root = memberFirst ? across : port;
          foreach (BlockPos cell in order)
            world.UnloadChunkAt(cell, unloadEntities: true);
          if (emptied)
            world.Networks.Forget();
          world.LoadEntities(
            order,
            initialized: cell => {
              if (cell.Equals(first))
                world.Networks.RebuildFromRoot(world.Accessor, root, networkType);
            }
          );
          if (!Joined(world, port, across))
            return $"is off the {networkType} network of the member against it after a load with the graph "
              + $"{(emptied ? "emptied" : "kept")} and the {(memberFirst ? "member" : "port")} first";
        }
    } catch (System.Exception e) {
      return $"threw {BlockLaws.Describe(e)}";
    }
    return null;
  }

  private static bool Joined(TestWorld world, BlockPos port, BlockPos across) =>
    world.NetworkAt(port) is { } network && network == world.NetworkAt(across);

  /// <summary>Stands a bare member of <paramref name="networkType"/> coupling on <paramref name="face"/> at
  /// <paramref name="at"/>, under a block whose entity class rebuilds it on a load.</summary>
  private static void StandMember(
    TestWorld world,
    BlockPos at,
    string networkType,
    BlockFacing face
  ) {
    string side = face.Code[..1];
    string entityClass = $"test.portmember.{networkType}.{side}";
    var code = new AssetLocation($"test:portmember-{networkType}-{side}");
    world.RegisterBlockEntityFactory(
      entityClass,
      () => TestMemberBlockEntity.Declaring(networkType, side)
    );
    Block block =
      world.World.GetBlock(code)
      ?? TestBlocks.Configure(
        new Block { EntityClass = entityClass },
        code.ToString(),
        world.World.Blocks.Max(b => b?.BlockId ?? 0) + 1
      );
    BlockEntity member = TestMemberBlockEntity.Declaring(networkType, side);
    world.Place(at, block, member);
    world.Initialize(member);
  }
}
