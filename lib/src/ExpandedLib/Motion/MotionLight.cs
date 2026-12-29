using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Motion;

/// <summary>The light on one thing that moves, read where it stands and read again only when it has changed cell or
/// the light there has changed. Main thread only.</summary>
/// <param name="view">The client's view.</param>
/// <param name="footprint">The cells of the machine the thing belongs to, stood in for a cell that lets no light in;
/// may be empty.</param>
public sealed class MotionLight(
  MotionView view,
  IReadOnlyList<BlockPos> footprint
) {
  // The brightest light a cell holds: a block that takes this much away is dark inside.
  private const int FullLight = 32;

  private readonly BlockPos _cell = new(0, 0, 0, 0);
  private readonly BlockPos _asked = new(0, 0, 0, 0);
  private BlockPos? _read;
  private int _stamp;
  private int? _packed;
  private Vec4f _light = new();

  /// <summary>The light at <paramref name="point"/>. When the cell there is opaque it is the light of the nearest
  /// cell of the footprint that is not; when all are, the dark cell's own.</summary>
  /// <param name="point">World blocks, the height counted through the dimensions.</param>
  /// <returns>Block light in rgb and sun light in a, as the game's shaders take it. Shared: not to be
  /// changed.</returns>
  public Vec4f At(Vec3d point) => At(point.X, point.Y, point.Z);

  // Allocates nothing of its own.
  internal Vec4f At(double x, double y, double z) {
    int height = (int)Math.Floor(y);
    _cell.Set(
      (int)Math.Floor(x),
      height % BlockPos.DimensionBoundary,
      (int)Math.Floor(z)
    );
    _cell.dimension = height / BlockPos.DimensionBoundary;
    if (
      _read == null
      || !_cell.Equals(_asked)
      || _stamp != Stamp(_asked, _read)
    ) {
      _asked.Set(_cell.X, _cell.Y, _cell.Z);
      _asked.dimension = _cell.dimension;
      _read = Lit(_asked, x, y, z);
      _stamp = Stamp(_asked, _read);
    }
    // The game relights on a thread of its own and raises no event for it.
    int packed = view.Blocks.GetLightRGBsAsInt(
      _read.X,
      _read.InternalY,
      _read.Z
    );
    if (packed != _packed) {
      _packed = packed;
      _light = view.Blocks.GetLightRGBs(_read.X, _read.InternalY, _read.Z);
    }
    return _light;
  }

  private int Stamp(BlockPos cell, BlockPos lit) =>
    view.LightStamp(cell) + view.LightStamp(lit);

  private BlockPos Lit(BlockPos cell, double x, double y, double z) {
    if (!Opaque(cell))
      return cell;
    BlockPos lit = cell;
    double nearest = double.MaxValue;
    for (int i = 0; i < footprint.Count; i++) {
      BlockPos candidate = footprint[i];
      double dx = x - (candidate.X + 0.5);
      double dy = y - (candidate.InternalY + 0.5);
      double dz = z - (candidate.Z + 0.5);
      double distance = dx * dx + dy * dy + dz * dz;
      if (distance >= nearest || Opaque(candidate))
        continue;
      nearest = distance;
      lit = candidate;
    }
    return lit;
  }

  private bool Opaque(BlockPos cell) =>
    view.Blocks.GetBlock(cell).GetLightAbsorption(view.Blocks, cell)
    >= FullLight;
}
