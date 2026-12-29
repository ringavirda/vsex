using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The item shapes of a casting's product keep the casting's own parts and size where the product is
/// the casting worked, and the take-off draws the cogs its stage pays.</summary>
public class KitShapeGuards {
  private static JObject Shape(string path) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", path + ".json")
      )
    );

  /// <summary>The axes on which a held item's size is off its casting's.</summary>
  /// <param name="cast">The casting's extents in voxels, x y z.</param>
  /// <param name="item">The item's extents in voxels, x y z.</param>
  /// <returns>One line per axis that differs by more than 0.1 voxel; empty when the sizes match.</returns>
  public static IReadOnlyList<string> SizeFaults(
    double[] cast,
    double[] item
  ) =>
    [
      .. Enumerable
        .Range(0, 3)
        .Where(a => System.Math.Abs(item[a] - cast[a]) > 0.1)
        .Select(a => $"axis {a}: {item[a]} against the cast's {cast[a]}"),
    ];

  /// <summary>The extents of a shape's drawn elements.</summary>
  /// <param name="shape">A shape file's root.</param>
  /// <returns>The size along x, y and z in voxels, rounded to 0.01.</returns>
  public static double[] Extents(JToken shape) {
    JToken[] leaves =
    [
      .. shape["elements"]!
        .SelectTokens("$..*")
        .OfType<JObject>()
        .Where(e => e["faces"] != null && e["name"] != null),
    ];
    return
    [
      .. Enumerable
        .Range(0, 3)
        .Select(a =>
          System.Math.Round(
            leaves.Max(l => (double)l["to"]![a]!)
              - leaves.Min(l => (double)l["from"]![a]!),
            2
          )
        ),
    ];
  }

  // Fails when the held bracket bundle draws the foot bracket where it stands on the machine, 17 voxels off the
  // top bracket, instead of beside it as the cast pair lies.
  [Fact]
  public void The_bracket_bundle_is_the_size_of_the_cast_pair() {
    double[] cast = Premise
      .NotEmpty(
        Extents(Shape("item/cast-drillpress-brackets")),
        "extents of the cast pair"
      )
      .ToArray();
    double[] bundle = Extents(Shape("item/drillpress-brackets"));

    Assert.Empty(SizeFaults(cast, bundle));
  }

  // Fails when an item a voxel too long on one axis passes as the casting's size (mutant: SizeFaults returns an empty
  // list).
  [Fact]
  [PlantedDefect(typeof(KitShapeGuards), nameof(SizeFaults))]
  public void An_item_off_its_castings_size_is_named() {
    static JObject Box(int to) =>
      JObject.Parse(
        $$$"""{"elements":[{"name":"A","from":[0,0,0],"to":[{{{to}}},4,4],"faces":{}}]}"""
      );

    Assert.Empty(SizeFaults(Extents(Box(8)), Extents(Box(8))));
    Assert.Equal(
      ["axis 0: 9 against the cast's 8"],
      SizeFaults(Extents(Box(8)), Extents(Box(9)))
    );
  }

  // Fails when the pit wheel item draws a part the cast wheel lacks (the cogs are paid at the take-off's own stage).
  [Fact]
  public void The_pit_wheel_item_has_the_cast_wheels_parts() {
    string[] parts(string path) =>
      [
        .. Shape(path)
          .SelectTokens("$..[?(@.name)]")
          .Where(e => e["children"] is not JArray { Count: > 0 })
          .Select(e => (string)e["name"]!)
          .Where(n => !n.StartsWith("Hub"))
          .Order(),
      ];

    Assert.Equal(
      parts("castiron/item/cast-takeoff-pitwheel"),
      parts("item/takeoff-pitwheel")
    );
  }

  // Fails when the take-off's cog stage no longer names the Cogs group its shape draws, 36 cogs of it.
  [Fact]
  public void The_take_off_still_draws_its_cogs() {
    Assert.Contains(
      BlockTakeoff
        .Definitions("iiex")
        .SelectMany(d =>
          DefinitionLayouts.Resolved(d).SelectTokens("$..addElements[*]")
        )
        .Select(t => (string?)t),
      p => p == "WheelShaft/Cogs"
    );

    JToken cogs = Shape("mpenergy/takeoff")
      .SelectTokens("$..children[?(@.name == 'Cogs')]")
      .Single();
    Assert.Equal(36, cogs["children"]!.Count());
  }
}
