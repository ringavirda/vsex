using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Items.MachineParts;

/// <summary>
/// The cast bosses keyed at the workbench vice: the sluice handwheel and the two flywheel bosses. Each is worth the
/// units of the casting it is worked from.
/// </summary>
public class KeyedBossItemDefinitions : IExItemDefProvider {
  /// <summary>The sluice handwheel, eye and keyway worked.</summary>
  public const string HandWheelCode = "handwheel";

  /// <summary>The normal flywheel's boss, eye and keyway worked.</summary>
  public const string FlywheelBossCode = "flywheel-boss";

  /// <summary>The large flywheel's boss, eye and keyway worked.</summary>
  public const string FlywheelLargeBossCode = "flywheellarge-boss";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Worked(
        domain,
        HandWheelCode,
        CastPartItemDefinitions.HandWheelUnits,
        ItemViewKind.Plate
      ),
      Worked(
        domain,
        FlywheelBossCode,
        CastPartItemDefinitions.FlywheelBossUnits,
        ItemViewKind.Lump
      ),
      Worked(
        domain,
        FlywheelLargeBossCode,
        CastPartItemDefinitions.FlywheelLargeBossUnits,
        ItemViewKind.Lump
      ),
    ];

  private static ExItemDef Worked(
    string domain,
    string code,
    int units,
    ItemViewKind? view
  ) {
    ExItemDef def = ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .Attribute("materialUnits", units);
    if (view is { } kind)
      def = def.Views(kind);
    return def.CreativeCommon("*");
  }
}
