using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>
/// The smithed iron vice set: five parts forged at the anvil, the screw as a blank the screw plate threads,
/// and the <c>legvice</c> they are assembled into in the hand grid. All are iron, no metal variant.
/// </summary>
public class ViceItemDefinitions : IExItemDefProvider {
  /// <summary>The long leg with its foot, without a domain.</summary>
  public const string FixedLegCode = "viceleg-fixed";

  /// <summary>The front leg with its cheeks and tongue, without a domain.</summary>
  public const string HingedLegCode = "viceleg-hinged";

  /// <summary>A jaw, without a domain; the vice takes two.</summary>
  public const string JawCode = "vicejaw";

  /// <summary>The screw with its head, without a domain; threaded from <see cref="ScrewBlankCode"/> with the screw plate.</summary>
  public const string ScrewCode = "vicescrew";

  /// <summary>The forged, unthreaded screw, without a domain.</summary>
  public const string ScrewBlankCode = "vicescrewblank";

  /// <summary>The flat spring, without a domain.</summary>
  public const string SpringCode = "vicespring";

  /// <summary>The assembled vice, without a domain.</summary>
  public const string LegViceCode = "legvice";

  /// <summary>Material units of the vice screw and of its blank.</summary>
  public const int ScrewUnits = 51;

  /// <summary>Each item's code to its material units (100 per ingot), from the drawn part's measured volume.</summary>
  public static readonly IReadOnlyDictionary<string, int> Units =
    new Dictionary<string, int> {
      [FixedLegCode] = 67,
      [HingedLegCode] = 64,
      [JawCode] = 33,
      [ScrewCode] = ScrewUnits,
      [ScrewBlankCode] = ScrewUnits,
      [SpringCode] = 4,
      [LegViceCode] = 259,
    };

  public static IEnumerable<ExItemDef> Definitions(string domain) {
    List<ExItemDef> defs = [];
    foreach ((string code, int units) in Units) {
      ExItemDef def = ExItemDef
        .Create(domain, code, $"stock/{code}")
        .Shape($"{domain}:item/{(code == ScrewBlankCode ? ScrewCode : code)}")
        .Views(
          ItemViewKind.Lump,
          tip: code == LegViceCode ? "+y" : null,
          guiRotation: code == LegViceCode ? new Vec3d(155, 45, 0) : null
        )
        .Texture("iron5", "game:block/metal/sheet-plain/iron5")
        .MaxStackSize(code == LegViceCode ? 1 : StackRule.Metal(units))
        .MaterialDensity(7850)
        .Attribute("materialUnits", units)
        .CreativeCommon("*");
      defs.Add(code == ScrewBlankCode ? def.StorageFlags(257) : def);
    }
    return defs;
  }
}
