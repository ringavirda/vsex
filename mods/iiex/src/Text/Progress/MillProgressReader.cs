using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using IronIndustryExpanded.Text.Sources;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text.Progress;

/// <summary>
/// Reads where a piece of stock stands on the mill's routes: a pile laid and not yet welded says what each roll set
/// brings it to, a piece the mill has worked says the passes to the last stop of the set that worked it, the heat to
/// roll at and what the shear takes from it.
/// </summary>
/// <param name="world">The world that resolves names and the stack's temperature.</param>
/// <param name="routes">The routes read; <see cref="ProcessRouteRegistry.Shared"/> when null.</param>
/// <param name="jobs">The jobs the shear's stops are read from; <see cref="JobRegistry.Shared"/> when null.</param>
/// <param name="words">The words to print in, asked at each read; <see cref="ProcessWords.Of"/> of the world when null.</param>
/// <param name="temperature">The stack's temperature in degrees C; the collectible's own when null.</param>
public sealed class MillProgressReader(
  IWorldAccessor world,
  ProcessRouteRegistry? routes = null,
  JobRegistry? jobs = null,
  System.Func<ProcessWords>? words = null,
  System.Func<ItemStack, float>? temperature = null
) : IProgressReader {
  /// <summary>The roller family whose top roll is screwed to the gap the player sets.</summary>
  public const string ScrewedFamily = "flatwide";

  /// <inheritdoc />
  public bool Claims(CollectibleObject collectible) =>
    collectible is ItemStockPiece;

  /// <inheritdoc />
  public bool TryRead(
    ItemStack stack,
    [NotNullWhen(true)] out ProgressState? state
  ) {
    state = null;
    ProcessRouteRegistry registry = routes ?? ProcessRouteRegistry.Shared;
    JobRegistry shear = jobs ?? JobRegistry.Shared;
    if (
      WorkPiece.FromStack(stack) is not { } piece
      || registry.Route(piece.Form.Name) is null
    )
      return false;
    ProcessWords say = words?.Invoke() ?? ProcessWords.Of(world);
    float heat =
      temperature?.Invoke(stack)
      ?? stack.Collectible.GetTemperature(world, stack);
    (string Output, int Feeds, IReadOnlyList<string> Lines)? read =
      piece.Family is { } family
        ? Worked(piece, family, registry, shear, say, heat)
      : piece.Form.IsPile && !piece.Welded
        ? Laid(piece, registry, shear, say, heat)
      : null;
    if (read is not { } found)
      return false;
    state = new ProgressState(
      found.Output,
      0,
      System.Math.Max(1, found.Feeds),
      ExlibLang.ProgressUnitPasses,
      "",
      null,
      found.Lines
    );
    return true;
  }

  private static bool Screwed(RollSetSpec spec) => spec.Family == ScrewedFamily;

  private (string, int, IReadOnlyList<string>)? Laid(
    WorkPiece piece,
    ProcessRouteRegistry registry,
    JobRegistry shear,
    ProcessWords say,
    float heat
  ) {
    var lines = new List<string>();
    string? first = null;
    int feeds = 0;
    foreach (RollSetItem item in RollSets.Of(world)) {
      RollSetSpec spec = item.Spec;
      MillStop stop = MillStops.Last(
        spec,
        registry,
        shear,
        piece,
        Screwed(spec),
        0f
      );
      if (stop.Kind == MillStopKind.None)
        continue;
      first ??= stop.Code;
      feeds = stop.Feeds;
      string set = say.Say(SetKey + spec.Family, []);
      string product = MillWords.Product(say, stop.Code, stop.Count);
      string line = say.Say(
        stop.Kind == MillStopKind.Shear ? IiexLang.ProcesstextSetcut
          : stop.Feeds == 1 ? IiexLang.ProcesstextSetone
          : IiexLang.ProcesstextSetclaim,
        [set, product]
      );
      if (!lines.Contains(line))
        lines.Add(line);
    }
    if (first == null)
      return null;
    lines.Insert(
      0,
      say.Say(
        heat < IiexValues.RollingTempC
          ? IiexLang.ProcesstextHeatweld
          : IiexLang.ProcesstextRollnow,
        [Temperature()]
      )
    );
    return (first, feeds, lines);
  }

  private (string, int, IReadOnlyList<string>)? Worked(
    WorkPiece piece,
    string family,
    ProcessRouteRegistry registry,
    JobRegistry shear,
    ProcessWords say,
    float heat
  ) {
    if (RollSets.SpecOf(world, family) is not { } spec)
      return null;
    MillStop stop = MillStops.Last(
      spec,
      registry,
      shear,
      piece,
      Screwed(spec),
      0f
    );
    StrokeJob? job = MillStops.ShearJobAt(shear, piece);
    var lines = new List<string>();
    if (stop.Kind == MillStopKind.None) {
      if (job == null)
        return null;
      lines.Add(
        say.Say(
          ExlibLang.ProcesstextActionLine,
          [
            say.Say(shear.Machine(BlockEntityShearKey)!.Action, []),
            MillWords.Product(say, job.Output, job.Count),
          ]
        )
      );
      return (job.Output, 1, lines);
    }

    bool claim = stop.Kind == MillStopKind.Claim;
    bool cold = heat < IiexValues.RollingTempC;
    string product = MillWords.Product(say, stop.Code, stop.Count);
    if (claim)
      lines.Add(say.Say(IiexLang.ProcesstextUnfinished, [product]));
    if (cold)
      lines.Add(say.Say(IiexLang.ProcesstextHeat, [Temperature()]));
    string set = Lower(say.Say(SetKey + family, []));
    float? gap =
      Screwed(spec)
      && MillSchedule.For(spec, piece.Form.Name, registry) is { } s
        ? MillFeed.NextRung(s, piece)
        : null;
    lines.Add(
      gap is { } next
        ? say.Say(
          IiexLang.ProcesstextPassesGap,
          [stop.Feeds, set, RouteTextSource.Gauge(next)]
        )
        : say.Say(IiexLang.ProcesstextPasses, [stop.Feeds, set])
    );
    if (!claim)
      lines.Add(say.Say(IiexLang.ProcesstextThencut, [product]));
    if (!claim && job != null && cold)
      lines.Add(
        say.Say(
          IiexLang.ProcesstextCutnow,
          [MillWords.Product(say, job.Output, job.Count)]
        )
      );
    return (stop.Code, stop.Feeds, lines);
  }

  private static string Temperature() =>
    ((int)IiexValues.RollingTempC).ToString(CultureInfo.InvariantCulture);

  private const string SetKey = "iiex:processtext-set-";

  private const string BlockEntityShearKey = Structures
    .Machines
    .Shear
    .BlockEntityShear
    .MachineKey;

  private static string Lower(string name) =>
    name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
