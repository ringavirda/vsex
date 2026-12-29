using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;

namespace IronIndustryExpanded.Items;

/// <summary>The riveted pipe cap, cut from one iron plate at the vice. The cast cap is a cast part, in
/// <see cref="CastPartItemDefinitions"/>.</summary>
public class PipeCapItemDefinitions : IExItemDefProvider {
  /// <summary>The riveted cap's code, without a domain.</summary>
  public const string RivetedCode = "pipecap-riveted";

  /// <summary>Holes in the riveted cap, one to each bolt head of its drawing.</summary>
  public const int RivetedHoles = 8;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, RivetedCode, $"stock/{RivetedCode}")
        .Shape($"{domain}:item/{RivetedCode}")
        .MaxStackSize(16)
        .MaterialDensity(7850)
        .Views(ItemViewKind.Plate)
        .CreativeCommon("*"),
    ];
}
