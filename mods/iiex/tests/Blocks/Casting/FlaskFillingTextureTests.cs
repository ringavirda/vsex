using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The fillings a flask draws are tesselated with the flask block as their texture source, so every texture
/// key their enabled faces use is in that block's own map.</summary>
[Collection(SharedIiex.Name)]
public class FlaskFillingTextureTests(SharedIiex shared) {
  private static IEnumerable<string> KeysOf(JToken elements) =>
    elements
      .SelectMany(e =>
        ((JObject?)e["faces"])
          ?.Properties()
          .Where(f => f.Value["enabled"]?.Value<bool>() != false)
          .Where(_ => !JToken.DeepEquals(e["from"], e["to"]))
          .Select(f => ((string?)f.Value["texture"] ?? "").TrimStart('#'))
        ?? []
      )
      .Concat(elements.SelectMany(e => KeysOf(e["children"] ?? new JArray())))
      .Where(key => key.Length > 0)
      .Distinct();

  // The filling shapes that belong to the flask a block code names; the pit variant draws the pit flask's as well.
  private IEnumerable<IAsset> FillingsOf(Block block) {
    string[] parts = block.Code.Path.Split('-');
    string[] flasks = parts.Contains("pit")
      ? [parts[1], "pitflask"]
      : [parts[1]];
    return shared
      .World.Api.Assets.GetManyInCategory("shapes", "casting/", "iiex")
      .Where(a =>
        a.Location.Path.Contains("-filling")
        && flasks.Any(f =>
          a.Location.Path.StartsWith("shapes/casting/" + f + "-")
        )
      );
  }

  // Fails when a flask block's map lacks a key its fillings paint with (the "sand" of the cores, once left off).
  [Fact]
  public void Every_filling_key_is_in_the_map_of_the_flask_that_draws_it() {
    var failures = new List<string>();
    Block[] flasks =
    [
      .. shared.World.World.Blocks.Where(b =>
        b?.Code?.Domain == "iiex"
        && b.Code.Path.StartsWith("casting-")
        && b.EntityClass?.StartsWith("iiex.BlockEntitySandCasting") == true
      ),
    ];
    Assert.NotEmpty(flasks);
    foreach (Block block in flasks)
      foreach (IAsset filling in FillingsOf(block))
        foreach (string key in KeysOf(JObject.Parse(filling.ToText())["elements"]!))
          if (!block.Textures.ContainsKey(key))
            failures.Add($"{block.Code} [{filling.Location.Path}] '{key}'");
    Assert.True(
      failures.Count == 0,
      $"{failures.Count} keys not in the block's map:\n"
        + string.Join("\n", failures.Take(40))
    );
  }

  private static IEnumerable<JToken> All(JToken elements) =>
    elements.SelectMany(e => All(e["children"] ?? new JArray()).Prepend(e));

  // Fails when an element of a filling's metal has a drawn face: a view that draws the shape whole shows a solid casting.
  [Fact]
  public void The_metal_of_a_filling_has_no_drawn_face() {
    var failures = new List<string>();
    int metal = 0;
    foreach (
      IAsset filling in shared
        .World.Api.Assets.GetManyInCategory("shapes", "casting/", "iiex")
        .Where(a => a.Location.Path.Contains("-filling"))
    )
      foreach (
        JToken element in All(
          new JArray(
            JObject.Parse(filling.ToText())["elements"]!.Where(e =>
              (string?)e["name"] == "Metal"
            )
          )
        )
      ) {
        metal++;
        if (
          ((JObject?)element["faces"])
            ?.Properties()
            .Any(f => f.Value["enabled"]?.Value<bool>() != false) == true
        )
          failures.Add($"{filling.Location.Path} '{element["name"]}'");
      }
    Assert.NotEqual(0, metal);
    Assert.True(
      failures.Count == 0,
      $"{failures.Count} drawn elements of metal:\n"
        + string.Join("\n", failures.Take(40))
    );
  }
}
