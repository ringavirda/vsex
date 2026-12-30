using System.IO;
using System.Text.Json;
using ExpandedLib.Testing;
using Vintagestory.API.Config;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Holds modinfo.json's <c>exlib</c> dependency floor to at most the version in ExpandedLib's own
/// <c>modinfo.json</c>, which the package rows of the build are read from. A published mod keeps the
/// floor it was released with.
/// </summary>
public class ExlibDependencyTests {
  /// <summary>The <c>version</c> of a <c>modinfo.json</c>'s text, or null when it holds none; a
  /// dependency's floor is not read.</summary>
  public static string? VersionOf(string modinfo) {
    using JsonDocument doc = JsonDocument.Parse(modinfo);
    return doc.RootElement.TryGetProperty("version", out JsonElement version)
      ? version.GetString()
      : null;
  }

  private static string Modinfo(string mod) =>
    File.ReadAllText(Path.Combine(RepoPaths.Src(mod), "modinfo.json"));

  [Fact]
  public void The_exlib_floor_is_not_above_the_ExpandedLib_version() {
    using JsonDocument doc = JsonDocument.Parse(Modinfo("iiex"));
    string? floor = doc
      .RootElement.GetProperty("dependencies")
      .GetProperty("exlib")
      .GetString();

    Assert.True(
      GameVersion.IsAtLeastVersion(VersionOf(Modinfo("exlib")), floor),
      $"iiex asks for exlib {floor}, above this tree's version."
    );
  }

  // Fails when VersionOf reads a dependency's floor or finds a version that is absent.
  [Fact]
  [PlantedDefect(typeof(ExlibDependencyTests), nameof(VersionOf))]
  public void Only_the_version_field_is_the_version() {
    const string Depends = "{ \"dependencies\": { \"exlib\": \"9.9.9\" } }";
    const string Lib =
      "{ \"dependencies\": { \"exlib\": \"9.9.9\" }, \"version\": \"0.8.2\" }";

    Assert.Equal("0.8.2", VersionOf(Lib));
    Assert.Null(VersionOf(Depends));
  }
}
