using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The machine tools' job files under <c>config/jobs</c>, as written, one record a file.</summary>
internal static class MachiningJobFiles {
  public sealed record Row(
    string Machine,
    string Input,
    string Output,
    int Count,
    IReadOnlyList<(string Code, int Count)> Byproducts,
    JObject Show,
    JObject Work
  );

  /// <summary>The lathe's, the drilling press's and the shaper's jobs, in file name order.</summary>
  public static IReadOnlyList<Row> All => Of("drillpress", "lathe", "shaper");

  /// <param name="machines">Folder names under <c>config/jobs</c>.</param>
  public static IReadOnlyList<Row> Of(params string[] machines) =>
    [
      .. machines.SelectMany(machine =>
        Directory
          .GetFiles(
            Path.Combine(RepoPaths.Assets("iiex"), "config", "jobs", machine),
            "*.json"
          )
          .Order(System.StringComparer.Ordinal)
          .Select(path => Read(machine, JObject.Parse(File.ReadAllText(path))))
      ),
    ];

  /// <summary>A copy of <paramref name="cut"/> with its removed mass and material filled in from
  /// <paramref name="world"/>; fails the test when they cannot be.</summary>
  public static MachiningJob Resolved(MachiningJob cut, IWorldAccessor world) {
    MachiningJob copy = cut with { };
    Assert.Empty(MachiningJobs.Resolve(world.Collectibles, [copy]));
    return copy;
  }

  private static Row Read(string machine, JObject job) {
    JToken output = job["outputs"]![0]!;
    return new(
      machine,
      (string)job["inputs"]![0]!["code"]!,
      (string)output["code"]!,
      (int?)output["quantity"] ?? 1,
      [
        .. (job["byproducts"] ?? new JArray()).Select(b =>
          ((string)b["code"]!, (int?)b["quantity"] ?? 1)
        ),
      ],
      (JObject)job["show"]!,
      (JObject)job["work"]!
    );
  }
}
