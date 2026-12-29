using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Rendering;

/// <summary>The top-level shape groups a block declares as glowing, under
/// <c>attributes.heatGlow.groups</c>.</summary>
internal static class HeatGroups {
  internal const string AttributeKey = "heatGlow";

  internal static IReadOnlyCollection<string> Of(Block block) =>
    block.Attributes?[AttributeKey]["groups"].Token is JObject groups
      ? [.. groups.Properties().Select(group => group.Name)]
      : [];

  // The declared groups whose entry says "as": "fuel".
  internal static IReadOnlyCollection<string> FuelOf(Block block) =>
    block.Attributes?[AttributeKey]["groups"].Token is JObject groups
      ?
      [
        .. groups
          .Properties()
          .Where(group =>
            group.Value is JObject entry && (string?)entry["as"] == "fuel"
          )
          .Select(group => group.Name),
      ]
      : [];

  // The declared groups that hold what is no metal, each with the texture codes of those faces, null for every
  // face: "as": "surface" or "fuel" takes the whole group, "surfaceTextures" the named codes.
  internal static IReadOnlyDictionary<string, string[]?> SurfacesOf(Block block) {
    var surfaces = new Dictionary<string, string[]?>();
    if (block.Attributes?[AttributeKey]["groups"].Token is not JObject groups)
      return surfaces;
    foreach (JProperty group in groups.Properties()) {
      if (group.Value is not JObject entry)
        continue;
      if ((string?)entry["as"] is "surface" or "fuel")
        surfaces[group.Name] = null;
      else if (entry["surfaceTextures"] is JArray codes)
        surfaces[group.Name] = [.. codes.Select(code => (string)code!)];
    }
    return surfaces;
  }

  /// <summary>Logs an error, once, for each declaration that shows nothing: groups that are not an object, a block
  /// whose block entity class is no <see cref="IGlowsWithHeat"/>, and a declared group its block's shape has not. A
  /// shape whose asset is not loaded is unchecked.</summary>
  internal static void Check(ICoreAPI api) {
    var logged = new HashSet<string>();
    foreach (Block block in api.World.Blocks ?? []) {
      if (block.Code == null || block.Attributes?[AttributeKey].Exists != true)
        continue;
      string family = $"{block.Code.Domain}:{block.Code.FirstCodePart()}";
      if (block.Attributes[AttributeKey]["groups"].Token is not JObject) {
        if (logged.Add($"{family}|groups"))
          api.Logger.Error(
            "[exlib] {0}: heatGlow.groups must be an object keyed by group name",
            block.Code
          );
        continue;
      }
      IReadOnlyCollection<string> declared = Of(block);
      if (declared.Count == 0)
        continue;
      if (
        (
          block.EntityClass is { } name
            ? api.ClassRegistry.GetBlockEntity(name)
            : null
        )
          is not { } type
        || !typeof(IGlowsWithHeat).IsAssignableFrom(type)
      ) {
        if (logged.Add($"{family}|entity"))
          api.Logger.Error(
            "[exlib] {0}: heatGlow is declared, but its block entity class is no IGlowsWithHeat",
            block.Code
          );
      }
      if (block.Shape?.Base == null)
        continue;
      AssetLocation at = ExMeshCache.ShapePathOf(block);
      if (ExMeshCache.LoadShape(api, at) is not { } shape)
        continue;
      foreach (
        string group in declared.Where(wanted =>
          !shape.Elements.Any(el => el.Name == wanted)
        )
      )
        if (logged.Add($"{at}|{group}"))
          api.Logger.Error(
            "[exlib] {0}: heatGlow declares the group '{1}', which {2} has not",
            block.Code,
            group,
            at
          );
    }
  }
}
