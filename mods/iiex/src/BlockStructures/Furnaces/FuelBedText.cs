using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>What iiex gives the library's fuel bed: the configured defaults and the HUD text.</summary>
public static class FuelBedText {
  /// <summary>Fuel units one drawn layer holds by default. Config-driven, at least 1.</summary>
  public static int DefaultUnitsPerLayer =>
    Math.Max(1, IiexValues.FireboxUnitsPerLayer);

  /// <summary>Drawn layers in one cell by default, matching the shape's <c>CokeL1</c>..<c>CokeL6</c>
  /// elements.</summary>
  public static int DefaultLayersPerCell =>
    Math.Max(1, IiexValues.FireboxLayersPerCell);

  /// <summary>Units one firebox cell holds when full at the defaults: 6 layers x 2 units.</summary>
  public static int DefaultCellCapacity =>
    DefaultLayersPerCell * DefaultUnitsPerLayer;

  /// <summary>Hands the library's fuel bed the configured defaults, read live from config.</summary>
  internal static void SetBedDefaults() =>
    BEBehaviorFuelBed.SetDefaults(
      () => IiexValues.FireboxLayersPerCell,
      () => IiexValues.FireboxUnitsPerLayer,
      () => IiexValues.BoilerFuelMinTemp
    );

  /// <summary>The HUD line of one fire laid over <paramref name="beds"/>: their units and capacities summed,
  /// each fuel they hold named once.</summary>
  public static string InfoLine(params BEBehaviorFuelBed[] beds) =>
    FuelsOf(beds) is { } fuels
      ? Lang.Get(
        "iiex:firebox-fuel",
        fuels,
        beds.Sum(b => b.Units),
        beds.Sum(b => b.CellCapacity)
      )
      : Lang.Get("iiex:firebox-empty");

  private static string? FuelsOf(BEBehaviorFuelBed[] beds) {
    string[] fuels =
    [
      .. beds.Select(b => b.Contents()?.GetName()).OfType<string>().Distinct(),
    ];
    return fuels.Length == 0 ? null : string.Join(", ", fuels);
  }
}
