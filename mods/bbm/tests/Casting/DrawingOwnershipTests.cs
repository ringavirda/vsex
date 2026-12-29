using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>Who makes each cast-iron part of the blower drawing.</summary>
public class DrawingOwnershipTests {
  // Paths are element names from the drawing's root, joined by '/'.
  private static readonly Dictionary<string, string> Castings = new() {
    ["cast-blower-soleplate"] = @"^S3Soles/Sole[NS]_\d+$",
    ["cast-blower-crosssole"] = @"^S3Soles/Cross\d_\d+$",
    // Joint laps and the first throw's cut-off stub are parts of the throws.
    ["cast-blower-throw"] = @"^S6Crank/(Throw|Joint)\d/",
    ["cast-blower-framehalf"] = @"^S7Frames/Frame\d/Half\d[NS]/",
    ["cast-blower-crankwheel"] = @"^S8Wheel/",
    ["cast-blower-guide"] = @"^S9Guides/Guide\d[NS]/",
    ["cast-blower-rod"] = @"^S10Rods/",
    ["cast-blower-crosshead"] = @"^S10Cross/Crosshead\d/(?!Pin\d|PistonRod)",
    ["cast-blower-piston"] = @"^S12Pistons/",
    ["cast-blower-barrel"] = @"^S13Barrels/",
    ["cast-blower-toprail"] = @"^S9Rails/",
    ["cast-blower-deck"] = @"^S11Deck/",
    ["cast-blower-cover"] = @"^S14Covers/",
  };

  private static readonly Dictionary<string, string> IiexOrBought = new() {
    ["crank and shaft bearings"] = @"^S4Bearings/",
    ["bearing caps"] = @"^S[56]Caps/",
    ["drive shaft"] = @"^S5Drive/",
    ["end shaft"] = @"^S6Crank/EndShaft/",
    ["pinion"] = @"^S8Pinion/",
    ["chest neck"] = @"^S15Chest/Neck/",
    ["safety valve"] = @"^S15Chest/SafetyValve/",
    ["turned rod pin and piston rod"] =
      @"^S10Cross/Crosshead\d/(Pin\d|PistonRod\d)",
  };

  private static readonly Dictionary<string, string> NotYetCast = new() { };

  // Fails when a cast-iron element of the drawing has no maker or two, or a listed maker has no element.
  [Fact]
  public void Every_cast_iron_element_has_one_maker() {
    using JsonDocument drawing = JsonDocument.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("bbm"), "shapes", "block", "blower.json")
      )
    );
    var elements = CastIron(drawing.RootElement, "").ToList();
    var makers = Castings.Concat(IiexOrBought).Concat(NotYetCast).ToList();

    Assert.Empty(
      elements.Where(path =>
        makers.Count(m => Regex.IsMatch(path, m.Value)) != 1
      )
    );
    Assert.Empty(
      makers
        .Where(m => !elements.Any(path => Regex.IsMatch(path, m.Value)))
        .Select(m => m.Key)
    );
  }

  // Fails when a casting is shipped without a place in the list, or listed without being shipped.
  [Fact]
  public void The_listed_castings_are_the_shipped_ones() {
    var shipped = Directory
      .GetFiles(
        Path.Combine(RepoPaths.Assets("bbm"), "itemtypes"),
        "cast-blower-*.json"
      )
      .Select(Path.GetFileNameWithoutExtension);

    Assert.Equal(Castings.Keys.Order(), shipped.Order());
  }

  // The paths of the elements under node that have an enabled face in a cast-iron texture.
  private static IEnumerable<string> CastIron(JsonElement node, string path) {
    string children = path.Length == 0 ? "elements" : "children";
    if (!node.TryGetProperty(children, out JsonElement list))
      yield break;
    foreach (JsonElement element in list.EnumerateArray()) {
      string name = element.GetProperty("name").GetString()!;
      string here = path.Length == 0 ? name : path + "/" + name;
      if (
        element.TryGetProperty("faces", out JsonElement faces)
        && faces.EnumerateObject().Any(f => IsCastIron(f.Value))
      )
        yield return here;
      foreach (string below in CastIron(element, here))
        yield return below;
    }
  }

  private static bool IsCastIron(JsonElement face) =>
    (
      !face.TryGetProperty("enabled", out JsonElement enabled)
      || enabled.GetBoolean()
    )
    && face.TryGetProperty("texture", out JsonElement texture)
    && texture.GetString()!.StartsWith("#cast-iron");
}
