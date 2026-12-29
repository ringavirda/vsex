using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

/// <summary>
/// No shipped shape points a texture at a file on the author's machine. The game reads every
/// <c>textures</c> value as an asset location, so a Model Creator path draws the missing-texture
/// placeholder for every player whose disk does not hold that file.
/// </summary>
public static class ShapeTextures {
  private static readonly Regex EditorPath = new(
    @"^[/\\]|^[A-Za-z]:[/\\]|wsl\.localhost",
    RegexOptions.IgnoreCase
  );

  /// <summary>Whether <paramref name="value"/> is a path on the author's disk rather than an asset
  /// location: it starts with a slash or a drive letter, or names <c>wsl.localhost</c>.</summary>
  /// <param name="value">A <c>textures</c> value from a shape.</param>
  /// <returns>True for an editor path; false for an asset location, domained or bare.</returns>
  public static bool IsEditorPath(string value) => EditorPath.IsMatch(value);

  /// <summary>Every string value of a top-level <c>textures</c> map, in every <c>*.json</c> shape
  /// under <paramref name="shapesDirectory"/>, that <see cref="IsEditorPath"/> names.</summary>
  /// <param name="shapesDirectory">A mod's <c>assets/{domain}/shapes</c> folder, searched
  /// recursively.</param>
  /// <returns>One line per value, <c>relative/path.json: key = value</c> with the path relative to
  /// <paramref name="shapesDirectory"/>, in file order; empty when clean.</returns>
  /// <exception cref="DirectoryNotFoundException"><paramref name="shapesDirectory"/> does not
  /// exist.</exception>
  /// <exception cref="JsonReaderException">A shape is not a JSON object.</exception>
  public static IReadOnlyList<string> EditorPaths(string shapesDirectory) {
    var offenders = new List<string>();
    foreach (
      string file in Directory.GetFiles(
        shapesDirectory,
        "*.json",
        SearchOption.AllDirectories
      )
    ) {
      if (JObject.Parse(File.ReadAllText(file))["textures"] is not JObject map)
        continue;
      offenders.AddRange(
        map.Properties()
          .Where(p => p.Value.Type == JTokenType.String)
          .Where(p => IsEditorPath((string)p.Value!))
          .Select(p =>
            $"{Path.GetRelativePath(shapesDirectory, file)}: {p.Name} = {p.Value}"
          )
      );
    }
    return offenders;
  }

  /// <summary>Every texture named by a shipped shape or a loaded collectible that has no png.</summary>
  /// <remarks>A shape's <c>textures</c> values are judged as written, whatever a collectible puts over
  /// them: the game loads every texture of an item's shape into its atlas. A collectible's textures are
  /// judged as loaded, with their alternates, overlays and tiles. A value with no domain takes the
  /// shape's. <c>game</c> textures are read from the install and the repository's <c>game</c> overlays,
  /// another mod's from its own asset tree.</remarks>
  /// <param name="assets">A mod's <c>assets/{domain}</c> folder: its <c>shapes</c> are read and its
  /// <c>textures</c> hold the domain's pngs.</param>
  /// <param name="collectibles">Loaded blocks and items (<c>TestWorld.LoadAsGame</c>) whose own textures
  /// are judged; those of another domain than <paramref name="assets"/> are skipped.</param>
  /// <returns>One line per missing texture, <c>relative/shape.json: key = value</c> or
  /// <c>code: key = value</c>; empty when every one exists.</returns>
  /// <exception cref="InvalidOperationException">A <c>game</c> texture is named and no game install is
  /// found.</exception>
  /// <exception cref="JsonReaderException">A shape is not a JSON object.</exception>
  public static IReadOnlyList<string> Missing(
    string assets,
    IEnumerable<CollectibleObject> collectibles
  ) {
    string domain = Path.GetFileName(Path.TrimEndingDirectorySeparator(assets));
    var found = new Dictionary<AssetLocation, bool>();
    bool Exists(AssetLocation texture) =>
      found.TryGetValue(texture, out bool known)
        ? known
        : found[texture] = TextureRoots(domain, assets, texture.Domain)
          .Any(root => HasPng(root, texture.Path));

    var offenders = new List<string>();
    string shapes = Path.Combine(assets, "shapes");
    if (Directory.Exists(shapes))
      foreach (
        string file in Directory
          .GetFiles(shapes, "*.json", SearchOption.AllDirectories)
          .Order(StringComparer.Ordinal)
      ) {
        if (
          JObject.Parse(File.ReadAllText(file))["textures"] is not JObject map
        )
          continue;
        offenders.AddRange(
          map.Properties()
            .Where(p => p.Value.Type == JTokenType.String)
            .Where(p => !Exists(AssetLocation.Create((string)p.Value!, domain)))
            .Select(p =>
              $"{Path.GetRelativePath(assets, file)}: {p.Name} = {p.Value}"
            )
        );
      }

    foreach (CollectibleObject collectible in collectibles) {
      if (collectible.Code?.Domain != domain)
        continue;
      IEnumerable<KeyValuePair<string, CompositeTexture>> own =
        collectible switch {
          Block block => (block.Textures ?? new TextureDictionary()).Concat(
            block.TexturesInventory ?? new TextureDictionary()
          ),
          Item item => item.Textures ?? [],
          _ => [],
        };
      foreach ((string key, CompositeTexture texture) in own)
        offenders.AddRange(
          Parts(texture)
            .Where(t => t.Path != "inherit" && !Exists(t))
            .Select(t => $"{collectible.Code}: {key} = {t}")
        );
    }
    return [.. offenders.Distinct()];
  }

  private static IEnumerable<AssetLocation> Parts(CompositeTexture texture) {
    if (texture.Base != null)
      yield return texture.Base;
    foreach (BlendedOverlayTexture overlay in texture.BlendedOverlays ?? [])
      yield return overlay.Base;
    foreach (
      CompositeTexture other in (texture.Alternates ?? []).Concat(
        texture.Tiles ?? []
      )
    )
      foreach (AssetLocation part in Parts(other))
        yield return part;
  }

  /// <summary>The <c>textures</c> folders a texture may lie in, in the order they are searched.</summary>
  internal static IEnumerable<string> TextureRoots(
    string domain,
    string assets,
    string of
  ) {
    if (of == domain)
      return [Path.Combine(assets, "textures")];
    if (of != "game")
      return [Path.Combine(RepoPaths.Assets(of), "textures")];
    string install = Path.Combine(
      VsAssemblyResolver.InstallPath
        ?? throw new InvalidOperationException(
          "The game install is not found."
        ),
      "assets"
    );
    return new[] { "game", "survival", "creative" }
      .Select(origin => Path.Combine(install, origin))
      .Concat(
        RepoPaths.AllAssetTrees().Where(t => Path.GetFileName(t) == "game")
      )
      .Select(tree => Path.Combine(tree, "textures"));
  }

  // A trailing wildcard names every png under its folder.
  private static bool HasPng(string root, string path) {
    if (!path.Contains('*'))
      return File.Exists(Path.Combine(root, path + ".png"));
    string directory = Path.Combine(root, Path.GetDirectoryName(path)!);
    return Directory.Exists(directory)
      && Directory
        .EnumerateFiles(directory, Path.GetFileName(path) + ".png")
        .Any();
  }
}
