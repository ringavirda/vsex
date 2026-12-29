using System.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public class AssetCheckTests {
  private static CheckReport Run(TempMod mod, string? schemas = null) {
    var index = AssetIndex.Open(mod.Root);
    return AssetCheck.Run(index, index.Entries, schemas);
  }

  // Fails when a parse error, a schema fault, a missing name or an unchecked element is dropped.
  [Fact]
  public void EachFaultIsFoundWithItsLine() {
    using var mod = new TempMod();
    mod.Add("assets/demo/config/jobmachines/a.json", "{\n\"jobs\": \"gone\"}");
    mod.Add("assets/demo/config/jobs/b.json", "{}");
    mod.Add("assets/demo/blocktypes/broken.json", "{\n  \"code\": ");
    mod.Add("assets/demo/surfaces/bed.json", """{ "elements": ["Sand"] }""");
    mod.Add(
      "schemas/jobs.1.json",
      """{ "type": "object", "required": ["id"] }"""
    );
    var report = Run(mod, System.IO.Path.Combine(mod.Root, "schemas"));

    var missing = report.Findings.Single(f => f.Pointer == "/jobs");
    Assert.Equal("no job gone", missing.Message);
    Assert.Equal(2, missing.Line);
    Assert.Contains(
      report.Findings,
      f => f.File.Path == "b.json" && f.Message.Contains("id")
    );
    Assert.Equal(
      2,
      report.Findings.Single(f => f.File.Path == "broken.json").Line
    );
    Assert.Equal(3, report.Findings.Count);
    Assert.Equal("Sand", Assert.Single(report.Unchecked).Message);
    // The jobmachine and the surface have a schema kind and no schema file.
    Assert.Equal(2, report.WithoutSchema);
  }

  // Mutation: the pointer is compared with its array indices.
  [Fact]
  public void AFindingThatOnlyMovedIsNotNew() {
    using var mod = new TempMod();
    string file = mod.Add(
      "assets/demo/config/jobmachines/a.json",
      """{ "jobs": ["gone"] }"""
    );
    var before = Run(mod).Findings;
    System.IO.File.WriteAllText(file, """{ "jobs": ["lost", "gone"] }""");
    var added = AssetCheck.New(before, Run(mod).Findings);
    Assert.Equal("no job lost", Assert.Single(added).Message);
  }

  // Mutation: a finding is matched however often it stood.
  [Fact]
  public void ASecondCopyOfAFindingIsNew() {
    using var mod = new TempMod();
    string file = mod.Add(
      "assets/demo/config/jobmachines/a.json",
      """{ "jobs": ["gone"] }"""
    );
    var before = Run(mod).Findings;
    System.IO.File.WriteAllText(file, """{ "jobs": ["gone", "gone"] }""");
    Assert.Single(AssetCheck.New(before, Run(mod).Findings));
  }
}
