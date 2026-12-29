using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex smithing recipe has a code no other one has; the rule is
/// <see cref="RecipeCodes.SmithingCodes"/>.</summary>
[GuardOf(typeof(RecipeCodes), nameof(RecipeCodes.SmithingCodes))]
[Collection(ItemViewsCollection.Name)]
public class SmithingCodeGuards {
  // Fails when an iiex smithing recipe has no code or shares one (mutant: the code of the crucible steel thread die
  // loses its ingot suffix).
  [Fact]
  public void Every_smithing_recipe_has_its_own_code() {
    using var world = CraftWalkGuards.LoadWithRecipes();
    Premise.NotEmpty(world.SmithingRecipes, "smithing recipes");

    var findings = RecipeCodes.SmithingCodes(world.SmithingRecipes);

    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }
}
