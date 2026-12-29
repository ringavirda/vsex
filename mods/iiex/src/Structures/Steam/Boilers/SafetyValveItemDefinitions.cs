using System.Collections.Generic;
using ExpandedLib.Definitions;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Steam.Boilers;

/// <summary>The lever safety valve a Cornish boiler's seat takes. The boiler checks the held code to fit it
/// and hands the same item back when it is taken off or the boiler is lost.</summary>
public class SafetyValveItemDefinitions : IExItemDefProvider {
  /// <summary>The valve's code, without a domain.</summary>
  public const string Code = "safetyvalve";

  /// <summary>Whether <paramref name="stack"/> is the iiex valve item; an item of the same path in another domain is not.</summary>
  public static bool IsValve(ItemStack? stack) =>
    stack?.Collectible?.Code is { Domain: "iiex", Path: Code };

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, Code, $"boiler/{Code}")
        .Shape("iiex:item/safetyvalve")
        .TextureAll("game:block/metal/plate/iron")
        .MaxStackSize(1)
        .MaterialDensity(7800)
        .CreativeCommon("*"),
    ];
}
