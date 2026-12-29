using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;

namespace IronIndustryExpanded.Recipes.Grid.Items;

/// <summary>Chisels a spent thread die, machine cutter or machine drill into bits of its metal, as vanilla's
/// <c>metalbit.json</c> does an ingot.</summary>
public class SpentToolRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) {
    foreach (string metal in BenchDieItemDefinitions.ThreadDieDurability.Keys)
      yield return Chisel(
        domain,
        SpentToolItemDefinitions.ThreadDieCode,
        "Thread Die",
        metal,
        SpentToolItemDefinitions.SpentThreadDieUnits
      );
    foreach (string metal in MachineCutterItemDefinitions.Durability.Keys)
      yield return Chisel(
        domain,
        SpentToolItemDefinitions.CutterCode,
        "Machine Cutter",
        metal,
        SpentToolItemDefinitions.SpentCutterUnits
      );
    foreach (string metal in MachineDrillItemDefinitions.Durability.Keys)
      yield return Chisel(
        domain,
        SpentToolItemDefinitions.DrillCode,
        "Machine Drill",
        metal,
        SpentToolItemDefinitions.SpentDrillUnits
      );
  }

  private static ExRecipeDef Chisel(
    string domain,
    string spentCode,
    string name,
    string metal,
    int units
  ) =>
    ExRecipeDef
      .Create(domain, "grid", $"{spentCode}bits-{metal}")
      .Grid(r => {
        r.Name($"Spent {name} Bits ({metal})")
          .Pattern("C,I")
          .Size(1, 2)
          .Ingredient("C", i => i.Tagged("item", "tool-chisel").Tool())
          .Ingredient(
            "I",
            i => i.Item($"{domain}:{spentCode}-{metal}").Quantity(1)
          )
          .OutputItem(
            $"game:metalbit-{metal}",
            units / SpentToolItemDefinitions.BitUnits
          );
        if (metal != "steel")
          r.Raw("showInCreatedBy", false);
      });
}
