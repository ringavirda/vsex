using System;
using System.Collections.Generic;
using HarmonyLib;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Patches;

/// <summary>Harmony postfix on the vanilla forge's <c>ForgeContentsRenderer.RegenMesh</c>: a stock piece in the forge is
/// drawn at its stage from <see cref="ItemStockPiece.MeshFor"/>, the mesh every other place that shows the piece uses,
/// through the item's <c>inForgeTransform</c> and the forge's turn as vanilla draws a forgable. A pile of equal pieces
/// is drawn as one mesh per piece laid out by <see cref="ForgePile.Offset"/> and turned a little as by hand (<see cref="HandLaid"/>).</summary>
[HarmonyPatch]
public static class ForgeStagePatch {
  /// <summary>The mesh of <paramref name="stack"/> as the forge draws it, or null when vanilla's own mesh stands: the
  /// stack is neither stock nor a pile of a forgable item, or its mesh cannot be built.</summary>
  /// <param name="capi">The client.</param>
  /// <param name="stack">What lies in the forge.</param>
  /// <param name="rotationRad">The forge's turn, in radians per axis, about the cell's centre.</param>
  /// <param name="pos">The forge's block, which seeds how each piece of a pile lies by hand.</param>
  public static MeshData? StageMesh(
    ICoreClientAPI capi,
    ItemStack? stack,
    Vec3f rotationRad,
    BlockPos? pos = null
  ) {
    List<MeshData>? pieces = LaidPieces(capi, stack, pos);
    if (pieces == null)
      return null;
    MeshData mesh = pieces[0].Clone();
    mesh.Clear();
    foreach (MeshData laid in pieces)
      mesh.AddMeshData(laid);
    mesh.Rotate(
      new Vec3f(0.5f, 0f, 0.5f),
      rotationRad.X,
      rotationRad.Y,
      rotationRad.Z
    );
    return mesh;
  }

  /// <summary>The meshes of the pieces of <paramref name="stack"/> as they lie on the forge's floor before the forge's
  /// own turn: one per piece of a pile, each turned a quarter about its own centre when it is drawn longer along z
  /// than along x, so that its length lies along x as <see cref="ForgePile.Offset"/> lays it.</summary>
  /// <param name="capi">The client.</param>
  /// <param name="stack">What lies in the forge.</param>
  /// <param name="pos">The forge's block, which seeds how each piece of a pile lies by hand.</param>
  /// <returns>One mesh per piece, or null under the conditions <see cref="StageMesh"/> returns null for.</returns>
  internal static List<MeshData>? LaidPieces(
    ICoreClientAPI capi,
    ItemStack? stack,
    BlockPos? pos
  ) {
    if (stack?.Collectible is not { } collectible)
      return null;
    ForgePile.Size? size = ForgePile.SizeOf(stack);
    MeshData? single;
    if (
      stack.Item is ItemStockPiece item
      && WorkPiece.FromStack(stack) is { } piece
    )
      single = item.MeshFor(capi, piece);
    else if (stack.Item != null && ForgePile.Piles(stack)) {
      capi.Tesselator.TesselateItem(stack.Item, out single);
    } else
      return null;
    if (single == null)
      return null;

    ModelTransform? tf = collectible.Attributes?[
      "inForgeTransform"
    ].AsObject<ModelTransform>();
    tf?.EnsureDefaultValues();
    if (tf != null)
      single.ModelTransform(tf);

    bool pile = ForgePile.Piles(stack);
    if (pile)
      LengthwiseOnX(single);
    int count = pile ? stack.StackSize : 1;
    (float gapX, float gapZ) = pile
      ? ForgePile.Gap(stack, size!.Value)
      : (0f, 0f);
    float scale = tf?.ScaleXYZ.X ?? 1f;
    var laidPieces = new List<MeshData>(count);
    for (int i = 0; i < count; i++) {
      (float x, float y, float z) = pile
        ? ForgePile.Offset(i, size!.Value)
        : (0f, 0f, 0f);
      if (pile) {
        x *= 1f + gapX / size!.Value.Length;
        z *= 1f + gapZ / size!.Value.Width;
      }
      MeshData laid = single.Clone();
      HandLaid.Pose hand = pile ? HandLaid.Of(i, pos) : HandLaid.Of(0, pos);
      float cx = (x + hand.X) * scale / 16f;
      float cz = (z + hand.Z) * scale / 16f;
      laid.Translate(cx, y * scale / 16f, cz);
      laid.Rotate(
        new Vec3f(0.5f + cx, 0f, 0.5f + cz),
        0f,
        hand.YawDegrees * GameMath.DEG2RAD,
        0f
      );
      laidPieces.Add(laid);
    }
    return laidPieces;
  }

  // The mesh's own extent decides, so any shape the forge takes lies right whichever way it was drawn.
  private static void LengthwiseOnX(MeshData mesh) {
    float minX = float.MaxValue,
      maxX = float.MinValue,
      minZ = float.MaxValue,
      maxZ = float.MinValue;
    for (int v = 0; v < mesh.VerticesCount; v++) {
      float x = mesh.xyz[v * 3];
      float z = mesh.xyz[v * 3 + 2];
      minX = Math.Min(minX, x);
      maxX = Math.Max(maxX, x);
      minZ = Math.Min(minZ, z);
      maxZ = Math.Max(maxZ, z);
    }
    if (maxZ - minZ <= maxX - minX)
      return;
    mesh.Rotate(
      new Vec3f((minX + maxX) / 2f, 0f, (minZ + maxZ) / 2f),
      0f,
      GameMath.PIHALF,
      0f
    );
  }

  [HarmonyPostfix]
  [HarmonyPatch(
    typeof(ForgeContentsRenderer),
    nameof(ForgeContentsRenderer.RegenMesh)
  )]
  public static void Postfix(
    ICoreClientAPI ___capi,
    ItemStack ___stack,
    Vec3f ___rotationRad,
    BlockPos ___pos,
    ref MultiTextureMeshRef ___workItemMeshRef
  ) {
    if (StageMesh(___capi, ___stack, ___rotationRad, ___pos) is not { } mesh)
      return;
    ___workItemMeshRef?.Dispose();
    ___workItemMeshRef = ___capi.Render.UploadMultiTextureMesh(mesh);
  }
}
