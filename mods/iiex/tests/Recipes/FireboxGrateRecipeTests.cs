using System.Collections.Generic;
using System.Linq;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The grate bar is what the firebox's grid recipe pays for its grate.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FireboxGrateRecipeTests {
  private static SortedDictionary<string, int> Bill(string name) {
    JToken recipe = FurnaceRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Single(r => (string?)r["name"] == name);
    var ingredients = (JObject)recipe["ingredients"]!;
    var bill = new SortedDictionary<string, int>();
    foreach (
      char key in ((string)recipe["ingredientPattern"]!).Where(char.IsLetter)
    ) {
      JToken ingredient = ingredients[key.ToString()]!;
      if ((bool?)ingredient["isTool"] == true)
        continue;
      string code = (string)ingredient["code"]!;
      bill[code] =
        bill.GetValueOrDefault(code) + ((int?)ingredient["quantity"] ?? 1);
    }
    return bill;
  }

  // Fails when the firebox's bars go back to a rod, or its grate takes another count of bars than its three.
  [Fact]
  public void Firebox_takes_three_grate_bars_and_no_rod() {
    SortedDictionary<string, int> bill = Bill("Firebox");

    Assert.Equal(3, bill["iiex:castgratebar"]);
    Assert.DoesNotContain(bill.Keys, k => k.Contains("rod-iron"));
  }
}
