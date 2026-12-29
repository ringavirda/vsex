using System;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every texture key a pattern's shape paints with resolves, on the loaded item, to the pattern board's
/// pine.</summary>
[Collection(SharedIiex.Name)]
public class PatternWoodTextureTests(SharedIiex shared) {
  // Fails when the itemtype stops mapping a shape's texture key to the pattern pine (the shape's own plank then shows).
  [Fact]
  public void Every_shape_texture_key_resolves_to_the_pattern_pine() {
    Item[] patterns =
    [
      .. shared.World.World.Items.Where(i =>
        i?.Code != null
        && i.Code.Domain == "iiex"
        && i.Code.Path.StartsWith("pattern-")
      ),
    ];
    Assert.NotEmpty(patterns);

    int checkedKeys = 0;
    foreach (Item item in patterns) {
      var shape = JObject.Parse(
        shared
          .World.Api.Assets.Get(
            item.Shape.Base.Clone()
              .WithPathPrefixOnce("shapes/")
              .WithPathAppendixOnce(".json")
          )
          .ToText()
      );
      foreach (JProperty key in ((JObject)shape["textures"]!).Properties()) {
        Assert.True(
          item.Textures.ContainsKey(key.Name),
          $"{item.Code}: no texture for '{key.Name}'"
        );
        Assert.Equal(
          "block/wood/patternpine",
          item.Textures[key.Name].Base.Path
        );
        checkedKeys++;
      }
    }
    Assert.True(checkedKeys >= patterns.Length);
  }
}
