using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every collectible and block behaviour on every item and block of the loaded game has a class
/// name in the registry, the name the type packet writer sends and the client reads back. Judged on the
/// server-side registry the harness loads, with the casing irons and the worked-step blanks attached as the mod system attaches them.</summary>
[Collection(SharedIiex.Name)]
public class BehaviourClassGuards(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  // Fails when a behaviour type nobody registered sits on a collectible or block: the client's type packet then reads a null code.
  [Fact]
  public void Every_behaviour_on_the_loaded_game_has_a_registered_class_name() {
    CasingIrons.Attach(_world.Api);
    WorkedStepShapes.Attach(_world.Api);
    IronIndustryExpanded.Structures.Casting.Patterns.CollectibleBehaviorPatternPourInfo.Attach(
      _world.Api
    );
    IClassRegistryAPI registry = _world.Api.ClassRegistry;

    CollectibleObject[] corpus =
    [
      .. Premise.NotEmpty(
        _world
          .World.Items.Where(i => i?.Code != null)
          .Cast<CollectibleObject>()
          .Concat(_world.World.Blocks.Where(b => b is { Id: not 0 })),
        "items and blocks of the loaded game"
      ),
    ];

    IReadOnlyList<string> unnamed = Unnamed(corpus, registry);

    Assert.True(
      unnamed.Count == 0,
      "Behaviours with no registered class name:\n" + string.Join("\n", unnamed)
    );
  }

  // Fails when Unnamed skips a behaviour type the registry has no name for, so an unregistered type passes.
  [Fact]
  [PlantedDefect(typeof(BehaviourClassGuards), nameof(Unnamed))]
  public void An_unregistered_behaviour_type_is_named() {
    var item = new Item { Code = new AssetLocation("test:planted") };
    item.CollectibleBehaviors = [new Unregistered(item)];

    string line = Assert.Single(Unnamed([item], _world.Api.ClassRegistry));

    Assert.Equal($"test:planted: {typeof(Unregistered).FullName}", line);
  }

  private sealed class Unregistered(CollectibleObject collObj)
    : CollectibleBehavior(collObj);

  /// <summary>The behaviours of <paramref name="collectibles"/> whose type has no class name in
  /// <paramref name="registry"/>, as <c>code: type</c>, each once, in order; empty when every one is named.</summary>
  public static IReadOnlyList<string> Unnamed(
    IEnumerable<CollectibleObject> collectibles,
    IClassRegistryAPI registry
  ) =>
    [
      .. collectibles
        .SelectMany(c =>
          c.CollectibleBehaviors.Select(b =>
            (Code: c.Code.ToString(), Behavior: b)
          )
        )
        .Where(e => ClassNameOf(registry, e.Behavior) == null)
        .Select(e => $"{e.Code}: {e.Behavior.GetType().FullName}")
        .Distinct()
        .Order(),
    ];

  // The name the block and item type packet writers send for a behaviour: block behaviours by the block registry, the rest by the collectible one.
  private static string? ClassNameOf(
    IClassRegistryAPI registry,
    CollectibleBehavior behavior
  ) =>
    behavior is BlockBehavior
      ? registry.GetBlockBehaviorClassName(behavior.GetType())
      : registry.GetCollectibleBehaviorClassName(behavior.GetType());
}
