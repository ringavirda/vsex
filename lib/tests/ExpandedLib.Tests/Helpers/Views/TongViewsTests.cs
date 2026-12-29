using System;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Where a piece sits in the tongs, and what the load pass and <see cref="TongViews.Hold"/> leave on a
/// collectible.</summary>
[Collection("ItemViews")]
public class TongViewsTests {
  private static string Fixture =>
    Path.Combine(
      RepoPaths.Root,
      "lib",
      "tests",
      "ExpandedLib.Tests",
      "Helpers",
      "Views",
      "Fixtures",
      "viewsfixture"
    );

  private static TestWorld World => GameWorlds.Get([Fixture]);

  // A box of the given size in voxels, centred on the block.
  private static MeshData Box(double x, double y, double z) {
    var mesh = new MeshData(8, 0);
    for (int i = 0; i < 8; i++) {
      mesh.xyz[i * 3] = (float)((8 + ((i & 1) == 0 ? -x : x) / 2) / 16);
      mesh.xyz[i * 3 + 1] = (float)((8 + ((i & 2) == 0 ? -y : y) / 2) / 16);
      mesh.xyz[i * 3 + 2] = (float)((8 + ((i & 4) == 0 ? -z : z) / 2) / 16);
    }
    mesh.VerticesCount = 8;
    return mesh;
  }

  private static ModelTransform Read(JObject attributes, string key) =>
    attributes[key]!.ToObject<ModelTransform>()!;

  // The corners of the drawn box in the left hand's frame, in voxels, as the game draws a transform on it.
  private static Vec3d[] Placed(ModelTransform tf, MeshData drawn) {
    double[,] turn = CollectibleViews.Rotation(
      new Vec3d(tf.Rotation.X, tf.Rotation.Y - 180, tf.Rotation.Z)
    );
    var origin = new Vec3d(tf.Origin.X, tf.Origin.Y, tf.Origin.Z);
    var shift = new Vec3d(tf.Translation.X, tf.Translation.Y, tf.Translation.Z);
    return
    [
      .. Enumerable
        .Range(0, 8)
        .Select(i =>
        {
          Vec3d turned = CollectibleViews.Mul(
            turn,
            new Vec3d(
              drawn.xyz[i * 3] - origin.X,
              drawn.xyz[i * 3 + 1] - origin.Y,
              drawn.xyz[i * 3 + 2] - origin.Z
            )
          );
          double s = tf.ScaleXYZ.X;
          return new Vec3d(
            16 * (origin.X + s * (shift.X + turned.X)),
            16 * (origin.Y + s * (shift.Y + turned.Y)),
            16 * (origin.Z + s * (shift.Z + turned.Z))
          );
        }),
    ];
  }

  private static double[] Span(Vec3d[] p) =>
    [
      p.Max(v => v.X) - p.Min(v => v.X),
      p.Max(v => v.Y) - p.Min(v => v.Y),
      p.Max(v => v.Z) - p.Min(v => v.Z),
    ];

  private static void AssertSpan(double x, double y, double z, MeshData drawn) {
    double[] span = Span(
      Placed(
        Read(TongViews.PoseOf(drawn)!.Attributes, TongViews.MetalKey),
        drawn
      )
    );
    Assert.Equal(x, span[0], 2);
    Assert.Equal(y, span[1], 2);
    Assert.Equal(z, span[2], 2);
  }

  // Fails when a jaws point is moved off the piece, such as by dropping the translation's scale division.
  [Theory]
  [InlineData(5, 5, 5)]
  [InlineData(14, 14, 14)]
  [InlineData(2, 2, 24)]
  [InlineData(3, 2, 7)]
  [InlineData(1, 1, 8)]
  public void The_jaws_lie_inside_the_piece_and_it_stays_clear_of_the_hand(
    double x,
    double y,
    double z
  ) {
    MeshData drawn = Box(x, y, z);
    JObject pose = TongViews.PoseOf(drawn)!.Attributes;
    foreach (
      (string key, Vec3d jaws) in new[]
      {
        (TongViews.WoodKey, TongViews.WoodJaws),
        (TongViews.MetalKey, TongViews.MetalJaws),
      }
    ) {
      Vec3d[] p = Placed(Read(pose, key), drawn);
      Assert.InRange(jaws.X, p.Min(v => v.X), p.Max(v => v.X));
      Assert.InRange(jaws.Y, p.Min(v => v.Y), p.Max(v => v.Y));
      Assert.InRange(jaws.Z, p.Min(v => v.Z), p.Max(v => v.Z));
      Assert.True(p.Max(v => v.X) <= -5, $"{key}: reaches the hand");
    }
  }

  // Fails when a long piece stands across the jaws (LongestAcross raised to 20).
  [Fact]
  public void A_piece_over_ten_voxels_lies_along_the_tongs() =>
    AssertSpan(12, 4, 4, Box(4, 4, 12));

  // Fails when the rod clause is dropped: the eight voxel rod then stands up across the jaws.
  [Fact]
  public void A_short_rod_lies_along_the_tongs() =>
    AssertSpan(8, 1, 1, Box(1, 1, 8));

  // Fails when a short piece that is no rod is laid along (Slender lowered to 2): its length is no longer upright.
  [Fact]
  public void A_short_piece_stands_across_the_jaws() =>
    AssertSpan(3, 2, 7, Box(3, 2, 7));

  // Fails when the widest held size is raised to 10: the block is then drawn 10 wide.
  [Fact]
  public void A_wide_piece_shrinks_to_seven_voxels() =>
    AssertSpan(7, 7, 7, Box(14, 14, 14));

  // Fails when a bound of an opening moves past the case.
  [Theory]
  [InlineData(1, "narrow")]
  [InlineData(2.5, "medium")]
  [InlineData(4, "wide")]
  public void The_opening_follows_the_side_the_jaws_close_on(
    double thick,
    string opening
  ) =>
    Assert.Equal(
      opening,
      (string?)
        TongViews.PoseOf(Box(thick, 6, 20))!.Attributes[TongViews.OpeningKey]
    );

  // Fails when the empty mesh is measured.
  [Fact]
  public void A_mesh_without_vertices_has_no_pose() =>
    Assert.Null(TongViews.PoseOf(new MeshData(8, 0)));

  private static JObject Tongs(TongPose pose) => pose.Attributes;

  private static JToken? Worn(CollectibleObject c, string key) =>
    ((JObject)c.Attributes.Token)[key];

  private static Item Piece(JObject tongs) {
    var item = new Item();
    TongViews.Add(item, (JObject)tongs.DeepClone());
    return item;
  }

  // Fails when Hold does not write the pose, or a null pose does not bring the shape's back.
  [Fact]
  public void Hold_sets_the_drawn_pose_and_a_null_pose_restores_the_shapes() {
    TongPose shape = TongViews.PoseOf(Box(2, 2, 24))!;
    TongPose drawn = TongViews.PoseOf(Box(2, 2, 12))!;
    Item item = Piece(Tongs(shape));

    TongViews.Hold(item, drawn);
    Assert.True(
      JToken.DeepEquals(
        Tongs(drawn)[TongViews.MetalKey],
        Worn(item, TongViews.MetalKey)
      )
    );
    TongViews.Hold(item, null);
    Assert.True(
      JToken.DeepEquals(
        Tongs(shape)[TongViews.MetalKey],
        Worn(item, TongViews.MetalKey)
      )
    );
  }

  // Fails when what a pose added beside the shape's keys is left behind, here or after the next pass's removal.
  [Fact]
  public void Hold_takes_back_the_keys_the_shape_had_not() {
    TongPose drawn = TongViews.PoseOf(Box(2, 2, 12))!;
    var wood = new JObject {
      [TongViews.WoodKey] = Tongs(drawn)[TongViews.WoodKey]!.DeepClone(),
    };
    Item restored = Piece(wood);
    Item removed = Piece(wood);

    TongViews.Hold(restored, drawn);
    TongViews.Hold(restored, null);
    TongViews.Hold(removed, drawn);
    TongViews.Remove(removed);

    Assert.Null(Worn(restored, TongViews.MetalKey));
    Assert.Null(Worn(removed, TongViews.MetalKey));
    Assert.Null(Worn(removed, TongViews.OpeningKey));
  }

  // Fails when Hold writes over a collectible's own transform, or a hidden piece is drawn.
  [Fact]
  public void Hold_leaves_an_authored_and_a_hidden_piece() {
    TongPose drawn = TongViews.PoseOf(Box(2, 2, 12))!;
    var own = new Item {
      Attributes = new JsonObject(
        JToken.Parse("{\"onTongTransform\":{\"scale\":2}}")
      ),
    };
    var nothing = new JObject {
      [TongViews.WoodKey] = JToken.FromObject(ItemViews.HiddenHand),
      [TongViews.MetalKey] = JToken.FromObject(ItemViews.HiddenHand),
    };
    Item hidden = Piece(nothing);

    TongViews.Hold(own, drawn);
    TongViews.Hold(hidden, drawn);

    Assert.Null(Worn(own, TongViews.MetalKey));
    Assert.Equal(2, (int)Worn(own, TongViews.WoodKey)!["scale"]!);
    Assert.Equal(
      0,
      Read((JObject)hidden.Attributes.Token, TongViews.MetalKey).ScaleXYZ.X
    );
  }

  // Fails when Remove keeps what Add wrote: the other side's values then count as authored.
  [Fact]
  public void What_one_side_added_is_taken_back_on_the_other() {
    Item server = Piece(Tongs(TongViews.PoseOf(Box(2, 2, 24))!));
    var client = new Item { Attributes = server.Attributes.Clone() };
    TongPose next = TongViews.PoseOf(Box(3, 2, 7))!;

    TongViews.Remove(client);
    TongViews.Add(client, (JObject)Tongs(next).DeepClone());

    Assert.True(
      JToken.DeepEquals(
        Tongs(next)[TongViews.WoodKey],
        Worn(client, TongViews.WoodKey)
      )
    );
  }

  private static Item Probe(string shapeOf) =>
    new() {
      Code = new AssetLocation("viewsfixture:probe"),
      Shape = World.World.GetItem(new AssetLocation(shapeOf)).Shape,
    };

  private static JObject? For(CollectibleObject c, bool hidden = false) =>
    TongViews.AttributesFor(World.Api, c, hidden, new ViewIndex(World.Api));

  // Fails when the game piece's own transform is not taken for a twin shape or a work item.
  [Fact]
  public void A_game_shape_and_a_work_item_take_the_game_pieces_own() {
    Item plate = World.World.GetItem(new AssetLocation("game:metalplate-iron"));
    Item work = ItemViews.WorkItemReference(World.Api)!;

    Assert.True(
      JToken.DeepEquals(
        plate.Attributes[TongViews.WoodKey].Token,
        For(Probe("game:metalplate-iron"))![TongViews.WoodKey]
      )
    );
    Assert.True(
      JToken.DeepEquals(
        work.Attributes[TongViews.WoodKey].Token,
        For(
          new ItemWorkItem { Code = new AssetLocation("viewsfixture:work") }
        )![TongViews.WoodKey]
      )
    );
  }

  // Fails when a hidden piece is computed as drawn, an authored one is overwritten or a shapeless one is given any.
  [Fact]
  public void A_hidden_an_authored_and_a_shapeless_piece() {
    Item shaft = Probe("viewsfixture:longshaft");
    var authored = new Item {
      Code = new AssetLocation("viewsfixture:own"),
      Shape = shaft.Shape,
      Attributes = new JsonObject(
        JToken.Parse("{\"onMetalTongTransform\":{}}")
      ),
    };
    var shapeless = new Item { Code = new AssetLocation("viewsfixture:none") };

    Assert.Equal(0, Read(For(shaft, true)!, TongViews.MetalKey).ScaleXYZ.X);
    Assert.NotEqual(0, Read(For(shaft)!, TongViews.MetalKey).ScaleXYZ.X);
    Assert.Null(For(authored));
    Assert.Null(For(shapeless));
  }

  // Fails when the pass does not call ApplyTongs.
  [Fact]
  public void The_pass_gives_a_fixture_item_both_transforms() {
    Item shaft = World.World.GetItem(
      new AssetLocation("viewsfixture:longshaft")
    );

    Assert.True(shaft.Attributes[TongViews.WoodKey].Exists);
    Assert.True(shaft.Attributes[TongViews.MetalKey].Exists);
    Assert.True(shaft.Attributes[TongViews.OpeningKey].Exists);
  }
}
