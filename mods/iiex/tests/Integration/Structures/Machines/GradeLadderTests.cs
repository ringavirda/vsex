using System.IO;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shipped iron ladder as the loaded game resolves it.</summary>
[Collection(IiexWorldCollection.Name)]
public class GradeLadderTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private static string GoldenPath =>
    Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Data",
      "goldens",
      "ladders",
      "iron.json"
    );

  private string[] Members() =>
    [
      .. _world
        .Api.World.Items.Where(i => GradeLadders.Shared.For(i)?.Code == "iron")
        .Select(i => i.Code.ToString())
        .Order(),
    ];

  // The resolved list is a golden, not a proved rule: a member added or lost on either side of the ladder shows here.
  [Fact]
  public void The_iron_ladder_resolves_to_its_golden() {
    string actual = new JArray(Members()).ToString() + "\n";
    if (ExpandedLib.Testing.DefinitionGoldens.WriteRequested) {
      Directory.CreateDirectory(Path.GetDirectoryName(GoldenPath)!);
      File.WriteAllText(GoldenPath, actual);
    }

    Assert.True(File.Exists(GoldenPath), $"no golden at {GoldenPath}");
    Assert.Equal(File.ReadAllText(GoldenPath), actual);
  }

  // Fails when a grade's name is not a key of every shipped lang file (mutant: a name key renamed in the ladder).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_grade_name_is_in_the_lang_files(string lang) {
    JObject strings = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{lang}.json")
      )
    );
    GradeLadder ladder = GradeLadders.Shared.All.Single(l => l.Code == "iron");

    foreach (GradeStep step in ladder.Steps) {
      Assert.StartsWith("iiex:", step.Name);
      Assert.True(
        strings.ContainsKey(step.Name["iiex:".Length..]),
        $"{lang}: {step.Name}"
      );
    }
  }
}
