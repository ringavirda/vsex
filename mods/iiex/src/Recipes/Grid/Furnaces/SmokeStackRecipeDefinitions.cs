using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Furnaces;

/// <summary>Code-first recipes of the smoke stack's intake and its brick flues, made at the workbench under its diagram.</summary>
public class SmokeStackRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) {
    string diagram = $"{domain}:diagram-smokestack";
    return
    [
      BrickFlueRecipeDefinitions.AtBench(
        ExRecipeDef
          .Create(domain, "grid", "smokestack")
          .Grid(r =>
            r.Name("Smoke Stack Intake")
              .Pattern("R,B,M")
              .Size(1, 3)
              .Diagram(diagram)
              .Ingredient("R", IronRod(1))
              .Ingredient(
                "B",
                i =>
                  i.Item("game:burnedbrick-*")
                    .Named("brick", BrickFlueDefinitions.CommonBricks)
                    .Quantity(1)
              )
              .Ingredient("M", Mortar(1))
              .OutputBlock($"{domain}:smokestack-intake-{{brick}}-n")
          ),
        domain,
        diagram
      ),
    ];
  }
}
