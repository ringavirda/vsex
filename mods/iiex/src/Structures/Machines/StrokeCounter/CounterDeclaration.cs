using System.Linq;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Machines.StrokeCounter;

/// <summary>A counted machine's declaration of its counter's lid and dials, read from the stroke counter behaviour's
/// properties: <c>infoControl</c> as the id of the control whose look shows
/// the count, <c>needles</c> as the element names,
/// <c>strokesPerTick</c> as the strokes one tick of the counter stands for, <c>halfStrokes</c> as true when the count
/// is of half strokes, <c>needleAxis</c> as <c>x</c>, <c>y</c> or <c>z</c> and <c>needleSign</c> as 1 or -1.</summary>
public sealed class CounterDeclaration {
  /// <summary>The dial needles' element names, needle 0 first.</summary>
  public string[] Needles { get; private init; } = [];

  /// <summary>The id of the machine's control that shows the count; null shows it whichever control or body is looked
  /// at.</summary>
  public string? InfoControl { get; private init; }

  /// <summary>The strokes one tick of the counter stands for, 1 or more; the needles follow the ticks.</summary>
  public int StrokesPerTick { get; private init; } = 1;

  /// <summary>True when the count is of half strokes, shown as such in the block info.</summary>
  public bool HalfStrokes { get; private init; }

  /// <summary>The axis the needles turn about: 'x', 'y' or 'z'.</summary>
  public char NeedleAxis { get; private init; } = 'y';

  /// <summary>1 or -1: the sign of the needles' turn about <see cref="NeedleAxis"/>.</summary>
  public int NeedleSign { get; private init; } = 1;

  /// <summary>A declaration of no needles, one stroke a tick, axis y and sign 1.</summary>
  public static CounterDeclaration None => new();

  /// <summary>Reads the declaration from the behaviour's <paramref name="properties"/>; absent entries leave
  /// no needles, one stroke a tick, axis y and sign 1. An axis other than x, y or z (any case) and a
  /// <c>strokesPerTick</c> under 1 are logged as errors and leave their defaults.</summary>
  /// <param name="properties">The behaviour's JSON properties.</param>
  /// <param name="blockCode">The block's code, named in the logged errors.</param>
  /// <param name="logger">Receives the errors; null logs nothing.</param>
  public static CounterDeclaration Read(
    JsonObject properties,
    string blockCode,
    ILogger? logger = null
  ) {
    var written = properties["needleAxis"].AsString("y");
    var axis = written.ToLowerInvariant();
    if (axis is not ("x" or "y" or "z")) {
      logger?.Error(
        $"[iiex] {blockCode}: needleAxis '{written}' is not x, y or z, using y"
      );
      axis = "y";
    }
    var strokesPerTick = properties["strokesPerTick"].AsInt(1);
    if (strokesPerTick < 1) {
      logger?.Error(
        $"[iiex] {blockCode}: strokesPerTick {strokesPerTick} is under 1, using 1"
      );
      strokesPerTick = 1;
    }
    return new() {
      InfoControl = properties["infoControl"].AsString(),
      Needles =
        properties["needles"].AsArray<string>([])?.OfType<string>().ToArray()
        ?? [],
      StrokesPerTick = strokesPerTick,
      HalfStrokes = properties["halfStrokes"].AsBool(false),
      NeedleAxis = axis[0],
      NeedleSign = properties["needleSign"].AsInt(1) < 0 ? -1 : 1,
    };
  }
}

/// <summary>The clips that show a counted machine's lid and the synced bit that picks one.</summary>
public static class CounterLidClips {
  /// <summary>The clip that opens the lid: shut at frame 0, open at frame 29.</summary>
  public const string Open = "counterlidopen";

  /// <summary>The clip that shuts the lid: open at frame 0, shut at frame 29.</summary>
  public const string Shut = "counterlidclosed";

  /// <summary>The synced tree attribute that reads true while the lid stands open.</summary>
  public const string StateKey = "strokeCounterLidOpen";
}
