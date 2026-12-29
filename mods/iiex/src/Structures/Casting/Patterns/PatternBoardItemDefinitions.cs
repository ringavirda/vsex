using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Structures.Casting.Patterns;

/// <summary>The pattern board: shellacked pine, the one wood every pattern is carved from.</summary>
public class PatternBoardItemDefinitions : IExItemDefProvider {
  /// <summary>The item code.</summary>
  public const string Code = "patternboard";

  /// <summary>The texture of the board and of every pattern.</summary>
  public const string Texture = "block/wood/patternpine";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Board(domain)];

  private static ExItemDef Board(string domain) =>
    ExItemDef
      .Create(domain, Code, "casting/patternboard")
      .Shape("game:item/plank")
      .Texture("wood", $"{domain}:{Texture}")
      .MaxStackSize(64)
      .CreativeCommon("*");
}
