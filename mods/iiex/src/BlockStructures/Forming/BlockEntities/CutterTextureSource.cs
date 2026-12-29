using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>A machine's texture source with the cutter's texture code, <c>steel</c>, answered by the shape texture
/// of the fitted cutter's metal; every other code passes to <paramref name="inner"/>. The lathe and shaper shapes
/// carry a texture under each cutter metal's name.</summary>
/// <param name="inner">The block's own texture source.</param>
/// <param name="metal">The fitted cutter's metal, the name of a texture in the machine's shape.</param>
internal sealed class CutterTextureSource(
  ITexPositionSource inner,
  string metal
) : ITexPositionSource {
  internal const string CutterTexture = "steel";

  /// <summary>The metal a fitted cutter is drawn in.</summary>
  /// <param name="tool">The stack in the tool slot, or null.</param>
  /// <returns>The tool's metal variant when it is a cutter metal, <see cref="CutterTexture"/> for a tool of no known
  /// metal, null with no tool.</returns>
  internal static string? MetalOf(ItemStack? tool) =>
    tool?.Collectible is { } item
      ? item.Variant?["metal"] is { } metal
      && MachineCutterItemDefinitions.Tiers.ContainsKey(metal)
        ? metal
        : CutterTexture
      : null;

  public Size2i AtlasSize => inner.AtlasSize;

  public TextureAtlasPosition this[string textureCode] =>
    inner[textureCode == CutterTexture ? metal : textureCode];
}
