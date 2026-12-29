using System;
using ExpandedLib.Rendering;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The curve of hot things and the pixels of a heated texture.</summary>
public class HeatGlowTests {
  // Fails under: the divisor 2 made 1.5.
  [Theory]
  [InlineData(549f, 0)]
  [InlineData(550f, 0)]
  [InlineData(710f, 80)]
  [InlineData(1060f, 255)]
  [InlineData(1500f, 255)]
  public void Vertex_climbs_from_550(float temp, int glow) =>
    Assert.Equal(glow, HeatGlow.Vertex(temp));

  // Fails under: the hold removed, or the hold applied to both.
  [Fact]
  public void Color_holds_at_1200_unless_told_not_to() {
    Assert.Equal(HeatGlow.Color(1200f), HeatGlow.Color(1500f));
    float[] loose = HeatGlow.Color(1500f, held: false);
    Assert.Equal([1f, 1f, 1f], new[] { loose[0], loose[1], loose[2] });
  }

  [Fact]
  public void ColourAt1700IsTheColourAt1200AndNotWhite() {
    float[] hot = HeatGlow.Color(1700f);
    float[] cap = HeatGlow.Color(1200f);

    Assert.Equal(cap, hot);
    Assert.Equal(1f, hot[0]);
    Assert.Equal(1f, hot[1]);
    Assert.Equal(0.5f, hot[2]);
  }

  [Fact]
  public void ColourBelowTheCapStillFollowsTemperature() {
    float[] warm = HeatGlow.Color(900f);
    float[] hot = HeatGlow.Color(1100f);

    Assert.NotEqual(warm, hot);
    Assert.Equal(1f, warm[0]);
    Assert.Equal(0f, warm[1]);
  }

  // Fails under: the band drawn at its floor in place of its middle.
  [Theory]
  [InlineData(549f, 0)]
  [InlineData(550f, 1)]
  [InlineData(599f, 1)]
  [InlineData(600f, 2)]
  [InlineData(710f, 4)]
  [InlineData(1200f, 14)]
  [InlineData(1300f, 16)]
  [InlineData(1700f, 16)]
  public void Bands_are_50_wide_up_to_16(float temp, int band) {
    Assert.Equal(band, HeatGlow.Band(temp));
    Assert.Equal(725f, HeatGlow.BandTemp(4));
  }

  // Fails under: the metal bake left as the mould's multiply, its colour held at 1200 C, a term of the live mix or
  // of the chunk light dropped, or the top band lowered to 14.
  [Theory]
  [InlineData(67, 57, 49)]
  [InlineData(200, 190, 180)]
  public void A_metal_bake_in_a_chunk_shows_the_live_piece_s_colour(
    int r,
    int g,
    int b
  ) {
    Assert.Equal(1, HeatGlow.Band(550f));
    int[] cold = [r, g, b];
    int argb = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
    static float Mix(float x, float y, float a) => x + ((y - x) * a);

    void Matches(float temperature, int band) {
      int vertex = HeatGlow.Vertex(temperature);
      float level = vertex / 256f;
      float[] glow = HeatGlow.Color(temperature, held: false);
      // fogandlight.vsh applyLight in full daylight, for either pass.
      float light = 1.05f * (1f + (level / 4f));
      int baked = HeatTextures.ShadeMetal([argb], band)[0];

      for (int c = 0; c < 3; c++) {
        // standard.vsh with GLOWSUB at glowSub 0, then standard.fsh at tempGlowMode 0, bloom on.
        float colour = Mix(light, glow[c], level / 2f);
        float live = Mix(
          cold[c] * colour,
          255f * glow[c],
          level * (vertex / 255f)
        );
        // chunkopaque.fsh: the texel by the light of the vertex shader.
        float chunk = ((baked >> (16 - (8 * c))) & 0xFF) * light;
        Assert.InRange(
          Math.Min(255f, chunk),
          Math.Min(255f, live) - 2f,
          Math.Min(255f, live) + 2f
        );
      }
    }

    for (int band = 1; band <= HeatGlow.TopBand; band++)
      Matches(HeatGlow.BandTemp(band), band);
    Matches(1300f, HeatGlow.Band(1300f));
    Assert.Equal(argb, HeatTextures.ShadeMetal([argb], 0)[0]);
    Assert.Equal(0x80, HeatTextures.ShadeMetal([0x80 << 24], 4)[0] >>> 24);
  }

  // Fails under: the 0.8 share of the incandescence put back.
  [Theory]
  [InlineData(4, 52, 29, 28)]
  [InlineData(8, 106, 0, 0)]
  [InlineData(14, 202, 182, 64)]
  public void Shade_heats_set_iron(int band, int r, int g, int b) {
    int iron = unchecked((int)0xFF000000) | (101 << 16) | (91 << 8) | 86;

    int hot = HeatTextures.Shade([iron], band)[0];

    Assert.InRange((hot >> 16) & 0xFF, r - 2, r + 2);
    Assert.InRange((hot >> 8) & 0xFF, g - 2, g + 2);
    Assert.InRange(hot & 0xFF, b - 2, b + 2);
    Assert.Equal(0xFF, hot >>> 24);
  }

  // Fails under: the pixels shaded from the mean colour in place of their own.
  [Theory]
  [InlineData(8)]
  [InlineData(14)]
  public void Shade_keeps_the_grain_of_the_texture(int band) {
    int dark = unchecked((int)0xFF402010);
    int light = unchecked((int)0xFFB08060);

    int[] hot = HeatTextures.Shade([dark, light], band);

    Assert.True(((hot[1] >> 16) & 0xFF) - ((hot[0] >> 16) & 0xFF) >= 40);
  }

  // Fails under: a clear pixel counted into the mean, or its alpha not kept.
  [Fact]
  public void Shade_leaves_clear_pixels_out_of_the_mean_and_band_0_alone() {
    int iron = unchecked((int)0x80000000) | (101 << 16) | (91 << 8) | 86;
    int clear = 0x00FFFFFF;

    Assert.Equal(
      HeatTextures.Shade([iron], 4)[0],
      HeatTextures.Shade([iron, clear], 4)[0]
    );
    Assert.Equal(0x80, HeatTextures.Shade([iron], 4)[0] >>> 24);
    int[] cold = [iron, clear];
    int[] same = HeatTextures.Shade(cold, 0);
    Assert.Equal(cold, same);
    Assert.NotSame(cold, same);
  }

  // Fails under: no hold, so a falling band follows its edge, or a hold that never lets go.
  [Theory]
  [InlineData(1013f, 11, 11)]
  [InlineData(990f, 11, 11)]
  [InlineData(989f, 11, 9)]
  [InlineData(1065f, 10, 11)]
  [InlineData(490f, 1, 1)]
  [InlineData(489f, 1, 0)]
  [InlineData(540f, 0, 0)]
  public void A_falling_band_is_held_under_its_edge(
    float temp,
    int shown,
    int band
  ) => Assert.Equal(band, HeatGlow.Band(temp, shown));

  // Fails under: the old glow kept, the other flags cleared, or the live temperature written in place of the band's.
  [Theory]
  [InlineData(500f, 0)]
  [InlineData(710f, 87)]
  [InlineData(740f, 87)]
  public void Set_writes_the_band_s_glow_and_keeps_the_other_flags(
    float temp,
    int glow
  ) {
    var mesh = new MeshData(4, 6, false, true, true, true) {
      VerticesCount = 2,
    };
    mesh.Flags[0] = VertexFlags.ReflectiveBitMask | 200;
    mesh.Flags[1] = 200;

    HeatGlow.Set(mesh, temp);

    Assert.Equal(VertexFlags.ReflectiveBitMask | glow, mesh.Flags[0]);
    Assert.Equal(glow, mesh.Flags[1]);
  }
}
