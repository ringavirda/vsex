using System;
using ExpandedLib.Industry.MechanicalPower;

namespace IronIndustryExpanded.Structures.Machines.Shear;

/// <summary>
/// The shear's crank: its phase, the frame of the drawn <c>cycle</c> clip it stands for, and the swing's close where
/// the cut ends. Phase is in radians of the crank, 0 to 2 pi, one clip a turn; the crank turns once for every
/// <see cref="BlockEntityShear.CrankRatio"/> turns of the input shaft.
/// </summary>
public static class ShearCrank {
  /// <summary>Frames in the drawn <c>cycle</c> clip, one crank turn.</summary>
  public const int Frames = 60;

  /// <summary>The frame at which the clip draws the moving blade lowest and the cut ends.</summary>
  public const int CloseFrame = 28;

  /// <summary>The crank phase of <see cref="CloseFrame"/>, radians.</summary>
  public const float CloseRad = CloseFrame * MathF.Tau / Frames;

  /// <summary>The phase the input shaft's absolute angle stands for; phase 0 is the shaft at angle 0, where the
  /// crank's drawn shaft lips meet their neighbours' and the clip is at frame 0.</summary>
  /// <param name="inputAngleRad">The input node's signed, unwrapped angle, radians.</param>
  /// <param name="sign">+1 where the crank turns with the shaft, -1 against it.</param>
  /// <param name="ratio">Input-shaft radians per crank radian, above zero.</param>
  /// <returns>The phase, 0 up to 2 pi.</returns>
  public static float Phase(double inputAngleRad, int sign, float ratio) =>
    (float)DrivePose.Phase(inputAngleRad, sign, Clip(ratio));

  /// <summary>The <c>cycle</c> clip as the input shaft plays it: one pass for every <paramref name="ratio"/> turns.</summary>
  public static DriveClip Clip(float ratio) => new(Frames, ratio * Math.Tau);

  /// <summary>Radians of input shaft until the next close that a cut starting no later than the crank's present
  /// phase can end at: this turn's close when the crank is short of the cut's start, the next turn's when it is in the
  /// cut or past it. Turning backward the cut is the arc after the close, and the same rule is mirrored. Outside the
  /// cut it is exactly <see cref="InputToClose"/>, and inside it is one crank turn more.</summary>
  /// <param name="phase">The crank phase, 0 to 2 pi.</param>
  /// <param name="arcRad">The cut's arc in crank radians, 0 to pi.</param>
  /// <param name="ratio">Input-shaft radians per crank radian, above zero.</param>
  /// <param name="forward">Whether the crank's phase is rising; false when it is falling.</param>
  /// <returns>Input-shaft radians, above zero.</returns>
  public static float InputToCut(
    float phase,
    float arcRad,
    float ratio,
    bool forward = true
  ) {
    float toClose = InputToClose(phase, ratio, forward);
    float left = forward ? CloseRad - phase : phase - CloseRad;
    return left > 0f && left < arcRad ? toClose + MathF.Tau * ratio : toClose;
  }

  /// <summary>Radians of input shaft until the crank next reaches the close, in its present sense.</summary>
  /// <param name="phase">The crank phase, 0 to 2 pi.</param>
  /// <param name="ratio">Input-shaft radians per crank radian, above zero.</param>
  /// <param name="forward">Whether the crank's phase is rising; false when it is falling.</param>
  /// <returns>Input-shaft radians, above zero.</returns>
  public static float InputToClose(float phase, float ratio, bool forward) =>
    (float)DrivePose.DriveToReach(phase, CloseRad, forward, Clip(ratio));

  /// <summary>Whether the crank, stepped forward from <paramref name="prev"/> to <paramref name="now"/>, passed the
  /// close.</summary>
  /// <param name="prev">The phase before the step, 0 to 2 pi.</param>
  /// <param name="now">The phase after the step, 0 to 2 pi; behind <paramref name="prev"/> when the step wrapped.</param>
  public static bool Crossed(float prev, float now) =>
    DrivePose.Crossed(prev, now, CloseRad);

  /// <summary>The clip frame a crank phase stands at, 0 up to <see cref="Frames"/>.</summary>
  public static float Frame(float phase) => DrivePose.Frame(phase, Frames);
}
