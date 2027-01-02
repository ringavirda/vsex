using System.IO;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Ties the <c>exlib</c> and <c>ppex</c> floors in the <c>modinfo.json</c> of ppex and smex to the
/// versions of the mods they are built against.
/// </summary>
public class ExlibDependencyTests {
  private static JObject Modinfo(string mod) =>
    JObject.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Src(mod), "modinfo.json"))
    );

  // Fails when ppex or smex asks for an exlib of an older minor version than the one whose members it calls, or for a
  // later one than it is built against; a fix of exlib alone leaves the floor as it was released.
  [Theory]
  [InlineData("ppex")]
  [InlineData("smex")]
  public void The_exlib_floor_is_of_the_minor_version_built_against(string mod) {
    string built = (string)Modinfo("exlib")["version"]!;
    string floor = (string)Modinfo(mod)["dependencies"]!["exlib"]!;

    Assert.Equal(Minor(built), Minor(floor));
    Assert.True(ReleasedVersions.Compare(floor, built) <= 0, floor);
  }

  // Fails when smex asks for an older version of ppex than the one whose members it calls.
  [Fact]
  public void The_ppex_floor_of_smex_is_the_version_built_against() =>
    Assert.Equal(
      (string?)Modinfo("ppex")["version"],
      (string?)Modinfo("smex")["dependencies"]!["ppex"]
    );

  private static string Minor(string version) =>
    version[..version.LastIndexOf('.')];
}
