using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Patches.Anvil;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The mesh of a laid ball, as the anvil, the forge and the hand draw it.</summary>
[Collection(HarmonyCollection.Name)]
public class ShingleSlagTextureTests {
  private const float MetalU = 0.25f;
  private const float SlagU = 0.5f;

  // Fails when a laid ball's slag voxels are drawn in the metal's texture.
  [Fact]
  public void A_laid_balls_slag_voxels_take_the_blooms_slag_texture() {
    using var patches = new HarmonyFixture(
      "iiex",
      typeof(ShingleSlagTexturePatch).Assembly
    );
    IWorldAccessor world = SharedIiex.Get().Api.World;
    var capi = Substitute.For<ICoreClientAPI>();
    var bloom = world.GetItem(new AssetLocation("game:ironbloom"));
    capi.World.GetItem(new AssetLocation("game:ironbloom")).Returns(bloom);
    var anvil = new Block();
    var ingotPile = new Block();
    capi.World.GetBlock(new AssetLocation("anvil-copper")).Returns(anvil);
    capi.World.GetBlock(new AssetLocation("ingotpile")).Returns(ingotPile);
    capi.BlockTextureAtlas.Size.Returns(new Size2i(1024, 1024));
    capi.BlockTextureAtlas.GetPosition(ingotPile, "iron")
      .Returns(new TextureAtlasPosition { x1 = MetalU });
    capi.BlockTextureAtlas.GetPosition(anvil, "ironbloom")
      .Returns(new TextureAtlasPosition { x1 = SlagU });
    var voxels = new byte[16, 6, 16];
    Shingling.LayBall(voxels, new Random(1));

    MeshData mesh = ItemWorkItem.GenMesh(
      capi,
      new ItemStack(world.GetItem(new AssetLocation(Shingling.WorkItemCode))),
      voxels
    );

    // Voxels are meshed in x, y, z order, 24 vertices each.
    byte[] laid = voxels.Cast<byte>().Where(v => v != 0).ToArray();
    Assert.Contains((byte)EnumVoxelMaterial.Slag, laid);
    Assert.Equal(laid.Length * 24, mesh.VerticesCount);
    for (int i = 0; i < mesh.VerticesCount; i++) {
      float u = laid[i / 24] == (byte)EnumVoxelMaterial.Slag ? SlagU : MetalU;
      Assert.InRange(mesh.Uv[2 * i], u, u + 0.1f);
    }
  }
}
