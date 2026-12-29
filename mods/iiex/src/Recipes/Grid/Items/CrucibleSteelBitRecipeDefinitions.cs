using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Recipes.Grid.Items;

/// <summary>Chisels a crucible steel work item into <c>iiex:metalbit-cruciblesteel</c>, the recovery vanilla's
/// <c>metalbit.json</c> gives every other work item; the patch <c>metalbit-skip-cruciblesteel.json</c> keeps
/// vanilla's group from resolving a <c>game:metalbit-cruciblesteel</c>.</summary>
public class CrucibleSteelBitRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) =>
    [
      ExRecipeDef
        .Create(domain, "grid", "cruciblesteelbits")
        .Grid(r =>
          r.Name("Crucible Steel Bits (from work item)")
            .Pattern("C,I")
            .Size(1, 2)
            .Ingredient("C", i => i.Tagged("item", "tool-chisel").Tool())
            .Ingredient("I", i => i.Item("game:workitem-cruciblesteel"))
            .OutputItem($"{domain}:metalbit-cruciblesteel", 20)
        ),
    ];
}
