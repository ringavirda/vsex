using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="RepoPaths"/>'s domain lookup: a known domain resolves to its declared mod,
/// an unknown one falls back to a folder of its own name, and <see cref="RepoPaths.Register"/>
/// declares a new domain.</summary>
public class RepoPathsTests {
  [Fact]
  public void Assets_of_an_unknown_domain_falls_back_to_a_same_named_mod_folder() {
    string path = RepoPaths.Assets("nosuchdomain");
    Assert.Equal(
      Path.Combine(
        RepoPaths.Root,
        "mods",
        "nosuchdomain",
        "assets",
        "nosuchdomain"
      ),
      path
    );
  }

  [Fact]
  public void Register_makes_a_new_domain_resolve_to_its_declared_mod() {
    RepoPaths.Register("harnesstest-domain", "harnesstest-mod");
    string path = RepoPaths.Assets("harnesstest-domain");
    Assert.Equal(
      Path.Combine(
        RepoPaths.Root,
        "mods",
        "harnesstest-mod",
        "assets",
        "harnesstest-domain"
      ),
      path
    );
  }

  [Fact]
  public void Register_replaces_an_earlier_registration_for_the_same_domain() {
    RepoPaths.Register("harnesstest-replace", "harnesstest-first");
    RepoPaths.Register("harnesstest-replace", "harnesstest-second");
    string path = RepoPaths.Assets("harnesstest-replace");
    Assert.Equal(
      Path.Combine(
        RepoPaths.Root,
        "mods",
        "harnesstest-second",
        "assets",
        "harnesstest-replace"
      ),
      path
    );
  }
}

/// <summary>The repository root, and the paths <see cref="RepoPaths"/> and <see cref="RepoManifest"/> resolve
/// under it.</summary>
[Collection(RepoRootCollection.Name)]
public class RepoPathsRootTests {
  private static string Found() {
    string? previous = DefinitionGoldens.RepoRootOverride;
    DefinitionGoldens.RepoRootOverride = null;
    try {
      return DefinitionGoldens.RepoRoot();
    } finally {
      DefinitionGoldens.RepoRootOverride = previous;
    }
  }

  // Fails when the walk stops short of the tree's root, or passes it.
  [Fact]
  public void The_found_root_is_the_tree_root() {
    string root = Found();

    Assert.True(File.Exists(Path.Combine(root, "vsex.slnx")), root);
  }

  // Each row fails when its marker is dropped from the root markers; every row fails when versions.json
  // becomes one.
  [Theory]
  [InlineData("Consumer.slnx")]
  [InlineData("Consumer.sln")]
  [InlineData(".git")]
  [InlineData(".git/HEAD")]
  public void A_folder_carrying_one_marker_is_a_root(string marker) {
    using var files = new PlantedFiles();
    files.Write(marker, "");
    files.Write("tests/versions.json", "{}");
    files.Write("tests/bin/x.dll", "");

    Assert.Equal(
      files.Root.TrimEnd(Path.DirectorySeparatorChar),
      DefinitionGoldens.RootAbove(files.Path("tests/bin"))
    );
  }

  // Each row fails when its folder is not looked in; the last when the folder beside Data is looked in first.
  [Theory]
  [InlineData("tests/Data/goldens", "tests/Data/goldens")]
  [InlineData("tests/goldens", "tests/goldens")]
  [InlineData("tests/Data/goldens", "tests/goldens", "tests/Data/goldens")]
  public void Test_data_is_read_from_the_data_folder_first(
    string expected,
    params string[] folders
  ) {
    using var files = new PlantedFiles();
    foreach (string folder in folders)
      files.Write(folder + "/a.json", "{}");

    Assert.Equal(
      files.Path(expected),
      RepoPaths.TestData(files.Path("tests"), "goldens")
    );
  }

  // Fails when Wiki or Handbook takes another folder.
  [Fact]
  public void Wiki_and_handbook_resolve_under_the_root_and_the_mod_assets() {
    Assert.Equal(
      Path.Combine(RepoPaths.Root, "wiki", "pages", "exlib"),
      RepoPaths.Wiki("exlib")
    );
    Assert.Equal(
      Path.Combine(RepoPaths.Mod("iiex"), "assets", "iiex", "handbook", "en"),
      RepoPaths.Handbook("iiex")
    );
  }
}
