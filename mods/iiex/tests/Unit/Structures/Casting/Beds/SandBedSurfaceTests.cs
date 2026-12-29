using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The sand casting bed's molten surfaces against its shipped shape: each full quad sits above the
/// cavity it fills and under the rim around it.
/// </summary>
public class SandBedSurfaceTests {
  private const float Step = 0.25f;

  // Fails when RowSurface's sow offset or length changes (18 a row to 16): a furrow quad lands off its pit.
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  public void A_rows_surface_lies_over_its_sow_and_furrows(int row) {
    Cuboidf[] boxes = BlockEntitySandCastingBed.RowSurface(row);
    Assert.Equal(1 + SandBedLayout.FurrowsPerSow, boxes.Length);
    foreach (Cuboidf box in boxes)
      AssertOverCavity(box);
  }

  // Fails when MainSurface goes back to a different run (6, 11, -62, 9, 12, 0): the quad leaves the channel.
  [Fact]
  public void The_main_surface_lies_over_the_main_channel() =>
    AssertOverCavity(BlockEntitySandCastingBed.MainSurface);

  // Fails when PoolSurface sits a voxel up or down: its floor is then above the quad's bottom or its top is off the sand level.
  [Fact]
  public void The_basin_pool_lies_over_the_basin_channel() =>
    AssertOverCavity(BlockEntitySandCastingBed.PoolSurface);

  // Fails when SpoutSurface goes back to (6, 14, 10, 10, 16, 16): the quad spans both trough rims.
  [Fact]
  public void The_spout_lies_over_the_trough_floor() {
    Cuboidf spout = BlockEntitySandCastingBed.SpoutSurface;
    List<Box> carved = Elements(full: false);
    Assert.Contains(
      Columns(spout).Select(c => TopAt(carved, c.X, c.Z)),
      t => t <= spout.Y1
    );
    Assert.True(
      spout.Y2 <= TopAt(carved, 6.5f, 13f),
      "the spout quad reaches above the trough rim"
    );
  }

  private static IEnumerable<(float X, float Z)> Columns(Cuboidf box) {
    for (float x = box.X1 + Step / 2; x < box.X2; x += Step)
      for (float z = box.Z1 + Step / 2; z < box.Z2; z += Step)
        yield return (x, z);
  }

  private static void AssertOverCavity(Cuboidf box) {
    List<Box> carved = Elements(full: false);
    List<Box> sand = Elements(full: true);
    List<float> floors = [.. Columns(box).Select(c => TopAt(carved, c.X, c.Z))];

    Assert.True(
      floors.Any(t => t <= box.Y1),
      $"no column under {box} has its floor at or under the quad's bottom (lowest {floors.Min()})"
    );
    Assert.True(
      floors.Any(t => t < box.Y2),
      $"every column under {box} stands at or above the quad's top at fill 1 (lowest {floors.Min()})"
    );
    Assert.True(
      Columns(box).All(c => TopAt(sand, c.X, c.Z) >= box.Y2),
      $"the sand does not reach the quad's top over {box}"
    );
  }

  private static float TopAt(List<Box> elements, float x, float z) =>
    elements
      .Where(e => x >= e.X1 && x < e.X2 && z >= e.Z1 && z < e.Z2)
      .Select(e => e.Y2)
      .DefaultIfEmpty(0f)
      .Max();

  /// <summary>
  /// The shipped shape's elements in the principal's voxel frame: the carved ones, or with
  /// <paramref name="full"/> only those under a <c>Full</c> element, the sand.
  /// </summary>
  private static List<Box> Elements(bool full) {
    JObject json = BlockSandCastingBed.Definitions("iiex").Single().ToJson();
    string file = MegablockFrames.ShapeFile((string)json["shape"]!["base"]!);
    var found = new List<Box>();
    Walk(
      JObject.Parse(File.ReadAllText(file))["elements"],
      0f,
      0f,
      0f,
      full,
      false,
      found
    );
    return found;
  }

  private static void Walk(
    JToken? elements,
    float ox,
    float oy,
    float oz,
    bool full,
    bool inFull,
    List<Box> into
  ) {
    foreach (JToken el in elements ?? new JArray()) {
      string name = (string)el["name"]!;
      bool sand = inFull || name.EndsWith("Full", StringComparison.Ordinal);
      float[] from = el["from"]!.Select(t => (float)t).ToArray();
      float[] to = el["to"]!.Select(t => (float)t).ToArray();
      if (sand == full)
        into.Add(
          new Box(
            from[0] + ox,
            to[1] + oy,
            from[2] + oz,
            to[0] + ox,
            to[2] + oz
          )
        );
      Walk(
        el["children"],
        ox + from[0],
        oy + from[1],
        oz + from[2],
        full,
        sand,
        into
      );
    }
  }

  private readonly record struct Box(
    float X1,
    float Y2,
    float Z1,
    float X2,
    float Z2
  );
}
