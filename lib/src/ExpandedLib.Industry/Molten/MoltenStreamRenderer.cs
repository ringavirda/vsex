using ExpandedLib.Helpers;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Molten;

/// <summary>Draws the column a spout pours, in the poured metal's texture and glow. Client only.</summary>
public class MoltenStreamRenderer : StreamRenderer {
  /// <summary>Metal temperature in C, drives the glow.</summary>
  public float Temperature;

  /// <summary>The metal whose texture is drawn; <c>null</c> skips the draw.</summary>
  public ItemStack? MetalStack;

  private AssetLocation? _textureName;

  public override double RenderOrder => 0.5;

  /// <summary>Creates a renderer for <paramref name="spout"/> turned by <paramref name="rotationY"/> radians.</summary>
  /// <param name="pos">The cell the column is drawn in.</param>
  /// <param name="api">The client the renderer draws on.</param>
  /// <param name="spout">The spout in the shape's frame; its landing is the column's foot.</param>
  /// <param name="rotationY">The turn about Y in radians.</param>
  public MoltenStreamRenderer(
    BlockPos pos,
    ICoreClientAPI api,
    MoltenSpout spout,
    float rotationY
  )
    : base(
      pos,
      api,
      spout.Lip,
      spout.Landing,
      spout.Width,
      spout.Depth,
      rotationY
    ) { }

  protected override void ConfigureShader(
    IStandardShaderProgram shader,
    IRenderAPI render
  ) {
    if (MetalStack != null)
      HeatShader.Surface(Api, shader, MetalStack, Temperature);
  }

  protected override bool BindStreamTexture(IRenderAPI render) =>
    MetalStack != null
    && MoltenRenderer.BindMetalTexture(render, MetalStack, ref _textureName);
}
