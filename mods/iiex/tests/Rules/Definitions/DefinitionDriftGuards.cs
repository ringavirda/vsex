using System;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The files the build writes below assets/iiex, from the compact definitions of defs/ and from the C#
/// providers, whose files <see cref="IiexDefinitionGoldenTests"/> compares.</summary>
public class DefinitionDriftGuards {
  // Fails when a compact definition's file differs from it or is missing, or a file has no definition of either kind
  // (mutants: edit one by hand, delete one, add one; run with -NoBuild, since a build rewrites them).
  [Fact]
  public void Every_expanded_file_stands_as_its_definition_expands() {
    string assets = Path.GetDirectoryName(RepoPaths.Assets("iiex"))!;
    string defs = Path.Combine(Path.GetDirectoryName(assets)!, "defs");

    string schema = Path.Combine(
      RepoPaths.Root,
      "lib",
      "build",
      "schemas",
      "def.1.json"
    );
    DefTree tree = DefTree.Read("iiex", defs, assets, schema);

    Premise.NotEmpty(
      Directory.EnumerateFiles(defs, "*.json", SearchOption.AllDirectories),
      "definitions"
    );
    var provided = DefinitionGoldens
      .Cases("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
      .Select(c => ((string)c[0])["iiex/".Length..])
      .ToHashSet();
    Assert.Empty(
      tree.Drift()
        .Where(d =>
          d.Problem != "has no definition" || !provided.Contains(d.RelativePath)
        )
        .Select(d => $"{d.RelativePath} {d.Problem}")
    );
  }
}
