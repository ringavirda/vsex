using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Shafts.Gears;

/// <summary>The numbers of a pair of meshing line gears: tooth counts, ratings, the link a fit would add, and the
/// phase that makes neighbouring wheels interlock.</summary>
internal static class LineGearMesh {
  /// <summary>The torque a mesh carries without strain, as a share of its ultimate.</summary>
  internal const float RatingShare = 0.1f;

  /// <summary>The teeth of a wheel.</summary>
  /// <param name="wheel">16, 21 or 11.</param>
  internal static int Teeth(int wheel) =>
    wheel switch {
      21 => 32,
      11 => 16,
      _ => 24,
    };

  /// <summary>The torque (N*m), at the smaller wheel's shaft, at which the teeth of a pair containing
  /// <paramref name="wheel"/> part at once.</summary>
  /// <param name="wheel">16, 21 or 11.</param>
  internal static float PairUltimateNm(int wheel) =>
    wheel == 16
      ? IiexValues.LineGear16UltimateNm
      : IiexValues.LineGear21UltimateNm;

  /// <summary>The torque (N*m), at the input wheel's shaft, at which a mesh from <paramref name="wheel"/> to
  /// <paramref name="partner"/> parts: the pair's ultimate carried to the input's speed.</summary>
  /// <param name="wheel">The input wheel: 16, 21 or 11.</param>
  /// <param name="partner">The output wheel.</param>
  internal static float UltimateNm(int wheel, int partner) =>
    PairUltimateNm(wheel)
    * Teeth(wheel)
    / Math.Min(Teeth(wheel), Teeth(partner));

  /// <summary>The torque (N*m), at the output wheel's shaft, a mesh from <paramref name="wheel"/> to
  /// <paramref name="partner"/> carries without strain: a tenth of the pair's ultimate carried to the output's speed.</summary>
  /// <param name="wheel">The input wheel: 16, 21 or 11.</param>
  /// <param name="partner">The output wheel.</param>
  internal static float RatingNm(int wheel, int partner) =>
    PairUltimateNm(wheel)
    * RatingShare
    * Teeth(partner)
    / Math.Min(Teeth(wheel), Teeth(partner));

  /// <summary>The fraction of the carried torque a mesh delivers.</summary>
  internal static float Efficiency => 1f - IndustryValues.MpGearMeshLoss;

  /// <summary>The wheel of a worn pair that strips: an L11 of an L21 and L11 pair, else the one the mesh last drove.</summary>
  /// <param name="near">The holder's cell.</param>
  /// <param name="nearWheel">The holder's wheel.</param>
  /// <param name="far">The partner's cell.</param>
  /// <param name="farWheel">The partner's wheel.</param>
  /// <param name="driven">The cell the mesh last drove.</param>
  internal static BlockPos Lost(
    BlockPos near,
    int nearWheel,
    BlockPos far,
    int farWheel,
    BlockPos driven
  ) =>
    nearWheel == 11 ? near
    : farWheel == 11 ? far
    : driven;

  /// <summary>True when the cell's two coordinates in the wheel's plane sum to an odd number: such a wheel is drawn
  /// half a tooth turned, so that any two wheels in side cells interlock.</summary>
  /// <param name="pos">The wheel's cell.</param>
  /// <param name="orientation">The shaft's orientation, <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  internal static bool OddCell(BlockPos pos, string orientation) =>
    (
      orientation switch {
        "we" => pos.Y + pos.Z,
        "ud" => pos.X + pos.Z,
        _ => pos.X + pos.Y,
      } & 1
    ) != 0;

  /// <summary>The frame the wheel is drawn in: the shaft's own turn, then half a tooth about the axis in an odd cell.</summary>
  /// <param name="block">The line gear shaft.</param>
  /// <param name="pos">The wheel's cell.</param>
  /// <returns>A 16-float column-major rotation about the cell centre.</returns>
  internal static float[] Frame(BlockCastIronLineGearShaft block, BlockPos pos) {
    float[] frame = Mat4f.Create();
    Mat4f.RotateX(frame, frame, block.Shape.rotateX * GameMath.DEG2RAD);
    Mat4f.RotateY(frame, frame, block.Shape.rotateY * GameMath.DEG2RAD);
    if (block.Orientation is { } orientation && OddCell(pos, orientation))
      Mat4f.RotateZ(frame, frame, GameMath.PI / Teeth(block.Wheel));
    return frame;
  }

  /// <summary>The cell's turning parts with the wheel drawn as its own part in its own frame.</summary>
  /// <param name="shaftParts">The parts the shaft draws, the wheel among their elements.</param>
  /// <param name="block">The block of the cell.</param>
  /// <param name="pos">The cell.</param>
  /// <returns>The parts unchanged for a block that is not a line gear shaft or draws the whole shape.</returns>
  internal static IReadOnlyList<TurningPart> Parts(
    IReadOnlyList<TurningPart> shaftParts,
    Block block,
    BlockPos pos
  ) {
    if (
      block is not BlockCastIronLineGearShaft gear
      || shaftParts.Any(p => p.Elements.Contains("*"))
    )
      return shaftParts;
    return
    [
      .. shaftParts.Select(p =>
        p with
        {
          Elements = [.. p.Elements.Where(e => e != WheelElement)],
        }
      ),
      new TurningPart([WheelElement], Frame: Frame(gear, pos)),
    ];
  }

  /// <summary>The root element of the shaft shape holding the wheel.</summary>
  internal const string WheelElement = "Wheel";
}
