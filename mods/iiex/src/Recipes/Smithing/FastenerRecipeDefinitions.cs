using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Fasteners;

namespace IronIndustryExpanded.Recipes.Smithing;

/// <summary>Smithing (anvil) recipes for the bolt blank, the rivet, the screw plate and the thread die, each forged from one ingot: the blank and the rivet from iron, the screw plate from iron or steel, the die from
/// steel only; steel is vanilla's or crucible steel.</summary>
public class FastenerRecipeDefinitions : IExRecipeDefProvider {
  private static object Ingot(params string[] metals) =>
    new {
      type = "item",
      code = "game:ingot-*",
      name = "metal",
      allowedVariants = metals,
    };

  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "smithing", "boltblank")
        .Body(
          new
          {
            ingredient = Ingot("iron"),
            name = "Bolt blanks",
            // Four T blanks on the bar, two a side; each head is two layers thick; each blank stands for a bundle of two.
            pattern = new[]
            {
              new[]
              {
                "#__#__#",
                "#######",
                "#__#__#",
                "___#___",
                "#__#__#",
                "#######",
                "#__#__#",
              },
              new[]
              {
                "#_____#",
                "#_____#",
                "#_____#",
                "_______",
                "#_____#",
                "#_____#",
                "#_____#",
              },
            },
            code = "boltblank-{metal}",
            output = new
            {
              type = "item",
              code = $"{domain}:boltblank",
              stacksize = 8,
            },
          }
        ),
      ExRecipeDef
        .Create(domain, "smithing", "rivet")
        .Body(
          new
          {
            ingredient = Ingot("iron"),
            name = "Rivets",
            // Four rivets on the bar, two a side; each a head with a domed crown on one shank.
            pattern = new[]
            {
              new[]
              {
                "#__#__#",
                "#######",
                "#__#__#",
                "___#___",
                "#__#__#",
                "#######",
                "#__#__#",
              },
              new[]
              {
                "_______",
                "#_____#",
                "_______",
                "_______",
                "_______",
                "#_____#",
                "_______",
              },
            },
            code = "rivet-{metal}",
            output = new
            {
              type = "item",
              code = $"{domain}:{FastenerItemDefinitions.RivetCode}",
              stacksize = FastenerItemDefinitions.RivetPilesPerIngot,
            },
          }
        ),
      ExRecipeDef
        .Create(domain, "smithing", "shaftkey")
        .Body(
          new
          {
            ingredient = Ingot("iron"),
            name = "Shaft keys",
            // Eight gib-head keys on the bar, four a side, point to the bar, gib up at the far end.
            pattern = new[]
            {
              new[]
              {
                "#######",
                "___#___",
                "#######",
                "___#___",
                "#######",
                "___#___",
                "#######",
              },
              new[]
              {
                "#_____#",
                "_______",
                "#_____#",
                "_______",
                "#_____#",
                "_______",
                "#_____#",
              },
            },
            code = "shaftkey-{metal}",
            output = new
            {
              type = "item",
              code = $"{domain}:{FastenerItemDefinitions.ShaftKeyCode}",
              stacksize = 8,
            },
          }
        ),
      ScrewPlate(
        domain,
        "screwplate",
        "screwplate-{metal}",
        Ingot("iron", "meteoriciron")
      ),
      ScrewPlate(domain, "screwplatesteel", "screwplate-steel", Ingot("steel")),
      ScrewPlate(
        domain,
        "screwplatecruciblesteel",
        "screwplate-steel",
        new { type = "item", code = $"{domain}:ingot-cruciblesteel" },
        "-cruciblesteel"
      ),
      ThreadDie(domain, "threaddiesteel", "threaddie-steel", Ingot("steel")),
      ThreadDie(
        domain,
        "threaddiecruciblesteel",
        "threaddie-steel",
        new { type = "item", code = $"{domain}:ingot-cruciblesteel" },
        "-cruciblesteel"
      ),
    ];

  /// <summary>A thread die forged from one ingot: four chasers on a plate, a nut tap below them.</summary>
  private static ExRecipeDef ThreadDie(
    string domain,
    string name,
    string code,
    object ingredient,
    string codeSuffix = ""
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", name)
      .Body(
        new {
          ingredient,
          name = "Thread die",
          pattern = new[]
          {
            new[] { "#_#_#_#", "#_#_#_#", "#_#_#_#", "_______", "_#####_" },
          },
          code = code + codeSuffix,
          output = new { type = "item", code = $"{domain}:{code}" },
        }
      );

  /// <summary>A screw plate forged from one ingot: a plate with three holes and a grip at each end.</summary>
  private static ExRecipeDef ScrewPlate(
    string domain,
    string name,
    string code,
    object ingredient,
    string codeSuffix = ""
  ) =>
    ExRecipeDef
      .Create(domain, "smithing", name)
      .Body(
        new {
          ingredient,
          name = "Screw plate",
          pattern = new[] { new[] { "_#######_", "##_#_#_##", "_#######_" } },
          code = code + codeSuffix,
          output = new { type = "item", code = $"{domain}:{code}" },
        }
      );
}
