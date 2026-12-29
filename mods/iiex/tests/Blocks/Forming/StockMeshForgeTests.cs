using System;
using HarmonyLib;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using IronIndustryExpanded.Patches;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The vanilla forge draws a stock piece at its stage, from the mesh the piece draws everywhere else.</summary>
[Collection(HarmonyCollection.Name)]
public class StockMeshForgeTests {
  internal static ItemStack Stock(WorkPiece piece) {
    var item = new ItemStockPiece {
      Code = new AssetLocation("iiex:stock-bloom"),
      ItemId = 1,
      Attributes = new JsonObject(JToken.Parse("""{ "stockForm": "bloom" }""")),
    };
    var stack = new ItemStack(item);
    piece.ToStack(stack);
    return stack;
  }

  internal static MeshData Base() {
    float[] xyz = new float[24];
    int n = 0;
    foreach (float x in new[] { 0.25f, 0.75f })
      foreach (float y in new[] { 0f, 0.5f })
        foreach (float z in new[] { 0f, 1f }) {
          xyz[n++] = x;
          xyz[n++] = y;
          xyz[n++] = z;
        }
    return new MeshData(8, 0) { xyz = xyz, VerticesCount = 8 };
  }

  // Fails when the postfix is skipped: the forge keeps its own ref and the stage never reaches the upload.
  [Fact]
  public void Forge_draws_the_stage() {
    var piece = new WorkPiece(Tests.Stock.Bloom, 1.75f, 1.5f, "flatwide");
    var capi = Substitute.For<ICoreClientAPI>();
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator
      .When(t => t.TesselateItem(Arg.Any<Item>(), out MeshData _))
      .Do(ci => ci[1] = Base());
    capi.Tesselator.Returns(tesselator);
    MeshData? uploaded = null;
    var ours = new MultiTextureMeshRef([], []);
    capi.Render.UploadMultiTextureMesh(Arg.Do<MeshData>(m => uploaded = m))
      .Returns(ours);
    MultiTextureMeshRef vanilla = new([], []);

    ForgeStagePatch.Postfix(
      capi,
      Stock(piece),
      new Vec3f(0f, 0f, 0f),
      new BlockPos(0, 0, 0),
      ref vanilla
    );

    Assert.Same(ours, vanilla);
    Assert.NotNull(uploaded);
    float dx = uploaded!.xyz[4 * 3] - uploaded.xyz[0];
    float dz = uploaded.xyz[4 * 3 + 2] - uploaded.xyz[2];
    Assert.Equal(
      0.5f * StockMesh.ScaleOf(piece).X,
      MathF.Sqrt(dx * dx + dz * dz),
      3
    );
    dx = uploaded.xyz[3] - uploaded.xyz[0];
    dz = uploaded.xyz[5] - uploaded.xyz[2];
    Assert.Equal(StockMesh.ScaleOf(piece).Z, MathF.Sqrt(dx * dx + dz * dz), 3);
  }

  [Fact]
  public void The_postfix_is_patched_onto_the_forge_renderer() {
    var harmony = new Harmony("iiextest.forgestage");
    try {
      harmony.CreateClassProcessor(typeof(ForgeStagePatch)).Patch();
      var original = AccessTools.Method(
        typeof(ForgeContentsRenderer),
        nameof(ForgeContentsRenderer.RegenMesh)
      );

      Assert.Contains(
        Harmony.GetPatchInfo(original).Postfixes,
        p => p.PatchMethod.DeclaringType == typeof(ForgeStagePatch)
      );
    } finally {
      harmony.UnpatchAll(harmony.Id);
    }
  }

  [Fact]
  public void A_stack_that_is_not_stock_is_left_to_vanilla() {
    var capi = Substitute.For<ICoreClientAPI>();
    var item = new Item {
      Code = new AssetLocation("game:ingot-iron"),
      ItemId = 2,
    };

    Assert.Null(
      ForgeStagePatch.StageMesh(capi, new ItemStack(item), new Vec3f())
    );
  }
}
