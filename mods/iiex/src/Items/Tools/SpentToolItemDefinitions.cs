using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>What a worn-out thread die, machine cutter or machine drill leaves: one spent item a metal, in the tool's own shape,
/// that no machine takes. A chisel turns it into bits.</summary>
public class SpentToolItemDefinitions : IExItemDefProvider {
  /// <summary>The spent thread die's code, without a domain; the metal variant follows.</summary>
  public const string ThreadDieCode = "spentthreaddie";

  /// <summary>The spent machine cutter's code, without a domain; the metal variant follows.</summary>
  public const string CutterCode = "spentmachinecutter";

  /// <summary>The spent machine drill's code, without a domain; the metal variant follows.</summary>
  public const string DrillCode = "spentmachinedrill";

  /// <summary>Metal units (u) a thread die or a machine cutter is forged from, one ingot.</summary>
  public const int ToolUnits = 100;

  /// <summary>Metal units (u) a spent thread die is worth: the 17 voxels of its smithing pattern at 42 voxels to
  /// 100 u, rounded down to whole bits, as the next two are.</summary>
  public const int SpentThreadDieUnits = 40;

  /// <summary>Metal units (u) a spent machine cutter is worth, 21 voxels.</summary>
  public const int SpentCutterUnits = 50;

  /// <summary>Metal units (u) a spent machine drill is worth, 9 voxels.</summary>
  public const int SpentDrillUnits = 20;

  /// <summary>Units (u) of metal one bit holds.</summary>
  public const int BitUnits = 5;

  // The tool's wear attribute: the one spent tool of its metal.
  internal static JObject Wear(string spentCode) =>
    new() {
      [MachineToolWear.AttributeKey] = new JObject {
        ["spent"] = spentCode,
        ["count"] = 1,
      },
    };

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Spent(
        domain,
        ThreadDieCode,
        "machined/spentthreaddie",
        $"{domain}:item/threaddie",
        [.. BenchDieItemDefinitions.ThreadDieDurability.Keys],
        SpentThreadDieUnits
      ),
      Spent(
        domain,
        CutterCode,
        "tools/spentmachinecutter",
        $"{domain}:item/{MachineCutterItemDefinitions.Code}",
        [.. MachineCutterItemDefinitions.Durability.Keys],
        null
      ),
      Spent(
        domain,
        DrillCode,
        "tools/spentmachinedrill",
        $"{domain}:item/{MachineDrillItemDefinitions.Code}",
        [.. MachineDrillItemDefinitions.Durability.Keys],
        null
      ),
    ];

  private static ExItemDef Spent(
    string domain,
    string code,
    string assetName,
    string shape,
    string[] metals,
    int? units
  ) {
    ExItemDef def = ExItemDef
      .Create(domain, code, assetName)
      .Shape(shape)
      .Views(ItemViewKind.Lump, tip: "+x")
      .VariantGroup("metal", metals)
      .MaxStackSize(units is { } u ? StackRule.Metal(u) : 16)
      .MaterialDensity(7850)
      .CreativeCommon("*-steel");
    if (units is { } worth)
      def.Attribute("materialUnits", worth);
    foreach (string metal in metals) {
      def.TextureByType(
        $"*-{metal}",
        "metal",
        $"game:block/metal/ingot/{metal}"
      );
      if (metal != "steel")
        def.RootKeyByType(
          "attributesByType",
          $"*-{metal}",
          MachineCutterItemDefinitions.Unlisted(new JObject())
        );
    }
    return def;
  }
}
