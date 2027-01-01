using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockStructures.Engine;
using PipesAndPowerExpanded.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// What a <see cref="LeftPlant"/> comes to when one server tick lasts <see cref="Seconds"/> s, against the same plant
/// ticked once a second for as long, and once for <see cref="SlowTick"/> s. Compared are its figure, everything its machines save and the pressure, content
/// and temperature of every pipe run.
/// </summary>
internal static class StalledPlant {
  public const int Seconds = 40;

  /// <summary>How far outside the short ticks a number may end, as a share of the span they ran through.</summary>
  public const double Margin = 0.1;

  /// <summary>The longest tick, in s, whose own outcome counts with the short ones: a pipe run steps as much at
  /// once.</summary>
  public const float SlowTick = 2f;

  /// <summary>Seconds a plant runs before the stall, to be at work when it comes.</summary>
  public const int Warm = 2;

  // Ordinary seconds after the stalled one, in which a run or a machine it overfilled gives way.
  private const int After = 2;

  private static readonly Regex Number = new(@"-?\d+(\.\d+)?([eE][+-]?\d+)?");

  private sealed record Reading(
    Dictionary<string, double> Numbers,
    Dictionary<string, string> Words
  );

  /// <summary>Holds <paramref name="machine"/> in <paramref name="case_"/> to no strays.</summary>
  public static void Holds(
    ITestOutputHelper output,
    string machine,
    string case_,
    Func<LeftPlant> build
  ) {
    List<string> strays = Strays(build);
    output.WriteLine($"{machine}, {case_}: {strays.Count} strays");
    Assert.True(
      strays.Count == 0,
      $"{machine}, {case_}:\n{string.Join('\n', strays)}"
    );
  }

  /// <summary>Holds every production machine of <paramref name="mod"/> and every other file of it that takes a tick
  /// to a row of <paramref name="table"/>; <paramref name="rowless"/> names the files that need none.</summary>
  public static void EveryMachine(
    string mod,
    Type table,
    IReadOnlyCollection<string> rowless
  ) {
    MissedTime.EveryTimekeeper(mod, table, rowless);
    Dictionary<string, Type> entities = SaveRegistry
      .Instance.Registrations.GroupBy(r => r.Name)
      .ToDictionary(g => g.Key, g => g.Last().Type);
    string[] machines =
    [
      .. LoadedLine
        .Blocks.Where(b => b.Code.Domain == mod && b.EntityClass != null)
        .Select(b => entities.GetValueOrDefault(b.EntityClass))
        .OfType<Type>()
        .Where(t =>
          t.IsAssignableTo(typeof(BlockEntityProductionMachine))
          || t.IsAssignableTo(typeof(BlockEntityMultiblockMachine))
        )
        .Select(t => t.Name.Replace("BlockEntity", "").ToLowerInvariant())
        .Distinct(),
    ];
    Assert.NotEmpty(machines);
    Assert.Empty(machines.Except(MissedTime.Rows(table)));
  }

  /// <summary>The machine of the save golden <paramref name="name"/>, alone on its shipped block.</summary>
  public static LeftPlant Golden(string name) {
    SaveGolden saved = SaveGoldens.Read(name);
    TestWorld world = SaveRegistry.Instance.Wire(new TestWorld());
    Block block = LoadedLine.Blocks.First(b =>
      b.Code.ToString() == saved.BlockCode
    );
    BlockPos at = SaveGoldens.Load(saved, world, block).Pos.Copy();
    return new LeftPlant {
      World = world,
      Machines = [at],
      Step = () => {
        world.Tick(1);
        world.AdvanceBlockEntityTime(1000);
      },
      Figure = () => 0f,
    };
  }

  /// <summary>One line for each thing the stalled plant ends with that the short ticks never come to; empty when the
  /// stall shows nowhere.</summary>
  /// <exception cref="InvalidOperationException">The short ticks move nothing of the plant.</exception>
  public static List<string> Strays(Func<LeftPlant> build) {
    LeftPlant steady = Warmed(build);
    List<Reading> path = [Read(steady)];
    for (int i = 0; i < Seconds + After; i++) {
      steady.Step();
      path.Add(Read(steady));
    }
    if (path[0].Numbers.All(n => path.All(r => Same(r, n))))
      throw new InvalidOperationException("the plant stands still");

    LeftPlant slow = Warmed(build);
    TickSlots.Stall(slow.World, SlowTick, slow.Step);
    path.Add(Read(slow));
    for (int i = 0; i < After; i++) {
      slow.Step();
      path.Add(Read(slow));
    }

    var strays = new List<string>();
    LeftPlant stalled = Warmed(build);
    TickSlots.Stall(stalled.World, Seconds, stalled.Step);
    Compare(path, Read(stalled), strays);
    for (int i = 0; i < After; i++) {
      stalled.Step();
      Compare(path, Read(stalled), strays);
    }
    return [.. strays.Distinct()];
  }

  private static bool Same(Reading reading, KeyValuePair<string, double> n) =>
    reading.Numbers.TryGetValue(n.Key, out double now) && now == n.Value;

  private static LeftPlant Warmed(Func<LeftPlant> build) {
    LeftPlant plant = build();
    for (int i = 0; i < Warm; i++)
      plant.Step();
    return plant;
  }

  /// <summary><paramref name="plant"/> loaded from what its machines save, which starts their ticks.</summary>
  public static LeftPlant Loaded(LeftPlant plant) {
    plant.Reload(0);
    return plant;
  }

  /// <summary><paramref name="plant"/> with <paramref name="mishap"/> done to it just before the second that stalls
  /// and <paramref name="mended"/> just after.</summary>
  public static LeftPlant Mishap(LeftPlant plant, Action mishap, Action mended) {
    int second = 0;
    return plant.Stepping(() => {
      bool now = second++ == Warm;
      if (now)
        mishap();
      plant.Step();
      if (now)
        mended();
    });
  }

  /// <summary>Loads <paramref name="plant"/>, whose first machine is an engine, and holds the engine's steam at
  /// <paramref name="atm"/> from then on.</summary>
  public static LeftPlant Steamed(LeftPlant plant, float atm) {
    Loaded(plant);
    return plant.Stepping(() => {
      Feed(plant, atm);
      plant.Step();
    });
  }

  /// <summary>Fills the steam inlet of the engine <paramref name="plant"/> starts with up to
  /// <paramref name="atm"/>.</summary>
  public static void Feed(LeftPlant plant, float atm) {
    BlockPos at = plant.Machines[0];
    var engine = (BlockEngine)plant.World.GetBlock(at);
    var run = (PipeNetwork)
      plant.World.NetworkAt(at.AddCopy(engine.SteamInletFace))!;
    run.TryProduceGas(
      atm * run.State!.MaxVolume,
      150f,
      "Steam",
      plant.World.Accessor,
      maxOutputPressure: atm
    );
  }

  private static void Compare(
    List<Reading> path,
    Reading stalled,
    List<string> strays
  ) {
    foreach (var (key, value) in stalled.Numbers) {
      double[] seen =
      [
        .. path.Where(r => r.Numbers.ContainsKey(key))
          .Select(r => r.Numbers[key]),
      ];
      if (seen.Length == 0)
        continue;
      double low = seen.Min();
      double high = seen.Max();
      double slack = (high - low) * Margin + 0.001;
      if (value < low - slack || value > high + slack)
        strays.Add(
          FormattableString.Invariant(
            $"{key}: {value:0.###}, short ticks {low:0.###} to {high:0.###}"
          )
        );
    }
    foreach (var (key, word) in stalled.Words)
      if (!path.Any(r => r.Words.GetValueOrDefault(key) == word))
        strays.Add($"{key}: {word}");
  }

  private static Reading Read(LeftPlant plant) {
    var reading = new Reading([], []);
    reading.Numbers["figure"] = plant.Figure();
    foreach (BlockPos at in plant.Machines) {
      BlockEntity? machine = plant.World.GetBlockEntity(at);
      reading.Words[$"{at} stands"] = machine?.GetType().Name ?? "nothing";
      if (machine == null)
        continue;
      var tree = new TreeAttribute();
      machine.ToTreeAttributes(tree);
      foreach (var entry in tree.Where(e => e.Key != "pm_lastHours"))
        Add(
          reading,
          $"{machine.GetType().Name} {entry.Key}",
          LeftPlant.Stamp.Replace(entry.Value.ToJsonToken(), "")
        );
    }
    foreach (
      PipeNetwork run in plant.World.Networks.AllNetworks.OfType<PipeNetwork>()
    ) {
      BlockPos first = run.Nodes.MinBy(n => (n.X, n.Y, n.Z))!;
      string name = $"run at {first.X} {first.Y} {first.Z}";
      reading.Words[$"{name} pipes"] = run.Nodes.Count.ToString(
        CultureInfo.InvariantCulture
      );
      if (run.State is not { } state)
        continue;
      reading.Numbers[$"{name} pressure"] = GasLine.Pressure(run);
      reading.Numbers[$"{name} volume"] = state.Volume;
      reading.Numbers[$"{name} temperature"] = state.Temperature;
    }
    return reading;
  }

  private static void Add(Reading reading, string key, string token) {
    int i = 0;
    reading.Words[key] = Number.Replace(
      token,
      m => {
        reading.Numbers[i == 0 ? key : $"{key} {i}"] = double.Parse(
          m.Value,
          CultureInfo.InvariantCulture
        );
        i++;
        return "#";
      }
    );
  }
}
