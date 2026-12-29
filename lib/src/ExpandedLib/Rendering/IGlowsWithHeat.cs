namespace ExpandedLib.Rendering;

/// <summary>A block entity that answers the temperature of the parts its block's <c>heatGlow</c> attribute
/// declares.</summary>
public interface IGlowsWithHeat {
  /// <summary>The temperature of a drawn part. Read on the main and tesselation threads, so it reads only fields the
  /// entity assigns whole.</summary>
  /// <param name="path">The drawn element, group/element, as in the shape; group/* for a group's own faces.</param>
  /// <returns>Degrees C, or null for a part that shows no heat now.</returns>
  float? HeatOf(string path);
}
