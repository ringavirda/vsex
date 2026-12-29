using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Smithing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Newtonsoft.Json.Linq;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex grid recipe places its keys, matches an input no other family recipe
/// matches, and crafts an oriented block in its creative default; the rules are
/// <see cref="GridRecipes"/>'.</summary>
[GuardOf(typeof(GridRecipes), nameof(GridRecipes.Check))]
public class GridRecipeGuards(ITestOutputHelper output) {
  /// <summary>Finding, and why it stands.</summary>
  private static readonly Dictionary<string, string> Allowed = new();

  /// <summary>Finding, and the defect it records.</summary>
  private static readonly Dictionary<string, string> KnownFindings = new();

  [Fact]
  public void Every_grid_recipe_is_placed_unique_and_crafts_its_creative_default() {
    Premise.Covers(
      DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .Select(DefinitionGoldens.RelativePath),
      "iiex"
    );
    GridRecipes.Result result = GridRecipes.Check(
      "iiex",
      IiexChecks.Grids,
      ("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
    );
    output.WriteLine(
      $"{result.Recipes} grid recipes, {result.Findings.Count} finding(s)"
    );
    foreach (string finding in result.Findings)
      output.WriteLine(finding);

    Assert.True(result.Recipes > 0, "iiex ships no grid recipe");
    FindingLists.Assert(result.Findings, Allowed, KnownFindings);
  }

  // Fails when a recipe's key spends its diagram: consumeDiagram then reads true.
  [Fact]
  public void Every_diagram_key_keeps_its_diagram() {
    var spending = new List<string>();
    int keyed = 0;
    foreach (
      ExRecipeDef def in DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExRecipeDef>()
    ) {
      JToken json = def.ToJson();
      foreach (JToken recipe in json is JArray arr ? arr : [json]) {
        if (recipe["attributes"]?["diagram"] is not { } diagram)
          continue;
        keyed++;
        if ((bool?)recipe["attributes"]!["consumeDiagram"] != false)
          spending.Add($"{def.Location}: {diagram} is spent");
      }
    }

    Assert.True(keyed > 0, "no keyed recipe is read");
    Assert.Empty(spending);
  }

  /// <summary>The recipes that may take vanilla steel: the cutting tools, whose edge cuts metal, and the
  /// chisel recipe that turns a crucible steel work item into its bits.</summary>
  private static readonly Dictionary<string, string[]> Cutting = WithAnvilFaces(
    new() {
      ["iiex:recipes/grid/shearblade.json"] =
      [
        "game:metalplate-steel",
        "iiex:metalplate-cruciblesteel",
      ],
      ["iiex:recipes/grid/die.json"] =
      [
        "game:metalplate-steel",
        "iiex:metalplate-cruciblesteel",
      ],
      ["iiex:recipes/grid/cruciblesteelbits.json"] =
      [
        "game:workitem-cruciblesteel",
        "iiex:metalbit-cruciblesteel",
      ],
      ["iiex:recipes/grid/spentthreaddiebits-steel.json"] =
      [
        "game:metalbit-steel",
      ],
      ["iiex:recipes/grid/spentmachinecutterbits-steel.json"] =
      [
        "game:metalbit-steel",
      ],
      ["iiex:recipes/grid/spentmachinedrillbits-steel.json"] =
      [
        "game:metalbit-steel",
      ],
      ["iiex:recipes/smithing/screwplatesteel.json"] = ["game:ingot-*"],
      ["iiex:recipes/smithing/screwplatecruciblesteel.json"] =
      [
        "iiex:ingot-cruciblesteel",
      ],
      ["iiex:recipes/smithing/threaddiesteel.json"] = ["game:ingot-*"],
      ["iiex:recipes/smithing/threaddiecruciblesteel.json"] =
      [
        "iiex:ingot-cruciblesteel",
      ],
      ["iiex:recipes/smithing/filebitsteel.json"] = ["game:ingot-*"],
      ["iiex:recipes/smithing/filebitcruciblesteel.json"] =
      [
        "iiex:ingot-cruciblesteel",
      ],
      ["iiex:recipes/smithing/scraperbitsteel.json"] = ["game:ingot-*"],
      ["iiex:recipes/smithing/scraperbitcruciblesteel.json"] =
      [
        "iiex:ingot-cruciblesteel",
      ],
      ["iiex:recipes/smithing/bracebitsteel.json"] = ["game:ingot-*"],
      ["iiex:recipes/smithing/bracebitcruciblesteel.json"] =
      [
        "iiex:ingot-cruciblesteel",
      ],
      ["iiex:recipes/smithing/machinecuttersteel.json"] = ["game:ingot-*"],
      ["iiex:recipes/smithing/machinecuttercruciblesteel.json"] =
      [
        "iiex:ingot-cruciblesteel",
      ],
      ["iiex:recipes/smithing/machinedrillsteel.json"] = ["game:ingot-*"],
      ["iiex:recipes/smithing/machinedrillcruciblesteel.json"] =
      [
        "iiex:ingot-cruciblesteel",
      ],
    }
  );

  /// <summary>Adds the steel face recipes, one per ingot in <see cref="AnvilFace.SteelIngots"/>, each admitted
  /// for its own ingot.</summary>
  private static Dictionary<string, string[]> WithAnvilFaces(
    Dictionary<string, string[]> admitted
  ) {
    foreach (string ingot in AnvilFace.SteelIngots)
      admitted[
        $"iiex:recipes/smithing/{AnvilPartRecipeDefinitions.SteelFaceName(ingot)}.json"
      ] = [ingot];
    return admitted;
  }

  // Fails when a recipe outside Cutting takes vanilla steel or a rusty gear.
  [Fact]
  public void No_iiex_recipe_takes_vanilla_steel_or_a_rusty_gear() {
    var named = new List<string>();
    int recipes = 0;
    foreach (
      ExRecipeDef def in DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExRecipeDef>()
    ) {
      recipes++;
      Scan(def.ToJson(), def.Location.ToString(), named);
    }

    Assert.True(recipes > 0, "no iiex recipe definition is read");
    Assert.Empty(named);
  }

  // Fails when Scan admits steel outside Cutting, turns away a listed cutting tool, or lets a metal stock
  // wildcard through with no allowedVariants.
  [Fact]
  public void The_steel_allowance_is_the_cutting_tools_only() {
    JToken steel = JToken.Parse(
      """{ "ingredients": { "P": { "type": "item", "code": "game:metalplate-steel" } } }"""
    );
    var frame = new List<string>();
    var blade = new List<string>();
    var open = new List<string>();
    var iron = new List<string>();
    var crucible = new List<string>();

    Scan(
      JToken.Parse(
        """{ "ingredients": { "P": { "type": "item", "code": "iiex:metalplate-cruciblesteel" } } }"""
      ),
      "iiex:recipes/grid/machines.json",
      crucible
    );
    Scan(steel, "iiex:recipes/grid/machines.json", frame);
    Scan(steel, "iiex:recipes/grid/shearblade.json", blade);
    foreach (string stock in Stock)
      Scan(
        JToken.Parse($$"""{ "type": "item", "code": "{{stock}}" }"""),
        "iiex:recipes/grid/machines.json",
        open
      );
    Scan(
      JToken.Parse(
        """{ "type": "item", "code": "game:metalplate-*", "allowedVariants": ["iron"] }"""
      ),
      "iiex:recipes/grid/machines.json",
      iron
    );

    Assert.Equal(
      ["iiex:recipes/grid/machines.json: game:metalplate-steel"],
      frame
    );
    Assert.Equal(
      ["iiex:recipes/grid/machines.json: iiex:metalplate-cruciblesteel"],
      crucible
    );
    Assert.Empty(blade);
    Assert.Equal(
      [
        "iiex:recipes/grid/machines.json: game:metalplate-*",
        "iiex:recipes/grid/machines.json: game:rod-*",
        "iiex:recipes/grid/machines.json: game:metalnailsandstrips-*",
        "iiex:recipes/grid/machines.json: game:ingot-*",
      ],
      open
    );
    Assert.Empty(iron);
  }

  // Fails when a stock wildcard in Cutting is admitted with allowedVariants beyond steel.
  [Fact]
  public void The_screw_plate_steel_takes_only_the_steel_ingot_variant() {
    JToken ingot = JToken.Parse(
      """{ "type": "item", "code": "game:ingot-*", "allowedVariants": ["steel", "copper"] }"""
    );
    var named = new List<string>();
    Scan(ingot, "iiex:recipes/smithing/screwplatesteel.json", named);

    Assert.Equal(
      ["iiex:recipes/smithing/screwplatesteel.json: game:ingot-*"],
      named
    );
  }

  // Fails when a steel ingredient put on the key is admitted, or a steel face recipe is turned away.
  [Fact]
  public void The_guard_admits_the_steel_face_recipes_only() {
    var faces = new List<string>();
    var key = new List<string>();
    foreach (
      ExRecipeDef def in AnvilPartRecipeDefinitions
        .Definitions("iiex")
        .Where(d => d.Location.ToString().Contains("anvilface"))
    )
      Scan(def.ToJson(), def.Location.ToString(), faces);
    JObject keyRecipe = (JObject)
      AnvilPartRecipeDefinitions
        .Definitions("iiex")
        .Single(d => d.Location.ToString().EndsWith("anvilkey.json"))
        .ToJson()
        .DeepClone();
    keyRecipe["ingredient"] = JObject.Parse(
      """{ "type": "item", "code": "game:ingot-steel" }"""
    );
    Scan(keyRecipe, "iiex:recipes/smithing/anvilkey.json", key);

    Assert.Empty(faces);
    Assert.Equal(
      ["iiex:recipes/smithing/anvilkey.json: game:ingot-steel"],
      key
    );
  }

  // Fails when the steel bit's recipes are turned away by the steel guard, or a bit recipe is no longer found.
  [Fact]
  public void The_steel_bit_passes_the_steel_guard() {
    var named = new List<string>();
    ExRecipeDef[] bits =
    [
      .. DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExRecipeDef>()
        .Where(d => d.Location.ToString().Contains("smithing/bracebit")),
    ];
    foreach (ExRecipeDef def in bits)
      Scan(def.ToJson(), def.Location.ToString(), named);

    Assert.Equal(3, bits.Length);
    Assert.Empty(named);
  }

  // Fails when either source loses its steel shear blade recipe.
  [Fact]
  public void The_steel_shear_blade_comes_from_each_steel_source() {
    var plates = new List<string>();
    foreach (
      ExRecipeDef def in DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExRecipeDef>()
        .Where(d =>
          d.Location.ToString() == "iiex:recipes/grid/shearblade.json"
        )
    )
      foreach (JToken recipe in (JArray)def.ToJson())
        if ((string?)recipe["output"]?["code"] == "iiex:shearblade-steel")
          plates.AddRange(
            ((JObject)recipe["ingredients"]!)
              .PropertyValues()
              .Select(i => (string)i["code"]!)
              .Where(c => c.Contains("metalplate-"))
          );

    Assert.Equal(
      [
        "game:metalplate-iron",
        "game:metalplate-iron",
        "game:metalplate-steel",
        "iiex:metalplate-cruciblesteel",
      ],
      plates.Order(StringComparer.Ordinal)
    );
  }

  /// <summary>The game's metal stock families, each a wildcard over every metal.</summary>
  private static readonly string[] Stock =
  [
    "game:metalplate-*",
    "game:rod-*",
    "game:metalnailsandstrips-*",
    "game:ingot-*",
  ];

  // An exact code is admitted only with no allowedVariants; a stock wildcard only as ["steel"].
  private static bool CuttingVariants(JObject obj, string code) =>
    code.Contains('*')
      ? obj["allowedVariants"] is JArray only
        && only.Count == 1
        && (string?)only[0] == "steel"
      : obj["allowedVariants"] == null;

  private static void Scan(JToken token, string where, List<string> named) {
    switch (token) {
      case JObject obj:
        // The code beside an output is the recipe's own name.
        string? code = obj["output"] == null ? (string?)obj["code"] : null;
        if (
          code != null
          && !(
            Cutting.TryGetValue(where, out string[]? admitted)
            && admitted.Contains(code)
            && CuttingVariants(obj, code)
          )
          && (
            code.EndsWith("-cruciblesteel")
            || code.StartsWith("game:")
              && (
                code == "game:gear-rusty"
                || code.EndsWith("-steel")
                || Stock.Contains(code) && obj["allowedVariants"] == null
                || obj["allowedVariants"] is JArray variants
                  && variants.Any(v => (string?)v == "steel")
              )
          )
        )
          named.Add($"{where}: {code}");
        foreach (JProperty property in obj.Properties())
          Scan(property.Value, where, named);
        break;
      case JArray array:
        foreach (JToken item in array)
          Scan(item, where, named);
        break;
    }
  }
}
