using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Crafting.CastAnvil;

/// <summary>
/// The horn routes of the cast anvil: the jobs of <see cref="Machine"/>, one file each in
/// <c>config/jobs/</c>. The blank lies on the horn and the job's steps are worked by its blows.
/// </summary>
public static class HornRoutes {
  /// <summary>The machine key the horn routes' jobs name.</summary>
  public const string Machine = "iiex:castanvil-horn";

  /// <summary>The sequence of a horn route.</summary>
  /// <param name="key">The route's job id, or an older key it answers to; null for none.</param>
  /// <returns>The sequence, or null when the key names no horn route.</returns>
  public static CraftSequence? Sequence(string? key) =>
    CraftSequenceRegistry.Shared.Sequence(Machine, key);

  /// <summary>The horn routes that take a blank.</summary>
  /// <param name="world">The world the jobs resolve in.</param>
  /// <param name="blank">The stack in hand or on the horn; null for none.</param>
  /// <returns>Every loaded route whose blank the stack satisfies, its count included, in load order; empty when none
  /// does.</returns>
  public static IReadOnlyList<ResolvedJob> For(
    IWorldAccessor world,
    ItemStack? blank
  ) =>
    [
      .. JobRegistry
        .Shared.Taking(Machine, blank, world)
        .Where(r => blank!.StackSize >= r.Piece.Quantity),
    ];

  /// <summary>The routes a stack on the horn can be worked by, as <see cref="CastAnvilHorn.Routes"/> reads them.</summary>
  /// <param name="world">The world the jobs resolve in.</param>
  /// <param name="blank">The piece on the horn.</param>
  /// <returns>One route per job <see cref="For"/> finds whose part resolves, its part a copy of the job's output and
  /// its blank count the piece's quantity.</returns>
  public static IReadOnlyList<HornRoute> Of(
    IWorldAccessor world,
    ItemStack blank
  ) =>
    [
      .. For(world, blank)
        .Where(r => r.Output.ResolvedItemStack != null)
        .Select(r => new HornRoute(
          Sequence(r.Job.Id)!,
          r.Output.ResolvedItemStack.Clone(),
          r.Piece.Quantity,
          r.Job
        )),
    ];
}
