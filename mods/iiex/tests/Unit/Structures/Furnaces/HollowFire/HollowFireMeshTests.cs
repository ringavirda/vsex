using System;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>What the hollow fire draws: the coke group by fill, stock at its stage length and heat on the bed anchors,
/// and the key that decides when the mesh is built again.</summary>
public class HollowFireMeshTests {
  private static WorkPiece Bloom => WorkPiece.Fresh(Stock.Bloom);

  private static WorkPiece Bar => WorkPiece.Fresh(Stock.MerchantBar);

  // A box in block units, length along z, the way MeshFor gives a stage: x and z centred on 0.5.
  private static MeshData Box(float width, float thickness, float length) {
    float[] xyz = new float[24];
    int n = 0;
    foreach (float x in new[] { 0.5f - width / 2f, 0.5f + width / 2f })
      foreach (float y in new[] { 0f, thickness })
        foreach (float z in new[] { 0.5f - length / 2f, 0.5f + length / 2f }) {
          xyz[n++] = x;
          xyz[n++] = y;
          xyz[n++] = z;
        }
    return new MeshData(8, 0) {
      xyz = xyz,
      Flags = new int[8],
      VerticesCount = 8,
    };
  }

  private static (float Min, float Max) Extent(MeshData mesh, int axis) {
    float[] values = Enumerable
      .Range(0, mesh.VerticesCount)
      .Select(i => mesh.xyz[i * 3 + axis])
      .ToArray();
    return (values.Min(), values.Max());
  }

  private static HollowFireMesh.Laid LaidAt(
    Place place,
    WorkPiece piece,
    float tempC = 20f
  ) => new(place, "iiex:stock", piece, tempC);

  // A stage as long as the piece is: its length in voxels over 16.
  private static MeshData StageOf(HollowFireMesh.Laid laid) =>
    Box(
      laid.Piece!.Width / 16f,
      laid.Piece!.Thickness / 16f,
      laid.Piece!.Length / 16f
    );

  // Fails when the stage cache ignores the heat (mutant: StageKey without the band): a hot piece reuses the cold
  // stage, or one band's tint serves every band.
  [Fact]
  public void A_stage_is_shared_only_within_one_heat_band() {
    string Key(float t) =>
      HollowFireMesh.StageKey(LaidAt(Place.LongBack, Bar, t));

    Assert.Equal(Key(1110f), Key(1140f));
    Assert.NotEqual(Key(1140f), Key(1160f));
    Assert.NotEqual(Key(20f), Key(1300f));
  }

  // Fails when the mesh is drawn from a default shape and not the piece's stage: the length no longer follows the piece.
  [Fact]
  public void Stage_mesh_matches_stage_length() {
    foreach (WorkPiece piece in new[] { Bloom, Bar }) {
      MeshData mesh = HollowFireMesh.Build(
        [LaidAt(Place.LongBack, piece)],
        StageOf
      )!;

      (float min, float max) = Extent(mesh, 0);
      Assert.Equal(piece.Length / 16f, max - min, 3);
    }
  }

  [Fact]
  public void A_piece_lies_flat_on_its_anchor() {
    Vec3f at = HollowFireMesh.PlaceAnchors[(int)Place.EastFront];
    MeshData mesh = HollowFireMesh.Build(
      [LaidAt(Place.EastFront, Bloom)],
      StageOf
    )!;

    (float x0, float x1) = Extent(mesh, 0);
    (float y0, _) = Extent(mesh, 1);
    (float z0, float z1) = Extent(mesh, 2);
    Assert.Equal(at.X / 16f, (x0 + x1) / 2f, 3);
    Assert.Equal(at.Y / 16f, y0, 3);
    Assert.Equal(at.Z / 16f, (z0 + z1) / 2f, 3);
  }

  // Fails when the laid stock is not turned with the block: at 90 degrees the piece stays on the unturned anchor.
  [Theory]
  [InlineData(0)]
  [InlineData(90)]
  [InlineData(180)]
  [InlineData(270)]
  public void A_piece_turns_with_the_block(int angle) {
    var block = new Block { Shape = new CompositeShape { rotateY = angle } };
    Vec3f at = HollowFireMesh.PlaceAnchors[(int)Place.EastFront];
    MeshData mesh = HollowFireMesh.BuildTurned(
      block,
      [LaidAt(Place.EastFront, Bloom)],
      StageOf
    )!;

    (double x, double z) = ExOrientation.RotateXZ(
      at.X / 16.0 - 0.5,
      at.Z / 16.0 - 0.5,
      angle
    );
    (float x0, float x1) = Extent(mesh, 0);
    (float z0, float z1) = Extent(mesh, 2);
    Assert.Equal(0.5 + x, (x0 + x1) / 2f, 3);
    Assert.Equal(0.5 + z, (z0 + z1) / 2f, 3);
  }

  // Fails when the layer is left out of the mesh: the second piece is drawn inside the first.
  [Fact]
  public void A_layer_rises_by_the_layers_under_it() {
    WorkPiece piece = WorkPiece.Fresh(Stock.MerchantBar);
    MeshData Mesh(int layer) =>
      HollowFireMesh.Build(
        [new(Place.WestBack, "iiex:stock", piece, 20f, layer)],
        StageOf
      )!;

    (float bottom, _) = Extent(Mesh(0), 1);
    (float third, _) = Extent(Mesh(2), 1);

    Assert.Equal(2f * piece.Thickness / 16f, third - bottom, 3);
  }

  // Fails when the layer is out of the key: a piece laid on another keeps the mesh without it.
  [Fact]
  public void Mesh_key_moves_with_the_layers() {
    WorkPiece piece = WorkPiece.Fresh(Stock.MerchantBar);
    HollowFireMesh.Laid One(int layer) =>
      new(Place.WestBack, "iiex:stock", piece, 20f, layer);

    Assert.NotEqual(
      HollowFireMesh.Key(3f, true, [One(0)]),
      HollowFireMesh.Key(3f, true, [One(0), One(1)])
    );
    Assert.NotEqual(
      HollowFireMesh.Key(3f, true, [One(0)]),
      HollowFireMesh.Key(3f, true, [One(1)])
    );
  }

  // Fails when the glow is not written to the vertices, or is written unclamped.
  [Theory]
  [InlineData(500f, 0)]
  [InlineData(550f, 12)]
  [InlineData(800f, 137)]
  [InlineData(1300f, 255)]
  public void Glow_follows_the_heat(float tempC, int glow) {
    MeshData mesh = HollowFireMesh.Build(
      [LaidAt(Place.Plate, Bloom, tempC)],
      StageOf
    )!;

    Assert.All(
      mesh.Flags,
      flag => Assert.Equal(glow, flag & VertexFlags.GlowLevelBitMask)
    );
  }

  // Fails when the temperature is taken out of the key: a piece crossing a band keeps its old mesh.
  [Fact]
  public void Mesh_key_moves_on_a_50C_band() {
    string Key(float tempC) =>
      HollowFireMesh.Key(3f, true, [LaidAt(Place.Plate, Bloom, tempC)]);

    Assert.Equal(Key(500f), Key(549f));
    Assert.NotEqual(Key(549f), Key(550f));
  }

  [Fact]
  public void Mesh_key_moves_on_contents_fill_and_light() {
    HollowFireMesh.Laid[] one = [LaidAt(Place.Plate, Bloom)];
    string key = HollowFireMesh.Key(3f, true, one);

    Assert.NotEqual(key, HollowFireMesh.Key(3f, false, one));
    Assert.NotEqual(key, HollowFireMesh.Key(6f, true, one));
    Assert.NotEqual(key, HollowFireMesh.Key(3f, true, []));
    Assert.NotEqual(
      key,
      HollowFireMesh.Key(3f, true, [LaidAt(Place.Plate, Bar)])
    );
    Assert.NotEqual(
      key,
      HollowFireMesh.Key(3f, true, [LaidAt(Place.LongBack, Bloom)])
    );
  }

  // Fails when the group is Full whatever the fill.
  [Theory]
  [InlineData(0f, false, "Coke/Empty")]
  [InlineData(0f, true, "Coke/Empty")]
  [InlineData(0.4f, false, "Coke/Low")]
  [InlineData(1f, false, "Coke/Low")]
  [InlineData(4f, false, "Coke/Low")]
  [InlineData(4.2f, false, "Coke/Full")]
  [InlineData(5f, false, "Coke/Full")]
  [InlineData(8f, false, "Coke/Full")]
  [InlineData(2f, true, "Coke/Lit/Low")]
  [InlineData(7f, true, "Coke/Lit/Full")]
  public void Coke_group_follows_fill(float coke, bool lit, string group) =>
    Assert.Equal(group, HollowFireMesh.CokeGroup(coke, lit));

  // Guards the anchors against the shape: each is the sum of its parents' and child's from.
  [Fact]
  public void Anchors_are_the_shapes_Bed_Flame_and_Leak_children() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      "hollowfire.json"
    );
    JArray elements = (JArray)
      JObject.Parse(File.ReadAllText(path))["elements"]!;

    Vec3f Anchor(string parent, string child) {
      JToken top = elements.First(e => (string?)e["name"] == parent);
      float[] a = top["from"]!.Select(v => (float)v).ToArray();
      float[] b = top["children"]!.First(e => (string?)e["name"] == child)[
        "from"
      ]!
        .Select(v => (float)v)
        .ToArray();
      return new Vec3f(a[0] + b[0], a[1] + b[1], a[2] + b[2]);
    }

    string[] places = Enum.GetNames<Place>();
    for (int i = 0; i < places.Length; i++)
      Assert.Equal(HollowFireMesh.PlaceAnchors[i], Anchor("Bed", places[i]));
    Assert.Equal(HollowFireMesh.FlameWest, Anchor("Flame", "West"));
    Assert.Equal(HollowFireMesh.FlameEast, Anchor("Flame", "East"));
    Assert.Equal(HollowFireMesh.LeakWest, Anchor("Leak", "West"));
    Assert.Equal(HollowFireMesh.LeakEast, Anchor("Leak", "East"));
    Assert.Equal(
      HollowFireMesh.LeakJoint,
      new Vec3f(
        (float)elements.First(e => (string?)e["name"] == "Leak")["from"]![0]!,
        (float)elements.First(e => (string?)e["name"] == "Leak")["from"]![1]!,
        (float)elements.First(e => (string?)e["name"] == "Leak")["from"]![2]!
      )
    );
  }
}
