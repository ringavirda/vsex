using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The height of the shaper's cutter in every job's clip, against the piece in its seat.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaperTipTests : IClassFixture<IiexWorld> {
  private static MachineKind Shaper => ToolJobBridge.Shipped("iiex:shaper");

  private static readonly Dictionary<string, Job> Jobs = Directory
    .GetFiles(
      Path.Combine(RepoPaths.Assets("iiex"), "config", "jobs", "shaper"),
      "*.json"
    )
    .Select(Parsed)
    .ToDictionary(j => j.Id);

  public static TheoryData<string> AllJobs() => [.. Jobs.Keys.Order()];

  private static Job Parsed(string file) {
    Assert.True(
      JobLoader.TryParseJob(
        new(JToken.Parse(File.ReadAllText(file))),
        "iiex",
        out Job? job,
        out string? error
      ),
      error
    );
    return job!;
  }

  private static string PathOf(string item) =>
    item == "iiex:rollingmill-screwboxblank-threaded"
      ? "item/rollingmill-screwboxblank"
      : item.Replace("iiex:", "item/");

  // Fails when a clip starts its cutter over the piece or deep in it, or a keyseat job shows the cutter in place of the
  // bar (mutants: ToolSlide 0 in feed-arbor-pinion; no tooling in pulley-1-main).
  [Theory]
  [MemberData(nameof(AllJobs))]
  public void The_cutter_starts_a_bite_deep_in_the_piece(string id) {
    Job job = Jobs[id];
    float[] bites = ShaperBite.Depths(
      job,
      Shaper.Anchors.Single(a => a.Name == job.Show.Seat),
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        PathOf(job.Piece.Code) + ".json"
      )
    );

    Assert.True(bites.Length > 0, $"{id}: no metal under the stroke");
    Assert.InRange(bites.Max(), ShaperBite.Least, ShaperBite.Most);
  }
}
