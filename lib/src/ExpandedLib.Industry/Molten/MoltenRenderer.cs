using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Molten;

/// <summary>Renders the glowing liquid-metal surface inside canals, taps and barrels.</summary>
/// <param name="pos">The block the surface is drawn in.</param>
/// <param name="api">The client the renderer draws on.</param>
/// <param name="footprintBoxes">The surface's cross-sections in voxels of the shape's frame, before
/// <paramref name="rotationY"/>.</param>
/// <param name="rotationY">The block's turn about Y in radians.</param>
/// <param name="fillStartY">Height of the empty surface above the block's floor, in blocks.</param>
/// <param name="fillHeightLevels">Voxels the surface rises from empty to full.</param>
/// <param name="combine">Whether all boxes are drawn as one mesh; else one box is drawn, picked by fill
/// level.</param>
public class MoltenRenderer(
  BlockPos pos,
  ICoreClientAPI api,
  Cuboidf[] footprintBoxes,
  float rotationY = 0f,
  float fillStartY = 0.125f,
  float fillHeightLevels = 12,
  bool combine = false
)
  : MoltenSurfaceRenderer(
    pos,
    api,
    footprintBoxes,
    rotationY,
    fillStartY,
    fillHeightLevels,
    combine
  );
