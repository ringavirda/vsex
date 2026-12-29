using System;
using IronIndustryExpanded.Patches.Forge;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Shared;

/// <summary>The small fixed disorder of pieces a hand laid down: a few degrees of yaw and a fraction of a voxel off
/// the line. The same place and piece always give the same pose; drawing only.</summary>
public static class HandLaid {
  /// <summary>The largest yaw, in degrees, either way.</summary>
  public const float MaxYawDegrees = 2f;

  /// <summary>The largest shift along each floor axis, in voxels, either way.</summary>
  public const float MaxShift = 0.08f;

  /// <summary>How one piece lies off its line.</summary>
  /// <param name="YawDegrees">Turn about the vertical axis.</param>
  /// <param name="X">Shift along x, in voxels.</param>
  /// <param name="Z">Shift along z, in voxels.</param>
  public readonly record struct Pose(float YawDegrees, float X, float Z);

  /// <summary>The pose of piece <paramref name="index"/> in the pile at <paramref name="pos"/>.</summary>
  /// <param name="index">The piece, counted from 0.</param>
  /// <param name="pos">The block the pile lies in; null seeds from the index alone.</param>
  /// <returns>A yaw within <see cref="MaxYawDegrees"/> and shifts within <see cref="MaxShift"/>, never changing
  /// between calls with the same arguments. Rotation never lifts a piece, so a layer keeps resting on the one
  /// below.</returns>
  public static Pose Of(int index, BlockPos? pos = null) {
    uint h = 2166136261u;
    h = Mix(h, pos?.X ?? 0);
    h = Mix(h, pos?.Y ?? 0);
    h = Mix(h, pos?.Z ?? 0);
    h = Mix(h, index);
    return new Pose(
      Unit(ref h) * MaxYawDegrees,
      Unit(ref h) * MaxShift,
      Unit(ref h) * MaxShift
    );
  }

  /// <summary>The extra pitch a grid of pieces of <paramref name="size"/> needs so that no pose in
  /// <see cref="Of"/> carries a piece into its neighbour: twice the shift plus twice the growth of a piece's reach
  /// when turned by <see cref="MaxYawDegrees"/>.</summary>
  /// <param name="size">The drawn size of the piece, in voxels.</param>
  /// <returns>The gap to add between neighbours along x and along z, in voxels.</returns>
  public static (float X, float Z) Spacing(ForgePile.Size size) {
    float sin = MathF.Sin(MaxYawDegrees * GameMath.DEG2RAD);
    return (
      2f * (MaxShift + size.Width / 2f * sin),
      2f * (MaxShift + size.Length / 2f * sin)
    );
  }

  private static uint Mix(uint h, int value) {
    h ^= (uint)value;
    h *= 16777619u;
    h ^= h >> 15;
    h *= 2246822519u;
    h ^= h >> 13;
    return h;
  }

  // A value in [-1, 1], advancing the state.
  private static float Unit(ref uint h) {
    h = Mix(h, unchecked((int)0x9E3779B9u));
    return (h & 0xFFFF) / 32767.5f - 1f;
  }
}
