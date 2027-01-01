using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The blower's two diagrams: the patterns and core boxes each one holds, how their boards lie, the
/// steps that work them, and the insignia of their trade.</summary>
public class DiagramTests : LoadedTest {
  private Dictionary<string, List<GridRecipe>> Carved() =>
    World
      .World.GridRecipes.Where(r =>
        r.Output.Code.Domain == "bbm"
        && (
          r.Output.Code.Path.StartsWith("pattern-")
          || r.Output.Code.Path.StartsWith("corebox-")
        )
      )
      .GroupBy(r => RecipeDiagram.Of(r)!)
      .ToDictionary(g => g.Key, g => g.ToList());

  // Fails when a pattern or the core box is keyed to another diagram or to none.
  [Theory]
  [InlineData(
    "blower",
    "pattern-crosssole pattern-deck pattern-framehalf pattern-guide pattern-soleplate pattern-toprail"
  )]
  [InlineData(
    "machinery",
    "corebox-barrel pattern-barrel pattern-cover pattern-crankwheel pattern-crosshead pattern-piston pattern-rod pattern-throw"
  )]
  public void A_diagram_holds_the_patterns_of_its_part_of_the_machine(
    string diagram,
    string parts
  ) {
    Dictionary<string, List<GridRecipe>> carved = Carved();

    Assert.Equal(2, carved.Count);
    Assert.Equal(
      parts.Split(' '),
      carved["bbm:diagram-" + diagram]
        .Select(r => r.Output.Code.Path.Replace("cast-blower-", ""))
        .Order()
    );
  }

  // Fails when two patterns or core boxes of one diagram lay their boards alike, the whole shape moved on the grid included.
  [Fact]
  public void No_two_patterns_of_a_diagram_lay_their_boards_in_one_shape() {
    foreach ((string diagram, List<GridRecipe> recipes) in Carved()) {
      string[] shapes = [.. recipes.Select(Shape)];

      Assert.True(
        shapes.Distinct().Count() == shapes.Length,
        diagram + ": " + string.Join(" | ", shapes)
      );
    }
  }

  // Fails when a pattern or the core box has no knife step, or a step names no recipe.
  [Fact]
  public void Every_pattern_and_core_box_is_carved_with_a_knife() {
    string[] carved =
    [
      .. Carved().SelectMany(d => d.Value).Select(r => r.Name.ToString()),
    ];
    JObject catalogue = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("bbm"),
          "config",
          "craftsequences",
          "workbench.json"
        )
      )
    );

    Assert.Equal(
      carved.Order(),
      catalogue["sequences"]!.Select(s => (string)s["recipe"]!).Order()
    );
    Assert.All(
      carved,
      name =>
        Assert.Equal(
          "game:knife-*",
          CraftSequenceRegistry
            .Shared.Sequence(BlockEntityWorkbench.Machine, name)
            ?.Steps.Single()
            .Tool
        )
    );
  }

  private static string Shape(GridRecipe recipe) {
    string cells = recipe.IngredientPattern.Replace(",", "");
    (int Row, int Column)[] boards =
    [
      .. Enumerable
        .Range(0, cells.Length)
        .Where(i => cells[i] == 'P')
        .Select(i => (i / recipe.Width, i % recipe.Width)),
    ];
    int top = boards.Min(b => b.Row);
    int left = boards.Min(b => b.Column);
    return string.Join(
      " ",
      boards.Select(b => $"{b.Row - top},{b.Column - left}")
    );
  }

  // Fails when the trade of any loaded diagram, the blower's or iiex's, ships no 5 x 5 texture: its row in the
  // design table has no mark, or a stretched one.
  [Fact]
  public void Every_diagrams_trade_has_a_5x5_insignia() {
    string[] trades =
    [
      .. World
        .World.Items.Where(RecipeDiagram.IsDiagram)
        .Select(i => DiagramTypes.Trade(World.World, i))
        .Distinct(),
    ];

    Assert.Contains("bbm:blowing", trades);
    Assert.All(
      trades,
      trade => {
        AssetLocation asset = DiagramCategoryPane.InsigniaAsset(trade);
        string file = Path.Combine(RepoPaths.Assets(asset.Domain), asset.Path);
        Assert.True(File.Exists(file), $"{trade} has no {file}");
        byte[] head = File.ReadAllBytes(file);
        Assert.Equal((5, 5), (head[19], head[23]));
      }
    );
  }
}
