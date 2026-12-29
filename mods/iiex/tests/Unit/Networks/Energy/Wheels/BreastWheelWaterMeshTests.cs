using System.Linq;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The liquid-pass conversion of the breast wheel's water: waterflags per face and the flow the texture
/// runs along.</summary>
public class BreastWheelWaterMeshTests {
  private static readonly TextureAtlasPosition Atlas = new() {
    x1 = 0,
    y1 = 0,
    x2 = 1,
    y2 = 1,
  };

  private const int Wave = 1;

  private const int Still = 2;

  // One quad with the given corners and normal; uv run (0,0) (1,0) (1,1) (0,1) over the corners in order.
  private static MeshData Quad(Vec3f normal, params float[][] corners) {
    var mesh = new MeshData(4, 6, false, true, false, true);
    float[][] uv =
    [
      [0, 0],
      [1, 0],
      [1, 1],
      [0, 1],
    ];
    for (int k = 0; k < 4; k++) {
      mesh.xyz[k * 3] = corners[k][0];
      mesh.xyz[k * 3 + 1] = corners[k][1];
      mesh.xyz[k * 3 + 2] = corners[k][2];
      mesh.Uv[k * 2] = uv[k][0];
      mesh.Uv[k * 2 + 1] = uv[k][1];
      mesh.Flags[k] = VertexFlags.PackNormal(normal);
    }
    mesh.VerticesCount = 4;
    return mesh;
  }

  private static Block Water(int rectIndex = 6) =>
    new() { ClimateColorMapResolved = new ColorMap { RectIndex = rectIndex } };

  private static readonly float[][] Flat =
  [
    [0, 0, 0],
    [1, 0, 0],
    [1, 0, 1],
    [0, 0, 1],
  ];

  private static readonly float[][] Upright =
  [
    [0, 0, 0],
    [1, 0, 0],
    [1, 1, 0],
    [0, 1, 0],
  ];

  private static int Wavy(MeshData mesh, int k) =>
    mesh.CustomInts.Values[k] & Wave;

  // Fails when a top face is not waved at every vertex (the n.Y > 0.5 branch), a bottom face is waved, or a side
  // face is waved below its upper edge.
  [Fact]
  public void Wave_goes_to_top_faces_and_the_upper_edge_of_sides() {
    MeshData top = Quad(new Vec3f(0, 1, 0), Flat);
    MeshData bottom = Quad(new Vec3f(0, -1, 0), Flat);
    MeshData side = Quad(new Vec3f(0, 0, -1), Upright);
    foreach (MeshData mesh in new[] { top, bottom, side })
      BreastWheelWaterMesh.ToLiquid(
        mesh,
        Atlas,
        Water(),
        new Vec3f(1, 0, 0),
        2f,
        1
      );

    Assert.All(Enumerable.Range(0, 4), k => Assert.Equal(Wave, Wavy(top, k)));
    Assert.All(Enumerable.Range(0, 4), k => Assert.Equal(0, Wavy(bottom, k)));
    Assert.Equal(
      [0, 0, Wave, Wave],
      Enumerable.Range(0, 4).Select(k => Wavy(side, k))
    );
    Assert.All(
      new[] { top, bottom, side },
      mesh =>
        Assert.All(
          Enumerable.Range(0, 4),
          k => Assert.Equal(Still, mesh.CustomInts.Values[k] & Still)
        )
    );
  }

  // Fails when a face keeps colour map id 0 (the id write dropped) or takes the map's RectIndex without the plus
  // one, when a season id is set, or when the vanilla colour int for the face differs from a water block's own.
  [Fact]
  public void Every_face_takes_the_water_blocks_climate_map_index_plus_one() {
    MeshData mesh = Quad(new Vec3f(0, 1, 0), Flat);
    mesh.AddMeshData(Quad(new Vec3f(0, 0, -1), Upright));
    Block water = Water();
    BreastWheelWaterMesh.ToLiquid(
      mesh,
      Atlas,
      water,
      new Vec3f(1, 0, 0),
      2f,
      1
    );

    Assert.Equal(2, mesh.ColorMapIdsCount);
    int expected = new ColorMapData(
      0,
      water.ClimateColorMapResolved.RectIndex + 1,
      150,
      90,
      water.Frostable
    ).Value;
    Assert.All(
      Enumerable.Range(0, 2),
      f => {
        Assert.Equal(7, mesh.ClimateColorMapIds[f]);
        Assert.Equal(0, mesh.SeasonColorMapIds[f]);
        Assert.Equal(
          expected,
          ColorMapData.FromValues(
            mesh.SeasonColorMapIds[f],
            mesh.ClimateColorMapIds[f],
            150,
            90,
            false,
            0
          )
        );
      }
    );
  }

  // Fails when a top face's flow is not the horizontal run in world x and z (the texture and the foam both read it
  // there), or its uv do not run against x and z.
  [Fact]
  public void A_top_face_flows_along_the_run_in_world_x_and_z() {
    MeshData top = Quad(new Vec3f(0, 1, 0), Flat);
    BreastWheelWaterMesh.ToLiquid(
      top,
      Atlas,
      Water(),
      new Vec3f(1, 0, 0),
      2f,
      1
    );

    Assert.Equal(2f, top.CustomFloats.Values[0], 3);
    Assert.Equal(0f, top.CustomFloats.Values[1], 3);
    Assert.Equal(2 * 4, top.CustomFloats.Count);
  }

  // Fails when a face with -0.5 <= n.Y < 0 keeps Flow's uv direction: the shader reverses the texture there, so
  // the flow must be negated for a run of -Y to descend.
  [Fact]
  public void A_down_leaning_side_face_negates_its_flow_against_the_shaders_reversal() {
    var leaning = new Vec3f(0, -2f / 7f, 0.96f);
    MeshData lean = Quad(leaning, Upright);
    MeshData upright = Quad(new Vec3f(0, 0, -1), Upright);
    foreach (MeshData mesh in new[] { lean, upright })
      BreastWheelWaterMesh.ToLiquid(
        mesh,
        Atlas,
        Water(),
        new Vec3f(1, 0, 0),
        2f,
        0
      );

    Assert.True(upright.CustomFloats.Values[1] > 0.5f);
    Assert.True(lean.CustomFloats.Values[1] < -0.5f);
  }

  // A pool's top and side face, the surface depth voxels over a floor two voxels up in the second row.
  private static (MeshData Mesh, float Floor) Pool(float depth, bool bedded) {
    float floor = 1 + 2f / 16f;
    float top = floor + depth / 16f;
    MeshData mesh = Quad(
      new Vec3f(0, 1, 0),
      [0, top, 0],
      [1, top, 0],
      [1, top, 1],
      [0, top, 1]
    );
    mesh.AddMeshData(
      Quad(
        new Vec3f(0, 0, -1),
        [0, floor, 0],
        [1, floor, 0],
        [1, top, 0],
        [0, top, 0]
      )
    );
    BreastWheelWaterMesh.ToLiquid(
      mesh,
      Atlas,
      Water(),
      new Vec3f(1, 0, 0),
      2f,
      2,
      bedded ? floor : float.NegativeInfinity
    );
    return (mesh, floor);
  }

  // Fails when a face less than 3 voxels over the floor keeps a wave bit (the depth test dropped from the wave
  // flag), or loses its still bit or its flow with it.
  [Fact]
  public void Water_shallow_over_the_floor_does_not_wave_but_still_flows() {
    MeshData shallow = Pool(2.9f, true).Mesh;
    MeshData plain = Pool(2.9f, false).Mesh;

    Assert.All(Enumerable.Range(0, 8), k => Assert.Equal(0, Wavy(shallow, k)));
    Assert.Equal(
      plain.CustomInts.Values.Take(8).Select(v => v & ~Wave),
      shallow.CustomInts.Values.Take(8)
    );
    Assert.Equal(
      plain.CustomFloats.Values.Take(16),
      shallow.CustomFloats.Values.Take(16)
    );
  }

  // Fails when water at the limit or deeper stops waving (the depth test inverted, strict at 3 voxels, or measured
  // from the face's lowest vertex).
  [Theory]
  [InlineData(3f)]
  [InlineData(14f)]
  public void Water_from_3_voxels_over_the_floor_waves_as_without_a_floor(
    float depth
  ) {
    MeshData mesh = Pool(depth, true).Mesh;

    Assert.Equal(
      Pool(depth, false).Mesh.CustomInts.Values.Take(8),
      mesh.CustomInts.Values.Take(8)
    );
    Assert.Equal(
      [Wave, Wave, Wave, Wave, 0, 0, Wave, Wave],
      Enumerable.Range(0, 8).Select(k => Wavy(mesh, k))
    );
  }
}
