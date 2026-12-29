using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>
/// The vice routes of the workbench: the jobs of <see cref="Machine"/> in the shared job format, one file per route
/// under <c>config/jobs/workbench-vice/</c>. The blank is seated in the face vice, or laid on the top, and the route's
/// steps are worked on it.
/// </summary>
public static class ViceRoutes {
  /// <summary>The machine key the vice routes are filed under.</summary>
  public const string Machine = "iiex:workbench-vice";

  /// <summary>The sequence of a vice route.</summary>
  /// <param name="key">The route's job id, or an older key it answers to; null for none.</param>
  /// <returns>The sequence, or null when the key names no vice route.</returns>
  public static CraftSequence? Sequence(string? key) =>
    CraftSequenceRegistry.Shared.Sequence(Machine, key);

  /// <summary>The sequence of a vice route.</summary>
  /// <param name="route">The route; null for none.</param>
  /// <returns>The sequence filed under the route's id, or null for no route.</returns>
  public static CraftSequence? Sequence(ResolvedJob? route) =>
    Sequence(route?.Job.Id);

  /// <summary>The key a part-worked piece and the bench store for a route: its job id.</summary>
  /// <param name="route">The route; null for none.</param>
  public static string? Key(ResolvedJob? route) => route?.Job.Id;

  /// <summary>Whether <paramref name="key"/>, as a piece or the bench stored it, names the route.</summary>
  public static bool Names(ResolvedJob? route, string? key) =>
    route != null && route.Job.Answers(key);

  /// <summary>Every vice route, resolved, in load order.</summary>
  /// <param name="world">The world the routes resolve in.</param>
  public static IReadOnlyList<ResolvedJob> All(IWorldAccessor world) =>
    [
      .. JobRegistry
        .Shared.JobsOf(Machine)
        .Select(j => JobRegistry.Shared.Resolved(j, world)),
    ];

  /// <summary>The vice routes that take a blank.</summary>
  /// <param name="world">The world the routes resolve in.</param>
  /// <param name="blank">The stack in hand or in the vice; null for none.</param>
  /// <returns>Every loaded route whose blank the stack satisfies, in load order; only the chosen route for a stack
  /// that carries <see cref="WorkProgress.RouteKey"/>; empty when none does.</returns>
  public static IReadOnlyList<ResolvedJob> Offered(
    IWorldAccessor world,
    ItemStack? blank
  ) {
    if (blank?.Collectible == null)
      return [];
    string? chosen = WorkProgress.Route(blank.Attributes);
    return
    [
      .. JobRegistry
        .Shared.Taking(Machine, blank, world)
        .Where(r => chosen == null || r.Job.Answers(chosen)),
    ];
  }

  /// <summary>The vice route that takes a blank.</summary>
  /// <param name="world">The world the routes resolve in.</param>
  /// <param name="blank">The stack in hand or in the vice; null for none.</param>
  /// <returns>The first of <see cref="Offered"/>, or null when none does.</returns>
  public static ResolvedJob? For(IWorldAccessor world, ItemStack? blank) =>
    Offered(world, blank).FirstOrDefault();

  /// <summary>The vice route under a key.</summary>
  /// <param name="world">The world the route resolves in.</param>
  /// <param name="key">The route's job id, or an older key it answers to; null for none.</param>
  /// <returns>The route, or null when the key names no vice route.</returns>
  public static ResolvedJob? Named(IWorldAccessor world, string? key) =>
    JobRegistry.Shared.Find(key) is { Machine: Machine } job
      ? JobRegistry.Shared.Resolved(job, world)
      : null;

  /// <summary>The vice route that makes a finished part.</summary>
  /// <param name="world">The world the routes resolve in.</param>
  /// <param name="part">The part in the vice; null for none.</param>
  /// <param name="worked">The key of the route the part was worked on, which tells apart the routes that make one part
  /// from different blanks; null or a key that makes no such part for none.</param>
  /// <returns>The route named by <paramref name="worked"/> when it makes the part, otherwise the first loaded route
  /// whose output is the part's collectible, or null when none is.</returns>
  public static ResolvedJob? Making(
    IWorldAccessor world,
    ItemStack? part,
    string? worked = null
  ) {
    if (part?.Collectible == null)
      return null;
    ResolvedJob[] making = [.. All(world).Where(r => r.Makes(part))];
    return making.FirstOrDefault(r => worked != null && r.Job.Answers(worked))
      ?? making.FirstOrDefault();
  }

  /// <summary>The blank a route takes.</summary>
  /// <param name="route">A vice route; null for none.</param>
  /// <returns>A stack of the route's blank, or null when the route is null or its blank names no single item.</returns>
  public static ItemStack? BlankOf(ResolvedJob? route) =>
    route?.Piece.ResolvedItemStack is { } blank
      ? new ItemStack(blank.Collectible)
      : null;

  /// <summary>Where a route's blank is held.</summary>
  /// <param name="route">A vice route; null for none.</param>
  /// <returns><see cref="BenchDrawing.AtTop"/> when the route's seat is the top, otherwise
  /// <see cref="BenchDrawing.AtVice"/>.</returns>
  public static string PlaceOf(ResolvedJob? route) =>
    route?.Job.Show.Seat is BenchDrawing.AtTop
      ? BenchDrawing.AtTop
      : BenchDrawing.AtVice;

  /// <summary>Where a vice route holds its piece.</summary>
  /// <param name="route">A vice route; null for none.</param>
  /// <param name="finished">Whether the piece is the route's finished part, which takes the pose's further turn as
  /// well.</param>
  /// <param name="angle">The block's shape rotation about Y, in degrees.</param>
  /// <returns>The transform <see cref="BenchDrawing.Held"/> gives for the route's pose; null when the route is null or
  /// declares no pose.</returns>
  public static float[]? Hold(ResolvedJob? route, bool finished, float angle) {
    if (route?.Job.Show.Pose is not { } pose)
      return null;
    return BenchDrawing.Held(
      Degrees(pose.Origin)!,
      Degrees(pose.Rotation)!,
      finished ? Degrees(pose.Output) : null,
      angle
    );
  }

  /// <summary>The selection boxes a vice route declares for its piece.</summary>
  /// <param name="route">A vice route; null for none.</param>
  /// <param name="finished">Whether the piece is the route's finished part, whose boxes are the show's output boxes;
  /// the blank and the work on it take its blank boxes.</param>
  /// <returns>The boxes in voxels of the bench's frame facing north from the principal cell's min corner; null when
  /// the route is null or declares none for the piece, which leaves the piece's bounds under its pose to stand.</returns>
  public static IReadOnlyList<Cuboidf>? Boxes(ResolvedJob? route, bool finished) {
    float[][]? declared = finished
      ? route?.Job.Show.OutputBoxes
      : route?.Job.Show.BlankBoxes;
    if (declared is not { Length: > 0 })
      return null;
    return
    [
      .. declared.Select(v => new Cuboidf(v[0], v[1], v[2], v[3], v[4], v[5])),
    ];
  }

  private static Vec3f? Degrees(float[]? v) =>
    v is { Length: 3 } ? new Vec3f(v[0], v[1], v[2]) : null;

  /// <summary>Whether a route's blank lies turned over on the top.</summary>
  /// <param name="route">A vice route; null for none.</param>
  /// <returns>True when the route's show is turned.</returns>
  public static bool TurnedOver(ResolvedJob? route) =>
    route?.Job.Show.Turned == true;
}

/// <summary>Works a vice step: a step counted in hits goes on while held, each finished swing a hit that wears the tool.</summary>
public static class ViceWork {
  /// <summary>Advances a vice route's run by one frame of a hold.</summary>
  /// <param name="run">The run of the seated blank's route.</param>
  /// <param name="world">The world the run resolves byproducts in.</param>
  /// <param name="dt">Seconds held since the last frame; 0 or more.</param>
  /// <param name="active">The player's active-hand slot.</param>
  /// <param name="offhand">The player's off-hand slot.</param>
  /// <param name="effects">Receives the strokes' animation and sound; null plays none.</param>
  /// <param name="goes">False once the hold has nothing more to do: the hands stopped matching or the step
  /// finished.</param>
  /// <returns>What the frame did.</returns>
  public static CraftSequenceProgress Hold(
    CraftSequenceRun run,
    IWorldAccessor world,
    float dt,
    ItemSlot? active,
    ItemSlot? offhand,
    ICraftEffects? effects,
    out bool goes
  ) {
    int before = run.Struck;
    CraftSequenceProgress progress = run.Hold(
      world,
      dt,
      active,
      offhand,
      false,
      effects
    );
    if (progress == CraftSequenceProgress.Working)
      for (int hit = before; hit < run.Struck; hit++)
        Wear(active, world);
    goes =
      progress
        is CraftSequenceProgress.Working
          or CraftSequenceProgress.WaitingForOutput;
    return progress;
  }

  // Each use but the one that ends the step; the finished step wears the tool itself.
  private static void Wear(ItemSlot? slot, IWorldAccessor world) {
    ItemStack? stack = slot?.Itemstack;
    if (slot == null || stack == null || stack.Collectible.Durability <= 0)
      return;
    float chance =
      stack.Collectible.Attributes?[CraftSequenceRun.StepWearAttribute].AsFloat(
        1f
      ) ?? 1f;
    if (world.Rand.NextDouble() >= chance)
      return;
    int left = stack.Collectible.GetRemainingDurability(stack) - 1;
    if (left <= 0)
      slot.Itemstack = null;
    else
      stack.Attributes.SetInt("durability", left);
    slot.MarkDirty();
  }
}
