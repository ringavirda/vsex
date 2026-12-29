using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>What a bed off its lime costs a blast furnace: hearth heat, iron to the slag, and slag for lime over
/// the band. The band is the edges of
/// the <c>standard</c> entry of <see cref="IiexConfig.BurdenProfiles"/>, blended by the coke share of the fuel; without
/// that entry nothing costs anything.</summary>
public static class BurdenFlux {
  private const string StandardKey = "standard";

  /// <summary>Square of how far <paramref name="mix"/>'s flux share of ore and flux stands off the band, as a ratio of
  /// the nearer edge: 0 in the band, 1 with no flux under it. 0 for a mix with neither ore nor flux, which an unstamped
  /// charge has.</summary>
  /// <param name="mix">Parts of ore and flux; its fuel part is not read.</param>
  /// <param name="cokeShare">Coke share of the fuel's carbon, 0 charcoal to 1 coke.</param>
  public static float OffBand(BurdenMix mix, float cokeShare) {
    if (!mix.HasBurden || Band(cokeShare) is not var (lo, hi))
      return 0f;

    float share = mix.FluxShare;
    float off =
      share < lo ? 1f - share / lo
      : share > hi ? 1f - hi / share
      : 0f;
    return off * off;
  }

  /// <summary>Share of its iron a load of <paramref name="mix"/> loses to the slag, 0 to
  /// <see cref="IiexConfig.BfFluxIronLost"/>; 0 in and over the band.</summary>
  /// <inheritdoc cref="OffBand" path="/param"/>
  public static float IronLost(BurdenMix mix, float cokeShare) =>
    Band(cokeShare) is var (lo, _) && mix.FluxShare < lo
      ? IiexValues.BfFluxIronLost * OffBand(mix, cokeShare)
      : 0f;

  /// <summary>Ore items' worth of slag a laid item of <paramref name="mix"/> adds for lime over the band:
  /// <see cref="IiexConfig.BfSlagPerExcessFlux"/> times the flux share over the upper edge; 0 in and under the band.</summary>
  /// <inheritdoc cref="OffBand" path="/param"/>
  public static float ExcessSlag(BurdenMix mix, float cokeShare) =>
    Band(cokeShare) is var (_, hi)
      ? IiexValues.BfSlagPerExcessFlux * Math.Max(0f, mix.FluxShare - hi)
      : 0f;

  /// <summary>Heat (C) the flux share of <paramref name="bands"/> takes off the hearth:
  /// <see cref="IiexConfig.BfFluxHeatCost"/> times <see cref="OffBand"/> of their unit-weighted stamps. Fuel and
  /// unstamped bands are left out of the share; 0 when nothing is left.</summary>
  /// <param name="bands">The charge bands read, in any order.</param>
  /// <param name="cokeShare">Coke share of the fuel's carbon, 0 charcoal to 1 coke.</param>
  public static float HeatLoss(
    IEnumerable<ChargeSegment> bands,
    float cokeShare
  ) {
    float iron = 0f;
    float flux = 0f;
    foreach (ChargeSegment band in bands) {
      iron += band.Mix.IronFrac * band.Units;
      flux += band.Mix.FluxFrac * band.Units;
    }
    return IiexValues.BfFluxHeatCost
      * OffBand(new BurdenMix(iron, flux, 0f), cokeShare);
  }

  /// <summary><paramref name="balance"/> with <paramref name="loss"/> degrees C more taken by the charge, the settled
  /// temperature floored at <paramref name="ambient"/>.</summary>
  public static HeatBalance Chill(
    HeatBalance balance,
    float loss,
    float ambient
  ) =>
    balance with {
      TLoss = balance.TLoss + loss,
      ChargeLoss = balance.ChargeLoss + loss,
      TProcess = Math.Max(ambient, balance.TProcess - loss),
    };

  private static (float Lo, float Hi)? Band(float cokeShare) =>
    IiexValues.BurdenProfiles.FirstOrDefault(p => p.Key == StandardKey)
      is not { } standard
      ? null
      : (
        Blend(standard.MinFlux, standard.MinFluxCoke, cokeShare),
        Blend(standard.MaxFlux, standard.MaxFluxCoke, cokeShare)
      );

  /// <summary>A band edge between its charcoal and coke figures; the charcoal one where no coke figure is set.</summary>
  internal static float Blend(float charcoal, float? coke, float cokeShare) =>
    charcoal + ((coke ?? charcoal) - charcoal) * cokeShare;
}
