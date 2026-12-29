using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Every iiex item shape texture without a domain exists under iiex's textures; an item shape resolves it in iiex.
/// </summary>
public class ItemShapeTextureGuards {
  /// <summary>The domainless item shape textures that have no png.</summary>
  /// <param name="assets">The mod's assets folder, whose <c>textures</c> folder holds the pngs.</param>
  /// <param name="shapes">Item shape files.</param>
  /// <returns>One line per texture, <c>shape: key = path</c>; empty when every one exists.</returns>
  public static IReadOnlyList<string> Missing(
    string assets,
    IEnumerable<string> shapes
  ) =>
    [
      .. shapes
        .SelectMany(file =>
          (JObject.Parse(File.ReadAllText(file))["textures"] as JObject ?? [])
            .Properties()
            .Select(p => (File: file, Key: p.Name, Path: (string?)p.Value))
        )
        .Where(t =>
          t.Path is { Length: > 0 } path
          && !path.Contains(':')
          && !File.Exists(Path.Combine(assets, "textures", path + ".png"))
        )
        .Select(t =>
          $"{Path.GetRelativePath(assets, t.File)}: {t.Key} = {t.Path}"
        ),
    ];

  /// <summary>Fails when an item shape's <c>textures</c> map names a path with no domain and no png under
  /// <c>assets/iiex/textures</c> (mutant: <c>game:</c> removed from <c>canalplate-forged.json</c>).</summary>
  [Fact]
  public void Every_domainless_item_shape_texture_exists_in_iiex() {
    string assets = RepoPaths.Assets("iiex");
    IReadOnlyList<string> shapes = Premise.NotEmpty(
      Directory.GetFiles(
        Path.Combine(assets, "shapes", "item"),
        "*.json",
        SearchOption.AllDirectories
      ),
      "item shapes"
    );

    IReadOnlyList<string> offenders = Missing(assets, shapes);

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  // Fails when a missing domainless texture passes, or a domained one is held to the folder (mutant: Missing returns
  // an empty list).
  [Fact]
  [PlantedDefect(typeof(ItemShapeTextureGuards), nameof(Missing))]
  public void A_texture_with_no_png_and_no_domain_is_named() {
    string assets = Directory.CreateTempSubdirectory().FullName;
    try {
      Directory.CreateDirectory(Path.Combine(assets, "textures", "item"));
      File.WriteAllText(
        Path.Combine(assets, "textures", "item", "here.png"),
        ""
      );
      string shape = Path.Combine(assets, "plain.json");
      File.WriteAllText(
        shape,
        """{"textures":{"a":"item/here","b":"item/gone","c":"game:item/gone"}}"""
      );

      Assert.Equal(["plain.json: b = item/gone"], Missing(assets, [shape]));
    } finally {
      Directory.Delete(assets, true);
    }
  }
}
