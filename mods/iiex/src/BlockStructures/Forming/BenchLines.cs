using System;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>The help, status and refusal lines of a fastener bench, each naming the machine's own tool and stock: the
/// nail machine's cutters and nail plate, the riveter's rivet or bolt die and heading rod or small square, the bolt
/// cutter's thread die and blank bundles. Each takes a <see cref="BenchDieItemDefinitions"/> machine key and throws
/// <see cref="ArgumentException"/> for a key that is no bench's.</summary>
public static class BenchLines {
  /// <summary>Help line offering the tool at the bench.</summary>
  public static string Fit(string machine) =>
    machine switch {
      BenchDieItemDefinitions.NailMachine => IiexLang.BenchHelpFitNailcutter,
      BenchDieItemDefinitions.RivetMachine => IiexLang.BenchHelpFitRiveter,
      BenchDieItemDefinitions.BoltCutterMachine =>
        IiexLang.BenchHelpFitBoltcutter,
      _ => throw NotABench(machine),
    };

  /// <summary>Help line taking the fitted tool back.</summary>
  public static string TakeBack(string machine) =>
    machine switch {
      BenchDieItemDefinitions.NailMachine =>
        IiexLang.BenchHelpTakedieNailcutter,
      BenchDieItemDefinitions.RivetMachine => IiexLang.BenchHelpTakedieRiveter,
      BenchDieItemDefinitions.BoltCutterMachine =>
        IiexLang.BenchHelpTakedieBoltcutter,
      _ => throw NotABench(machine),
    };

  /// <summary>Status line naming the fitted tool.</summary>
  public static string Fitted(string machine) =>
    machine switch {
      BenchDieItemDefinitions.NailMachine => IiexLang.BenchDieFittedNailcutter,
      BenchDieItemDefinitions.RivetMachine => IiexLang.BenchDieFittedRiveter,
      BenchDieItemDefinitions.BoltCutterMachine =>
        IiexLang.BenchDieFittedBoltcutter,
      _ => throw NotABench(machine),
    };

  /// <summary>Status line of a bench with no tool fitted.</summary>
  public static string None(string machine) =>
    machine switch {
      BenchDieItemDefinitions.NailMachine => IiexLang.BenchDieNoneNailcutter,
      BenchDieItemDefinitions.RivetMachine => IiexLang.BenchDieNoneRiveter,
      BenchDieItemDefinitions.BoltCutterMachine =>
        IiexLang.BenchDieNoneBoltcutter,
      _ => throw NotABench(machine),
    };

  /// <summary>Refusal for a feed with no tool fitted, as the key <c>SendIngameError</c> takes.</summary>
  public static string NoDie(string machine) =>
    machine switch {
      BenchDieItemDefinitions.NailMachine => "iiex-bench-nodie-nailcutter",
      BenchDieItemDefinitions.RivetMachine => "iiex-bench-nodie-riveter",
      BenchDieItemDefinitions.BoltCutterMachine =>
        "iiex-bench-nodie-boltcutter",
      _ => throw NotABench(machine),
    };

  /// <summary>Refusal for a feed the fitted tool has no job for, as the key <c>SendIngameError</c> takes.</summary>
  public static string NoJob(string machine) =>
    machine switch {
      BenchDieItemDefinitions.NailMachine => "iiex-bench-nojob-nailcutter",
      BenchDieItemDefinitions.RivetMachine => "iiex-bench-nojob-riveter",
      BenchDieItemDefinitions.BoltCutterMachine =>
        "iiex-bench-nojob-boltcutter",
      _ => throw NotABench(machine),
    };

  /// <summary>Refusal of a piece the bench has part worked, offered to anything else, as the key
  /// <c>SendIngameError</c> takes.</summary>
  public static string PartWorked(string machine) =>
    machine switch {
      BenchDieItemDefinitions.NailMachine => "iiex-partworked-nailcutter",
      BenchDieItemDefinitions.RivetMachine => "iiex-partworked-riveter",
      BenchDieItemDefinitions.BoltCutterMachine => "iiex-partworked-boltcutter",
      _ => throw NotABench(machine),
    };

  /// <summary>Refusal for fitting a die another machine's jobs are for, as the key <c>SendIngameError</c>
  /// takes.</summary>
  /// <param name="owner">The bare machine key the die's jobs name, one of the three benches, any case.</param>
  /// <returns>The line naming that bench; the bolt cutter's for any other key.</returns>
  public static string OtherDie(string owner) =>
    owner.ToLowerInvariant() switch {
      BenchDieItemDefinitions.NailMachine => "iiex-bench-otherdie-nailcutter",
      BenchDieItemDefinitions.RivetMachine => "iiex-bench-otherdie-riveter",
      _ => "iiex-bench-otherdie-boltcutter",
    };

  /// <summary>Refusal for a job whose product the bin cannot take, as the key <c>SendIngameError</c> takes:
  /// <c>{0}</c> is what the bin holds, <c>{1}</c> what the job makes. The bin is either full of the job's own product
  /// or holds another kind.</summary>
  public static string BinFull(bool holdsOther) =>
    holdsOther ? "iiex-bench-binfull-other" : "iiex-bench-binfull-full";

  private static ArgumentException NotABench(string machine) =>
    new($"'{machine}' is not a fastener bench", nameof(machine));
}
