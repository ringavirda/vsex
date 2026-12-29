using ExpandedLib.Rendering;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockNetworkMolten;

/// <summary>What the molten blocks' code supplies to their surface files and asks of them.</summary>
internal static class MoltenSurfaces {
  /// <summary>The region of a block's own metal.</summary>
  public const string Metal = "metal";

  public static SurfaceRegion Of(AssetLocation shape, string region) =>
    ShapeSurfaces.For(shape).Region(region);

  /// <summary>The use of a shape's file by a surface that rises with one fill level and takes the metal's
  /// texture and heat.</summary>
  public static SurfaceUse Use(AssetLocation shape, params string[] regions) =>
    new(shape, new SurfaceContext(["fill", "metal", "temperature"], regions));
}
