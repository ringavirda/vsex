using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Forming;

// The jobs of every machine whose work is rolling, derived from the stock forms, their routes and the world's roll
// sets: one per form and set branch, from the form's item to the thinnest stopping point of that branch.
internal static class RollingJobs {
  // Run after the job files have refilled the shared registry and the stock forms and routes are loaded.
  internal static void Contribute(ICoreAPI api) {
    if (api.World is not { } world)
      return;
    foreach (
      JobProblem problem in File(
        world,
        JobRegistry.Shared,
        ProcessRouteRegistry.Shared
      )
    )
      api.Logger.Error(
        "[exlib] job {0}: {1}: {2}",
        problem.Job.Id,
        problem.Field,
        problem.Text
      );
  }

  // Files the jobs of every rolling machine of the registry, and returns those it refused.
  internal static IReadOnlyList<JobProblem> File(
    IWorldAccessor world,
    JobRegistry registry,
    ProcessRouteRegistry routes
  ) {
    JobMachine[] mills =
    [
      .. registry.Machines.Where(m => m.Work == RollingWork.SchemaId),
    ];
    var problems = new List<JobProblem>();
    foreach (JobMachine mill in mills) {
      string path = new AssetLocation(mill.Key).Path;
      bool shared = mills.Count(m => new AssetLocation(m.Key).Path == path) > 1;
      problems.AddRange(registry.Contribute(Of(world, mill, routes, shared)));
    }
    return problems;
  }

  // One job a form and set family, in the mill's domain when a set of that domain has the family, else the first by
  // name; none for a form without an item, a branch with no stop or a code the world lacks.
  internal static IReadOnlyList<Job> Of(
    IWorldAccessor world,
    JobMachine mill,
    ProcessRouteRegistry routes,
    bool shared = false
  ) {
    var jobs = new List<Job>();
    var taken = new HashSet<(string Form, string Sets)>();
    var key = new AssetLocation(mill.Key);
    string own = key.Domain;
    RollSetItem[] sets =
    [
      .. RollSets
        .Of(world)
        .OrderBy(s => s.Item.Code.Domain != own)
        .ThenBy(s => s.Item.Code.Domain, System.StringComparer.Ordinal),
    ];
    foreach (string family in routes.Families) {
      if (
        routes.Route(family) is not { } route
        || !StockFormRegistry.Shared.TryGet(family, out StockForm? form)
        || form!.Item is not { } from
        || Type(world, from) is not { } fromType
      )
        continue;
      foreach (RollSetItem set in sets) {
        if (!set.Spec.AcceptsForm(family))
          continue;
        ProcessStage[] rungs = [.. route.RungsFor(set.Spec.Family)];
        if (
          rungs.LastOrDefault(s => s.IsStoppingPoint) is not { } stop
          || Type(world, stop.Code!) is not { } madeType
        )
          continue;
        string domain = set.Item.Code.Domain;
        // Told apart by the mill's domain: mills of two mods may share a path.
        string path = shared && domain != own ? $"{key.Path}-{own}" : key.Path;
        string id = $"{domain}:{path}/{family}-{set.Spec.Family}";
        if (!taken.Add((family, set.Spec.Family)))
          continue;
        var work = new JObject {
          [RollingWork.SetFamilyKey] = set.Spec.Family,
          [RollingWork.FromKey] = form.BaseThickness,
          [RollingWork.ToKey] = stop.Thickness,
          [RollingWork.FeedsKey] = rungs
            .Where(s => s.Thickness >= stop.Thickness)
            .Sum(s => RollingWork.FeedsAt(form, s.Thickness)),
        };
        jobs.Add(
          new Job(
            id,
            mill.Key,
            [new JobStack(fromType, from)],
            [new JobStack(madeType, stop.Code!)],
            [],
            JobNeeds.None,
            JobShow.None,
            new JsonObject(work),
            []
          )
        );
      }
    }
    return jobs;
  }

  // The job stack type of a code; null when the world has no such collectible.
  private static string? Type(IWorldAccessor world, string code) {
    var location = new AssetLocation(code);
    return world.GetItem(location) != null ? "item"
      : world.GetBlock(location) != null ? "block"
      : null;
  }
}
