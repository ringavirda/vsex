using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;

namespace IronIndustryExpanded.Tests;

/// <summary>The definitions iiex writes as compact files in defs/, read as the asset files they expand to.</summary>
internal static class IiexFileDefs {
  /// <summary>The block definition of <c>assets/iiex/blocktypes/&lt;assetName&gt;.json</c>.</summary>
  /// <param name="assetName">The path below <c>blocktypes</c> without <c>.json</c>, such as <c>forming/shaper</c>.</param>
  /// <exception cref="System.InvalidOperationException">No such file definition.</exception>
  public static ExBlockDef Block(string assetName) =>
    DefinitionGoldens
      .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
      .OfType<ExBlockDef>()
      .Single(d => d.Location.Path == $"blocktypes/{assetName}.json");

  /// <summary>The recipe definition of <c>assets/iiex/recipes/&lt;category&gt;/&lt;name&gt;.json</c>.</summary>
  /// <param name="category">The folder below <c>recipes</c>, such as <c>grid</c>.</param>
  /// <param name="name">The file name without <c>.json</c>.</param>
  /// <exception cref="System.InvalidOperationException">No such file definition.</exception>
  public static ExRecipeDef Recipe(string category, string name) =>
    DefinitionGoldens
      .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
      .OfType<ExRecipeDef>()
      .Single(d => d.Location.Path == $"recipes/{category}/{name}.json");
}
