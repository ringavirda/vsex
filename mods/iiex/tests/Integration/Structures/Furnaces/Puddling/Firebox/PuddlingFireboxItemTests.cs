using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling firebox as an item: its stack is drawn in the common brick it names, and the client drops
/// those meshes when it unloads the block.</summary>
[Collection(IiexWorldCollection.Name)]
public class PuddlingFireboxItemTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private Block Firebox =>
    _world.World.GetBlock(new AssetLocation("iiex:furnace-puddlingfirebox-n"));

  // Fails when two kinds share one mesh, a kind is tesselated again on every draw, a stack naming none is not drawn
  // as tier 1, or the mesh is drawn in another kind than its stack's.
  [Fact]
  public void A_firebox_item_is_drawn_once_per_kind() {
    ICoreClientAPI capi = _world.ClientApi;
    bool tesselates = _world.ClientTesselates;
    capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    ExMeshCache.DisposeGroup(capi, BlockPuddlingFirebox.MeshGroup);
    try {
      _world.ClientTesselates = true;
      Block block = Firebox;
      int before = Uploads(capi).Length;

      void Draw(string? kind) {
        var stack = new ItemStack(block);
        if (kind != null)
          stack.Attributes.SetString(PartBrick.Key, kind);
        var info = new ItemRenderInfo();
        block.OnBeforeRender(capi, stack, EnumItemRenderTarget.Gui, ref info);
      }

      Draw(null);
      Draw(PartBrick.Default);
      Draw("game:burnedbrick-brown");
      Draw("game:burnedbrick-red");
      Draw("game:burnedbrick-brown");
      MeshData[] meshes = [.. Uploads(capi).Skip(before)];

      Assert.Equal(3, meshes.Length);
      Assert.NotEqual(meshes[0].Uv, meshes[1].Uv);
      Assert.NotEqual(meshes[1].Uv, meshes[2].Uv);
    } finally {
      _world.ClientTesselates = tesselates;
      ExMeshCache.DisposeGroup(capi, BlockPuddlingFirebox.MeshGroup);
    }
  }

  // Fails when the loaded firebox keeps its uploaded meshes after the client unloads it.
  [Fact]
  public void Unloading_disposes_the_uploaded_meshes() {
    ICoreClientAPI capi = _world.ClientApi;
    var held = new MultiTextureMeshRef([], []);
    capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>()).Returns(held);
    ExMeshCache.DisposeGroup(capi, BlockPuddlingFirebox.MeshGroup);
    ExMeshCache.GetOrCreateRef(
      capi,
      BlockPuddlingFirebox.MeshGroup,
      PartBrick.Default,
      () => new MeshData()
    );

    Firebox.OnUnloaded(capi);

    Assert.True(held.Disposed);
  }

  private static MeshData[] Uploads(ICoreClientAPI capi) =>
    [
      .. capi
        .Render.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "UploadMultiTextureMesh")
        .Select(c => (MeshData)c.GetArguments()[0]!),
    ];
}
