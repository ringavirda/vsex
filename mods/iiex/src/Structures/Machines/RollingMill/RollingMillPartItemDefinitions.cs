using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Castings;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>
/// The rolling mill's smithed parts: the screw's blank, the screw key, the nut plate and the screw box, each forged from one
/// ingot and finished at the vice. The screw box's bore is cut at the lathe, so its threaded blank has no bench route;
/// the screw and the chock are the lathe's outputs and have none either, and the safety cap is drilled from the chock.
/// </summary>
public class RollingMillPartItemDefinitions : IExItemDefProvider {
  /// <summary>The screw's blank: the smithed bar upset to a square head, thread not yet cut.</summary>
  public const string ScrewBlankCode = "rollingmill-screwblank";

  /// <summary>The key that turns the screw by its square head.</summary>
  public const string ScrewKeyCode = "rollingmill-screwkey";

  /// <summary>The nut plate's blank: the plate with its stud holes punched, the screw hole not yet cut.</summary>
  public const string NutPlateBlankCode = "rollingmill-nutplateblank";

  /// <summary>The nut plate with its screw hole drilled and squared.</summary>
  public const string NutPlateCode = "rollingmill-nutplate";

  /// <summary>The brass screw box as smithed, its bore plain for the lathe.</summary>
  public const string ScrewBoxBlankCode = "rollingmill-screwboxblank";

  /// <summary>The screw box's blank with its bore threaded at the lathe, drawn as the plain blank.</summary>
  public const string ScrewBoxBlankThreadedCode =
    "rollingmill-screwboxblank-threaded";

  /// <summary>The screw box with its hexagon chiselled and filed.</summary>
  public const string ScrewBoxCode = "rollingmill-screwbox";

  /// <summary>The screw down: the blank with its square thread cut at the lathe.</summary>
  public const string ScrewCode = "rollingmill-screw";

  /// <summary>A chock with its bore turned at the lathe.</summary>
  public const string ChockCode = "rollingmill-chock";

  /// <summary>A chock with two stud holes drilled in its cap face.</summary>
  public const string SafetyCapCode = "rollingmill-safetycap";

  /// <summary>Units of metal in each smithed part: the one ingot it is smithed from.</summary>
  public const int PartUnits = 100;

  /// <summary>Units the lathe's bore takes from the chock's casting.</summary>
  public const int ChockBoreUnits = 25;

  /// <summary>Units the lathe's thread takes from the screw's blank.</summary>
  public const int ScrewThreadUnits = 11;

  /// <summary>Units the lathe's thread takes from the screw box's blank.</summary>
  public const int ScrewBoxThreadUnits = 4;

  /// <summary>Units of the bored chock and the safety cap bored from it.</summary>
  public const int ChockUnits =
    CastPartItemDefinitions.RollingMillChockUnits - ChockBoreUnits;

  /// <summary>Units of the threaded screw.</summary>
  public const int ScrewUnits = PartUnits - ScrewThreadUnits;

  /// <summary>Units of the screw box's threaded blank and the screw box.</summary>
  public const int ScrewBoxUnits = PartUnits - ScrewBoxThreadUnits;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Part(domain, ScrewBlankCode, ScrewBlankCode, 7850, ItemViewKind.Bar),
      Part(domain, ScrewKeyCode, ScrewKeyCode, 7850, ItemViewKind.Lump),
      Part(
        domain,
        NutPlateBlankCode,
        NutPlateBlankCode,
        7850,
        ItemViewKind.Lump
      ),
      Part(domain, NutPlateCode, NutPlateCode, 7850, ItemViewKind.Lump),
      Part(
        domain,
        ScrewBoxBlankCode,
        ScrewBoxBlankCode,
        8500,
        ItemViewKind.Lump
      ),
      Part(
        domain,
        ScrewBoxBlankThreadedCode,
        ScrewBoxBlankCode,
        8500,
        ItemViewKind.Lump,
        ScrewBoxUnits
      ),
      Part(
        domain,
        ScrewBoxCode,
        ScrewBoxCode,
        8500,
        ItemViewKind.Lump,
        ScrewBoxUnits
      ),
      Part(domain, ScrewCode, ScrewCode, 7850, ItemViewKind.Bar, ScrewUnits),
      Part(domain, ChockCode, ChockCode, 7200, ItemViewKind.Lump, ChockUnits),
      Part(
        domain,
        SafetyCapCode,
        SafetyCapCode,
        7200,
        ItemViewKind.Lump,
        ChockUnits
      ),
    ];

  private static ExItemDef Part(
    string domain,
    string code,
    string shape,
    int density,
    ItemViewKind kind,
    int units = PartUnits
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"{domain}:item/{shape}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(density)
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");
}
