using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;

namespace IronIndustryExpanded.Items.Forgings;

/// <summary>
/// The forged parts machines share: lever, link, pull hook, rack bar and crank handle, each forged
/// from one iron ingot and paid wherever a machine draws one. No metal variant.
/// </summary>
public class ForgedPartItemDefinitions : IExItemDefProvider {
  /// <summary>The lever's code, without a domain.</summary>
  public const string LeverCode = "lever";

  /// <summary>The link's code, without a domain.</summary>
  public const string LinkCode = "link";

  /// <summary>The pull hook's code, without a domain.</summary>
  public const string PullHookCode = "pullhook";

  /// <summary>The rack bar's code, without a domain.</summary>
  public const string RackBarCode = "rackbar";

  /// <summary>The crank handle's code, without a domain.</summary>
  public const string CrankHandleCode = "crankhandle";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Part(domain, LeverCode, ItemViewKind.Lump),
      Part(domain, LinkCode, ItemViewKind.Lump),
      Part(domain, PullHookCode, ItemViewKind.Lump),
      Part(domain, RackBarCode, ItemViewKind.Bar),
      Part(domain, CrankHandleCode, ItemViewKind.Lump),
    ];

  private static ExItemDef Part(
    string domain,
    string code,
    ItemViewKind view
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:item/{code}")
      .Texture("metal", "game:block/metal/ingot/iron")
      .Views(view)
      .MaxStackSize(16)
      .MaterialDensity(7850)
      .Attribute("materialUnits", 100)
      .CreativeCommon("*");
}
