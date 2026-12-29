using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Where <see cref="SelectorCoverage.GoldenBlocktypes"/> reads a domain's goldens from, over a
/// planted repository.</summary>
[Collection(RepoRootCollection.Name)]
public sealed class SelectorCoverageGoldenTests : IDisposable {
  private readonly string _domain = $"plantedgold{Guid.NewGuid():N}";
  private readonly PlantedFiles _files = new();
  private readonly string? _previousRoot = DefinitionGoldens.RepoRootOverride;

  public SelectorCoverageGoldenTests() {
    DefinitionGoldens.RepoRootOverride = _files.Root;
    // A golden another test project keeps among its fixtures, shaped like a tree of its own.
    Golden($"tools/Tool.Tests/fixtures/mods/{_domain}/tests", "nested");
  }

  public void Dispose() {
    DefinitionGoldens.RepoRootOverride = _previousRoot;
    _files.Dispose();
  }

  private void Manifest(string entries) =>
    _files.Write(
      "exmod.json",
      $$"""{ {{entries}}, "tests": ["apart/Lib.Tests", "tools/Tool.Tests"] }"""
    );

  private void Golden(string tests, string name, string folder = "goldens") =>
    _files.Write(
      $"{tests}/{folder}/{_domain}/blocktypes/{name}.json",
      $$"""{ "code": "{{name}}" }"""
    );

  private string[] Read() =>
    [
      .. SelectorCoverage
        .GoldenBlocktypes(_domain)
        .Select(Path.GetFileNameWithoutExtension)!,
    ];

  // Fails when a test project's goldens are read beside the mod's own.
  [Fact]
  public void A_mods_own_tests_folder_is_the_only_one_read() {
    Manifest($$""" "mods": { "{{_domain}}": { "path": "mods/own" } } """);
    Golden("mods/own/tests", "own");
    Golden("tools/Tool.Tests", "beside");

    Assert.Equal(["own"], Read());
  }

  // Fails when Data/goldens is not looked in, or tests/goldens is looked in first.
  [Fact]
  public void Goldens_under_the_data_folder_are_read_first() {
    Manifest($$""" "mods": { "{{_domain}}": { "path": "mods/own" } } """);
    Golden("mods/own/tests", "data", "Data/goldens");
    Assert.Equal(["data"], Read());

    Golden("mods/own/tests", "beside");
    Assert.Equal(["data"], Read());
  }

  // Fails when a sample's declared tests folder is not the one read.
  [Fact]
  public void A_samples_declared_tests_folder_is_read() {
    Manifest(
      $$""" "samples": { "{{_domain}}": { "path": "samples/own/src", "tests": "samples/own/checks" } } """
    );
    Golden("samples/own/checks", "own");
    Golden("tools/Tool.Tests", "beside");

    Assert.Equal(["own"], Read());
  }

  // Fails when a mod whose tests stand apart reads no golden, or a test project is searched below its own
  // goldens folder.
  [Fact]
  public void A_mod_without_a_tests_folder_is_read_from_the_test_projects() {
    Manifest($$""" "mods": { "{{_domain}}": { "path": "mods/own" } } """);
    Golden("apart/Lib.Tests", "own");

    Assert.Equal(["own"], Read());
  }
}
