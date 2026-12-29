using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A client's lathe draws the cutter only while a cutter is in the tool slot, in the fitted cutter's metal,
/// from the tree bytes the server sends.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheCutterDrawTests : IClassFixture<IiexWorld> {
  // Three boxes of six faces: the cutter's rod, head and nose.
  private const int CutterVertices = 3 * 6 * 4;

  private readonly LatheStationTests _stations;
  private readonly TestWorld _world;

  public LatheCutterDrawTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
    _world = shared.World;
    _world.ClientTesselates = true;
    _world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
  }

  private ItemStack Cutter(string metal) {
    string code = $"test:cutter-{metal}";
    Item item =
      _world.World.GetItem(new AssetLocation(code))
      ?? _world.RegisterItem(code);
    item.Durability = 3;
    item.Variant = new RelaxedReadOnlyDictionary<string, string>(
      new Dictionary<string, string> { ["metal"] = metal }
    );
    item.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
    return new ItemStack(item);
  }

  private sealed class Drawing {
    public required LatheStationTests.Stand Stand;
    public required ClientTwin Twin;
  }

  private const string Rod = "game:rod-iron";
  private const string RodClip = "feed-l4";

  private Drawing Stood(
    ItemStack? tool,
    bool mounted = false,
    float? frame = null
  ) {
    LatheStationTests.Stand s = _stations.Stood(tool: false);
    if (mounted)
      _stations.Mount(s, Rod);
    s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = tool;
    if (frame is { } at) {
      ReflectionHelpers.SetField(s.Lathe, "_active", RodClip);
      ReflectionHelpers.SetField(s.Lathe, "_frame", at);
    }
    var drawing = new Drawing {
      Stand = s,
      Twin = ClientTwin.Stand(_world, s.Lathe)[0],
    };
    var lathe = (BlockEntityLathe)drawing.Twin.Twin;
    LatheConstructionTests.Plant(lathe, LatheConstructionTests.Stages - 1);
    ReflectionHelpers.SetProperty(
      lathe.GetBehavior<ExRightClickConstructable>()!,
      "shape",
      new CompositeShape {
        Base = lathe.Block.Shape.Base,
        SelectiveElements =
        [
          "Base/*",
          "GearGroup/*",
          "SpindleGroup/*",
          "TurretGroup/*",
        ],
      }
    );
    lathe.GetBehavior<BEBehaviorMotion>()!.Refresh();
    return drawing;
  }

  // The still body the chunk takes and every moving part, as one mesh.
  private MeshData Rebuilt(Drawing d) {
    d.Twin.Twin.OnExchanged(d.Stand.Block);
    return Seen(d);
  }

  private MeshData Seen(Drawing d) {
    BEBehaviorMotion motion = d.Twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    var meshes = new List<MeshData>();
    var chunk = Substitute.For<ITerrainMeshPool>();
    chunk
      .When(c => c.AddMeshData(Arg.Any<MeshData>(), Arg.Any<int>()))
      .Do(call => meshes.Add(call.Arg<MeshData>()));
    motion.OnTesselation(chunk, _world.DrawTesselator);
    MotionRenderer
      .For(_world.ClientApi)
      .OnRenderFrame(0f, EnumRenderStage.Before);
    meshes.AddRange(motion.Parts.Select(p => p.Mesh));
    MeshData all = meshes[0].Clone();
    foreach (MeshData mesh in meshes.Skip(1))
      all.AddMeshData(mesh);
    return all;
  }

  private MeshData Fitted(Drawing d, ItemStack? tool, float? frame = null) {
    d.Stand.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = tool;
    var sent = new TreeAttribute();
    d.Stand.Lathe.ToTreeAttributes(sent);
    if (frame is { } f) {
      sent.SetString("latheShown", RodClip);
      sent.SetFloat("latheFrame", f);
    }
    var received = new TreeAttribute();
    received.FromBytes(sent.ToBytes());
    d.Twin.Twin.FromTreeAttributes(received, _world.ClientApi.World);
    return Seen(d);
  }

  private static int Differing(MeshData a, MeshData b) =>
    Enumerable
      .Range(0, a.VerticesCount)
      .Count(i =>
        a.Uv[i * 2] != b.Uv[i * 2] || a.Uv[i * 2 + 1] != b.Uv[i * 2 + 1]
      );

  // Fails when the cutter's hide on an empty slot is removed (mutant: hideElements returns null).
  [Fact]
  public void An_empty_tool_slot_draws_no_cutter() {
    Drawing d = Stood(null);
    MeshData empty = Rebuilt(d);

    MeshData steel = Fitted(d, Cutter("steel"));

    Assert.Equal(CutterVertices, steel.VerticesCount - empty.VerticesCount);
  }

  // Fails when a client's lathe starts its feed clip elsewhere than the frame the server synced (mutant: Shown
  // ignores _syncedShown).
  [Fact]
  public void A_loaded_drawing_starts_at_the_synced_frame() {
    Drawing d = Stood(Cutter("steel"), mounted: true, frame: 8f);

    var lathe = (BlockEntityLathe)d.Twin.Twin;
    Assert.Equal(RodClip, lathe.ShownClip);
    Assert.Equal(8f, lathe.Frame, 3);
  }

  // Fails when a changed cutter starts the drawn clip over from the synced frame (mutant: FromTreeAttributes clears
  // _active before Apply).
  [Fact]
  public void A_changed_cutter_keeps_the_drawn_frame() {
    Drawing d = Stood(Cutter("steel"), mounted: true, frame: 8f);

    Fitted(d, Cutter("iron"), 12f);

    var lathe = (BlockEntityLathe)d.Twin.Twin;
    Assert.Equal(RodClip, lathe.ShownClip);
    Assert.Equal(8f, lathe.Frame, 3);
  }

  // Fails when a cutter taken out stays drawn (mutant: FromTreeAttributes skips the rebuild on a changed cutter).
  [Fact]
  public void Taking_the_cutter_out_removes_it_from_the_drawing() {
    Drawing d = Stood(Cutter("steel"));
    MeshData fitted = Rebuilt(d);

    MeshData taken = Fitted(d, null);

    Assert.Equal(CutterVertices, fitted.VerticesCount - taken.VerticesCount);
  }

  // Fails when the cutter takes no texture of its metal (mutant: Textures dropped from the lathe's MotionSetup).
  [Fact]
  public void An_iron_cutter_is_drawn_in_another_texture_than_a_steel_one() {
    Drawing d = Stood(Cutter("steel"));
    MeshData steel = Rebuilt(d);

    MeshData iron = Fitted(d, Cutter("iron"));

    Assert.Equal(steel.VerticesCount, iron.VerticesCount);
    Assert.Equal(CutterVertices, Differing(steel, iron));
  }

  // Fails when a tool of no known metal draws in another metal (mutant: CutterMetal returns the variant unchecked).
  [Fact]
  public void A_tool_of_no_known_metal_is_drawn_as_steel() {
    Drawing d = Stood(Cutter("steel"));
    MeshData steel = Rebuilt(d);

    Fitted(d, Cutter("bismuth"));
    MeshData other = Rebuilt(d);

    Assert.Equal(0, Differing(steel, other));
    Assert.Equal("steel", d.Stand.Lathe.CutterMetal);
  }

  // Fails when the texture source passes the cutter's code through (mutant: the source answers the code it is asked).
  [Fact]
  public void The_texture_source_answers_the_cutter_code_with_its_metal_and_passes_others() {
    var inner = Substitute.For<ITexPositionSource>();
    var iron = new TextureAtlasPosition();
    var cast = new TextureAtlasPosition();
    inner["iron"].Returns(iron);
    inner["cast-iron1"].Returns(cast);

    var source = new CutterTextureSource(inner, "iron");

    Assert.Same(iron, source["steel"]);
    Assert.Same(cast, source["cast-iron1"]);
  }
}
