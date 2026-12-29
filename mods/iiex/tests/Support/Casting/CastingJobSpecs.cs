using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The specs the casting jobs give iiex's patterns, read once from a world loaded as the game loads it.
/// The first read loads a world, so a caller stands in <see cref="ItemViewsCollection"/>.</summary>
internal static class CastingJobSpecs {
  private static readonly Lazy<
    Dictionary<string, IReadOnlyList<MoldSpec>>
  > All = new(Read);

  /// <summary>One spec a station of the pattern of <paramref name="type"/>; fails the test when there is
  /// none.</summary>
  public static IReadOnlyList<MoldSpec> Of(string type) {
    IReadOnlyList<MoldSpec> specs = All.Value[type];
    Assert.True(specs.Count > 0, $"{type}: no casting job builds a mould");
    return specs;
  }

  private static readonly string[] Flasks =
  [
    "smallflask",
    "floorflask",
    "pitflask",
    "longflask",
  ];

  private static readonly Lazy<
    ILookup<string, (string Flask, JObject Job)>
  > Files = new(() =>
    Flasks
      .SelectMany(flask =>
        Directory
          .GetFiles(
            Path.Combine(RepoPaths.Assets("iiex"), "config", "jobs", flask),
            "*.json"
          )
          .Order(StringComparer.Ordinal)
          .Select(f => (flask, Job: JObject.Parse(File.ReadAllText(f))))
      )
      .ToLookup(j => (string)j.Job["needs"]!["tool"]!)
  );

  private static IEnumerable<(string Flask, JObject Job)> JobsOf(string type) =>
    Files.Value[$"iiex:pattern-{type}"];

  /// <summary>Each (pattern <c>type</c>, the code it casts, flask) of the shipped job files, in the patterns' emit
  /// order.</summary>
  internal static IEnumerable<(
    string Type,
    string Code,
    string Size
  )> Casts() =>
    PatternItemDefinitions.PatternTypes.SelectMany(type =>
      JobsOf(type)
        .Select(j =>
          (type, (string)j.Job["outputs"]![0]!["code"]!, Size: j.Flask)
        )
    );

  /// <summary>The pattern types with a job at the flask <paramref name="size"/>, in emit order.</summary>
  internal static string[] PatternTypesAt(string size) =>
    [.. Casts().Where(c => c.Size == size).Select(c => c.Type)];

  /// <summary>The pattern types the long flask casts, whatever other flasks also cast them.</summary>
  internal static string[] LongFlaskPatternTypes => PatternTypesAt("longflask");

  /// <summary>The figures of each pattern's job files as one object: <c>output</c>, <c>units</c> (of one piece),
  /// <c>minPourTemp</c>, <c>metals</c> and <c>stations</c>, one a flask; with the pattern's own shape asset, null
  /// where the type has none. A type with no job file is left out.</summary>
  internal static IEnumerable<(
    string Type,
    JToken Mold,
    string? Shape
  )> Molds() =>
    PatternItemDefinitions
      .PatternTypes.Where(type => JobsOf(type).Any())
      .Select(type =>
        (type, (JToken)Mold(type), PatternItemDefinitions.ShapeOf(type))
      );

  /// <summary>The figures of one pattern's job files, as <see cref="Molds"/> gives them; fails the test when there
  /// is no file.</summary>
  internal static JObject Mold(string type) {
    var jobs = JobsOf(type).ToList();
    Assert.True(jobs.Count > 0, $"{type}: no casting job builds a mould");
    JObject first = jobs.First().Job;
    JToken made = first["outputs"]![0]!;
    return new JObject {
      ["output"] = new JObject {
        ["type"] = made["type"]!.DeepClone(),
        ["code"] = made["code"]!.DeepClone(),
      },
      ["units"] =
        (int)first["inputs"]![0]!["quantity"]! / (int)made["quantity"]!,
      ["minPourTemp"] = first["needs"]!["temperature"]?.DeepClone() ?? 0,
      ["metals"] = first["work"]!["metals"]!.DeepClone(),
      ["stations"] = new JArray(
        jobs.Select(j => {
          var station = (JObject)j.Job["work"]!.DeepClone();
          station.Remove("metals");
          station["size"] = j.Flask;
          station["shape"] = j.Job["show"]!["filling"]!.DeepClone();
          station["pieces"] = j.Job["outputs"]![0]!["quantity"]!.DeepClone();
          return station;
        })
      ),
    };
  }

  /// <summary>The drag filling shape of every closed job.</summary>
  internal static IEnumerable<string> ClosedShapes() =>
    PatternItemDefinitions.PatternTypes.SelectMany(type =>
      JobsOf(type)
        .Where(j => (string?)j.Job["work"]?["mould"] == "closed")
        .Select(j => (string)j.Job["show"]!["filling"]!)
    );

  private static Dictionary<string, IReadOnlyList<MoldSpec>> Read() {
    using var world = new TestWorld();
    try {
      world.LoadAsGame([RepoPaths.Mod("iiex")]);
      var specs = new Dictionary<string, IReadOnlyList<MoldSpec>>();
      foreach (string type in PatternItemDefinitions.PatternTypes)
        specs[type] = CastingWork.SpecsOf(
          new Item { Code = new AssetLocation($"iiex:pattern-{type}") }
        );
      return specs;
    } finally {
      ItemViewsCollection.Reseed();
    }
  }
}
