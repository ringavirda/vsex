using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Rendering;

/// <summary>The one curve of how hot things look: vertex glow, incandescence colour, temperature bands
/// and block light.</summary>
public static class HeatGlow {
  /// <summary>The temperature in C under which nothing glows.</summary>
  public const float ColdC = 550f;

  /// <summary>The temperature in C above which <see cref="Color"/> stops climbing while held.</summary>
  public const float HoldC = 1200f;

  /// <summary>The width of a band in C.</summary>
  public const float BandC = 50f;

  /// <summary>How far in C under its lower edge a band that is drawn is still held.</summary>
  public const float FallHoldC = 60f;

  /// <summary>The hottest band, from 1300 C, where the game's colour is white.</summary>
  public const int TopBand = 16;

  /// <summary>The vertex glow of a part at <paramref name="tempC"/>: 0 at 550 C, full at 1060 C.</summary>
  /// <param name="tempC">Degrees C.</param>
  /// <returns>0..255.</returns>
  public static int Vertex(float tempC) =>
    (int)Math.Clamp((tempC - ColdC) / 2f, 0f, 255f);

  /// <summary>Writes the vertex glow of the band of <paramref name="tempC"/> into every vertex of
  /// <paramref name="mesh"/> in place of its own, 0 under <see cref="ColdC"/>.</summary>
  /// <param name="mesh">The mesh, changed in place; one without vertex flags is left as it is.</param>
  /// <param name="tempC">Degrees C.</param>
  public static void Set(MeshData mesh, float tempC) {
    if (mesh.Flags == null)
      return;
    int band = Band(tempC);
    int glow = band > 0 ? Vertex(BandTemp(band)) : 0;
    for (int i = 0; i < mesh.VerticesCount; i++)
      mesh.Flags[i] = (mesh.Flags[i] & ~VertexFlags.GlowLevelBitMask) | glow;
  }

  /// <summary>The game's incandescence colour at <paramref name="tempC"/>.</summary>
  /// <param name="tempC">Degrees C.</param>
  /// <param name="held">Whether the colour is asked at no more than 1200 C: true for surfaces and the textures of
  /// <see cref="HeatTextures.Shade"/>; false for a work piece and for <see cref="HeatTextures.ShadeMetal"/>, which go
  /// white.</param>
  /// <returns>Red, green, blue and alpha, each 0..1.</returns>
  public static float[] Color(float tempC, bool held = true) =>
    ColorUtil.GetIncandescenceColorAsColor4f(
      (int)(held ? Math.Min(tempC, HoldC) : tempC)
    );

  /// <summary>The band <paramref name="tempC"/> falls in: 0 under 550 C, then one band each 50 C.</summary>
  /// <param name="tempC">Degrees C.</param>
  /// <returns>0..<see cref="TopBand"/>.</returns>
  public static int Band(float tempC) =>
    tempC < ColdC
      ? 0
      : (int)Math.Min(TopBand, Math.Floor((tempC - ColdC) / BandC) + 1);

  /// <summary>The band to draw for a part that draws <paramref name="shown"/> now: a rise is taken at once, and a
  /// fall only when <paramref name="tempC"/> is more than <see cref="FallHoldC"/> under the lower edge of
  /// <paramref name="shown"/>, so that a piece cooled and reheated about an edge is not redrawn each time.</summary>
  /// <param name="tempC">Degrees C.</param>
  /// <param name="shown">The band drawn now, 0..<see cref="TopBand"/>.</param>
  /// <returns>0..<see cref="TopBand"/>.</returns>
  public static int Band(float tempC, int shown) {
    int band = Band(tempC);
    return band < shown && tempC >= ColdC + (BandC * (shown - 1)) - FallHoldC
      ? shown
      : band;
  }

  /// <summary>Whether burning fuel at <paramref name="band"/> draws as embers: a band drawn at 870 C or
  /// over, which is 850 C and up.</summary>
  /// <param name="band">0..<see cref="TopBand"/>.</param>
  public static bool Embers(int band) => band > 0 && BandTemp(band) >= EmberC;

  internal const float EmberC = 870f;

  /// <summary>The temperature burning fuel is drawn at: its own, and never under 870 C, so that a fire shows embers
  /// for as long as it burns.</summary>
  /// <param name="tempC">The fire's temperature, in degrees C.</param>
  /// <returns>Degrees C, 870 or over.</returns>
  public static float Burning(float tempC) => Math.Max(tempC, EmberC);

  /// <summary>Temperature in C at which the first light step starts; nothing lights below it.</summary>
  public const float FirstStepC = 500f;

  /// <summary>Temperature in C between one light step and the next.</summary>
  public const float StepSpanC = 120f;

  /// <summary>Temperature in C a falling glow must drop under a step's start before it leaves the step.</summary>
  public const float HysteresisC = 20f;

  /// <summary>Block-light value added by each step.</summary>
  public const int LevelsPerStep = 4;

  /// <summary>Number of light steps; the last one is the full block light of 24.</summary>
  public const int Steps = 6;

  /// <summary>The block-light value (0-24) of hot metal in six steps, so a cooling or heating pile relights a few
  /// times instead of at every 30 C.</summary>
  /// <param name="temperature">Temperature in C.</param>
  /// <param name="lit">The value the cells last lit at; a falling temperature keeps it until it is
  /// <see cref="HysteresisC"/> under the step's start. 0 reads the temperature alone.</param>
  /// <returns>A multiple of <see cref="LevelsPerStep"/>, 0 to 24.</returns>
  public static byte Light(float temperature, byte lit = 0) {
    int step = 0;
    while (step < Steps && temperature >= FirstStepC + step * StepSpanC)
      step++;
    int held = lit / LevelsPerStep;
    if (
      held > step
      && temperature >= FirstStepC + (held - 1) * StepSpanC - HysteresisC
    )
      step = held;
    return (byte)(step * LevelsPerStep);
  }

  /// <summary>The temperature a band is drawn at, its middle.</summary>
  /// <param name="band">1..<see cref="TopBand"/>.</param>
  /// <returns>Degrees C.</returns>
  public static float BandTemp(int band) =>
    ColdC - (BandC / 2f) + (BandC * band);
}
