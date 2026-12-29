using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Forming.Items;

/// <summary>
/// Stock a fastener bench takes a piece at a time from a held stack, not drawn in the hand while the local player
/// feeds it. A piece given back carries the strokes it has had: the info shows them and it is drawn shortened by
/// their share.
/// </summary>
[ItemRegister]
public class ItemBenchStock : Item, IContainedMeshSource {
  private readonly Dictionary<int, MultiTextureMeshRef> _meshes = [];
  private readonly Dictionary<int, TongPose?> _poses = [];

  /// <summary>The share of its length a piece keeps after <paramref name="done"/> of <paramref name="strokes"/>
  /// strokes; a piece is never drawn shorter than one stroke's share.</summary>
  /// <param name="done">Strokes worked, 0 or more.</param>
  /// <param name="strokes">Strokes the piece takes, 0 for stock no bench takes.</param>
  /// <returns>1 for no strokes done or an item no bench takes, else (strokes - done) / strokes, at least 1 / strokes.</returns>
  public static float LengthKept(int done, int strokes) =>
    done <= 0 || strokes <= 0
      ? 1f
      : (strokes - Math.Min(done, strokes - 1)) / (float)strokes;

  /// <summary>A copy of <paramref name="mesh"/> with its longest axis scaled about the middle of its extent.</summary>
  /// <param name="mesh">The item's whole mesh, in block units; left as it is.</param>
  /// <param name="kept">The share of the length to keep, above 0.</param>
  /// <returns>The shortened copy.</returns>
  public static MeshData Shortened(MeshData mesh, float kept) {
    float[] lo = [float.MaxValue, float.MaxValue, float.MaxValue];
    float[] hi = [float.MinValue, float.MinValue, float.MinValue];
    for (int i = 0; i < mesh.VerticesCount; i++)
      for (int a = 0; a < 3; a++) {
        lo[a] = Math.Min(lo[a], mesh.xyz[i * 3 + a]);
        hi[a] = Math.Max(hi[a], mesh.xyz[i * 3 + a]);
      }

    int longest = 0;
    for (int a = 1; a < 3; a++)
      if (hi[a] - lo[a] > hi[longest] - lo[longest])
        longest = a;

    float[] scale = [1f, 1f, 1f];
    scale[longest] = kept;
    MeshData copy = mesh.Clone();
    copy.Scale(
      new Vec3f(
        (lo[0] + hi[0]) / 2f,
        (lo[1] + hi[1]) / 2f,
        (lo[2] + hi[2]) / 2f
      ),
      scale[0],
      scale[1],
      scale[2]
    );
    return copy;
  }

  /// <summary>The piece at the length its strokes leave, on the block atlas, for vanilla's ground storage and the
  /// other displays that hold a stack.</summary>
  public MeshData GenMesh(
    ItemSlot slot,
    ITextureAtlasAPI targetAtlas,
    BlockPos atBlockPos
  ) {
    if (api is not ICoreClientAPI capi)
      return new MeshData();
    MeshData? whole = ExChunkMesh.OfItem(capi, capi.Tesselator, this);
    if (whole == null)
      return new MeshData();
    float kept = LengthKept(StrokesDone(slot.Itemstack), StrokesOf());
    return kept < 1f ? Shortened(whole, kept) : whole;
  }

  /// <summary>A part-worked piece is no recipe's input.</summary>
  public override bool MatchesForCrafting(
    ItemStack inputStack,
    IRecipeBase recipe,
    IRecipeIngredient ingredient
  ) =>
    base.MatchesForCrafting(inputStack, recipe, ingredient)
    && (
      api is null
      || BlockEntityFastenerBench.PartWorkedBench(inputStack) is null
    );

  /// <inheritdoc/>
  public string GetMeshCacheKey(ItemSlot slot) =>
    $"{Code}|{StrokesDone(slot.Itemstack)}";

  private static int StrokesDone(ItemStack stack) =>
    stack.Attributes?.GetInt(BlockEntityFastenerBench.StrokesDoneKey) ?? 0;

  private int StrokesOf() => BenchDieItemDefinitions.StrokesOf(Code.Path);

  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    int done = StrokesDone(itemstack);
    int strokes = StrokesOf();
    TongPose? pose = null;
    if (LengthKept(done, strokes) < 1f) {
      if (!_meshes.TryGetValue(done, out MultiTextureMeshRef? mesh)) {
        capi.Tesselator.TesselateItem(this, out MeshData? whole);
        if (whole != null) {
          MeshData drawn = Shortened(whole, LengthKept(done, strokes));
          _meshes[done] = mesh = capi.Render.UploadMultiTextureMesh(drawn);
          _poses[done] = TongViews.PoseOf(drawn);
        }
      }
      if (mesh != null) {
        renderinfo.ModelRef = mesh;
        pose = _poses.GetValueOrDefault(done);
      }
    }
    TongViews.Hold(this, pose);
    HeldFeed.Blank(target, Environment.TickCount64, renderinfo);
  }

  public override void OnUnloaded(ICoreAPI api) {
    foreach (MultiTextureMeshRef mesh in _meshes.Values)
      mesh.Dispose();
    _meshes.Clear();
    _poses.Clear();
    base.OnUnloaded(api);
  }
}
