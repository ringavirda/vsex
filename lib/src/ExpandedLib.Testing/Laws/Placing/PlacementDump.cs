using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Checks;
using ExpandedLib.Structures;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>What every placement of a domain's blocks does as they stand, written as lines to
/// compare against a recorded copy: no outcome is a finding.</summary>
internal static class PlacementDump {
  private const string Clear = "clear";
  private const string Click = "click";
  private const string Wall = "wall";
  private const string Player = "player";
  private const string Animal = "animal";

  private sealed record Case(
    string Held,
    string Occupant,
    string Outcome,
    Vec3i? Cell,
    string Where,
    BlockFacing Face
  );

  /// <summary>Places each placeable block of <paramref name="domain"/> that writes a variant group,
  /// declares a footprint or overrides a placing method, from each of
  /// <see cref="PlacementLaw.Stands"/> against each face, in the clear and, where that lands it, once
  /// per cell it wrote with a solid block, a player and an animal standing there. A block assembled
  /// by hand is placed by its fixing, and also clicked down bare.</summary>
  /// <remarks>Leaves <paramref name="world"/>'s entity query stubbed and its players' hands
  /// empty. Cells are offsets from the cell aimed at.</remarks>
  /// <param name="world">A world holding every variant of the blocks judged, their items and
  /// exlib's structure filler (<see cref="BlockLaws.Stand"/>).</param>
  /// <param name="domain">The domain whose blocks are placed.</param>
  /// <returns>The lines of each blocktype, keyed by its code path, each line
  /// <c>held | occupant | outcome | occupied cells | stands and faces</c>.</returns>
  public static SortedDictionary<string, List<string>> Run(
    TestWorld world,
    string domain
  ) {
    TestPlayer player = world.Player("placer");
    player.GameMode = EnumGameMode.Survival;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    Block solid = BlockLaws.Solid(world);
    var sites = new BlockLaws.Sites();
    Dictionary<BlockPos, Entity> standing = [];
    world
      .World.GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call =>
        standing.TryGetValue(call.ArgAt<BlockPos>(0), out Entity? entity)
          ? [entity]
          : []
      );

    var dump = new SortedDictionary<string, List<string>>(
      StringComparer.Ordinal
    );
    foreach (
      IGrouping<string, Block> type in BlockLaws
        .Blocktypes(world, domain)
        .SelectMany(g => g)
        .Where(b => Judged(world, b))
        .GroupBy(b => BlockLaws.TypeOf(b))
        .OrderBy(g => g.Key, StringComparer.Ordinal)
    ) {
      var cases = new List<Case>();
      foreach (
        Block held in type.GroupBy(v =>
            PlacementLaw.HeldKey(v, [.. BlockSignals.PlacedGroupsOf(v)])
          )
          .Select(g => g.First())
          .OrderBy(b => b.Code.ToString(), StringComparer.Ordinal)
      )
        foreach ((string where, Vec3d eye) in PlacementLaw.Stands)
          foreach (BlockFacing face in BlockFacing.ALLFACES)
            cases.AddRange(
              At(world, player, sites, solid, standing, held, where, eye, face)
            );
      dump[type.Key[(type.Key.IndexOf(':') + 1)..]] = Fold(cases);
    }
    return dump;
  }

  private static bool Judged(TestWorld world, Block block) =>
    block is not BlockStructureFiller
    && !InteractionLaw.Unplaceable(block)
    && (
      BlockSignals.PlacedGroupsOf(block).Any()
      || BlockLaws.Signals(world, block).Footprint.Count > 0
      || Overrides(block, nameof(Block.TryPlaceBlock))
      || Overrides(block, nameof(Block.CanPlaceBlock))
      || Overrides(block, nameof(Block.DoPlaceBlock))
    );

  private static bool Overrides(Block block, string method) =>
    block
      .GetType()
      .GetMethods()
      .Any(m => m.Name == method && m.DeclaringType != typeof(Block));

  private static IEnumerable<Case> At(
    TestWorld world,
    TestPlayer player,
    BlockLaws.Sites sites,
    Block solid,
    Dictionary<BlockPos, Entity> standing,
    Block held,
    string where,
    Vec3d eye,
    BlockFacing face
  ) {
    string code = held.Code.ToString();
    (string outcome, List<Vec3i> wrote) = Attempt(
      world,
      player,
      sites.Next(),
      held,
      eye,
      face,
      bare: false
    );
    yield return new Case(code, Clear, outcome, null, where, face);
    if (HandAssemblySpec.Of(held) != null)
      yield return new Case(
        code,
        Click,
        Attempt(
          world,
          player,
          sites.Next(),
          held,
          eye,
          face,
          bare: true
        ).Outcome,
        null,
        where,
        face
      );
    if (!outcome.StartsWith("lands", StringComparison.Ordinal))
      yield break;

    foreach (Vec3i cell in wrote)
      foreach (string occupant in new[] { Wall, Player, Animal }) {
        BlockPos at = sites.Next();
        BlockPos taken = at.AddCopy(cell.X, cell.Y, cell.Z);
        if (occupant == Wall)
          world.Accessor.SetBlock(solid.BlockId, taken);
        else
          standing[taken] =
            occupant == Player ? new EntityPlayer() : new EntityAgent();
        string over = Attempt(
          world,
          player,
          at,
          held,
          eye,
          face,
          bare: false,
          occupant == Wall ? (taken, solid) : null
        ).Outcome;
        standing.Clear();
        yield return new Case(code, occupant, over, cell, where, face);
      }
  }

  // Frees the site before returning. `wall` is a block already standing there, left out of the
  // cells written while it stays.
  private static (string Outcome, List<Vec3i> Wrote) Attempt(
    TestWorld world,
    TestPlayer player,
    BlockPos at,
    Block held,
    Vec3d eye,
    BlockFacing face,
    bool bare,
    (BlockPos Pos, Block Block)? wall = null
  ) {
    player.Hold(null);
    player.HoldOffHand(null);
    player.Hotbar[1].Itemstack = null;
    try {
      string failure = "";
      bool went;
      if (bare) {
        player.Entity.Pos.SetPos(at.X + eye.X, at.Y + eye.Y, at.Z + eye.Z);
        went = held.TryPlaceBlock(
          world.World,
          player.Player,
          new ItemStack(held),
          new BlockSelection {
            Position = at.Copy(),
            Face = face,
            HitPosition = new Vec3d(
              0.5 + 0.5 * face.Normali.X,
              0.5 + 0.5 * face.Normali.Y,
              0.5 + 0.5 * face.Normali.Z
            ),
          },
          ref failure
        );
      } else
        went = PlacementLaw.PlaceAt(
          world,
          player,
          held,
          at,
          eye,
          face,
          out failure
        );

      (BlockPos Pos, Block Block)[] written =
      [
        .. world
          .SolidBlocks.Where(c =>
            Math.Abs(c.Key.X - at.X) <= InteractionLaw.SiteReach
            && Math.Abs(c.Key.Z - at.Z) <= InteractionLaw.SiteReach
            && !(wall is { } w && c.Key.Equals(w.Pos) && c.Value == w.Block)
          )
          .Select(c => (c.Key, c.Value))
          .OrderBy(c => c.Key.Y)
          .ThenBy(c => c.Key.X)
          .ThenBy(c => c.Key.Z),
      ];
      int fillers = written.Count(c => c.Block is BlockStructureFiller);
      string blocks = string.Join(
        " ",
        written
          .Where(c => c.Block is not BlockStructureFiller)
          .Select(c => $"{c.Block.Code} at {Name(Offset(c.Pos, at))}")
      );
      string stands =
        (blocks.Length == 0 ? "nothing" : blocks)
        + (fillers == 0 ? "" : $" with {fillers} fillers");
      string outcome = went
        ? $"lands {stands}"
        : $"refused {(string.IsNullOrEmpty(failure) ? "no code" : failure)}"
          + (written.Length == 0 ? "" : $", wrote {stands}");
      return (outcome, [.. written.Select(c => Offset(c.Pos, at))]);
    } catch (Exception e) {
      return ($"threw {BlockLaws.Describe(e)}", []);
    } finally {
      world.Free(at, InteractionLaw.SiteReach);
    }
  }

  private static Vec3i Offset(BlockPos pos, BlockPos from) =>
    new(pos.X - from.X, pos.Y - from.Y, pos.Z - from.Z);

  private static string Name(Vec3i cell) => $"({cell.X},{cell.Y},{cell.Z})";

  // One line per held stack, occupant, outcome and set of occupied cells.
  private static List<string> Fold(List<Case> cases) =>
    [
      .. cases
        .GroupBy(c => (c.Held, c.Occupant, c.Outcome, c.Where, c.Face))
        .Select(g =>
          (
            g.Key.Held,
            g.Key.Occupant,
            g.Key.Outcome,
            Cells: string.Join(
              " ",
              g.Where(c => c.Cell != null).Select(c => Name(c.Cell!))
            ),
            g.Key.Where,
            g.Key.Face
          )
        )
        .GroupBy(c => (c.Held, c.Occupant, c.Outcome, c.Cells))
        .Select(g =>
          $"{g.Key.Held} | {g.Key.Occupant} | {g.Key.Outcome} | "
          + $"{(g.Key.Cells.Length == 0 ? "-" : g.Key.Cells)} | "
          + string.Join(
            "; ",
            g.GroupBy(c => c.Where)
              .Select(w =>
                $"{w.Key} "
                + (
                  w.Count() == BlockFacing.ALLFACES.Length
                    ? "*"
                    : string.Concat(w.Select(c => c.Face.Code[0]))
                )
              )
          )
        ),
    ];
}
