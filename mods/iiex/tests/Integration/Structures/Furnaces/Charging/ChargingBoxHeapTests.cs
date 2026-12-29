using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The charging box draws the heap of its load, textured as the stock's item, and the placed box's boxes
/// hug its drawn shape.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ChargingBoxHeapTests {
  private static (
    TestWorld world,
    Item coke,
    Item pig,
    Item bit,
    Item scrap
  ) Stock() {
    var world = new TestWorld();
    Item coke = Textured(world.RegisterItem("game:coke"), "game:item/coke");
    Item pig = Textured(
      world.RegisterItem("iiex:pig"),
      "game:block/metal/tarnished/iron"
    );
    pig.Attributes = new JsonObject(JToken.Parse("{ materialUnits: 75 }"));
    Item bit = Textured(
      world.RegisterItem("game:metalbit-iron"),
      "game:item/metalbit/iron"
    );
    bit.Attributes = new JsonObject(JToken.Parse("{ materialUnits: 5 }"));
    Item scrap = Textured(
      world.RegisterItem("iiex:scrapbar"),
      "iiex:item/scrapbar"
    );
    scrap.Attributes = new JsonObject(JToken.Parse("{ materialUnits: 30 }"));
    return (world, coke, pig, bit, scrap);
  }

  private static Item Textured(Item item, string texture) {
    item.Textures = new() {
      ["all"] = new CompositeTexture(new AssetLocation(texture)),
    };
    return item;
  }

  private static Shape LoadedShape() =>
    JObject
      .Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "item",
            "chargingbox-full.json"
          )
        )
      )
      .ToObject<Shape>()!;

  // Fails when coke or burden draws the metal heap, or metal the coke heap (mutant: PathOf's test flipped).
  [Fact]
  public void Each_load_draws_its_own_heap_and_only_that_one() {
    var (_, coke, pig, bit, scrap) = Stock();

    foreach (
      (Item item, string heap, string other) in new[]
      {
        (coke, ChargingBoxHeap.CokePath, ChargingBoxHeap.MetalPath),
        (pig, ChargingBoxHeap.MetalPath, ChargingBoxHeap.CokePath),
        (bit, ChargingBoxHeap.MetalPath, ChargingBoxHeap.CokePath),
        (scrap, ChargingBoxHeap.MetalPath, ChargingBoxHeap.CokePath),
      }
    ) {
      var load = Filled(item, 1, 1);
      string[] paths = ExpandedLib
        .Helpers.ExShapeElements.AllPaths(
          ChargingBoxHeap.Heaped(LoadedShape(), load)
        )
        .ToArray();

      Assert.Equal(heap, ChargingBoxHeap.PathOf(load));
      Assert.Contains(paths, p => p.StartsWith(heap + "/"));
      Assert.DoesNotContain(paths, p => p.StartsWith(other));
      Assert.DoesNotContain(
        paths,
        p => p.Contains("Low") || p.Contains("Half")
      );
    }
  }

  private static ItemStack Filled(Item item, int num, int den) {
    int per = ItemChargingBox.UnitsPerItem(new ItemStack(item)) is > 0 and var u
      ? u
      : 1;
    int measure = ItemChargingBox.MeasureOf(new ItemStack(item));
    return new ItemStack(item, measure * num / den / per);
  }

  // Fails when a fill below a third, up to two thirds or full does not draw its own height and no other (mutant:
  // PathOf always returns the full path).
  [Fact]
  public void The_heap_is_drawn_at_the_height_of_the_fill() {
    var (_, coke, _, bit, _) = Stock();

    foreach (
      (
        Item item,
        string low,
        string half,
        string full,
        string[] others
      ) in new[]
      {
        (
          coke,
          ChargingBoxHeap.CokeLowPath,
          ChargingBoxHeap.CokeHalfPath,
          ChargingBoxHeap.CokePath,
          new[]
          {
            ChargingBoxHeap.MetalPath,
            ChargingBoxHeap.MetalLowPath,
            ChargingBoxHeap.MetalHalfPath,
          }
        ),
        (
          bit,
          ChargingBoxHeap.MetalLowPath,
          ChargingBoxHeap.MetalHalfPath,
          ChargingBoxHeap.MetalPath,
          new[]
          {
            ChargingBoxHeap.CokePath,
            ChargingBoxHeap.CokeLowPath,
            ChargingBoxHeap.CokeHalfPath,
          }
        ),
      }
    )
      foreach (
        (int num, int den, string expected) in new[]
        {
        (1, 4, low),
        (1, 3, low),
        (1, 2, half),
        (2, 3, half),
        (3, 4, full),
        (1, 1, full),
        }
      ) {
        var load = Filled(item, num, den);
        string[] tops = ExpandedLib
          .Helpers.ExShapeElements.AllPaths(
            ChargingBoxHeap.Heaped(LoadedShape(), load)
          )
          .Select(p => string.Join('/', p.Split('/').Take(2)))
          .Distinct()
          .Where(p => p.StartsWith("Chargingbox/Load"))
          .ToArray();

        Assert.Equal(expected, ChargingBoxHeap.PathOf(load));
        Assert.Equal([expected], tops);
        Assert.DoesNotContain(tops, p => others.Contains(p));
      }
  }

  // Fails when a step does not re-key the mesh (mutant: KeyOf drops PathOf for the heap's full path).
  [Fact]
  public void The_mesh_key_differs_across_the_steps() {
    var (_, coke, _, bit, _) = Stock();

    foreach (Item item in new[] { coke, bit }) {
      string[] keys = new[] { (1, 4), (1, 2), (1, 1) }
        .Select(f => ChargingBoxHeap.KeyOf(Filled(item, f.Item1, f.Item2)))
        .ToArray();
      Assert.Equal(3, keys.Distinct().Count());
      Assert.Equal(
        ChargingBoxHeap.KeyOf(Filled(item, 1, 4)),
        ChargingBoxHeap.KeyOf(Filled(item, 1, 3))
      );
    }
  }

  // Fails when preparing a load puts nothing into the atlas (mutant: Prepare's GetOrInsertTexture call dropped) or
  // puts in the box's own texture instead of the stock's.
  [Fact]
  public void Preparing_a_load_inserts_the_stock_texture_into_the_atlas() {
    var (_, coke, _, _, _) = Stock();
    var atlas = Substitute.For<ITextureAtlasAPI>();

    ChargingBoxHeap.Prepare(atlas, new ItemStack(coke));

    atlas
      .Received(1)
      .GetOrInsertTexture(
        Arg.Is<CompositeTexture>(t => t.Base.ToString() == "game:item/coke"),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      );
  }

  // Fails when preparing an empty box inserts a texture (mutant: Prepare's null guard dropped).
  [Fact]
  public void Preparing_no_load_inserts_nothing() {
    var atlas = Substitute.For<ITextureAtlasAPI>();

    ChargingBoxHeap.Prepare(atlas, null);

    atlas
      .DidNotReceiveWithAnyArgs()
      .GetOrInsertTexture(
        Arg.Any<CompositeTexture>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      );
  }

  // Fails when the heap keeps the shape's fixed texture instead of the stock's (mutant: TextureOf returns the
  // orecoalmix location).
  [Fact]
  public void The_heap_takes_the_texture_of_the_stock_item() {
    var (_, coke, pig, bit, scrap) = Stock();

    Assert.Equal(
      "game:item/coke",
      ChargingBoxHeap.TextureOf(new ItemStack(coke))!.Base.ToString()
    );
    Assert.Equal(
      "game:block/metal/tarnished/iron",
      ChargingBoxHeap.TextureOf(new ItemStack(pig))!.Base.ToString()
    );
    Assert.Equal(
      "game:item/metalbit/iron",
      ChargingBoxHeap.TextureOf(new ItemStack(bit))!.Base.ToString()
    );
    Assert.Equal(
      "iiex:item/scrapbar",
      ChargingBoxHeap.TextureOf(new ItemStack(scrap))!.Base.ToString()
    );
    Assert.NotEqual(
      ChargingBoxHeap.KeyOf(new ItemStack(pig)),
      ChargingBoxHeap.KeyOf(new ItemStack(bit))
    );
  }

  // Fails when the heap's faces point at a key other than the one the draw substitutes (mutant: a face of a heap
  // element on #iron5).
  [Fact]
  public void Every_face_of_every_heap_takes_the_load_texture() {
    Shape shape = LoadedShape();
    foreach (
      string path in new[]
      {
        ChargingBoxHeap.CokePath,
        ChargingBoxHeap.MetalPath,
        ChargingBoxHeap.CokeLowPath,
        ChargingBoxHeap.CokeHalfPath,
        ChargingBoxHeap.MetalLowPath,
        ChargingBoxHeap.MetalHalfPath,
      }
    ) {
      var element = Descend(shape.Elements, path.Split('/'));
      foreach (ShapeElement el in Flatten(element))
        foreach (ShapeElementFace? face in el.FacesResolved.Where(f => f != null))
          Assert.Equal(ChargingBoxHeap.LoadTexture, face!.Texture);
    }
  }

  // Fails when the loaded mesh is tesselated unturned (mutant: Mesh passes angle 0 whatever the side is).
  [Fact]
  public void The_mesh_is_tesselated_turned_by_the_angle_it_is_given() {
    var (_, coke, _, _, _) = Stock();
    var capi = Substitute.For<ICoreClientAPI>();
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(LoadedShape());
    capi.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    var turns = new System.Collections.Generic.List<float>();
    capi.Tesselator.When(t =>
        t.TesselateShape(
          Arg.Any<string>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int>(),
          Arg.Any<byte>(),
          Arg.Any<byte>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(ci => {
        turns.Add(ci.ArgAt<Vec3f>(4).Y);
        ci[2] = new MeshData();
      });
    var atlas = Substitute.For<ITextureAtlasAPI>();
    var box = Substitute.For<ITexPositionSource>();
    var load = new ItemStack(coke);

    foreach (int angle in new[] { 0, 90, 180, 270 })
      ChargingBoxHeap.Mesh(capi, atlas, box, load, angle);

    Assert.Equal([0f, 90f, 180f, 270f], turns);
  }

  private static ShapeElement Descend(ShapeElement[] level, string[] path) {
    ShapeElement el = level.Single(e => e.Name == path[0]);
    return path.Length == 1 ? el : Descend(el.Children, path[1..]);
  }

  private static System.Collections.Generic.IEnumerable<ShapeElement> Flatten(
    ShapeElement el
  ) => el.Children == null ? [el] : el.Children.SelectMany(Flatten).Prepend(el);

  // Fails when the placed box's collision or selection box leaves the drawn box (mutant: both back at the cell
  // corner, 0,0,0 to 0.81,0.49,0.78).
  [Fact]
  public void The_placed_boxes_equal_the_bounds_of_the_drawn_box() {
    var (lo, hi) = Bounds("chargingbox.json");
    JObject def = BlockChargingBoxPlaced.Definitions("iiex").Single().ToJson();

    foreach (string key in new[] { "collisionboxByType", "selectionboxByType" }) {
      JToken box = def[key]!["*-n"]!;
      Assert.Equal(lo[0], box["x1"]!.Value<float>(), 3);
      Assert.Equal(lo[1], box["y1"]!.Value<float>(), 3);
      Assert.Equal(lo[2], box["z1"]!.Value<float>(), 3);
      Assert.Equal(hi[0], box["x2"]!.Value<float>(), 3);
      Assert.Equal(hi[1], box["y2"]!.Value<float>(), 3);
      Assert.Equal(hi[2], box["z2"]!.Value<float>(), 3);
    }
    var (fullLo, fullHi) = Bounds("chargingbox-full.json", skipHeaps: true);
    Assert.Equal(lo, fullLo);
    Assert.Equal(hi, fullHi);
  }

  private static (float[] lo, float[] hi) Bounds(
    string file,
    bool skipHeaps = false
  ) {
    var lo = new[] { 99f, 99f, 99f };
    var hi = new[] { -99f, -99f, -99f };
    void Walk(JArray elements) {
      foreach (JObject e in elements) {
        string name = e["name"]!.Value<string>()!;
        if (skipHeaps && name.StartsWith("Load"))
          continue;
        float[] from = e["from"]!.Select(v => v.Value<float>()).ToArray();
        float[] to = e["to"]!.Select(v => v.Value<float>()).ToArray();
        if (!from.SequenceEqual(to))
          for (int i = 0; i < 3; i++) {
            lo[i] = System.Math.Min(lo[i], from[i] / 16f);
            hi[i] = System.Math.Max(hi[i], to[i] / 16f);
          }
        if (e["children"] is JArray children)
          Walk(children);
      }
    }
    Walk(
      (JArray)
        JObject.Parse(
          File.ReadAllText(
            Path.Combine(RepoPaths.Assets("iiex"), "shapes", "item", file)
          )
        )["elements"]!
    );
    return (
      lo.Select(v => (float)System.Math.Round(v, 3)).ToArray(),
      hi.Select(v => (float)System.Math.Round(v, 3)).ToArray()
    );
  }
}
