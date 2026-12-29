using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every smithing plan keeps its metal supported: the anvil never leaves a voxel above the first layer over air.</summary>
public class SmithingPlanSupportTests {
  private const string Domain = "iiex";
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  /// <summary>The cells of <paramref name="pattern"/> (layers of rows of characters, layer 0 the bottom) that hold
  /// metal over a cell that does not, as "layer L row R col C".</summary>
  private static List<string> Unsupported(JToken pattern) {
    string[][] layers = pattern
      .Select(l => l.Select(r => (string)r!).ToArray())
      .ToArray();
    var cells = new List<string>();
    for (int l = 1; l < layers.Length; l++)
      for (int r = 0; r < layers[l].Length; r++)
        for (int c = 0; c < layers[l][r].Length; c++)
          if (layers[l][r][c] == '#' && layers[l - 1][r][c] != '#')
            cells.Add($"layer {l} row {r} col {c}");
    return cells;
  }

  private static IEnumerable<(string Code, JToken Pattern)> Plans(
    IEnumerable<ExRecipeDef> defs
  ) =>
    defs.Where(d => d.Category == "smithing")
      .SelectMany(d =>
        d.ToJson() switch {
          JArray many => many.Select(t => (d.Code, t)),
          JToken one => [(d.Code, one)],
        }
      )
      .Where(p => p.Item2["pattern"] != null)
      .Select(p => (p.Code, p.Item2["pattern"]!));

  // Fails when any iiex smithing plan has a voxel in a layer above the first with no metal under it.
  [Fact]
  public void Every_smithing_plan_rests_on_metal() {
    string[] bad = Plans(
        DefinitionGoldens.Collect(Domain, Mod).OfType<ExRecipeDef>()
      )
      .Select(p => (p.Code, Cells: Unsupported(p.Pattern)))
      .Where(p => p.Cells.Count > 0)
      .Select(p => $"{p.Code}: {string.Join(", ", p.Cells)}")
      .ToArray();

    Assert.True(
      bad.Length == 0,
      "smithing plans with metal over air:\n  " + string.Join("\n  ", bad)
    );
  }

  // Fails when the check passes a plan whose one upper voxel has no metal under it.
  [Fact]
  public void An_upper_voxel_over_air_is_named() {
    ExRecipeDef recipe = ExRecipeDef
      .Create(Domain, "smithing", "probe")
      .Body(
        new { pattern = new[] { new[] { "#_", "##" }, new[] { "_#", "#_" } } }
      );

    string[] cells = Plans([recipe])
      .SelectMany(p => Unsupported(p.Pattern))
      .ToArray();

    Assert.Equal(["layer 1 row 0 col 1"], cells);
  }

  // Fails when a smithing recipe outputs a machine gear: gears are cut from cast blanks.
  [Fact]
  public void No_smithing_recipe_outputs_a_machine_gear() {
    string[] gears = DefinitionGoldens
      .Collect(Domain, Mod)
      .OfType<ExRecipeDef>()
      .Where(d => d.Category == "smithing")
      .SelectMany(d =>
        d.ToJson() switch {
          JArray many => many.Select(t => (d.Code, t)),
          JToken one => [(d.Code, one)],
        }
      )
      .Where(p =>
        ((string?)p.t["output"]?["code"])?.StartsWith("iiex:gear-") == true
      )
      .Select(p => p.Code)
      .ToArray();

    Assert.True(
      gears.Length == 0,
      "smithing recipes outputting iiex:gear-*: " + string.Join(", ", gears)
    );
  }
}
