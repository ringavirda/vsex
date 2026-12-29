using System.Numerics;

namespace ExpandedLib.Motion;

/// <summary>A turn and a shift of one element on top of what the clips give it.</summary>
/// <param name="Element">Shape element name.</param>
/// <param name="Degrees">Degrees added to the element's rotation about x, y and z, at its rotation origin; the game's
/// <c>ElementPose.degOffX</c> and its siblings.</param>
/// <param name="Offset">Voxels (16 to the metre) added to the element's place, in the frame a keyframe's offset
/// uses.</param>
public readonly record struct MotionOffset(
  string Element,
  Vector3 Degrees,
  Vector3 Offset
);
