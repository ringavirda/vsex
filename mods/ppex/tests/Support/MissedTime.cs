using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// A running plant that can be left. <see cref="Machines"/> are the cells saved, unloaded and loaded again;
/// <see cref="Step"/> runs one loaded second; <see cref="Returned"/> gives the loaded entities what their tree does
/// not hold; <see cref="Figure"/> reads what the plant's work moves.
/// </summary>
internal sealed class LeftPlant {
  public required TestWorld World { get; init; }
  public required BlockPos[] Machines { get; init; }
  public required Action Step { get; init; }
  public required Func<float> Figure { get; init; }
  public Action Returned { get; init; } = () => { };

  /// <summary>This plant with <paramref name="step"/> for its second.</summary>
  public LeftPlant Stepping(Action step) =>
    new() {
      World = World,
      Machines = Machines,
      Step = step,
      Figure = Figure,
      Returned = Returned,
    };

  /// <summary>The block entity standing at the first of <see cref="Machines"/> now.</summary>
  public T Machine<T>(int index = 0)
    where T : BlockEntity =>
    Assert.IsType<T>(World.GetBlockEntity(Machines[index]));

  public static readonly Regex Stamp = new(
    @"""?temperatureLastUpdate""?:\s*[^,}]+"
  );

  /// <summary>Saves and unloads the machines, lets <paramref name="hours"/> pass and loads them again.</summary>
  public void Reload(double hours) {
    foreach (BlockPos at in Machines) {
      World.Reload(at, _ => World.AdvanceHours(hours));
      hours = 0;
    }
    Returned();
  }

  /// <summary>Loads the plant, runs a second, lets <paramref name="hours"/> pass with it unloaded
  /// (<paramref name="away"/>) or loaded, runs <paramref name="seconds"/> more and returns its figure.
  /// <paramref name="replay"/> strips its machines of <c>fastForward</c>, which leaves exlib's own default, Replay.</summary>
  public (float Figure, Dictionary<string, string> Saved) Run(
    double hours,
    bool away = true,
    bool replay = false,
    int seconds = 1
  ) {
    if (replay)
      foreach (BlockPos at in Machines)
        World.GetBlock(at).Attributes = new JsonObject(new JObject());
    Reload(0);
    Step();
    if (away)
      Reload(hours);
    else
      World.AdvanceHours(hours);
    for (int i = 0; i < seconds; i++)
      Step();

    var saved = new Dictionary<string, string>();
    foreach (BlockPos at in Machines) {
      var tree = new TreeAttribute();
      World.GetBlockEntity(at)!.ToTreeAttributes(tree);
      foreach (var entry in tree.Where(e => e.Key != "pm_lastHours"))
        saved[$"{at} {entry.Key}"] = Stamp.Replace(
          entry.Value.ToJsonToken(),
          ""
        );
    }
    return (Figure(), saved);
  }
}

/// <summary>The hours of a night, and what they may do to a <see cref="LeftPlant"/>.</summary>
internal static class MissedTime {
  public const double Night = 8;

  /// <summary>A night passes and <paramref name="plant"/> stands as it would have without it; the same night,
  /// replayed, moves its figure.</summary>
  public static void NightChangesNothing(Func<LeftPlant> plant, bool away) {
    var none = plant().Run(0, away);
    var night = plant().Run(Night, away);
    Assert.Equal(none.Figure, night.Figure, 3);
    Assert.Equal(none.Saved, night.Saved);

    float still = plant().Run(0, away, replay: true).Figure;
    float replayed = plant().Run(Night, away, replay: true).Figure;
    Assert.True(
      Math.Abs(still - replayed) > 0.01f,
      $"a replayed night leaves the figure at {still}, so the plant shows nothing"
    );
  }

  /// <summary>As <see cref="NightChangesNothing"/>, for a machine that ticks for itself and has no replay: a minute
  /// of its own ticks moves the figure.</summary>
  public static void NightOfOwnTicksChangesNothing(
    Func<LeftPlant> plant,
    bool away
  ) {
    var none = plant().Run(0, away);
    var night = plant().Run(Night, away);
    Assert.Equal(none.Figure, night.Figure, 3);
    Assert.Equal(none.Saved, night.Saved);

    float run = plant().Run(0, away, seconds: 60).Figure;
    Assert.True(
      Math.Abs(none.Figure - run) > 0.01f,
      $"a minute of ticks leaves the figure at {run}, so the plant shows nothing"
    );
  }

  private static readonly Regex Clock = new(
    @"RegisterGameTickListener|RegisterDelayedCallback|\bCalendar\b|void OnProductionTick"
  );

  /// <summary>The source files of <paramref name="mod"/>, by name without extension, that take a tick or read the
  /// calendar.</summary>
  private static string[] Timekeepers(string mod) =>
    [
      .. Directory
        .EnumerateFiles(
          Path.Combine(ModTree.Root, mod, "src"),
          "*.cs",
          SearchOption.AllDirectories
        )
        .Where(f =>
          !f.Split(Path.DirectorySeparatorChar)
            .Any(part => part is "obj" or "bin")
          && File.ReadLines(f)
            .Any(l => !l.TrimStart().StartsWith("//") && Clock.IsMatch(l))
        )
        .Select(f => Path.GetFileNameWithoutExtension(f)!)
        .Order(StringComparer.Ordinal),
    ];

  /// <summary>The first <c>InlineData</c> value of every row of <paramref name="test"/>'s theories.</summary>
  public static string[] Rows(Type test) =>
    [
      .. test.GetMethods()
        .SelectMany(m => m.GetCustomAttributesData())
        .Where(a => a.AttributeType == typeof(InlineDataAttribute))
        .Select(a =>
          (IReadOnlyCollection<CustomAttributeTypedArgument>)
            a.ConstructorArguments[0].Value!
        )
        .Select(a => a.First().Value)
        .OfType<string>()
        .Distinct(),
    ];

  /// <summary>Holds every timekeeper of <paramref name="mod"/> to a row of <paramref name="table"/> named as its
  /// entity in lower case, or to a name in <paramref name="elsewhere"/>, and those names to timekeepers.</summary>
  public static void EveryTimekeeper(
    string mod,
    Type table,
    IReadOnlyCollection<string> elsewhere
  ) {
    string[] keepers = Timekeepers(mod);
    string[] rows = Rows(table);
    Assert.Empty(
      keepers
        .Except(elsewhere)
        .Where(k =>
          !rows.Contains(k.Replace("BlockEntity", "").ToLowerInvariant())
        )
    );
    Assert.Empty(elsewhere.Except(keepers));
  }
}
