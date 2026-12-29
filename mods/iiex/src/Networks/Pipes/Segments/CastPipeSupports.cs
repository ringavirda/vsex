using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Pipes.Segments;

/// <summary>One support a cast or riveted pipe cell draws.</summary>
/// <param name="Shape">The shape under <c>pipe/cast</c> (<c>pipe/riveted</c> for a riveted straight), drawn in the frame of the straight at <c>ns</c> or the bend at <c>nw</c>.</param>
/// <param name="ExtraRotateY">Degrees the shape is turned about y in that frame before the block's own rotation.</param>
/// <param name="Face">The face of the cell the support stands against, in the world.</param>
/// <param name="Rotation">Degrees about x, y and z the shape is turned in the game's order, replacing the block's own rotation and <paramref name="ExtraRotateY"/>; null to turn it with the block.</param>
internal readonly record struct PipeSupport(
  string Shape,
  int ExtraRotateY,
  BlockFacing Face,
  (int X, int Y, int Z)? Rotation = null
);

/// <summary>The supports a cast straight or bend, or a riveted straight, draws against a solid neighbour it does not pass through: a hanger under a solid block above, a roller chair on a solid block below and a wall bracket beside a solid wall, each drawn in the frame of the block's shape and turned with it. The vertical straight draws a bracket at each wall, turned about the wall's normal. The tee, the cross, the corner, the junction box and the riveted bends draw none.</summary>
internal static class CastPipeSupports {
  private static readonly PipeSupport[] StraightFrame =
  [
    new("supporthanger", 0, BlockFacing.UP),
    new("supportrollers", 0, BlockFacing.DOWN),
    new("supportbracket", 0, BlockFacing.WEST),
    new("supportbracket", 180, BlockFacing.EAST),
  ];

  private static readonly PipeSupport[] BendFrame =
  [
    new("bendsupporthanger", 0, BlockFacing.UP),
    new("bendsupportrollers", 0, BlockFacing.DOWN),
    new("bendsupportbracketeast", 0, BlockFacing.EAST),
    new("bendsupportbracketsouth", 0, BlockFacing.SOUTH),
  ];

  private static readonly PipeSupport[] UpDownFrame =
  [
    new("supportbracket", 0, BlockFacing.NORTH, (90, 0, 90)),
    new("supportbracket", 0, BlockFacing.EAST, (90, 0, 180)),
    new("supportbracket", 0, BlockFacing.SOUTH, (90, 0, 270)),
    new("supportbracket", 0, BlockFacing.WEST, (90, 0, 0)),
  ];

  /// <summary>The supports <paramref name="block"/> offers at solid faces, in the order of its frame.</summary>
  /// <param name="block">A pipe block; any block that is not a cast straight or bend or a riveted straight offers none.</param>
  /// <param name="solidToward">Whether the neighbour across a world face is solid on the side toward the cell.</param>
  /// <returns>One entry per frame face whose world face is solid, its <see cref="PipeSupport.Face"/> the world face.</returns>
  public static IReadOnlyList<PipeSupport> For(
    Block block,
    System.Func<BlockFacing, bool> solidToward
  ) {
    string tier = block.Variant["tier"];
    bool cast = tier == "cast";
    if (!cast && tier != "riveted")
      return [];
    bool vertical = block.Variant["orientation"] == "ud";
    PipeSupport[] frame = block.Variant["type"] switch {
      "straight" when vertical => UpDownFrame,
      "straight" => StraightFrame,
      "bend" when cast => BendFrame,
      _ => [],
    };
    var drawn = new List<PipeSupport>();
    foreach (PipeSupport support in frame) {
      BlockFacing face =
        support.Rotation == null
          ? Turn(support.Face, block.Shape)
          : support.Face;
      if (solidToward(face))
        drawn.Add(support with { Face = face });
    }
    return drawn;
  }

  /// <summary>The one support <paramref name="block"/> draws, by priority: a wall bracket (the first of north, east, south, west), else the roller chair, else the hanger.</summary>
  /// <param name="block">A pipe block, as for <see cref="For"/>.</param>
  /// <param name="solidToward">Whether the neighbour across a world face is solid on the side toward the cell.</param>
  /// <returns>The pick, or null when no face the block stands against is solid.</returns>
  public static PipeSupport? Pick(
    Block block,
    System.Func<BlockFacing, bool> solidToward
  ) {
    PipeSupport? best = null;
    int rank = int.MaxValue;
    foreach (PipeSupport support in For(block, solidToward)) {
      int r = Priority(support.Face);
      if (r < rank) {
        best = support;
        rank = r;
      }
    }
    return best;
  }

  private static int Priority(BlockFacing face) =>
    face == BlockFacing.NORTH ? 0
    : face == BlockFacing.EAST ? 1
    : face == BlockFacing.SOUTH ? 2
    : face == BlockFacing.WEST ? 3
    : face == BlockFacing.DOWN ? 4
    : 5;

  /// <summary>The meshes of the support <paramref name="block"/> draws at <paramref name="pos"/>: its pick within the whole run it belongs to, none when the run is carried there already.</summary>
  public static IEnumerable<MeshData> Meshes(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    Block block,
    IBlockAccessor accessor,
    BlockPos pos
  ) {
    PipeRun? run = CastPipeRuns.Picks(
      accessor.GetBlock,
      pos,
      (at, face) => FillerFaces.Passes(accessor, at, face)
    );
    if (run == null)
      yield break;
    CastPipeRuns.Announce(capi, run, pos);
    foreach (PipeRunCell cell in run.Cells) {
      if (!cell.Pos.Equals(pos) || cell.Pick is not { } support)
        continue;
      MeshData? mesh = ExMeshCache.GetOrCreate(
        capi,
        block,
        $"support|{support.Shape}|{support.ExtraRotateY}|{support.Rotation}",
        () => Build(capi, tesselator, block, support)
      );
      if (mesh != null)
        yield return mesh;
    }
  }

  private static MeshData? Build(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    Block block,
    PipeSupport support
  ) {
    var loc = new AssetLocation(
      block.Code.Domain,
      $"shapes/pipe/{block.Variant["tier"]}/{support.Shape}.json"
    );
    if (ExMeshCache.LoadShape(capi, loc) is not { } shape)
      return null;
    tesselator.TesselateShape(
      block,
      shape,
      out MeshData mesh,
      support.Rotation is { } r
        ? new Vec3f(r.X, r.Y, r.Z)
        : new Vec3f(
          block.Shape.rotateX,
          block.Shape.rotateY + support.ExtraRotateY,
          block.Shape.rotateZ
        )
    );
    return mesh;
  }

  /// <summary>The world face a face of the shape's frame lands on once the shape is turned about z, then y, then x, as the game turns a block shape.</summary>
  internal static BlockFacing Turn(BlockFacing face, CompositeShape shape) =>
    Turn(face, shape.rotateX, shape.rotateY, shape.rotateZ);

  /// <summary>The world face a face of the shape's frame lands on once the shape is turned by the given degrees about z, then y, then x.</summary>
  internal static BlockFacing Turn(
    BlockFacing face,
    float rotateX,
    float rotateY,
    float rotateZ
  ) {
    Vec3i v = face.Normali.Clone();
    v = Rotate(v, rotateZ, 2);
    v = Rotate(v, rotateY, 1);
    v = Rotate(v, rotateX, 0);
    return BlockFacing.FromNormal(v)!;
  }

  private static Vec3i Rotate(Vec3i v, float degrees, int axis) {
    int steps = (((int)Math.Round(degrees / 90f) % 4) + 4) % 4;
    for (int i = 0; i < steps; i++)
      v = axis switch {
        0 => new Vec3i(v.X, -v.Z, v.Y),
        1 => new Vec3i(v.Z, v.Y, -v.X),
        _ => new Vec3i(-v.Y, v.X, v.Z),
      };
    return v;
  }
}
