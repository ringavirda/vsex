using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's roll sets, parsed from the emitted definition exactly as the game reads it.</summary>
public static class ShippedRollSets {
  /// <summary>Each shipped set's spec by its <c>type</c> variant, in emit order.</summary>
  public static IReadOnlyDictionary<string, RollSetSpec> Specs { get; } =
    Read();

  /// <summary>The shipped <c>type</c> variants in emit order.</summary>
  public static IEnumerable<string> Types => Specs.Keys;

  /// <summary>The shipped set of <paramref name="type"/> as an item of <paramref name="world"/>, registered on the
  /// first call.</summary>
  public static Item Register(TestWorld world, string type) {
    var code = new AssetLocation($"iiex:rollset-{type}");
    if (world.World.GetItem(code) is { } held)
      return held;
    Item item = world.RegisterItem(code.ToString());
    item.Attributes = new JsonObject(Attributes()[$"*-{type}"]!);
    return item;
  }

  /// <summary>Registers every shipped set in <paramref name="world"/>.</summary>
  public static void RegisterAll(TestWorld world) {
    foreach (string type in Types)
      Register(world, type);
  }

  private static JObject Attributes() =>
    (JObject)
      RollSetItemDefinitions.Definitions("iiex").Single().ToJson()[
        "attributesByType"
      ]!;

  private static Dictionary<string, RollSetSpec> Read() {
    var specs = new Dictionary<string, RollSetSpec>();
    foreach ((string key, JToken? node) in Attributes()) {
      Assert.True(
        RollSetSpec.TryParse(
          new JsonObject(node!)[RollSetSpec.AttributeKey],
          out RollSetSpec? spec,
          out string? error
        ),
        $"shipped set \"{key}\" does not parse: {error}"
      );
      specs[key["*-".Length..]] = spec!;
    }
    return specs;
  }
}
