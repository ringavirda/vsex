using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Tests;

/// <summary>How the vice tests name a route: by the grid recipe name it had before it became a job, which the job keeps
/// as its first alias, so the tests' expected lists read as before.</summary>
internal static class ViceRouteNames {
  /// <summary>The route's first alias, else its job id.</summary>
  internal static string Of(ResolvedJob route) =>
    route.Job.Aliases.FirstOrDefault() ?? route.Job.Id;
}

/// <summary>The vice route job files read from disk in the form the craft-sequence file had: one sequence per job,
/// filed under the job's first alias, with its steps, byproducts, chips and teeth.</summary>
internal static class ViceJobFiles {
  /// <summary>The folder the vice route jobs are in.</summary>
  internal static string Folder =>
    Path.Combine(RepoPaths.Assets("iiex"), "config", "jobs", "workbench-vice");

  /// <summary>Every job file's JSON, in path order.</summary>
  internal static JObject[] Jobs() =>
    [
      .. Directory
        .EnumerateFiles(Folder, "*.json")
        .Order(System.StringComparer.Ordinal)
        .Select(f => JObject.Parse(File.ReadAllText(f))),
    ];

  /// <summary><c>{ "sequences": [...] }</c> as the craft-sequence file of the vice held it.</summary>
  internal static JObject Sequences() =>
    new() {
      ["schema"] = 1,
      ["machine"] = "iiex:workbench-vice",
      ["sequences"] = new JArray(
        Jobs()
          .Select(job => {
            var work = (JObject)job["work"]!.DeepClone();
            var sequence = new JObject {
              ["recipe"] =
                job["aliases"]?.First?.ToString() ?? (string)job["id"]!,
            };
            foreach (JProperty p in work.Properties())
              sequence[p.Name] = p.Value;
            if (job["byproducts"] is JArray by)
              sequence["byproducts"] = by.DeepClone();
            return sequence;
          })
      ),
    };
}
