using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the crucible hearth's exported shape: the element names and the one cell it occupies.</summary>
public class CrucibleHearthShapeTests {
  private static readonly string Path = System.IO.Path.Combine(
    RepoPaths.Assets("iiex"),
    "shapes",
    "furnace",
    "cruciblehearth.json"
  );

  private static JObject Shape() => JObject.Parse(File.ReadAllText(Path));

  /// <summary>Every element in the tree, as <c>Parent/Child</c> for a nested one.</summary>
  private static IEnumerable<string> Names(JToken? elements, string prefix = "") {
    foreach (JToken e in elements ?? new JArray()) {
      string name = (string)e["name"]!;
      yield return prefix + name;
      foreach (string child in Names(e["children"], prefix + name + "/"))
        yield return child;
    }
  }

  /// <summary>The shape carries the four pots, their stands, covers and the fuel bed as named groups.</summary>
  [Fact]
  public void The_hearth_carries_the_groups_the_code_will_name() {
    var names = Names(Shape()["elements"]).ToHashSet();

    Assert.Contains("Base/Masonry", names);
    Assert.All(
      new[] { 1, 2, 3 },
      n => Assert.Contains($"Base/Firebar{n}", names)
    );
    foreach (int n in new[] { 1, 2, 3, 4 }) {
      Assert.Contains($"Base/ClayStand{n}", names);
      Assert.Contains($"Crucibles/Crucible{n}", names);
      Assert.Contains($"FillingBlisterSteel/BlisterSteel{n}", names);
      Assert.Contains($"FillingSlag/Slag{n}", names);
      Assert.Contains($"Covers/Cover{n}", names);
    }
  }

  /// <summary>The fuel bed is named exactly as the firebox mesher names its own.</summary>
  [Fact]
  public void The_fuel_bed_matches_what_the_firebox_mesher_emits() {
    var names = Names(Shape()["elements"]).ToHashSet();
    List<string> full = BlockFirebox.ElementsFor(
      null,
      FuelBedText.DefaultLayersPerCell
    );

    Assert.All(
      full.Where(e => e.Contains("CokeL")),
      element => Assert.Contains(element, names)
    );
    Assert.Equal(6, names.Count(n => n.StartsWith("Coke/CokeL")));
  }

  /// <summary>The hearth occupies a single cell, holding all four pots.</summary>
  [Fact]
  public void The_hearth_is_a_single_cell() {
    double[] lo = [16, 16, 16];
    double[] hi = [0, 0, 0];

    void Walk(JToken? elements) {
      foreach (JToken e in elements ?? new JArray()) {
        if (e["from"] is JArray from && e["to"] is JArray to)
          for (int i = 0; i < 3; i++) {
            lo[i] = System.Math.Min(
              lo[i],
              System.Math.Min((double)from[i], (double)to[i])
            );
            hi[i] = System.Math.Max(
              hi[i],
              System.Math.Max((double)from[i], (double)to[i])
            );
          }
        Walk(e["children"]);
      }
    }
    Walk(Shape()["elements"]);

    Assert.Equal([-1d, -1d, 0d], lo);
    Assert.Equal([16d, 14d, 16d], hi);
  }

  /// <summary>Every texture in the export resolved to an asset code, not an absolute file path.</summary>
  [Fact]
  public void Every_texture_resolved_to_an_asset_code() {
    foreach (JProperty texture in ((JObject)Shape()["textures"]!).Properties()) {
      string value = (string)texture.Value!;
      Assert.Contains(':', value);
      Assert.DoesNotContain(":/", value);
    }
  }
}
