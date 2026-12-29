using System;
using System.Collections.Generic;
using ExpandedLib.Definitions;
using static ExpandedLib.Definitions.ExIngredients;
using static IronIndustryExpanded.Recipes.RecipeIngredients;

namespace IronIndustryExpanded.Recipes.Grid.Networks;

/// <summary>Code-first grid recipes for the iiex machines: the fluid intake and the steam condenser.</summary>
public class MachineRecipeDefinitions : IExRecipeDefProvider {
  public static IEnumerable<ExRecipeDef> Definitions(string domain) {
    return
    [
      ExRecipeDef
        .Create(domain, "grid", "machines")
        .Grid(FluidIntake)
        .Grid(SteamCondenser),
    ];
  }

  // --- non-gear machines ---
  private static void FluidIntake(GridRecipeBuilder r) =>
    r.Name("Fluid Intake")
      .Pattern("_H_,PIP,NPN")
      .Size(3, 3)
      .Ingredient("I", StraightPipe(1))
      .Ingredient("P", IronPlate(1))
      .Ingredient("N", IronNails(2))
      .Ingredient("H", Hammer)
      .OutputBlock("iiex:pipe-fluidintake-s");

  private static void SteamCondenser(GridRecipeBuilder r) =>
    r.Name("Steam Condenser")
      .Pattern("_H_,IPI,NP_")
      .Size(3, 3)
      .Ingredient("I", StraightPipe(1))
      .Ingredient("P", IronPlate(1))
      .Ingredient("H", Hammer)
      .Ingredient("N", IronNails(2))
      .OutputBlock("iiex:steamcondenser-n");

  // iiex-specific ingredient factories; the shared ones come from ExIngredients via `using static`.
  private static Func<IngredientBuilder, IngredientBuilder> StraightPipe(
    int qty
  ) => i => i.Block("iiex:pipe-riveted-straight-*").Quantity(qty);
}
