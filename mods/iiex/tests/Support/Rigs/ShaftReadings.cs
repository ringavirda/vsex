using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;

namespace IronIndustryExpanded.Tests;

/// <summary>Reads the charge shaft a furnace keeps to its own family.</summary>
internal static class ShaftReadings {
  public static ChargeShaft Shaft(this BlockEntityFurnaceCore furnace) =>
    (ChargeShaft)ReflectionHelpers.GetProperty(furnace, "Shaft")!;
}
