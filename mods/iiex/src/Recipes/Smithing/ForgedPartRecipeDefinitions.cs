using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Forgings;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the lever, link, pull hook, rack bar and crank handle, each forged from one iron ingot.</summary>
public class ForgedPartRecipeDefinitions : IExRecipeDefProvider {
  private static object Ingot() =>
    new {
      type = "item",
      code = "game:ingot-*",
      name = "metal",
      allowedVariants = new[] { "iron" },
    };

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      Part(
        domain,
        "lever",
        "Lever",
        ForgedPartItemDefinitions.LeverCode,
        // Boss (3x3, two layers), arm (two layers), eye (3x3 ring, one layer).
        [
          ["###_____###", "#########_#", "###_____###"],
          ["###________", "########___", "###________"],
        ]
      ),
      Part(
        domain,
        "link",
        "Link",
        ForgedPartItemDefinitions.LinkCode,
        // Two 3x3 eyes on a bar, two layers.
        [
          ["###___###", "#_#####_#", "###___###"],
          ["###___###", "#_#####_#", "###___###"],
        ]
      ),
      Part(
        domain,
        "pullhook",
        "Pull hook",
        ForgedPartItemDefinitions.PullHookCode,
        // Eye (one layer), shank, bill turned back (two layers).
        [
          ["###________", "#_#########", "###_______#", "_______####"],
          ["___________", "___########", "__________#", "_______####"],
        ]
      ),
      Part(
        domain,
        "rackbar",
        "Rack bar",
        ForgedPartItemDefinitions.RackBarCode,
        // An 11-long bar with six teeth, two layers.
        [
          ["###########", "#_#_#_#_#_#"],
          ["###########", "#_#_#_#_#_#"],
        ]
      ),
      Part(
        domain,
        "crankhandle",
        "Crank handle",
        ForgedPartItemDefinitions.CrankHandleCode,
        // Boss with a square eye, arm, grip forged flat across the rows.
        [
          ["###______", "#_#######", "###_____#", "________#", "________#"],
          ["###______", "#_#######", "###_____#", "________#", "________#"],
        ]
      ),
    ];

  private static ExRecipeDef Part(
    string domain,
    string name,
    string title,
    string code,
    string[][] pattern
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", name)
      .Body(
        new {
          ingredient = Ingot(),
          name = title,
          pattern,
          code = $"{code}-{{metal}}",
          output = new {
            type = "item",
            code = $"{domain}:{code}",
            stacksize = 1,
          },
        }
      );
}
