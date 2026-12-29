using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The process text edges and the bill edges of the machine tools' cuts, against a golden.</summary>
/// <remarks>The text edges by input, one input's in the order the game collects them, and the bill edges in that
/// order: the order lines and ways are listed in.</remarks>
[Collection(SharedIiex.Name)]
public class MachiningTextDumpTests(SharedIiex shared) {
  // Fails when a cut's words or bill differ from the golden (mutant: the lathe's roll files
  // renamed out of order).
  [Fact]
  public void The_machine_tools_text_and_bills_match_the_golden() {
    IWorldAccessor world = shared.World.World;
    var text = new ProcessText();
    text.Register(new JobTextSource());
    text.Build(world);
    List<BillEdge> bills = BillSources.All(world);

    string actual =
      string.Join(
        "\n",
        [
          .. text
            .Edges.Where(e => e.Source == "exlib:machining")
            .OrderBy(e => e.Input, StringComparer.Ordinal)
            .Select(Text),
          .. bills.Where(e => e.Source == "machining job").Select(Bill),
        ]
      ) + "\n";
    string file = DefinitionGoldens.SolutionRelative(
      "mods/iiex/tests/Data/goldens/machiningtext.txt"
    );
    if (DefinitionGoldens.WriteRequested) {
      File.WriteAllText(file, actual);
      return;
    }

    Assert.Equal(File.ReadAllText(file).ReplaceLineEndings("\n"), actual);
  }

  private static string Text(ProcessEdge e) =>
    string.Join(
      " | ",
      "text",
      $"{e.Input} x{e.InputCount}",
      $"{e.Output} x{e.OutputCount}",
      e.Process,
      e.Station,
      e.Hand,
      string.Join(", ", e.Details.Select(d => d.ToString())),
      e.Into ?? "-",
      e.Action ?? "-",
      string.Join(",", e.ActionArgs ?? []),
      e.HandbookOnly,
      e.FullName,
      e.Takes != null
    );

  private static string Bill(BillEdge e) =>
    string.Join(
      " | ",
      "bill",
      $"{e.Output} x{e.Yield}",
      e.Department,
      string.Join(", ", e.Inputs.Select(Part)),
      string.Join(", ", e.Byproducts.Select(Part)),
      e.Station,
      e.Seconds.ToString("0.####", CultureInfo.InvariantCulture),
      e.Way,
      e.Job ?? "-"
    );

  private static string Part(BillInput i) =>
    string.Create(
      CultureInfo.InvariantCulture,
      $"{i.Code} x{i.Quantity} {i.Use} {i.Placed}"
    );
}
