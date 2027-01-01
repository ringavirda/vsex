using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>An iiex stack takes in only its own item: the game offers every item a player picks up to the stacks already
/// held, and one that answers for another item turns it into one more of itself.</summary>
[Collection(SharedIiex.Name)]
public class StackMergeLaw(SharedIiex shared) {
  /// <summary>Whether <paramref name="item"/> decides itself what merges into it, in place of the game's rule of
  /// the same item with the same attributes.</summary>
  private static bool HasOwnRule(CollectibleObject item) =>
    item.GetType()
      .GetMethod(nameof(CollectibleObject.GetMergableQuantity))!
      .DeclaringType != typeof(CollectibleObject)
    || item.CollectibleBehaviors.Any(b =>
      b.GetType()
        .GetMethod(nameof(CollectibleBehavior.GetMergableQuantity))!
        .DeclaringType != typeof(CollectibleBehavior)
    );

  /// <summary>One line for each of <paramref name="others"/> that <paramref name="sink"/> takes in though it is another
  /// item.</summary>
  public static IEnumerable<string> TakenIn(
    CollectibleObject sink,
    IEnumerable<CollectibleObject> others
  ) =>
    others
      .Where(other =>
        other != sink
        && sink.GetMergableQuantity(
          new ItemStack(sink),
          new ItemStack(other),
          EnumMergePriority.AutoMerge
        ) > 0
      )
      .Select(other => $"{sink.Code} takes in {other.Code}");

  private sealed class Swallowing : Item {
    public override int GetMergableQuantity(
      ItemStack sinkStack,
      ItemStack sourceStack,
      EnumMergePriority priority
    ) => sourceStack.StackSize;
  }

  // Fails when an item that takes in everything reads as sound, or as taking in itself (mutant: TakenIn yields nothing).
  [Fact]
  [PlantedDefect(typeof(StackMergeLaw), nameof(TakenIn))]
  public void An_item_that_takes_in_another_is_told() {
    var sink = new Swallowing {
      ItemId = 1,
      Code = new AssetLocation("iiex:planted"),
    };
    var other = new Item { ItemId = 2, Code = new AssetLocation("game:stick") };

    Assert.Equal(
      ["iiex:planted takes in game:stick"],
      TakenIn(sink, [sink, other])
    );
  }

  // Fails when an item with a merge rule of its own takes in another item (mutant: ItemBurden asks only for the grade).
  [Fact]
  public void No_stack_takes_in_another_item() {
    List<CollectibleObject> all =
    [
      .. shared.World.World.Collectibles.Where(c =>
        c is { Id: not 0, Code: not null }
      ),
    ];
    List<CollectibleObject> own =
    [
      .. all.Where(c => c.Code.Domain == "iiex" && HasOwnRule(c)),
    ];
    Premise.NotEmpty(own, "iiex items with a merge rule of their own");

    List<string> found = [.. own.SelectMany(sink => TakenIn(sink, all))];

    Assert.True(
      found.Count == 0,
      $"{found.Count} pairs, among them\n" + string.Join("\n", found.Take(10))
    );
  }
}
