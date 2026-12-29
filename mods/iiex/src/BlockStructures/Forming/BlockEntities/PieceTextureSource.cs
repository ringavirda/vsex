using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>A fastener bench's texture source with the piece's texture code, <c>piece</c>, answered by
/// <paramref name="hot"/>, the same texture at the piece's heat; every other code passes to <paramref name="inner"/>.</summary>
/// <param name="inner">The block's own texture source.</param>
/// <param name="hot">The source that answers the piece code at the piece's heat.</param>
internal sealed class PieceTextureSource(
  ITexPositionSource inner,
  ITexPositionSource hot
) : ITexPositionSource {
  internal const string PieceTexture = "piece";

  public Size2i AtlasSize => inner.AtlasSize;

  public TextureAtlasPosition this[string textureCode] =>
    textureCode == PieceTexture ? hot[textureCode] : inner[textureCode];
}
