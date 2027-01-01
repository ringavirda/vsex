using System;
using ExpandedLib.Industry.MechanicalPower;

namespace IronIndustryExpanded.Structures.Machines.Shear;

/// <summary>
/// The shear's stop motion: the loose wheel's phase, the clutch tooth the eccentric is caught on, and the eccentric's
/// own phase. Phases are radians of the third shaft, 0 to 2 pi; the wheel turns once for
/// <see cref="BlockEntityShear.CrankRatio"/> turns of the input shaft, and eccentric phase 0 is the lever down, jaw open.
/// </summary>
public static class ShearCrank {
  /// <summary>Frames of the drawn <c>cycle</c> clip, one turn of the eccentric; frame 0 is the lever at rest.</summary>
  public const int Frames = 60;

  /// <summary>Teeth of the clutch between the loose wheel and the eccentric.</summary>
  public const int Teeth = 4;

  /// <summary>Radians between two clutch teeth.</summary>
  public const float ToothRad = MathF.Tau / Teeth;

  /// <summary>The eccentric's phase at which the cut ends, half its turn.</summary>
  public const float CloseRad = MathF.PI;

  // Radians a wheel may stand past a tooth by rounding and still be at it.
  private const double AtTooth = 1e-4;

  /// <summary>The loose wheel's phase at the input shaft's absolute angle.</summary>
  /// <param name="inputAngleRad">The input node's signed, unwrapped angle, radians.</param>
  /// <param name="sign">+1 where the wheel turns with the shaft, -1 against it.</param>
  /// <param name="ratio">Input-shaft radians per wheel radian, above zero.</param>
  /// <returns>The phase, 0 up to 2 pi.</returns>
  public static float WheelPhase(double inputAngleRad, int sign, float ratio) =>
    (float)
      DrivePose.Phase(
        inputAngleRad,
        sign,
        new DriveClip(Frames, ratio * Math.Tau)
      );

  /// <summary>The tooth the wheel brings round next.</summary>
  /// <param name="wheel">The loose wheel's phase, 0 to 2 pi.</param>
  /// <param name="forward">Whether the wheel's phase is rising; false when it is falling.</param>
  /// <returns>The tooth, 0 to 3, and the wheel's radians to it, zero up to a quarter turn.</returns>
  public static (int Tooth, float Rad) NextTooth(float wheel, bool forward) {
    double teeth = wheel / ToothRad;
    double next = forward
      ? Math.Ceiling(teeth - AtTooth)
      : Math.Floor(teeth + AtTooth);
    return (
      (int)next % Teeth,
      (float)Math.Max(0.0, (forward ? next - teeth : teeth - next) * ToothRad)
    );
  }

  /// <summary>The tooth that puts the eccentric nearest to <paramref name="turned"/>.</summary>
  /// <param name="wheel">The loose wheel's phase, 0 to 2 pi.</param>
  /// <param name="turned">Radians the eccentric has turned, as <see cref="Turned"/>.</param>
  /// <param name="forward">Whether the wheel's phase is rising.</param>
  /// <returns>The tooth, 0 to 3.</returns>
  public static int ToothAt(float wheel, float turned, bool forward) {
    double tooth = Math.Round(
      (wheel - (forward ? turned : -turned)) / ToothRad
    );
    return (int)(tooth - Math.Floor(tooth / Teeth) * Teeth);
  }

  /// <summary>Radians the eccentric has turned since it was caught, from where the wheel stands.</summary>
  /// <param name="wheel">The loose wheel's phase, 0 to 2 pi.</param>
  /// <param name="tooth">The tooth it is caught on, 0 to 3.</param>
  /// <param name="forward">Whether the wheel's phase is rising.</param>
  /// <param name="near">The radians it is known to have turned about now; picks the turn of the wheel.</param>
  /// <returns>Within half a turn of <paramref name="near"/>; below zero while the tooth is still on its way.</returns>
  public static float Turned(float wheel, int tooth, bool forward, float near) {
    double turned = (wheel - tooth * ToothRad) * (forward ? 1.0 : -1.0);
    return (float)(turned + Math.Round((near - turned) / Math.Tau) * Math.Tau);
  }

  /// <summary>The eccentric's drawn phase after it has turned <paramref name="turned"/> radians.</summary>
  /// <param name="turned">As <see cref="Turned"/>.</param>
  /// <param name="forward">Whether the wheel's phase is rising.</param>
  /// <returns>0 up to 2 pi; 0 before the tooth has come and once the turn is made.</returns>
  public static float Phase(float turned, bool forward) =>
    turned is <= 0f or >= MathF.Tau ? 0f
    : forward ? turned
    : MathF.Tau - turned;

  /// <summary>The clip frame an eccentric phase stands at, 0 up to <see cref="Frames"/>.</summary>
  public static float Frame(float phase) => DrivePose.Frame(phase, Frames);
}
