using System.Collections.Generic;
using System.Reflection;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks that no block's base code is a proper prefix of another's at a <c>-</c> boundary.</summary>
public class IiexCodePrefixTests {
  private const string Domain = "iiex";
  private static readonly Assembly Mod =
    typeof(IronIndustryExpanded.Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  [Fact]
  public void No_base_code_is_a_prefix_of_another() {
    IReadOnlyList<string> collisions = CodePrefixCollision.Collisions(
      Domain,
      Mod
    );

    Assert.True(
      collisions.Count == 0,
      $"{collisions.Count} base-code prefix collision(s) in {Domain}:\n  "
        + string.Join("\n  ", collisions)
    );
  }
}
