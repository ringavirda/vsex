using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the chunk tesselator keeps of a placed hollow fire: the motion layer gives the built stages' still body,
/// so neither the block's own mesh nor the construction's goes into the chunk, with the heap empty or laid.</summary>
public class HollowFireDrawTests {
  private static (DrawnCell Cell, int Built) Drawn(int completed, int coke) {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand(completed);
    rig.World.ClientTesselates = true;
    rig.Fire.ToggleWest();
    var heap = new DummySlot(
      new ItemStack(
        rig.World.GetItem(new AssetLocation("game:coke"))
          ?? rig.World.RegisterItem("game:coke"),
        coke
      )
    );
    for (int i = 0; i < coke; i++)
      Assert.Equal(HollowFireLayout.Refusal.None, rig.Fire.TryAddFuel(heap));
    DrawnCell cell = DrawnCell.Of(rig.World, HollowFireBlockTests.Origin);
    Shape shape = ExMeshCache.LoadShape(
      rig.World.ClientApi,
      ExMeshCache.ShapePathOf(rig.Block)
    )!;
    string[]? stages = rig
      .Fire.GetBehavior<ExRightClickConstructable>()
      ?.shape?.SelectiveElements;
    rig.World.ClientApi.Tesselator.TesselateShape(
      rig.Block,
      shape,
      out MeshData built,
      selectiveElements: stages
    );
    return (cell, built.VerticesCount);
  }

  // Fails when the hollow fire's OnTesselation drops the behaviours' skip answer (mutant: `return skip` changed to
  // `return false`), and when nothing draws the shape (mutant: `motion.Drive` removed from the entity's Initialize).
  [Theory]
  [InlineData(8, 0)]
  [InlineData(8, 4)]
  [InlineData(4, 0)]
  public void The_chunk_keeps_the_still_body_the_heap_and_the_stock(
    int completed,
    int coke
  ) {
    (DrawnCell cell, int built) = Drawn(completed, coke);

    Assert.False(cell.AnimatorDraws);
    Assert.True(cell.SkipsBlockMesh);
    Assert.DoesNotContain(cell.Meshes, m => m.FromBlock);
    Assert.True(
      cell.Meshes[0].Mesh.VerticesCount < built,
      $"the body holds {cell.Meshes[0].Mesh.VerticesCount} vertices, the built stages {built}"
    );
    if (coke > 0)
      Assert.True(cell.Meshes.Count > 1);
  }

  // Fails when the unfinished fire draws its empty heap (mutant: `IsConstructed &&` dropped from the coke mesh's add in
  // BlockEntityHollowFire.OnTesselation).
  [Theory]
  [InlineData(0, false)]
  [InlineData(7, false)]
  [InlineData(8, true)]
  public void The_empty_heap_is_drawn_only_once_the_fire_is_constructed(
    int completed,
    bool heapDrawn
  ) {
    (DrawnCell cell, _) = Drawn(completed, 0);

    // The first mesh is the still body.
    Assert.Equal(heapDrawn ? 2 : 1, cell.Meshes.Count);
  }

  // The vertex glows of the lit coke in the heap the client tesselates.
  private static int[] HeapGlows(Shape heap) =>
    [
      .. Faces(
          heap.Elements.Single(e => e.Name == "Coke")
            .Children.Single(e => e.Name == "Lit")
        )
        .Select(face => face.Glow)
        .Distinct(),
    ];

  private static IEnumerable<ShapeElementFace> Faces(ShapeElement el) =>
    (el.FacesResolved ?? [])
      .Where(face => face is { Enabled: true })
      .Concat((el.Children ?? []).SelectMany(Faces));

  // Fails when the heap reads no heat (mutant: HeatOf answers null) or is left undeclared.
  [Fact]
  public void Lit_coke_at_900_and_1300_C_glows_apart() {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand(8);
    rig.Fire.ToggleWest();
    Assert.Equal(
      HollowFireLayout.Refusal.None,
      rig.Fire.TryAddFuel(
        new DummySlot(
          new ItemStack(
            rig.World.GetItem(new AssetLocation("game:coke"))
              ?? rig.World.RegisterItem("game:coke")
          )
        )
      )
    );
    var drawn = new List<int[]>();
    rig.World.ClientApi.Tesselator.When(t =>
        t.TesselateShape(
          "hollow fire heap",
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
      .Do(call => {
        drawn.Add(HeapGlows(call.ArgAt<Shape>(1)));
        call[2] = new MeshData(4, 6);
      });
    ((Fire)ReflectionHelpers.GetField(rig.Fire, "_fire")!).TryLight();
    rig.Fire.MainBlast = 0.125f;
    ClientTwin twin = ClientTwin.Stand(rig.World, rig.Fire)[0];

    rig.Fire.MainBlast = 0.625f;
    Assert.True(twin.Sync());

    Assert.Equal(
      [
        [187],
        [255],
      ],
      drawn
    );
  }

  private static ItemStack Ball(HollowFireBlockTests.Rig rig, float tempC) {
    Item item =
      rig.World.GetItem(new AssetLocation("iiex:puddled-ironball"))
      ?? rig.World.RegisterItem("iiex:puddled-ironball", 1500f);
    item.Textures = new Dictionary<string, CompositeTexture> {
      ["all"] = new(new AssetLocation("game:item/resource/ironbloom")),
    };
    var stack = new ItemStack(item);
    item.SetTemperature(rig.World.World, stack, tempC);
    return stack;
  }

  // The texture the client last baked for a laid ball; asked after a sync.
  private static Func<string> BallTexture(HollowFireBlockTests.Rig rig) {
    string baked = "";
    rig.World.ClientApi.BlockTextureAtlas.GetOrInsertTexture(
        Arg.Any<AssetLocation>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<CreateTextureDelegate>(),
        Arg.Any<float>()
      )
      .Returns(call => {
        baked = call.Arg<AssetLocation>().ToString();
        call[2] = new TextureAtlasPosition();
        return true;
      });
    rig.World.ClientApi.Tesselator.When(t =>
        t.TesselateItem(
          Arg.Any<Item>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(call => {
        _ = call.ArgAt<ITexPositionSource>(2)["all"];
        call[1] = new MeshData(4, 6, false, true, true, true) {
          VerticesCount = 4,
        };
      });
    return () => baked;
  }

  // The colour the ball's mean pixel shows in full daylight, and its vertex glow.
  private static (int R, int G, int B, int Glow) Look(
    ClientTwin twin,
    string texture
  ) {
    var mesh = (MeshData)ReflectionHelpers.GetField(twin.Twin, "_stockMesh")!;
    int glow = mesh.Flags[0] & VertexFlags.GlowLevelBitMask;
    int band = int.Parse(texture[(texture.LastIndexOf('-') + 1)..]);
    int pixel = HeatTextures.ShadeMetal([unchecked((int)0xFF5B5153)], band)[0];
    float light = 1.05f * (1f + (glow / 256f / 4f));
    int Shown(int shift) => (int)(((pixel >> shift) & 0xFF) * light);
    return (Shown(16), Shown(8), Shown(0), glow);
  }

  // Fails when a falling band is drawn at once (mutant: Shown asks HeatGlow.Band(p.TempC, 0)), and when a taken piece's
  // band is held for the next one laid there (mutant: `_shownBands = bands` made a merge into the old bands).
  [Fact]
  public void A_ball_blown_from_900_to_898_C_keeps_its_colour() {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand(8);
    rig.Fire.ToggleWest();
    Func<string> texture = BallTexture(rig);
    Assert.Equal(
      HollowFireLayout.Refusal.None,
      rig.Fire.TryLay(new DummySlot(Ball(rig, 900f)), 0f, 10f)
    );
    ClientTwin twin = ClientTwin.Stand(rig.World, rig.Fire)[0];
    ItemStack Lying() =>
      (
        (List<ItemStack>[])ReflectionHelpers.GetField(rig.Fire, "_layers")!
      ).Single(lying => lying.Count > 0)[0];
    (int, int, int, int) At(float tempC) {
      Lying().Collectible.SetTemperature(rig.World.World, Lying(), tempC);
      rig.Fire.MarkDirty();
      Assert.True(twin.Sync());
      return Look(twin, texture());
    }
    (int, int, int, int) unblown = At(900f);

    ((Fire)ReflectionHelpers.GetField(rig.Fire, "_fire")!).TryLight();
    rig.Fire.MainBlast = 0.625f;

    Assert.Equal((185, 48, 29, 187), unblown);
    Assert.Equal(unblown, At(900f));
    Assert.Equal(unblown, At(898f));
    Assert.Equal(137, At(839f).Item4);
    Assert.Equal(unblown, At(900f));

    Assert.Equal(
      HollowFireLayout.Refusal.None,
      rig.Fire.TryTake(0f, 10f, out _)
    );
    rig.Fire.MarkDirty();
    Assert.True(twin.Sync());
    Assert.Equal(
      HollowFireLayout.Refusal.None,
      rig.Fire.TryLay(new DummySlot(Ball(rig, 898f)), 0f, 10f)
    );
    Assert.Equal((158, 40, 41, 162), At(898f));
  }
}
