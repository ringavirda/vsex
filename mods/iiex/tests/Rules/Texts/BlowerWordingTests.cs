using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the rivet item and the blower's readings tell the player: the rivet is a bundle of four, the
/// blower's status line reads a share of full speed.</summary>
public class BlowerWordingTests {
  private static readonly string[] Locales = ["en", "ru", "uk"];

  private static string Text(string locale, string key) =>
    JsonSerializer.Deserialize<Dictionary<string, string>>(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    )![key];

  // Fails when a locale names the rivet item without its bundle of four.
  [Fact]
  public void The_rivet_item_is_named_as_a_bundle_of_four() =>
    Assert.All(
      Locales,
      locale => Assert.EndsWith("(4)", Text(locale, "item-rivet"))
    );

  // Fails when the rivet item's shape draws more or fewer rivets than the pile holds.
  [Fact]
  public void The_rivet_icon_draws_the_four_rivets_of_a_pile() {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", "item", "rivet.json")
      )
    );

    Assert.Equal(
      FastenerItemDefinitions.RivetsPerPile,
      shape["elements"]!.Count()
    );
  }

  // Fails when the blower's status line reads a share of anything but full speed.
  [Fact]
  public void The_blowers_status_line_reads_a_share_of_full_speed() {
    Assert.EndsWith("% of full speed", Text("en", "blower-info-blowing"));
    Assert.DoesNotContain("rated", Text("en", "blower-info-blowing"));
  }
}
