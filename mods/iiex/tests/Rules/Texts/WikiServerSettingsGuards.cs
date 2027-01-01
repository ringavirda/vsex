using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib;
using ExpandedLib.Config;
using ExpandedLib.Industry;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The wiki's server settings page against the three configs: a row for every value the config command
/// shows, with its coded default and range, except those of machines this version withholds and those that
/// change nothing in play.</summary>
public class WikiServerSettingsGuards {
  /// <summary>The values only a withheld machine reads.</summary>
  private static readonly HashSet<string> Withheld =
  [
    nameof(IiexConfig.BoilingPoint),
    nameof(IiexConfig.SteamExpansionFactor),
    nameof(IiexConfig.SteamSaturationExponent),
    nameof(IiexConfig.ExhaustMaxOutputPressure),
    nameof(IiexConfig.BoilerOverpressureSeconds),
    nameof(IiexConfig.BoilerHeatUpSeconds),
    nameof(IiexConfig.BoilerShutdownDelaySeconds),
    nameof(IiexConfig.BoilerShutdownCondenseRate),
    nameof(IiexConfig.BoilerWaterIntakeFillFraction),
    nameof(IiexConfig.BoilerWaterIntakeRate),
    nameof(IiexConfig.BoilerExhaustPerSecond),
    nameof(IiexConfig.BoilerChokeExtinguishSeconds),
    nameof(IiexConfig.BoilerBlastResistanceThreshold),
    nameof(IiexConfig.BoilerExplosionDropRatio),
    nameof(IiexConfig.BoilerLidVentRate),
    nameof(IiexConfig.BoilerSteamLeakRate),
    nameof(IiexConfig.BoilerWaterSurfaceLowLevel),
    nameof(IiexConfig.BoilerWaterSurfaceHighLevel),
    nameof(IiexConfig.WaterPressureSteamBoost),
    nameof(IiexConfig.BoilerFuelDesignTemp),
    nameof(IiexConfig.CornishBoilerCapacity),
    nameof(IiexConfig.CornishBoilerMinBoilWater),
    nameof(IiexConfig.CornishBoilerMaxBoilWater),
    nameof(IiexConfig.CornishBoilerSteamPerSecond),
    nameof(IiexConfig.CornishBoilerMaxOutputPressure),
    nameof(IiexConfig.CornishBoilerExplosionRadius),
    nameof(IiexConfig.SafetyValveVentRate),
    nameof(IiexConfig.SafetyValveBlowdown),
    nameof(IiexConfig.SafetyValveLowestPressure),
    nameof(IiexConfig.SafetyValveNotchPressure),
    nameof(IiexConfig.WattEngineEngagePressure),
    nameof(IiexConfig.WattEngineBreakPressure),
    nameof(IiexConfig.WattEngineMaxPower),
    nameof(IiexConfig.WattEngineSteamRate),
    nameof(IiexConfig.WattEngineWaterRate),
    nameof(IiexConfig.EngineOverPressureSeconds),
    nameof(IiexConfig.ManualPumpWaterPerSecond),
    nameof(IiexConfig.FluidIntakeWaterDepth),
    nameof(IiexConfig.FluidIntakeExclusionRange),
    nameof(IiexConfig.CondenserSteamPerSecond),
    nameof(IiexConfig.CondenserWaterThroughput),
    nameof(IiexConfig.SteamEngineEfficiency),
    nameof(IiexConfig.MpRatedSpeed),
    nameof(IiexConfig.MpLoadPerEnginePower),
    nameof(IiexConfig.PumpWaterPerSecond),
    nameof(IiexConfig.CokeOvenLightC),
    nameof(IiexConfig.CokeOvenBakeHours),
    nameof(IiexConfig.CokeOvenYieldFrac),
    nameof(IiexConfig.RetortCoolRatePerHour),
    nameof(IiexConfig.FireboxMaxFuelBurnHours),
    nameof(IiexConfig.FireboxMeltStartDelayHours),
    nameof(IiexConfig.FireboxDisruptionFloorFraction),
    nameof(IiexConfig.KilnFireBlocks),
    nameof(IiexConfig.KilnFuelBurnPerSecond),
    nameof(IiexConfig.KilnHeatPerFuelUnit),
    nameof(IiexConfig.KilnRoastC),
    nameof(IiexConfig.KilnClinkerC),
    nameof(IiexConfig.KilnCalcineC),
    nameof(IiexConfig.KilnLightC),
    nameof(IiexConfig.KilnCoolPerSecond),
    nameof(IiexConfig.KilnFireOutSec),
    nameof(IiexConfig.KilnRegisterAirFactor),
    nameof(IiexConfig.HeatingFlueAreaM2),
    nameof(IiexConfig.HeatingFiringKgPerHour),
    nameof(IiexConfig.CrucibleFlueAreaM2),
    nameof(IiexConfig.CrucibleFiringKgPerHour),
    nameof(IiexConfig.CrucibleBedResistance),
    nameof(IiexConfig.CruciblePotFirings),
    nameof(IiexConfig.CrucibleMeltingPointC),
    nameof(IiexConfig.CrucibleChargeLoss),
    nameof(IiexConfig.CruciblePotChargeUnits),
    nameof(IiexConfig.CruciblePotYieldUnits),
    nameof(IiexConfig.CruciblePreheatHours),
    nameof(IiexConfig.CrucibleMeltHours),
    nameof(IiexConfig.CrucibleMeltIntervalHours),
    nameof(IiexConfig.BreastWheelLargeDiameter),
    nameof(IiexConfig.BreastWheelLargeFall),
    nameof(IiexConfig.BreastWheelLargeBreadth),
    nameof(IiexConfig.BreastWheelLargeRatio),
    nameof(IiexConfig.BreastWheelLargeRimSpeed),
    nameof(IiexConfig.BreastWheelLargeJournal),
    nameof(IiexConfig.BreastWheelLargeMass),
    nameof(IiexConfig.BreastWheelLargeBucketDepth),
    nameof(IiexConfig.FlywheelInertiaLarge),
    nameof(IiexConfig.FlywheelStandingLargeNm),
    nameof(IiexConfig.HopperTopCapacity),
  ];

  /// <summary>The pipes' bursting pressures and throughputs; the page says they do nothing yet.</summary>
  private static readonly HashSet<string> Inert =
  [
    nameof(IndustryConfig.PipeOverpressureSeconds),
    nameof(IiexConfig.RivetedPipeBurstPressure),
    nameof(IiexConfig.RivetedPipeThroughput),
    nameof(IiexConfig.RivetedPipeAirThroughput),
    nameof(IiexConfig.CastPipeBurstPressure),
    nameof(IiexConfig.CastPipeThroughput),
    nameof(IiexConfig.CastPipeAirThroughput),
  ];

  // Fails when a value has no row, a row names no value, a withheld one or an inert one, or a default or range
  // differs (mutant: one default edited).
  [Fact]
  public void Every_setting_has_its_row_with_the_coded_default_and_range() {
    string page = Path.Combine(
      Path.GetDirectoryName(WikiRoutesExport.PathOf("iiex", "values.json"))!,
      "..",
      "mechanics",
      "server-settings.md"
    );

    Assert.Equal(
      Coded("iiex", new IiexConfig())
        .Concat(Coded("exlib", new ExlibConfig()))
        .Concat(Coded("exlib.industry", new IndustryConfig()))
        .Where(v =>
          v.Split(' ', ':')[1] is var name
          && !Withheld.Contains(name)
          && !Inert.Contains(name)
        )
        .Order(StringComparer.Ordinal),
      Premise
        .NotEmpty(Written(File.ReadLines(page)), "setting rows of the page")
        .Order(StringComparer.Ordinal)
    );
  }

  // Fails when a row's default or range is not read, or a row above the first section counts.
  [Fact]
  [PlantedDefect(typeof(WikiServerSettingsGuards), nameof(Written))]
  public void A_row_is_read_with_its_section_default_and_range() =>
    Assert.Equal(
      ["iiex Fuel: 3, 1 to 5", "iiex Ash: game:ash, text"],
      Written([
        "| `Stray` | 1 | 0 or more | |",
        "### Furnaces - `iiex`",
        "| `Fuel` | 3 | 1 to 5 | |",
        "| `Ash` | :item[game:ash] | text | |",
      ])
    );

  /// <summary>Each setting row of the page as "section Name: default, range"; a row above the first section is
  /// left out.</summary>
  /// <param name="page">The page's lines.</param>
  public static List<string> Written(IEnumerable<string> page) {
    var written = new List<string>();
    string section = "";
    foreach (string line in page) {
      if (Regex.Match(line, "^### .* - `([^`]+)`$") is { Success: true } h)
        section = h.Groups[1].Value;
      else if (
        Regex.Match(line, @"^\| `(\w+)` \| ([^|]*) \| ([^|]*) \|") is { Success: true } row
      )
        if (section.Length > 0)
          written.Add(
            $"{section} {row.Groups[1].Value}: {Code(row.Groups[2].Value)}, {row.Groups[3].Value}"
          );
    }
    return written;
  }

  // An item default is written as the item's name, `:item[code]`.
  private static string Code(string cell) =>
    Regex.Replace(cell, @"^:item\[(.+)\]$", "$1");

  private static IEnumerable<string> Coded(string section, object config) {
    foreach (PropertyInfo p in config.GetType().GetProperties()) {
      if (!p.CanWrite || p.Name == nameof(IExVersionedConfig.ConfigVersion))
        continue;
      object? value = p.GetValue(config);
      string? cells = value switch {
        bool on => $"{(on ? "on" : "off")}, on, off",
        string text => $"{text}, text",
        float f => $"{Number(f)}, {Range(p)}",
        int i => $"{Number(i)}, {Range(p)}",
        _ => null,
      };
      if (cells != null)
        yield return $"{section} {p.Name}: {cells}";
    }
  }

  private static string Range(PropertyInfo p) {
    var range = p.GetCustomAttribute<ExConfigRangeAttribute>();
    if (range == null)
      return "0 or more";
    return double.IsPositiveInfinity(range.Max)
      ? $"{Number(range.Min)} or more"
      : $"{Number(range.Min)} to {Number(range.Max)}";
  }

  private static string Number(IFormattable value) =>
    value.ToString("0.#####", CultureInfo.InvariantCulture);
}
