using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Structures.Casting.Patterns;

namespace IronIndustryExpanded.Structures.Casting;

/// <summary>Sand cores for cored castings: a wood core box, the green core rammed in it and the dry core it dries to.</summary>
public class CoreItemDefinitions : IExItemDefProvider {
  /// <summary>The core kinds, each the code suffix of its core box, green core and dry core.</summary>
  public static readonly string[] Kinds =
  [
    "castpipestraight",
    "castpipebend",
    "castpipetjunction",
    "castpipexjunction",
    "castpipejunction",
    "castpipecorner",
    "castcolumnround",
    "castcolumnsquare",
    "casthollowfirereducer",
    "casthollowfirenozzle",
    "casthollowfiretueiron",
    "casthollowfirecock",
    "casttuyere",
    "castshaperram",
    "castdrillpresscolumn",
    "castdrillpresshead",
    "castvalvebodymain",
  ];

  /// <summary>The code path every green core starts with.</summary>
  public const string GreenPrefix = "greensandcore-";

  /// <summary>The code path every dry core starts with.</summary>
  public const string DryPrefix = "drysandcore-";

  /// <summary>In-game hours a green core takes to dry.</summary>
  public const int DryingHours = 24;

  private static ItemViewKind ViewOf(string core) =>
    core == "castpipestraight" ? ItemViewKind.Bar : ItemViewKind.Lump;

  public static IEnumerable<ExItemDef> Definitions(string domain) {
    foreach (string core in Kinds) {
      yield return CoreBox(domain, core).HiddenIfKit();
      yield return GreenCore(domain, core);
      yield return DryCore(domain, core);
    }
  }

  private static ExItemDef CoreBox(string domain, string core) =>
    ExItemDef
      .Create(domain, $"corebox-{core}", $"casting/corebox-{core}")
      .Shape($"{domain}:item/corebox-{core}")
      .MaxStackSize(1)
      .RootKey("durability", PatternItemDefinitions.WoodenPatternDurability)
      .Views(ViewOf(core))
      .CreativeCommon("*");

  private static ExItemDef GreenCore(string domain, string core) =>
    ExItemDef
      .Create(domain, $"{GreenPrefix}{core}", $"casting/greensandcore-{core}")
      .Shape($"{domain}:item/drysandcore-{core}")
      .Texture("sand", GreenSandItemDefinitions.Texture)
      .Attribute("sandcore", "green")
      .MaxStackSize(8)
      .MaterialDensity(1600)
      .RootKey(
        "transitionableProps",
        new[]
        {
          new
          {
            type = "Dry",
            freshHours = new { avg = 0 },
            transitionHours = new { avg = DryingHours },
            transitionedStack = new
            {
              type = "item",
              code = $"{domain}:drysandcore-{core}",
            },
            transitionRatio = 1,
          },
        }
      )
      .Views(ViewOf(core))
      .CreativeCommon("*");

  private static ExItemDef DryCore(string domain, string core) =>
    ExItemDef
      .Create(domain, $"{DryPrefix}{core}", $"casting/drysandcore-{core}")
      .Shape($"{domain}:item/drysandcore-{core}")
      .Attribute("sandcore", "dry")
      .MaxStackSize(8)
      .MaterialDensity(1600)
      .Views(ViewOf(core))
      .CreativeCommon("*");
}
