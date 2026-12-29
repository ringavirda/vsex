using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Client;
using Vintagestory.API.Client.Tesselation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

public partial class BlockBandedBrick {
  // The kinds that lean, each with the faces its bands are on when drawn on the north.
  private static readonly Dictionary<string, string[]> LeaningKinds = new() {
    [BandedBrick.Face] = ["n"],
    [BandedBrick.Corner] = ["n", "e"],
    [BandedBrick.End] = ["w", "n", "e"],
    [BandedBrick.LinedFace] = ["n"],
  };

  private readonly ConcurrentDictionary<
    (MeshData Source, int Sides),
    MeshData
  > _corners = new();

  private readonly ConcurrentDictionary<
    (MeshData Source, int Course, int Sides),
    MeshData
  > _leaning = new();

  private readonly ConcurrentDictionary<
    (int Course, int Sides),
    Cuboidf[]
  > _leaningBoxes = new();

  /// <summary>Closes the lining at a corner of its course, see <see cref="LiningCornerMesh.Draw"/>, or draws
  /// the ledges of a lined brick, see <see cref="LiningLedgeMesh"/>; then swaps in the leaning mesh, see <see cref="LeaningBrickMesh"/>, for a face, corner, end or lined face
  /// brick whose banded side faces out of a claimed place of <see cref="LeaningWall"/>. A lined face brick with a
  /// block solid towards its banded side takes the mesh of the lined brick, upright.</summary>
  public override void OnJsonTesselation(
    ref MeshData sourceMesh,
    ref int[] lightRgbsByCorner,
    BlockPos pos,
    Block[] chunkExtBlocks,
    int extIndex3d
  ) {
    base.OnJsonTesselation(
      ref sourceMesh,
      ref lightRgbsByCorner,
      pos,
      chunkExtBlocks,
      extIndex3d
    );
    if (!BandedBrick.IsLined(Kind))
      LiningCornerMesh.Draw(
        api,
        Brick,
        ref sourceMesh,
        pos,
        chunkExtBlocks,
        extIndex3d,
        _corners
      );
    bool upright = false;
    if (BandedBrick.IsLined(Kind)) {
      string side = Code.Path.Split('-')[3];
      BlockFacing banded = BlockFacing.FromFirstLetter(side);
      upright =
        Kind == BandedBrick.LinedFace
        && !IsClear(
          chunkExtBlocks[extIndex3d + TileSideEnum.MoveIndex[banded.Index]],
          banded
        );
      if (upright)
        sourceMesh = (
          (ICoreClientAPI)api
        ).TesselatorManager.GetDefaultBlockMesh(LinedOf(side));
      LiningLedgeMesh.Draw(
        api,
        ref sourceMesh,
        BandedBrick.LiningSides(Kind, side),
        chunkExtBlocks,
        extIndex3d,
        _corners
      );
    }
    if (upright || Leaning(EnumAppSide.Client, pos) is not var (course, open))
      return;
    MeshData standing = sourceMesh;
    sourceMesh = _leaning.GetOrAdd(
      (standing, course, open.Sum(f => 1 << f.Index)),
      _ =>
        LeaningBrickMesh.Lean(
          standing,
          open,
          LeaningBrickMesh.FootDepth(course)
        )
    );
    // The course below darkens the foot of a face that stands out over it: light it evenly.
    foreach (BlockFacing face in open)
      LightEvenly(lightRgbsByCorner, face.Index * 4);
  }

  /// <summary>The cell, or, for a brick that <see cref="OnJsonTesselation"/> draws leaning, the cell set in
  /// from each leaning side by the lean at the course's mid height. The register is read for the side of the block's
  /// own api, so a server and a client each answer from their own claims.</summary>
  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    LeaningBoxes(blockAccessor, pos)
    ?? base.GetSelectionBoxes(blockAccessor, pos);

  /// <summary>As <see cref="GetSelectionBoxes"/>.</summary>
  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) =>
    LeaningBoxes(blockAccessor, pos)
    ?? base.GetCollisionBoxes(blockAccessor, pos);

  /// <summary>Leans both meshes of the breaking cracks as the drawn brick leans. A lined face brick drawn upright
  /// takes the lined brick's meshes.</summary>
  public override void GetDecal(
    IWorldAccessor world,
    BlockPos pos,
    ITexPositionSource decalTexSource,
    ref MeshData decalModelData,
    ref MeshData blockModelData
  ) {
    base.GetDecal(
      world,
      pos,
      decalTexSource,
      ref decalModelData,
      ref blockModelData
    );
    if (Upright(world.BlockAccessor, pos) is { } lined) {
      var capi = (ICoreClientAPI)api;
      blockModelData = capi.TesselatorManager.GetDefaultBlockMesh(lined);
      capi.Tesselator.TesselateShape(
        "linedbrickdecal",
        ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(lined)),
        out decalModelData,
        decalTexSource,
        new Vec3f(0, lined.Shape.rotateY, 0)
      );
      return;
    }
    if (Stands(world.BlockAccessor, pos) is not var (course, open))
      return;
    float foot = LeaningBrickMesh.FootDepth(course);
    decalModelData = LeaningBrickMesh.Lean(decalModelData, open, foot);
    blockModelData = LeaningBrickMesh.Lean(blockModelData, open, foot);
  }

  // The lined brick a lined face brick is drawn as for the block solid towards its banded side; else null.
  private Block? Upright(IBlockAccessor blocks, BlockPos pos) {
    if (Kind != BandedBrick.LinedFace)
      return null;
    string side = Code.Path.Split('-')[3];
    BlockFacing banded = BlockFacing.FromFirstLetter(side);
    return IsClear(blocks, pos, banded) ? null : LinedOf(side);
  }

  private Block LinedOf(string side) =>
    api.World.GetBlock(
      new AssetLocation(BandedBrick.Code(BandedBrick.Lined, Brick, side))
    );

  // The course of the leaning place at pos and the sides of this brick that face out of it; null for none.
  private (int Course, BlockFacing[] Open)? Leaning(
    EnumAppSide side,
    BlockPos pos
  ) {
    if (
      LeaningWall.At(side, pos) is not { } place
      || !LeaningKinds.TryGetValue(Kind, out string[]? drawn)
    )
      return null;
    int turn = Array.IndexOf(BandedBrick.Sides, Code.Path.Split('-')[3]);
    BlockFacing[] open =
    [
      .. drawn
        .Select(f =>
          BlockFacing.FromFirstLetter(
            BandedBrick.Sides[(Array.IndexOf(BandedBrick.Sides, f) + turn) % 4]
          )
        )
        .Where(place.Outward.Contains),
    ];
    return open.Length == 0
      ? null
      : (LeaningWall.FirstCourse + place.Course, open);
  }

  // Leaning, less a lined face brick that is drawn upright for the block solid before it.
  private (int Course, BlockFacing[] Open)? Stands(
    IBlockAccessor blocks,
    BlockPos pos
  ) {
    var lean = Leaning(api.Side, pos);
    return
      Kind == BandedBrick.LinedFace
      && lean is var (_, open)
      && !IsClear(blocks, pos, open[0])
      ? null
      : lean;
  }

  private Cuboidf[]? LeaningBoxes(IBlockAccessor blocks, BlockPos pos) {
    if (Stands(blocks, pos) is not var (course, open))
      return null;
    return _leaningBoxes.GetOrAdd(
      (course, open.Sum(f => 1 << f.Index)),
      _ => {
        float depth =
          Math.Max(
            0,
            LeaningBrickMesh.FootDepth(course) + (LeaningBrickMesh.Slope * 8)
          ) / 16f;
        var box = new Cuboidf(0, 0, 0, 1, 1, 1);
        foreach (BlockFacing face in open) {
          box.X1 += face.Normali.X < 0 ? depth : 0;
          box.X2 -= face.Normali.X > 0 ? depth : 0;
          box.Z1 += face.Normali.Z < 0 ? depth : 0;
          box.Z2 -= face.Normali.Z > 0 ? depth : 0;
        }
        return [box];
      }
    );
  }

  private static void LightEvenly(int[] light, int first) {
    int brightest = light[first];
    for (int i = first + 1; i < first + 4; i++)
      if ((uint)light[i] >> 24 > (uint)brightest >> 24)
        brightest = light[i];
    Array.Fill(light, brightest, first, 4);
  }
}
