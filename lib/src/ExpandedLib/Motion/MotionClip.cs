namespace ExpandedLib.Motion;

/// <summary>One clip of a shape as it plays: which, where it stands and how strongly it shows.</summary>
/// <param name="Clip">Animation code, in any case.</param>
/// <param name="Frame">0 inclusive to the clip's frame count exclusive, fractions between two frames; a value outside
/// wraps round the clip.</param>
/// <param name="Weight">0 for the rest place to 1 for the clip's full pose; values outside are clamped. It is the
/// easing factor of an animation the game blends by <c>Add</c>. A rotation keyed <c>rotShortestDistance</c> shows
/// whole at any weight, as in the game.</param>
public readonly record struct MotionClip(
  string Clip,
  float Frame,
  float Weight = 1f
);
