using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shapes of the machines that draw their cutter through <see cref="CutterTextureSource"/> hold a texture for
/// the cutter's code and one under each cutter metal's name.</summary>
public class CutterTextureShapeTests {
  private static string[] Machines() =>
    [
      .. Directory
        .GetFiles(
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "src",
            "BlockStructures",
            "Forming",
            "BlockEntities"
          ),
          "BlockEntity*.cs"
        )
        .Where(f => File.ReadAllText(f).Contains("new CutterTextureSource("))
        .Select(f =>
          Path.GetFileNameWithoutExtension(f)["BlockEntity".Length..]
            .ToLowerInvariant()
        ),
    ];

  private static string[] Textures(string machine) =>
    [
      .. (
        (JObject)
          JObject.Parse(
            File.ReadAllText(
              Path.Combine(
                RepoPaths.Assets("iiex"),
                "shapes",
                "forming",
                $"{machine}.json"
              )
            )
          )["textures"]!
      )
        .Properties()
        .Select(p => p.Name),
    ];

  // Fails when a machine that draws its cutter through the source has a shape with no texture for one cutter metal:
  // the fitted cutter draws as a missing texture (mutant: the shaper shape's iron texture removed).
  [Fact]
  public void Every_machine_that_draws_a_cutter_has_a_texture_for_each_cutter_metal() {
    string[] machines = Machines();
    Assert.Contains("lathe", machines);
    Assert.Contains("shaper", machines);

    foreach (string machine in machines) {
      string[] textures = Textures(machine);
      Assert.Contains(CutterTextureSource.CutterTexture, textures);
      foreach (string metal in MachineCutterItemDefinitions.Tiers.Keys)
        Assert.True(
          textures.Contains(metal),
          $"{machine} shape has no texture for a {metal} cutter"
        );
    }
  }
}
