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

  // Fails when a mod asks for an older version than the one whose members it calls.
  [Theory]
  [InlineData("ppex", "exlib")]
  [InlineData("smex", "exlib")]
  [InlineData("smex", "ppex")]
  public void The_floor_is_the_version_built_against(string mod, string on) =>
    Assert.Equal(
      (string?)Modinfo(on)["version"],
      (string?)Modinfo(mod)["dependencies"]![on]
    );
}
