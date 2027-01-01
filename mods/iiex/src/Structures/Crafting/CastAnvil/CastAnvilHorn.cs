using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Crafting.CastAnvil;

/// <summary>The progress of a bend, written on the piece on the horn so it survives a reheat and a take-off.</summary>
/// <param name="Recipe">The route's job id, or an older key its job answers to.</param>
/// <param name="Step">The route's current step, 1-based.</param>
/// <param name="Hits">Blows struck in the current step.</param>
public readonly record struct HornWork(string Recipe, int Step, int Hits) {
  /// <summary>The attribute tree on the stack that holds the progress.</summary>
  public const string Attribute = "hornwork";

  /// <summary>Reads the progress of <paramref name="stack"/>.</summary>
  /// <param name="stack">The stack to read; null reads as no progress.</param>
  /// <returns>Null when the stack carries none.</returns>
  public static HornWork? Of(ItemStack? stack) =>
    stack?.Attributes.GetTreeAttribute(Attribute) is { } tree
      ? new HornWork(
        tree.GetString("recipe"),
        tree.GetInt("step", 1),
        tree.GetInt("hits")
      )
      : null;

  /// <summary>The step the piece stands at in a route of <paramref name="steps"/>, counted from 1: the saved one, held to
  /// the steps the route has now.</summary>
  /// <param name="steps">The route's steps, at least one.</param>
  public int StepIn(CraftStep[] steps) =>
    System.Math.Max(1, System.Math.Min(Step, steps.Length));

  /// <summary>Writes this progress on <paramref name="stack"/>, replacing what it carried.</summary>
  /// <param name="stack">The stack that takes the progress.</param>
  public void WriteTo(ItemStack stack) {
    var tree = new TreeAttribute();
    tree.SetString("recipe", Recipe);
    tree.SetInt("step", Step);
    tree.SetInt("hits", Hits);
    stack.Attributes[Attribute] = tree;
  }
}

/// <summary>One bending route of a blank on the horn.</summary>
/// <param name="Sequence">The route's steps, each counted in hits, filed under the route's job id.</param>
/// <param name="Output">The part the last blow makes, in the count the route yields.</param>
/// <param name="Blank">How many of the blank leave the hand when the route is seated.</param>
/// <param name="Job">The job behind the route; null for a route no job declares.</param>
public sealed record HornRoute(
  CraftSequence Sequence,
  ItemStack Output,
  int Blank = 1,
  Job? Job = null
) {
  /// <summary>Whether <paramref name="key"/>, as a piece stored it or a pick sent it, names the route: its sequence's
  /// key, or the id or an alias of its job; null names none.</summary>
  public bool Names(string? key) =>
    key != null && (Sequence.Recipe == key || Job?.Answers(key) == true);
}

/// <summary>What the horn takes: the blanks its jobs start from.</summary>
public static class CastAnvilHorn {
  /// <summary>The block-entity packet id of one blow on the horn, past vanilla's anvil packets (1000 to 1003).</summary>
  public const int BlowPacket = 1100;

  /// <summary>The block-entity packet id of a route picked for the blank in hand; its data is the route's job id.</summary>
  public const int SeatPacket = 1101;

  /// <summary>The routes a stack can be worked by, a stack of the size in hand or on the horn; empty for a stack none
  /// takes. Tests replace it.</summary>
  public static System.Func<
    IWorldAccessor,
    ItemStack,
    IReadOnlyList<HornRoute>
  > Routes { get; set; } = HornRoutes.Of;

  /// <summary>Whether a blow counts on <paramref name="stack"/>: an <see cref="IAnvilWorkable"/> answers for itself,
  /// any other blank works at or above half its melting point, as vanilla's ingot does.</summary>
  /// <param name="world">The world the temperature and melting point are read in.</param>
  /// <param name="stack">The piece on the horn.</param>
  public static bool CanWork(IWorldAccessor world, ItemStack stack) =>
    stack.Collectible is IAnvilWorkable workable
      ? workable.CanWork(stack)
      : stack.Collectible.GetTemperature(world, stack)
        >= stack.Collectible.GetMeltingPoint(world, null, new DummySlot(stack))
          / 2;

  /// <summary>The routes a blank in hand is offered: all of <see cref="Routes"/> for one with no progress, and for one
  /// that carries the progress of a route, that route alone.</summary>
  /// <param name="world">The world the routes are read in.</param>
  /// <param name="stack">The stack in hand.</param>
  /// <returns>Empty when the progress names a route the stack no longer takes, in its count, so such a stack
  /// is never seated nor split by a pick.</returns>
  public static IReadOnlyList<HornRoute> Offered(
    IWorldAccessor world,
    ItemStack stack
  ) =>
    HornWork.Of(stack) is { } work
      ? [.. Routes(world, stack).Where(r => r.Names(work.Recipe))]
      : Routes(world, stack);

  /// <summary>Whether a horn route's job takes a stack as its blank, in whatever count.</summary>
  /// <param name="world">The world the jobs resolve in.</param>
  /// <param name="stack">The stack in hand or on the horn; null is not a blank.</param>
  public static bool Takes(IWorldAccessor world, ItemStack? stack) =>
    JobRegistry.Shared.Taking(HornRoutes.Machine, stack, world).Count > 0;
}
