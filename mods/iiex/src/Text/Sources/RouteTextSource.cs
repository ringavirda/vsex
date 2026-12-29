using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using IronIndustryExpanded.Text.Progress;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Text.Sources;

/// <summary>The mill's routes: one edge per stock family, product and pass count, from the family's stock item to the
/// product of the mill's jobs, naming the roll sets of each job's branch. Sets whose jobs agree share an edge. Beside
/// each, for the tooltip lines alone, one edge per roll set from every item that enters the mill as the family's
/// stock to the last stop the set brings it to: a claimed item, or the shear's cut.</summary>
/// <param name="routes">The routes read; <see cref="ProcessRouteRegistry.Shared"/> when null.</param>
/// <param name="jobs">The jobs the mill's routes and the shear's stops are read from;
/// <see cref="JobRegistry.Shared"/> when null.</param>
public sealed class RouteTextSource(
  ProcessRouteRegistry? routes = null,
  JobRegistry? jobs = null
) : IProcessTextSource {
  /// <summary>The source's <see cref="Id"/>.</summary>
  public const string SourceId = "iiex:routes";

  private const string MillMachine = BlockEntityRollingMill.MachineKey;

  private const string ActionPrefix = "iiex:processtext-action-";

  /// <inheritdoc />
  public string Id => SourceId;

  /// <inheritdoc />
  public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) {
    ProcessRouteRegistry registry = routes ?? ProcessRouteRegistry.Shared;
    IReadOnlyList<Job> mill = (jobs ?? JobRegistry.Shared).JobsOf(MillMachine);
    foreach (string family in registry.Families) {
      if (
        !StockFormRegistry.Shared.TryGet(family, out StockForm? form)
        || form!.Item is not { } input
        || !Exists(world, input)
      )
        continue;
      foreach (ProcessEdge roll in RollEdges(world, registry, form!, input))
        yield return roll;
      var groups =
        new List<(string Output, int Passes, float To, List<string> Sets)>();
      foreach (RollSetItem set in RollSets.Of(world)) {
        if (
          !set.Spec.AcceptsForm(family)
          || mill.FirstOrDefault(j =>
            j.Piece.Code == input
            && (string?)j.Work!.Token![RollingWork.SetFamilyKey]
              == set.Spec.Family
          )
            is not { } job
        )
          continue;
        string output = job.Product.Code;
        int passes = (int)job.Work!.Token![RollingWork.FeedsKey]!;
        float to = (float)job.Work.Token[RollingWork.ToKey]!;
        int at = groups.FindIndex(g =>
          g.Output == output
          && g.Passes == passes
          && ProcessRoute.SameThickness(g.To, to)
        );
        if (at >= 0)
          groups[at].Sets.Add(set.Code);
        else
          groups.Add((output, passes, to, [set.Code]));
      }
      foreach (
        (string output, int passes, float to, List<string> sets) in groups
      ) {
        var details = new List<ProcessDetail>();
        for (int i = 0; i < sets.Count; i++)
          details.Add(
            new ProcessDetail(
              i == 0
                ? IiexLang.ProcesstextRolledOn
                : IiexLang.ProcesstextRolledOr,
              "item:" + sets[i]
            )
          );
        details.Add(
          ProcessRoute.SameThickness(form!.BaseThickness, to)
            ? new ProcessDetail(IiexLang.ProcesstextRolledWeld, Gauge(to))
            : new ProcessDetail(
              IiexLang.ProcesstextRolledPasses,
              passes.ToString(CultureInfo.InvariantCulture),
              Gauge(form.BaseThickness),
              Gauge(to)
            )
        );
        yield return new ProcessEdge(
          input,
          1,
          output,
          1,
          SourceId,
          IiexLang.ProcesstextRolled,
          null,
          false,
          [.. details]
        );
      }
    }
  }

  private IEnumerable<ProcessEdge> RollEdges(
    IWorldAccessor world,
    ProcessRouteRegistry registry,
    StockForm form,
    string stock
  ) {
    JobRegistry shear = jobs ?? JobRegistry.Shared;
    WorkPiece fresh = WorkPiece.Fresh(form) with { Welded = true };
    string[] inputs =
    [
      stock,
      .. StockFormRegistry
        .Shared.Feedstock.Where(pair =>
          string.Equals(
            pair.Value,
            stock,
            System.StringComparison.OrdinalIgnoreCase
          )
        )
        .Select(pair => pair.Key),
    ];
    foreach (RollSetItem set in RollSets.Of(world)) {
      RollSetSpec spec = set.Spec;
      MillStop stop = MillStops.Last(
        spec,
        registry,
        shear,
        fresh,
        spec.Family == MillProgressReader.ScrewedFamily,
        0f
      );
      if (stop.Kind == MillStopKind.None || !Exists(world, stop.Code))
        continue;
      string action =
        ActionPrefix
        + (stop.Kind == MillStopKind.Shear ? "rollcut-" : "roll-")
        + spec.Family;
      foreach (string input in inputs)
        yield return new ProcessEdge(
          input,
          1,
          stop.Code,
          stop.Count,
          SourceId,
          "",
          null,
          false,
          [],
          Action: action,
          Takes: stack => WorkPiece.FromStack(stack) is not { Family: not null }
        );
    }
  }

  /// <summary>A gauge in voxels as a process line words it: at least one decimal, at most two.</summary>
  /// <param name="voxels">The gauge, above 0.</param>
  public static string Gauge(float voxels) =>
    voxels.ToString("0.0#", CultureInfo.InvariantCulture);

  internal static bool Exists(IWorldAccessor world, string code) {
    var location = new AssetLocation(code);
    return world.GetItem(location) != null || world.GetBlock(location) != null;
  }
}
