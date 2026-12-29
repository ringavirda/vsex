using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Items;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Over every shipped iiex recipe: the machines' cutting tools need steel, the hand tools do not.</summary>
public class SteelToolRecipeTests {
  private static readonly Regex MachineTools = new(
    "^iiex:((machinecutter|machinedrill|shearblade|threaddie)-.+|nailcutters|die-rivet|die-bolt)$"
  );

  private sealed record Recipe(
    string File,
    string Output,
    IReadOnlyList<JObject> Spent
  );

  private static readonly IReadOnlyList<Recipe> Recipes =
  [
    .. Directory
      .EnumerateFiles(
        Path.Combine(RepoPaths.Assets("iiex"), "recipes"),
        "*.json",
        SearchOption.AllDirectories
      )
      .SelectMany(Read),
  ];

  // The file's recipes, each with the ingredients it spends.
  private static IEnumerable<Recipe> Read(string file) {
    JToken root = JToken.Parse(File.ReadAllText(file));
    foreach (JToken recipe in root as JArray ?? new JArray(root)) {
      IEnumerable<JToken?> ingredients = recipe["ingredients"] switch {
        JObject keyed => keyed.PropertyValues(),
        JArray listed => listed,
        _ => [recipe["ingredient"]],
      };
      if ((string?)recipe["output"]?["code"] is { } output)
        yield return new Recipe(
          Path.GetFileName(file),
          output,
          [.. ingredients.OfType<JObject>().Where(i => i["isTool"] == null)]
        );
    }
  }

  private static string[] Variants(JObject ingredient) =>
    ingredient["allowedVariants"]?.Values<string>().ToArray()! ?? [];

  // Whether the ingredient takes steel and nothing else, vanilla's or crucible steel.
  private static bool IsSteel(JObject ingredient) =>
    (string)ingredient["code"]! switch {
      "game:metalplate-steel"
      or "game:ingot-steel"
      or "iiex:metalplate-cruciblesteel"
      or "iiex:ingot-cruciblesteel" => true,
      string code => code.Contains('*') && Variants(ingredient) is ["steel"],
    };

  // Fails when a recipe of one of the seven takes no steel (mutations: put the iron ingot's recipe of the cutter,
  // the drill or the thread die back; give the shear blades or a die iron plate for its steel plate).
  [Fact]
  public void No_machine_cutting_tool_is_made_without_steel() {
    var made = Recipes.Where(r => MachineTools.IsMatch(r.Output)).ToList();

    Assert.Equal(
      [
        "die-bolt",
        "die-rivet",
        "machinecutter",
        "machinedrill",
        "nailcutters",
        "shearblade",
        "threaddie",
      ],
      made.Select(r => Regex.Replace(r.Output[5..], "-(steel|iron|\\{.*)$", ""))
        .Distinct()
        .Order(StringComparer.Ordinal)
    );
    Assert.Empty(
      made.Where(r => !r.Spent.Any(IsSteel))
        .Select(r => $"{r.File}: {r.Output}")
    );
  }

  // Whether some recipe gives the code from iron, its own iiex parts of iron too.
  private static bool MadeFromIron(string code) =>
    Recipes.Any(r =>
      r.Output.Replace("{metal}", "iron") == code
      && r.Spent.All(i => {
        string part = ((string)i["code"]!).Replace("{metal}", "iron");
        if (IsSteel(i))
          return false;
        if (part == "game:ingot-*")
          return Variants(i).Contains("iron");
        return !part.StartsWith("iiex:", StringComparison.Ordinal)
          || !part.EndsWith("-iron", StringComparison.Ordinal)
          || MadeFromIron(part);
      })
    );

  // Fails when a hand tool loses its iron route (mutations: drop the iron ingot from the file bit, the scraper bit,
  // the hand drill's bit or the screw plate).
  [Theory]
  [InlineData("iiex:file-iron")]
  [InlineData("iiex:scraper-iron")]
  [InlineData("iiex:bracebit-iron")]
  [InlineData("iiex:screwplate-iron")]
  public void Each_hand_tool_is_made_from_iron(string tool) =>
    Assert.True(MadeFromIron(tool), $"{tool} has no iron recipe");

  // Fails when an iron variant of a tool shows in a creative tab or the handbook, or a steel one is hidden
  // (mutations: CreativeCommon("*") on the itemtype; drop the variant's Unlisted).
  [Theory]
  [InlineData("machinecutter", "iron")]
  [InlineData("machinedrill", "iron")]
  [InlineData("shearblade", "iron")]
  [InlineData("threaddie", "iron,meteoriciron")]
  [InlineData("spentmachinecutter", "iron")]
  [InlineData("spentmachinedrill", "iron")]
  [InlineData("spentthreaddie", "iron,meteoriciron")]
  public void Only_the_steel_tool_is_listed(string code, string unmade) {
    var item = (JObject)
      DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExItemDef>()
        .Single(d => d.Code == code)
        .ToJson();
    var tabs = (JObject)item["creativeinventory"]!;
    var byType = (JObject)item["attributesByType"]!;

    Assert.NotEmpty(tabs.Properties());
    foreach (JProperty tab in tabs.Properties())
      Assert.Equal(["*-steel"], tab.Value.Values<string>());
    foreach (string metal in unmade.Split(','))
      Assert.True((bool?)byType[$"*-{metal}"]!["handbook"]?["exclude"]);
    Assert.Null(byType["*-steel"]?["handbook"]);
  }

  // Fails when bits still list a worn-out tool nobody can make under Created by, or a steel one is left out
  // (mutation: drop showInCreatedBy from the chisel recipe).
  [Fact]
  public void Only_the_steel_spent_tools_show_under_created_by() {
    ExRecipeDef[] chisels = [.. SpentToolRecipeDefinitions.Definitions("iiex")];

    Assert.NotEmpty(chisels);
    foreach (ExRecipeDef chisel in chisels) {
      bool shown =
        (bool?)((JArray)chisel.ToJson())[0]["showInCreatedBy"] ?? true;
      Assert.Equal(
        chisel
          .Location.ToString()
          .EndsWith("-steel.json", StringComparison.Ordinal),
        shown
      );
    }
  }
}
