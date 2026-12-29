using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What iiex's patches into the game and Expanded Matter name, against the blocks and items
/// the game loads without Expanded Matter.</summary>
[Collection(ItemViewsCollection.Name)]
public class VanillaPatchTests(VanillaPatchTests.LoadedGame shared)
  : IClassFixture<VanillaPatchTests.LoadedGame> {
  /// <summary>The loaded game with iiex, shared by every case of the class.</summary>
  public sealed class LoadedGame : IDisposable {
    public TestWorld World { get; } = ItemViewsCollection.LoadIiex();

    public void Dispose() {
      World.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private IEnumerable<CollectibleObject> Loaded =>
    shared
      .World.World.Items.Cast<CollectibleObject>()
      .Concat(shared.World.World.Blocks)
      .Where(c => c?.Code != null);

  // Fails when a marble stone's entry goes back to stone-marble, or the tier is raised to 2, which a
  // copper-capped pulverizer cannot crush.
  [Fact]
  public void Every_flux_stone_crushes_to_crushed_limestone_at_tier_1() {
    CollectibleObject[] stones =
    [
      .. Loaded.Where(c =>
        c.Code.Domain == "game"
        && c.Code.Path.StartsWith("stone-")
        && (
          c.Code.Path.EndsWith("limestone")
          || c.Code.Path.EndsWith("chalk")
          || c.Code.Path.EndsWith("marble")
        )
      ),
    ];

    Assert.Equal(
      [
        "stone-chalk",
        "stone-greenmarble",
        "stone-limestone",
        "stone-redmarble",
        "stone-whitemarble",
      ],
      stones.Select(c => c.Code.Path).Order(StringComparer.Ordinal)
    );
    Assert.All(
      stones,
      stone => {
        CrushingProperties? props = stone.CrushingProps;
        Assert.True(props != null, stone.Code + " does not crush");
        // The load leaves a crushed stack unresolved.
        Assert.True(
          props.CrushedStack.Resolve(shared.World.World, stone.Code.ToString())
        );
        Assert.Equal(
          "iiex:crushed-limestone",
          props.CrushedStack.ResolvedItemstack.Collectible.Code.ToString()
        );
        Assert.Equal(1f, props.Quantity.avg);
        Assert.Equal(1, props.HardnessTier);
      }
    );
  }

  // Fails when a patch names a file, a ByType key, a variant or a game or iiex code that loads nothing.
  [Fact]
  public void Every_key_and_code_of_a_patch_names_something_loaded() {
    string root = Path.Combine(RepoPaths.Mod("iiex"), "assets/iiex/patches");
    var dead = new List<string>();
    int checkedNames = 0;

    foreach (
      string file in new[] { "vanilla", "compat/em" }.SelectMany(folder =>
        Directory.GetFiles(Path.Combine(root, folder), "*.json")
      )
    ) {
      string name = Path.GetRelativePath(root, file).Replace('\\', '/');
      foreach (JObject op in JArray.Parse(File.ReadAllText(file))) {
        var target = new AssetLocation((string)op["file"]!);
        IAsset? asset = shared.World.Api.Assets.TryGet(target);
        if (asset == null) {
          dead.Add($"{name} {target}");
          continue;
        }
        JToken patched = JToken.Parse(asset.ToText());
        string[] path = ((string)op["path"]!).Split('/')[1..];
        JToken value = op["value"]!;

        void Check(bool found, string what) {
          checkedNames++;
          if (!found)
            dead.Add($"{name} {what}");
        }

        CollectibleObject[] Of() {
          string code = (string)patched["code"]!;
          return
          [
            .. Loaded.Where(c =>
              c.Code.Domain == target.Domain
              && (c.Code.Path == code || c.Code.Path.StartsWith(code + "-"))
            ),
          ];
        }

        int byType = Array.FindIndex(path, s => s.EndsWith("ByType"));
        if (byType >= 0) {
          IEnumerable<string> keys =
            byType + 1 < path.Length
              ? [path[byType + 1]]
              : ((JObject)value).Properties().Select(p => p.Name);
          foreach (string key in keys)
            Check(Of().Any(c => WildcardUtil.Match(key, c.Code.Path)), key);
        }

        if (path[^1] == "states")
          foreach (string state in value.Values<string>()!)
            Check(
              Of().Any(c => c.Code.Path == $"{patched["code"]}-{state}"),
              state
            );

        if (path[^1] == "skipVariants") {
          JToken ingredient = path[..^1]
            .Aggregate(
              patched,
              (token, part) =>
                token is JArray array ? array[int.Parse(part)] : token[part]!
            );
          var wildcard = new AssetLocation((string)ingredient["code"]!);
          foreach (string variant in value.Values<string>()!) {
            string skipped = wildcard.Path.Replace("*", variant);
            Check(Loaded.Any(c => c.Code.Path == skipped), skipped);
          }
        }

        foreach (
          JObject stack in (value as JContainer)
            ?.DescendantsAndSelf()
            .OfType<JObject>()
            ?? []
        ) {
          if ((string?)stack["type"] is not ("item" or "block"))
            continue;
          var code = new AssetLocation((string)stack["code"]!);
          // A code with a placeholder or another mod's domain is not resolved here.
          if (code.Domain is "game" or "iiex" && !code.Path.Contains('{'))
            Check(Loaded.Any(c => c.Code.Equals(code)), code.ToString());
        }
      }
    }

    Assert.NotEqual(0, checkedNames);
    Assert.True(dead.Count == 0, string.Join("\n", dead));
  }
}
