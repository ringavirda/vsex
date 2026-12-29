using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>One cloud of flame quads inside a furnace's chamber, in structure-local coordinates at the north facing: a
/// cell spans its offset to the offset plus 1.</summary>
/// <param name="Min">Low corner (m) of the box the quads start in.</param>
/// <param name="Max">High corner (m) of the box the quads start in.</param>
/// <param name="MinVelocity">Lowest velocity (m/s) on each axis.</param>
/// <param name="MaxVelocity">Highest velocity (m/s) on each axis.</param>
/// <param name="Life">Seconds a quad lives; no quad changes speed on its way.</param>
/// <param name="MinQuantity">Fewest quads a call, before <see cref="PlumeQuads.Cap"/>.</param>
/// <param name="MaxQuantity">Most quads a call, before <see cref="PlumeQuads.Cap"/>.</param>
/// <param name="MaxSize">Side (m) of the largest quad as it starts, before <see cref="PlumeQuads.Cap"/>.</param>
/// <param name="Growth">How much (m) a quad's side grows over its life.</param>
internal readonly record struct FlameLick(
  Vec3d Min,
  Vec3d Max,
  Vec3f MinVelocity,
  Vec3f MaxVelocity,
  float Life,
  float MinQuantity,
  float MaxQuantity,
  float MaxSize = 0.6f,
  float Growth = 0.6f
);

/// <summary>The top of the fuel standing on one grate, in structure-local metres at the north facing.</summary>
/// <param name="X0">Low x edge of the grate.</param>
/// <param name="Z0">Low z edge of the grate.</param>
/// <param name="X1">High x edge of the grate.</param>
/// <param name="Z1">High z edge of the grate.</param>
/// <param name="Y">Height of the top drawn course, or of the bars under a bed too thin to draw one.</param>
internal readonly record struct CoalSurface(
  double X0,
  double Z0,
  double X1,
  double Z1,
  double Y
);
