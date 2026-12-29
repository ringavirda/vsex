using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Structures.CastIron;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;

namespace IronIndustryExpanded.Tests;

/// <summary>Seeds <see cref="CastIronParts"/> from the pattern specs and the shipped vice and machine-tool jobs, as a
/// loaded world would work them out.</summary>
public static class CastIronPartSeeds {
  /// <summary>Stands the shipped parts in; idempotent.</summary>
  public static void SeedIiexParts() {
    var castings = CastingJobSpecs
      .Molds()
      .Select(m => new CastIronParts.Casting(
        (string)m.Mold["output"]!["code"]!,
        (int)m.Mold["units"]!,
        [.. m.Mold["metals"]!.Select(t => (string)t!)]
      ));
    string config = Path.Combine(RepoPaths.Assets("iiex"), "config");
    var steps = new List<CastIronParts.Step>();
    foreach (
      string path in Directory.GetFiles(
        Path.Combine(config, "jobs", "workbench-vice"),
        "*.json"
      )
    ) {
      JObject job = JObject.Parse(File.ReadAllText(path));
      JToken input = job["inputs"]!.Single(),
        output = job["outputs"]![0]!;
      steps.Add(
        new(
          (string)input["code"]!,
          (string)output["code"]!,
          Lost(job["byproducts"], "quantity")
        )
      );
    }
    foreach (MachiningJobFiles.Row job in MachiningJobFiles.All)
      steps.Add(
        new(
          job.Input,
          job.Output,
          job.Byproducts.Sum(b => CastIronParts.LostTo(b.Code, b.Count))
        )
      );

    CastIronParts.Use(CastIronParts.Derive(castings, steps, Fitted()));
  }

  private static int Lost(JToken? byproducts, string count) =>
    byproducts?.Sum(b =>
      CastIronParts.LostTo((string)b["code"]!, (int?)b[count] ?? 1)
    )
    ?? 0;

  private static IEnumerable<(string, int)> Fitted() {
    int round = StructuralCastItemDefinitions.FlangeRoundUnits;
    int square = StructuralCastItemDefinitions.FlangeSquareUnits;
    return
    [
      (
        "iiex:castiron-column-round-base",
        StructuralCastItemDefinitions.ColumnRoundBaseUnits + round
      ),
      (
        "iiex:castiron-column-round-shaft",
        StructuralCastItemDefinitions.ColumnRoundShaftUnits + (2 * round)
      ),
      (
        "iiex:castiron-column-round-head",
        StructuralCastItemDefinitions.ColumnRoundHeadUnits + round
      ),
      (
        "iiex:castiron-column-square-base",
        StructuralCastItemDefinitions.ColumnSquareBaseUnits + square
      ),
      (
        "iiex:castiron-column-square-shaft",
        StructuralCastItemDefinitions.ColumnSquareShaftUnits + (2 * square)
      ),
      (
        "iiex:castiron-column-square-head",
        StructuralCastItemDefinitions.ColumnSquareHeadUnits + square
      ),
      ("iiex:castiron-beam-n", StructuralCastItemDefinitions.BeamAssemblyUnits),
      ("iiex:castiron-bracket-n", StructuralCastItemDefinitions.BracketUnits),
      (
        "iiex:castiron-gratestairs-north",
        StructuralCastItemDefinitions.GratingStairsUnits
      ),
      ("iiex:castpulley-2", CastPartItemDefinitions.CastPulley2Units),
    ];
  }
}
