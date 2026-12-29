using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every texture key the enabled faces of an iiex item's or block's shape use resolves, as the game resolves
/// it, to a texture asset that exists. An item maps the key, then the shape's own textures, then <c>all</c>; a block
/// maps the key, then the side shorthands, then <c>all</c> for the main shape's codes, then the shape's own textures. A
/// shape a block entity loads beside the block's own shape gets no shape fallback, so its keys must be in the block's
/// map.</summary>
[Collection(SharedIiex.Name)]
public class ShapeTextureResolutionTests(
  SharedIiex shared,
  ShapeTextureResolutionTests.ParsedShapes parsed
) : IClassFixture<ShapeTextureResolutionTests.ParsedShapes> {
  /// <summary>Each shape file parsed once for the class; the checks only read a parsed shape.</summary>
  public sealed class ParsedShapes {
    private readonly Dictionary<string, JObject> _byPath = [];

    internal JObject Get(IAsset asset) =>
      _byPath.TryGetValue(asset.Location.ToString(), out JObject? shape)
        ? shape
        : _byPath[asset.Location.ToString()] = JObject.Parse(asset.ToText());
  }

  // Fails when an item's shape paints with a key its texture map and the shape's textures both lack, or whose file is missing.
  [Fact]
  public void Every_item_shape_key_resolves_to_an_existing_texture() {
    var failures = new List<string>();
    // The shingle work item is drawn as voxels by its class; vanilla's work item declares no shape either.
    foreach (
      Item item in shared.World.World.Items.Where(i =>
        i?.Code?.Domain == "iiex"
        && i.Shape?.Base != null
        && i.Code.ToString() != Shingling.WorkItemCode
      )
    )
      Check(
        failures,
        item.Code.ToString(),
        item.Shape,
        item.Textures,
        isBlock: false,
        []
      );
    Assert.True(failures.Count == 0, Report(failures));
  }

  // Fails when a block's shape paints with a key its texture map and the shape's textures both lack, or whose file is
  // missing, or when a shape its block entity loads beside the block's own uses a key the block's map lacks.
  [Fact]
  public void Every_block_shape_key_resolves_to_an_existing_texture() {
    var failures = new List<string>();
    foreach (
      Block block in shared.World.World.Blocks.Where(b =>
        b?.Code?.Domain == "iiex" && b.Shape?.Base != null
      )
    )
      Check(
        failures,
        block.Code.ToString(),
        block.Shape,
        block.Textures,
        isBlock: true,
        BesideShapes(block)
      );
    Assert.True(failures.Count == 0, Report(failures));
  }

  // Fails when a texture a block's or item's map names, or an overlay it lays over one, is not an asset.
  [Fact]
  public void Every_mapped_texture_and_overlay_exists() {
    var failures = new List<string>();
    IEnumerable<(string, IDictionary<string, CompositeTexture>)> maps = shared
      .World.World.Blocks.Where(b => b?.Code?.Domain == "iiex")
      .Select(b =>
        (b.Code.ToString(), (IDictionary<string, CompositeTexture>)b.Textures)
      )
      .Concat(
        shared
          .World.World.Items.Where(i => i?.Code?.Domain == "iiex")
          .Select(i =>
            (
              i.Code.ToString(),
              (IDictionary<string, CompositeTexture>)i.Textures
            )
          )
      );
    foreach ((string code, IDictionary<string, CompositeTexture> map) in maps)
      foreach (
        (string key, CompositeTexture tex) in map
          ?? new Dictionary<string, CompositeTexture>()
      )
        foreach (
          AssetLocation loc in new[] { tex.Base }.Concat(
            (tex.BlendedOverlays ?? []).Select(o => o.Base)
          )
        )
          if (!TextureExists(loc))
            failures.Add($"{code} '{key}': texture {loc} does not exist");
    Assert.True(failures.Count == 0, Report(failures));
  }

  // Fails when a shipped iiex shape's own texture value has no domain and names a texture only the game has.
  [Fact]
  public void Shape_textures_from_the_game_name_its_domain() {
    var failures = new List<string>();
    foreach (
      IAsset shape in shared.World.Api.Assets.GetManyInCategory(
        "shapes",
        "",
        "iiex"
      )
    )
      foreach (
        JProperty texture in (
          parsed.Get(shape)["textures"] as JObject ?? new JObject()
        ).Properties()
      ) {
        string path = (string?)texture.Value ?? "";
        if (path.Contains(':'))
          continue;
        if (!TextureAt("game", path) || TextureAt("iiex", path))
          continue;
        failures.Add(
          $"{shape.Location.Path} '{texture.Name}': {path} resolves under game, not iiex"
        );
      }
    Assert.True(failures.Count == 0, Report(failures));
  }

  private bool TextureAt(string domain, string path) =>
    shared.World.Api.Assets.TryGet(
      new AssetLocation(domain, "textures/" + path + ".png")
    ) != null;

  private bool TextureExists(AssetLocation loc) =>
    shared.World.Api.Assets.TryGet(
      loc.Clone().WithPathPrefixOnce("textures/").WithPathAppendixOnce(".png")
    ) != null;

  private static readonly Dictionary<string, string[]> Shorthands = new() {
    ["north"] = ["sides", "horizontals", "northsouth"],
    ["south"] = ["sides", "horizontals", "northsouth"],
    ["west"] = ["sides", "horizontals", "westeast"],
    ["east"] = ["sides", "horizontals", "westeast"],
    ["up"] = ["sides", "verticals"],
    ["down"] = ["sides", "verticals"],
  };

  // Shapes a block entity class tesselates with the block as texture source beside the block's own shape.
  private IEnumerable<AssetLocation> BesideShapes(Block block) {
    string? entity = block.EntityClass;
    if (entity == null)
      return [];
    if (entity.StartsWith("iiex.BlockEntityCastIronBevel"))
      return [new("iiex", "mpenergy/shaft"), new("iiex", "mpenergy/bevelgear")];
    if (entity.StartsWith("iiex.BlockEntityCastIronShaft"))
      return
      [
        new("iiex", "mpenergy/shaftsupport"),
        new("iiex", "mpenergy/shaftsupportpedestal"),
        new("iiex", "mpenergy/shaftsupporthanger"),
        new("iiex", "mpenergy/shaftsupportwall"),
      ];
    if (entity.StartsWith("iiex.BlockEntityMoltenCanal"))
      return
      [
        new("iiex", "molten/canal/end"),
        new("iiex", "molten/canal/plate"),
      ];
    if (entity.StartsWith("iiex.BlockEntitySandCasting")) {
      string[] parts = block.Code.Path.Split('-');
      string[] flasks = parts.Contains("pit")
        ? [parts[1], "pitflask"]
        : [parts[1]];
      return shared
        .World.Api.Assets.GetManyInCategory("shapes", "casting/", "iiex")
        .Select(a => a.Location.Path["shapes/".Length..^".json".Length])
        .Where(n =>
          flasks.Any(f => n.StartsWith("casting/" + f + "-"))
          && n.Contains("-filling")
        )
        .Select(n => new AssetLocation("iiex", n));
    }
    return [];
  }

  private static string Report(List<string> failures) =>
    $"{failures.Count} unresolved:\n" + string.Join("\n", failures);

  private JObject? Read(
    List<string> failures,
    string code,
    AssetLocation shapeLoc
  ) {
    IAsset? asset = shared.World.Api.Assets.TryGet(
      shapeLoc
        .Clone()
        .WithPathPrefixOnce("shapes/")
        .WithPathAppendixOnce(".json")
    );
    if (asset == null) {
      failures.Add($"{code} [{shapeLoc.Path}]: shape asset does not exist");
      return null;
    }
    return parsed.Get(asset);
  }

  private static CompositeTexture? Mapped(
    IDictionary<string, CompositeTexture>? map,
    string key
  ) =>
    map != null && map.TryGetValue(key, out CompositeTexture? tex) ? tex : null;

  private static CompositeTexture? Shorthand(
    IDictionary<string, CompositeTexture>? map,
    string key
  ) =>
    Shorthands.TryGetValue(key, out string[]? names)
      ? names.Select(n => Mapped(map, n)).FirstOrDefault(t => t != null)
      : null;

  private void Check(
    List<string> failures,
    string code,
    CompositeShape composite,
    IDictionary<string, CompositeTexture>? map,
    bool isBlock,
    IEnumerable<AssetLocation> beside
  ) {
    List<(AssetLocation Loc, JObject Shape)> mains = [];
    var bases = new List<AssetLocation> { composite.Base };
    if (composite.Alternates != null)
      bases.AddRange(composite.Alternates.Select(a => a.Base));
    foreach (AssetLocation loc in bases.Distinct())
      if (Read(failures, code, loc) is { } shape)
        mains.Add((loc, shape));

    HashSet<string> mainCodes = mains
      .Where(m => m.Loc.Equals(composite.Base))
      .SelectMany(m => Keys(m.Shape["elements"] ?? new JArray()))
      .ToHashSet();
    Dictionary<string, AssetLocation> inherited = [];
    foreach ((AssetLocation loc, JObject shape) in mains)
      foreach ((string key, AssetLocation file) in Own(shape, loc))
        inherited.TryAdd(key, file);

    var all = mains.Select(m => (m.Loc, m.Shape, Beside: false)).ToList();
    foreach (AssetLocation loc in beside)
      if (Read(failures, code, loc) is { } shape)
        all.Add((loc, shape, true));

    foreach ((AssetLocation shapeLoc, JObject shape, bool isBeside) in all) {
      Dictionary<string, AssetLocation> own = Own(shape, shapeLoc);
      foreach (string key in Keys(shape["elements"] ?? new JArray())) {
        AssetLocation? loc;
        if (isBeside) {
          loc = Mapped(map, key)?.Base ?? inherited.GetValueOrDefault(key);
          if (loc == null) {
            failures.Add(
              $"{code} [{shapeLoc.Path}] '{key}': not in the block's map"
            );
            continue;
          }
        } else {
          loc = isBlock
            ? (
              Mapped(map, key)
              ?? Shorthand(map, key)
              ?? (mainCodes.Contains(key) ? Mapped(map, "all") : null)
            )?.Base
              ?? own.GetValueOrDefault(key)
            : Mapped(map, key)?.Base
              ?? own.GetValueOrDefault(key)
              ?? Mapped(map, "all")?.Base;
          if (loc == null) {
            failures.Add(
              $"{code} [{shapeLoc.Path}] '{key}': no mapping and no shape texture"
            );
            continue;
          }
        }
        if (
          shared.World.Api.Assets.TryGet(
            loc.Clone()
              .WithPathPrefixOnce("textures/")
              .WithPathAppendixOnce(".png")
          ) == null
        )
          failures.Add(
            $"{code} [{shapeLoc.Path}] '{key}': texture {loc} does not exist"
          );
      }
    }
  }

  private static Dictionary<string, AssetLocation> Own(
    JObject shape,
    AssetLocation shapeLoc
  ) =>
    (shape["textures"] as JObject)
      ?.Properties()
      .ToDictionary(
        p => p.Name,
        p => AssetLocation.Create((string)p.Value!, shapeLoc.Domain)
      )
    ?? [];

  private static bool IsEmpty(JToken element) =>
    JToken.DeepEquals(element["from"], element["to"]);

  private static IEnumerable<string> Keys(JToken elements) =>
    elements
      .SelectMany(e =>
        ((JObject?)e["faces"])
          ?.Properties()
          .Where(f => f.Value["enabled"]?.Value<bool>() != false)
          .Where(_ => !IsEmpty(e))
          .Select(f => (string?)f.Value["texture"] ?? "")
        ?? []
      )
      .Concat(elements.SelectMany(e => Keys(e["children"] ?? new JArray())))
      .Select(t => t.TrimStart('#'))
      .Where(t => t.Length > 0)
      .Distinct();
}
