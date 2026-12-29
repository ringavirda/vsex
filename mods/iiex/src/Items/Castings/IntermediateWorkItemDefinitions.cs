using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Networks.Energy.Belts;

namespace IronIndustryExpanded.Items.Castings;

/// <summary>
/// The pieces a casting passes through between the shaper, the drilling machine or the lathe and the next machine.
/// The camring, the boss, the size 2 pulley and the 21 line gear blank keep their casting's units; the rest are worth
/// less, by what their machine takes off.
/// </summary>
public class IntermediateWorkItemDefinitions : IExItemDefProvider {
  /// <summary>The cast shaft with both lap faces planed and the key holes not yet drilled.</summary>
  public const string ShaftFacedCode = "castshaft-faced";

  /// <summary>The small gear blank with its eye drilled.</summary>
  public const string GearBlankSmallDrilledCode = "gearblanksmall-drilled";

  /// <summary>The belly helve cam ring with its eye bored to size and no keyway.</summary>
  public const string CamringBoredCode = "bored-bellyhelve-camring";

  /// <summary>The normal flywheel's boss with its eye bored to the main and no keyway.</summary>
  public const string FlywheelBossBoredCode = "bored-flywheel-boss";

  /// <summary>The size 1 pulley with its eye bored to the main and no keyway.</summary>
  public const string Pulley1BoredCode = "bored-pulley-1";

  /// <summary>The size 2 pulley with its eye bored to the main and no keyway.</summary>
  public const string Pulley2BoredCode = "bored-pulley-2";

  /// <summary>The large flywheel's boss with its eye bored to the main and no keyway.</summary>
  public const string FlywheelLargeBossBoredCode = "bored-flywheellarge-boss";

  /// <summary>The bevel gear blank with its eye bored and its cone not yet turned.</summary>
  public const string GearBlankBevelBoredCode = "gearblankbevel-bored";

  /// <summary>The line gear blank of size 11 with its eye drilled.</summary>
  public const string LineGearBlank11DrilledCode = "linegearblank-11-drilled";

  /// <summary>The line gear blank of size 16 with its eye drilled.</summary>
  public const string LineGearBlank16DrilledCode = "linegearblank-16-drilled";

  /// <summary>The line gear blank of size 21 with its eye cut by hand at the vice.</summary>
  public const string LineGearBlank21DrilledCode = "linegearblank-21-drilled";

  /// <summary>Units of cast iron in the faced shaft, 198.7 vx3.</summary>
  public const int ShaftFacedUnits = 497;

  /// <summary>Units of cast iron in the drilled small gear blank, 139.6 vx3.</summary>
  public const int GearBlankSmallDrilledUnits = 349;

  /// <summary>Units of cast iron in the bored cam ring: the casting's.</summary>
  public const int CamringBoredUnits =
    CastPartItemDefinitions.BellyHelveCamringUnits;

  /// <summary>Units of cast iron in the bored flywheel boss: the casting's.</summary>
  public const int FlywheelBossBoredUnits =
    CastPartItemDefinitions.FlywheelBossUnits;

  /// <summary>Units of cast iron in the bored size 1 pulley: the finished pulley's.</summary>
  public const int Pulley1BoredUnits = PulleyItemDefinitions.Size1Units;

  /// <summary>Units of cast iron in the bored size 2 pulley: the casting's.</summary>
  public const int Pulley2BoredUnits = CastPartItemDefinitions.CastPulley2Units;

  /// <summary>Units of cast iron in the bored large flywheel boss: the casting's.</summary>
  public const int FlywheelLargeBossBoredUnits =
    CastPartItemDefinitions.FlywheelLargeBossUnits;

  /// <summary>Units of cast iron in the bored bevel gear blank: the casting's less five cuttings.</summary>
  public const int GearBlankBevelBoredUnits = 735;

  /// <summary>Units of cast iron in the drilled size 11 line gear blank: the casting's less nine cuttings.</summary>
  public const int LineGearBlank11DrilledUnits = 1527;

  /// <summary>Units of cast iron in the drilled size 16 line gear blank: the casting's less eleven cuttings.</summary>
  public const int LineGearBlank16DrilledUnits = 2457;

  /// <summary>Units of cast iron in the drilled size 21 line gear blank: the casting's.</summary>
  public const int LineGearBlank21DrilledUnits =
    CastPartItemDefinitions.CastLineGearBlank21Units;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Worked(domain, ShaftFacedCode, ShaftFacedUnits, null),
      Worked(
        domain,
        GearBlankSmallDrilledCode,
        GearBlankSmallDrilledUnits,
        null
      ),
      Worked(domain, CamringBoredCode, CamringBoredUnits, ItemViewKind.Plate),
      Worked(
        domain,
        FlywheelBossBoredCode,
        FlywheelBossBoredUnits,
        ItemViewKind.Lump
      ),
      Worked(domain, Pulley1BoredCode, Pulley1BoredUnits, ItemViewKind.Plate),
      Worked(domain, Pulley2BoredCode, Pulley2BoredUnits, ItemViewKind.Plate),
      Worked(
        domain,
        FlywheelLargeBossBoredCode,
        FlywheelLargeBossBoredUnits,
        ItemViewKind.Lump
      ),
      Worked(domain, GearBlankBevelBoredCode, GearBlankBevelBoredUnits, null),
      Worked(
        domain,
        LineGearBlank11DrilledCode,
        LineGearBlank11DrilledUnits,
        null
      ),
      Worked(
          domain,
          LineGearBlank16DrilledCode,
          LineGearBlank16DrilledUnits,
          null
        )
        .HiddenInHand(),
      Worked(
          domain,
          LineGearBlank21DrilledCode,
          LineGearBlank21DrilledUnits,
          null
        )
        .HiddenInHand(),
    ];

  private static ExItemDef Worked(
    string domain,
    string code,
    int units,
    ItemViewKind? view
  ) {
    ExItemDef def = ExItemDef
      .Create(domain, code, $"machined/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Attribute("cuttingMaterial", "castiron");
    if (view is { } kind)
      def = def.Views(kind);
    return def.CreativeCommon("*");
  }
}
