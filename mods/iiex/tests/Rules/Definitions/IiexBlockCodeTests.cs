using System.Reflection;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks the generated <c>IiexBlocks</c> table against the definitions it was emitted from.</summary>
[Trait("exmod", "codes")]
public class IiexBlockCodeTests {
  private static readonly Assembly Mod =
    typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly;

  [Fact]
  public void Generated_block_codes_match_the_definitions() {
    var (ok, message) = BlockCodeEmitter.CheckOrWrite(
      "iiex",
      Mod,
      "IiexBlocks",
      "IronIndustryExpanded",
      "mods/iiex/src/Generated/IiexBlocks.g.cs"
    );

    Assert.True(ok, message);
  }
}
