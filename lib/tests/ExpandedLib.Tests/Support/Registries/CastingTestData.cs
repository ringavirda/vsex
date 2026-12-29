using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests.Casting;

internal static class CastingTestData {
  public const string TestFlaskFile = """
    {
      "schema": 1,
      "stations": [
        { "code": "testflask", "moulds": ["open"],
          "name": "test:station", "block": "test:flask", "surface": "exlib:casting/filling",
          "sand": { "base": "test:casting/base", "half": "test:casting/half", "item": "test:greensand" } }
      ]
    }
    """;

  /// <summary>A job registry holding the casting machines of <paramref name="files"/>.</summary>
  public static JobRegistry Registry(params string[] files) {
    var registry = new JobRegistry();
    foreach (string json in files)
      Declare(registry, json);
    return registry;
  }

  /// <summary>Declares a casting machine for each entry of <paramref name="json"/>'s <c>stations</c>. Fails on a
  /// refusal.</summary>
  public static void Declare(JobRegistry registry, string json) {
    foreach (CastingStationKind kind in Kinds(json))
      Assert.Null(Define(registry, kind));
  }

  public static IEnumerable<CastingStationKind> Kinds(string json) =>
    JObject.Parse(json)["stations"]!.Select(row => new CastingStationKind(
      (string)row["code"]!,
      [
        .. row["moulds"]!.Select(m =>
          Enum.Parse<MouldKind>((string)m!, ignoreCase: true)
        ),
      ],
      (string)row["sand"]!["base"]!,
      (string)row["sand"]!["half"]!,
      (string)row["sand"]!["item"]!,
      (string)row["name"]!,
      (string)row["block"]!,
      (string)row["surface"]!
    ));

  /// <summary><see cref="JobRegistry.DefineMachine"/> of the machine <paramref name="kind"/> is.</summary>
  public static string? Define(JobRegistry registry, CastingStationKind kind) {
    if (registry.Schema(CastingWork.SchemaId) == null)
      registry.ReplaceSchema(new CastingWork());
    return registry.DefineMachine(
      new JobMachine(
        kind.Code,
        kind.Name,
        "test:action",
        [kind.Block],
        CastingWork.SchemaId,
        "foundry",
        new Dictionary<string, JobSeat>(),
        [],
        new JsonObject(Data(kind))
      )
    );
  }

  /// <summary>The <c>data</c> block of a casting machine that is <paramref name="kind"/>.</summary>
  public static JObject Data(CastingStationKind kind) =>
    new() {
      ["moulds"] = new JArray(
        kind.Moulds.Select(m => m.ToString().ToLowerInvariant())
      ),
      ["surface"] = kind.Surface,
      ["sand"] = new JObject {
        ["base"] = kind.SandBase,
        ["half"] = kind.SandHalf,
        ["item"] = kind.SandItem,
      },
    };

  /// <summary>Parses the first entry of <paramref name="mold"/> at <paramref name="station"/>, with the mold's
  /// <c>units</c>, <c>output</c> and <c>minPourTemp</c>.</summary>
  public static bool TryParse(
    JsonObject mold,
    string station,
    JobRegistry registry,
    out MoldSpec? spec,
    out string? error
  ) {
    Assert.True(CastingWork.TryStation(registry, station, out var kind));
    return MoldSpec.TryParseStation(
      mold["stations"].AsArray()[0],
      MoldSpec.CurrentSchema,
      kind!,
      mold["units"].AsInt(),
      mold["minPourTemp"].AsFloat(),
      new JsonItemStack {
        Type = EnumItemClass.Item,
        Code = new AssetLocation(mold["output"]["code"].AsString()),
      },
      out spec,
      out error
    );
  }

  public static JsonObject Mold(string station, string extra = "") =>
    new(
      TestFillings.Declare(
        JToken.Parse(
          $$"""
          {
            "output": { "type": "item", "code": "game:ingot-iron" },
            "units": 100,
            "stations": [
              { "size": "{{station}}", "shape": "test:casting/piece", "pieces": 1,
                "cavity": [ { "x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 1, "z2": 1 } ]{{extra}} }
            ]
          }
          """
        )
      )
    );

  public static Item Collectible(string code, JsonObject? mold) =>
    new() {
      Code = new AssetLocation(code),
      Attributes = mold is null
        ? new JsonObject(JToken.Parse("{}"))
        : new JsonObject(new JObject { ["mold"] = mold.Token }),
    };
}
