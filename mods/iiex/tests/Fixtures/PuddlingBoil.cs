using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Works a puddling bath through its boil one machine second at a time, the step the furnace's melt cycle takes.</summary>
internal static class PuddlingBoil {
  /// <summary>Game hours one machine second covers at the default calendar.</summary>
  public const float Step = 1f / 120f;

  /// <summary>The heat factor at the settled 1470.8 C.</summary>
  public static readonly float WorkingHeat = HeatAt(1470.8f);

  /// <summary>The core's melt-speed factor at <paramref name="tempC"/> with the default margin keys.</summary>
  public static float HeatAt(float tempC) =>
    Math.Clamp(1f + 0.75f * (tempC - 1400f) / 200f, 0.5f, 2f);

  /// <summary>What a worked boil came to.</summary>
  /// <param name="NatureSec">Machine seconds from the bath forming to nature; negative when it never came.</param>
  /// <param name="Balls">Balls gathered.</param>
  /// <param name="Lost">Whole units burned to the cinder.</param>
  /// <param name="CinderUnits">Units the tap would run.</param>
  public readonly record struct Result(
    double NatureSec,
    int Balls,
    int Lost,
    int CinderUnits
  );

  /// <summary>Strokes at <paramref name="spacingSec"/> machine seconds apart from <paramref name="startSec"/> (the spacing by default) to <paramref name="untilSec"/>.</summary>
  public static List<double> Every(
    double spacingSec,
    double untilSec = 400,
    double? startSec = null
  ) {
    double first = startSec ?? spacingSec;
    return Enumerable
      .Range(0, (int)((untilSec - first) / spacingSec) + 1)
      .Select(i => first + i * spacingSec)
      .ToList();
  }

  /// <summary>Boils a freshly formed bath: a rabble stroke at each of <paramref name="strokesSec"/> until it comes to nature,
  /// then one ball every <paramref name="gatherEverySec"/> from <paramref name="gatherAfterSec"/> after nature, until
  /// no whole ball is left. With <paramref name="shutAtNature"/> the damper is shut as the bath comes to nature, so the
  /// gathering costs no iron.</summary>
  public static Result Run(
    PuddlingHearth bed,
    IEnumerable<double> strokesSec,
    double gatherEverySec = 3,
    double gatherAfterSec = 0,
    float? heat = null,
    bool shutAtNature = false
  ) {
    var strokes = new Queue<double>(strokesSec.OrderBy(s => s));
    double nature = -1;
    double nextGather = 0;
    int gathered = 0;
    for (int i = 0; i < 6000;) {
      double sec = i;
      if (bed.AtNature && nature < 0) {
        nature = sec;
        if (shutAtNature)
          ReflectionHelpers.SetField(
            ReflectionHelpers.GetField(bed, "_owner")!,
            "<Cap>k__BackingField",
            new BlockEntityPuddlingTop()
          );
        nextGather = sec + gatherAfterSec;
      }
      if (nature >= 0) {
        if (bed.BallsRemaining == 0)
          break;
        if (sec >= nextGather - 1e-9) {
          Assert.True(bed.TryRabble());
          gathered++;
          nextGather += gatherEverySec;
          continue;
        }
      } else if (strokes.Count > 0 && sec >= strokes.Peek() - 1e-9) {
        strokes.Dequeue();
        Assert.True(bed.TryRabble());
      }
      bed.Work(Step, heat ?? WorkingHeat);
      i++;
    }
    return new Result(
      nature,
      gathered,
      (int)Math.Floor(bed.LostUnits),
      bed.CinderUnits
    );
  }

  /// <summary>Boils a freshly formed bath worked every 7 s to nature, nothing lost, nothing gathered.</summary>
  public static void ToNature(PuddlingHearth bed) {
    var strokes = new Queue<double>(Every(7));
    for (int i = 0; i < 6000 && !bed.AtNature; i++) {
      if (strokes.Count > 0 && i >= strokes.Peek()) {
        strokes.Dequeue();
        Assert.True(bed.TryRabble());
      }
      bed.Work(Step, WorkingHeat);
    }
    Assert.True(bed.AtNature, "the bath never came to nature");
  }
}
