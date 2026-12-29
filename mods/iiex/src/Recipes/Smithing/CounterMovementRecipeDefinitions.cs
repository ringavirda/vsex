using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipe for the stroke counter's wheel train, <c>iiex:countermovement</c>, from one iron ingot.</summary>
public class CounterMovementRecipeDefinitions : IExRecipeDefProvider {
  /// <summary>Two layers: four ratchet wheels in a meshed train, the lever lying across the near pair on layer 1.</summary>
  public static readonly string[][] Plan =
  [
    [
      "###_###",
      "#_###_#",
      "###_###",
      "__#____",
      "###_###",
      "#_###_#",
      "###_###",
    ],
    [
      "_______",
      "__#____",
      "__#____",
      "__#____",
      "__#____",
      "__#____",
      "_______",
    ],
  ];

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "smithing", "countermovement")
        .Body(
          new
          {
            ingredient = new { type = "item", code = "game:ingot-iron" },
            name = "Counter movement",
            pattern = Plan,
            code = "countermovement",
            output = new { type = "item", code = $"{domain}:countermovement" },
          }
        ),
    ];
}
