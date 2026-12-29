using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Shared;

/// <summary>Texture mappings for blocks that wear a brick of vanilla's running-bond set or slag.</summary>
internal static class BrickTextures {
  /// <summary>The base every brick def lays its variant's texture over.</summary>
  internal const string Base = "game:block/clay/brick/four/running/cream1";

  /// <summary>
  /// Maps <paramref name="key"/> to the running-bond texture of the def's brick variant laid over
  /// <see cref="Base"/>, and for the slag variant to slag's own texture under slag's brick overlay, which has no
  /// running-bond texture. Both are <c>texturesByType</c> entries.
  /// </summary>
  /// <param name="def">The def whose variant group names the bricks.</param>
  /// <param name="key">The shape's texture key.</param>
  /// <param name="slagWildcard">The variant wildcard that matches only the slag variant.</param>
  /// <param name="group">The brick variant group's name.</param>
  internal static ExBlockDef LaidBrick(
    this ExBlockDef def,
    string key,
    string slagWildcard,
    string group = "brick"
  ) =>
    def.TextureByType(
        slagWildcard,
        key,
        Items.Materials.SlagItemDefinitions.Texture,
        Items.Materials.SlagItemDefinitions.BrickOverlay
      )
      .TextureByType(
        "*",
        key,
        Base,
        $"game:block/clay/brick/four/running/{{{group}}}1"
      );
}
