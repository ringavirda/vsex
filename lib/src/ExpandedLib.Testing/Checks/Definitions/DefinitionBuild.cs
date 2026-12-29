using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

// The definition build step's work on a mod's C# definition providers.
internal static class DefinitionBuild {
  /// <summary>Writes each provider's definition of <paramref name="asm"/> below
  /// <paramref name="assetsRoot"/>, leaving a file that already matches.</summary>
  /// <remarks>Writes below <paramref name="shippedRoot"/>, emptied first, the shipped release's form of
  /// each file that differs from it. Fills <see cref="ExDefinitions"/> and declares the releases of
  /// <paramref name="asm"/>, for a process that does nothing else.</remarks>
  /// <returns>Sorted paths below <paramref name="assetsRoot"/>: the files whose text changed, those
  /// that did not exist, those the domain's shipped release keeps out of the game, and those written
  /// below <paramref name="shippedRoot"/>.</returns>
  /// <exception cref="System.InvalidOperationException">An item's shape is of a third domain, so its
  /// texture keys cannot be read.</exception>
  internal static (
    IReadOnlyList<string> Written,
    IReadOnlyList<string> Created,
    IReadOnlyList<string> LeftOut,
    IReadOnlyList<string> Shipped
  ) Run(Assembly asm, string domain, string assetsRoot, string shippedRoot) {
    IReadOnlyList<IExDef> defs = DefinitionGoldens.CollectProvided(domain, asm);
    var before = defs.Select(DefinitionGoldens.RelativePath)
      .ToDictionary(p => p, p => Read(Path.Combine(assetsRoot, p)));
    DefinitionGoldens.WriteAll(domain, asm, assetsRoot, "1");
    var written = before
      .Keys.Where(p => Read(Path.Combine(assetsRoot, p)) != before[p])
      .Order(System.StringComparer.Ordinal)
      .ToList();

    ExReleases.Override = null;
    ExReleases.Env = null;
    ExReleases.DeclareFrom(asm, domain);
    ExDefinitions.Clear();
    foreach (IExDef def in defs)
      switch (def) {
        case ExBlockDef block:
          ExDefinitions.RegisterBlock(block, asm);
          break;
        case ExItemDef item:
          ExDefinitions.RegisterItem(item, asm);
          break;
        case ExRecipeDef recipe:
          ExDefinitions.RegisterRecipe(recipe, asm);
          break;
      }
    return (
      written,
      [.. written.Where(p => before[p] == null)],
      [
        .. LeftOut()
          .Select(l => l.Domain + "/" + l.Path)
          .Order(System.StringComparer.Ordinal),
      ],
      WriteShipped(domain, assetsRoot, shippedRoot)
    );
  }

  internal static IReadOnlyList<string> WriteShipped(
    string domain,
    string assetsRoot,
    string shippedRoot
  ) {
    if (Directory.Exists(shippedRoot))
      Directory.Delete(shippedRoot, recursive: true);
    foreach (ExItemDef def in ExDefinitions.Items)
      def.SpreadAllTexture(shape => TextureKeys(shape, domain, assetsRoot));

    var origin = new ExDefinitionOrigin();
    var shipped = new List<string>();
    foreach (
      var (location, asset) in ExDefinitions
        .BuildBlockAssets(origin)
        .Concat(ExDefinitions.BuildItemAssets(origin))
        .Concat(ExDefinitions.BuildRecipeAssets(origin))
    ) {
      string path = location.Domain + "/" + location.Path;
      string json = System.Text.Encoding.UTF8.GetString(asset.Data);
      if (
        Read(Path.Combine(assetsRoot, path)) is not { } file
        || DefinitionParity.Equal(JToken.Parse(file), JToken.Parse(json), out _)
      )
        continue;
      string target = Path.Combine(shippedRoot, path);
      Directory.CreateDirectory(Path.GetDirectoryName(target)!);
      File.WriteAllText(target, json);
      shipped.Add(path);
    }
    shipped.Sort(System.StringComparer.Ordinal);
    return shipped;
  }

  // The texture keys the shape `reference` declares, empty when no such file stands.
  private static IEnumerable<string> TextureKeys(
    string reference,
    string domain,
    string assetsRoot
  ) {
    AssetLocation shape = new AssetLocation(reference)
      .WithPathPrefixOnce("shapes/")
      .WithPathAppendixOnce(".json");
    IEnumerable<string> roots;
    if (shape.Domain == domain)
      roots = [Path.Combine(assetsRoot, domain)];
    else if (
      shape.Domain == "game"
      && VsAssemblyResolver.InstallPath is { } install
    )
      roots =
      [
        Path.Combine(install, "assets", "survival"),
        Path.Combine(install, "assets", "game"),
      ];
    else
      throw new System.InvalidOperationException(
        $"the build cannot read the texture keys of {shape}"
      );
    string? file = roots
      .Select(r => Path.Combine(r, shape.Path))
      .FirstOrDefault(File.Exists);
    return
      file != null
      && JObject.Parse(File.ReadAllText(file))["textures"] is JObject textures
      ? textures.Properties().Select(p => p.Name).ToList()
      : [];
  }

  // The locations of the registered definitions the shipped release injects nothing at.
  internal static IReadOnlyList<AssetLocation> LeftOut() {
    var origin = new ExDefinitionOrigin();
    var injected = ExDefinitions
      .BuildBlockAssets(origin)
      .Concat(ExDefinitions.BuildItemAssets(origin))
      .Concat(ExDefinitions.BuildRecipeAssets(origin))
      .Select(a => a.location)
      .ToHashSet();
    return
    [
      .. ExDefinitions
        .Withheld.Select(d => d.Location)
        .Concat(ExDefinitions.Recipes.Select(d => d.Location))
        .Where(l => !injected.Contains(l)),
    ];
  }

  private static string? Read(string file) =>
    File.Exists(file) ? File.ReadAllText(file) : null;
}
