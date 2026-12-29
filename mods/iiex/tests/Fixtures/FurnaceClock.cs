using System;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Runs a production machine through game hours in the one-second steps its live listener takes.</summary>
internal static class FurnaceClock {
  /// <summary>Game hours one one-second production tick covers at the default calendar speed.</summary>
  public const double Second = TestWorld.GameHoursPerSecond;

  /// <summary>Whole one-second ticks that cover <paramref name="hours"/> game hours.</summary>
  public static int Seconds(double hours) =>
    (int)Math.Ceiling(hours / Second - 1e-6);

  /// <summary>Moves the calendar on by one second's game hours and drives <paramref name="be"/>'s
  /// production tick once, repeated until <paramref name="hours"/> have passed (rounded to whole
  /// seconds).</summary>
  public static void RunHours(BlockEntity be, double hours) {
    var machine = be.GetBehavior<BEBehaviorProductionMachine>();
    int seconds = (int)Math.Round(hours / Second);
    for (int i = 0; i < seconds; i++) {
      be.Api.World.Calendar.Add((float)Second);
      machine.DriveProductionTick(1f);
    }
  }

  /// <summary>Moves the calendar on by <paramref name="hours"/> game hours and drives
  /// <paramref name="be"/>'s production tick once, as a listener tick that finds a sleep behind it.</summary>
  public static void Jump(BlockEntity be, double hours) {
    be.Api.World.Calendar.Add((float)hours);
    be.GetBehavior<BEBehaviorProductionMachine>().DriveProductionTick(1f);
  }

  /// <summary>Sets <c>BfMeltMarginGain</c> to 0 so the melt cadence is the nominal one; the returned scope restores it.</summary>
  public static IDisposable PinMeltSpeed() => new Pinned();

  private sealed class Pinned : IDisposable {
    private readonly float _gain = IiexValues.BfMeltMarginGain;

    public Pinned() => IiexValues.Edit(c => c.BfMeltMarginGain = 0f);

    public void Dispose() => IiexValues.Edit(c => c.BfMeltMarginGain = _gain);
  }
}
