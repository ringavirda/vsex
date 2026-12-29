using System;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Tests;

/// <summary>Clock and reference mold for the cooling-rate tests: a vanilla tool mold poured by hand
/// cools at the rate the fittings' mold pools are held to.</summary>
internal static class MoldCooling {
  /// <summary>Game hours one one-second server tick covers at the default calendar speed.</summary>
  public const double HoursPerTick = 1.0 / 120.0;

  /// <summary>Upper bound on the ticks a comparison runs.</summary>
  public const int MaxTicks = 2400;

  /// <summary>A vanilla fired tool mold standing at (2,0,0), initialised and poured by hand with
  /// <paramref name="units"/> of <paramref name="cast"/>'s metal at its current temperature.</summary>
  public static BlockEntityToolMold PouredByHand(
    TestWorld world,
    ItemStack cast,
    int units
  ) {
    var block = TestBlocks.Configure(
      new BlockToolMold(),
      "game:toolmold-burned-ingot-north",
      900,
      ("materialtype", "fired"),
      ("tooltype", "ingot")
    );
    var mold = new BlockEntityToolMold();
    world.Place(new BlockPos(2, 0, 0), block, mold);
    world.Initialize(mold);
    float temp = MoltenMetal.GetTemperature(world.World, cast);
    int amount = units;
    mold.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(
        world.World,
        cast.Collectible.Code.ToString(),
        temp
      )!,
      ref amount,
      temp
    );
    return mold;
  }

  /// <summary>Advances the calendar one tick at a time, running <paramref name="tick"/> after each,
  /// and returns the ticks until <paramref name="fitting"/> and <paramref name="byHand"/> each
  /// read hardened; a count of 0 means it had not hardened within <see cref="MaxTicks"/>.</summary>
  public static (int fitting, int byHand) TicksToHarden(
    TestWorld world,
    Action tick,
    Func<bool> fitting,
    BlockEntityToolMold byHand
  ) {
    int onFitting = 0;
    int poured = 0;
    for (int t = 1; t <= MaxTicks && (onFitting == 0 || poured == 0); t++) {
      world.AdvanceHours(HoursPerTick);
      tick();
      if (onFitting == 0 && fitting())
        onFitting = t;
      if (poured == 0 && byHand.IsHardened)
        poured = t;
    }
    return (onFitting, poured);
  }

  /// <summary>Ticks <paramref name="cell"/>'s thermal update <paramref name="ticks"/> times beside a
  /// reference stack of the same metal stamped with <paramref name="cooldownSpeed"/>; returns the
  /// cell's temperature and the reference's.</summary>
  public static (float cell, float reference) CoolBeside(
    TestWorld world,
    BlockEntityMoltenCanal cell,
    string metal,
    float startTemp,
    float cooldownSpeed,
    int ticks
  ) {
    var reference = MoltenMetal.CreateStack(
      world.World,
      metal,
      startTemp,
      cooldownSpeed
    )!;
    for (int t = 0; t < ticks; t++) {
      world.AdvanceHours(HoursPerTick);
      cell.UpdateThermal(world.World);
      MoltenMetal.GetTemperature(world.World, reference);
    }
    return (
      cell.CellTemperature,
      MoltenMetal.GetTemperature(world.World, reference)
    );
  }
}
