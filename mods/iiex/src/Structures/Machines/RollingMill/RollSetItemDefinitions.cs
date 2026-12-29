using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Items.MachineParts;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// The iiex roll sets: the swappable tooling that decides what a rolling mill makes. Each variant
/// carries its own <see cref="RollSetSpec"/> in a <c>rollset</c> attribute.
/// </summary>
public class RollSetItemDefinitions : IExItemDefProvider {
  // One roll set's spec, as a variant's nested attribute.
  // Declared in double, not float: a float widened to JSON leaks its binary error.
  private static object Set(
    string family,
    string[] accepts,
    double barrelWidth,
    double rollRadius,
    double minTorque,
    int materialUnits
  ) =>
    new {
      materialUnits,
      rollset = new {
        schema = RollSetSpec.CurrentSchema,
        family,
        accepts,
        barrelWidth,
        rollRadius,
        minTorque,
      },
    };

  /// <summary>Each entry maps a set's <c>type</c> variant to its attributes, in emit order.</summary>
  private static readonly Dictionary<string, object> Sets = new() {
    ["flat"] = Set(
      "flat",
      ["castbillet", "bloom"],
      barrelWidth: 2.0,
      rollRadius: 3.7,
      minTorque: 0.2,
      materialUnits: LatheTurnedItemDefinitions.FlatTopUnits
        + LatheTurnedItemDefinitions.FlatBottomUnits
    ),
    ["flatwide"] = Set(
      "flatwide",
      ["castbloom", "castslab", "bloom", "pile4"],
      barrelWidth: 24.0,
      rollRadius: 3.0,
      minTorque: 0.5,
      materialUnits: 2 * LatheTurnedItemDefinitions.FlatWideUnits
    ),
    ["grooved"] = Set(
      "grooved",
      [
        "castbillet",
        "bloom",
        "pile2",
        "pile4",
        "rodpile",
        "squarebar",
        "smallsquare",
      ],
      barrelWidth: 24.0,
      rollRadius: 3.7,
      minTorque: 0.3,
      materialUnits: LatheTurnedItemDefinitions.GroovedTopUnits
        + LatheTurnedItemDefinitions.GroovedBottomUnits
    ),
  };

  private static readonly string[] SetTypes = [.. Sets.Keys];

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [RollSet(domain)];

  private static ExItemDef RollSet(string domain) {
    var byType = new Dictionary<string, object>();
    foreach ((string type, object json) in Sets)
      byType["*-" + type] = json;

    var def = ExItemDef
      .Create(domain, "rollset", "machined/rollset")
      .HiddenInHand()
      // Fallback only; every shipped type has its own roll art below.
      .Shape("game:item/ingot")
      .TextureAll("iiex:block/metal/castiron")
      .VariantGroup("type", SetTypes)
      .MaxStackSize(1)
      .GuiTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = 0.5,
            z = 0.5,
          },
          scale = 0.55,
        }
      );

    foreach (string type in SetTypes)
      def.ShapeByType("*-" + type, $"{domain}:item/rollers-{type}");

    return def.RootKey("attributesByType", byType).CreativeCommon("*");
  }
}
