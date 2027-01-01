using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>A register of cells that hearth parts claim, one a game side, by world position and dimension. A claim
/// or a release writes that hearth's cells only, one after another under a lock; <see cref="At"/> takes no lock and
/// is safe on the tesselation thread.</summary>
/// <typeparam name="T">What a claim says of a cell.</typeparam>
internal sealed class HearthClaims<T> {
  private readonly object _gate = new();

  private readonly Dictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    Vec3i[]
  > _hearths = [];

  private readonly ConcurrentDictionary<
    (EnumAppSide Side, int X, int Y, int Z),
    ((EnumAppSide Side, int X, int Y, int Z) Hearth, T Value)[]
  > _cells = [];

  /// <summary>Claims <paramref name="cells"/> for the hearth part at <paramref name="hearth"/>, replacing that
  /// hearth's earlier claim. A cell in both claims is never seen unclaimed.</summary>
  /// <param name="cells">Offsets from <paramref name="hearth"/> in the world's directions, each once.</param>
  public void Claim(
    EnumAppSide side,
    BlockPos hearth,
    IEnumerable<(Vec3i At, T Value)> cells
  ) {
    (Vec3i At, T Value)[] claimed = [.. cells];
    var key = Key(side, hearth);
    lock (_gate) {
      foreach ((Vec3i at, T value) in claimed) {
        var cell = Cell(key, at);
        _cells[cell] = [.. Others(cell, key), (key, value)];
      }
      if (_hearths.TryGetValue(key, out Vec3i[]? before))
        foreach (Vec3i at in before.Except(claimed.Select(c => c.At)))
          Drop(key, at);
      _hearths[key] = [.. claimed.Select(c => c.At)];
    }
  }

  /// <summary>Lets go of the cells claimed by the hearth part at <paramref name="hearth"/>.</summary>
  /// <returns>The offsets it held; empty for a hearth that claimed none.</returns>
  public IReadOnlyList<Vec3i> Release(EnumAppSide side, BlockPos hearth) {
    lock (_gate)
      return Release(Key(side, hearth));
  }

  /// <summary>Drops every claim of <paramref name="side"/>.</summary>
  public void Clear(EnumAppSide side) {
    lock (_gate)
      foreach (var key in _hearths.Keys.Where(k => k.Side == side).ToList())
        Release(key);
  }

  /// <summary>What each hearth that claims <paramref name="pos"/> says of it; empty where none does.</summary>
  public IEnumerable<T> At(EnumAppSide side, BlockPos pos) =>
    _cells.TryGetValue(Key(side, pos), out var claims)
      ? claims.Select(c => c.Value)
      : [];

  private Vec3i[] Release((EnumAppSide Side, int X, int Y, int Z) key) {
    if (!_hearths.Remove(key, out Vec3i[]? held))
      return [];
    foreach (Vec3i at in held)
      Drop(key, at);
    return held;
  }

  private void Drop((EnumAppSide Side, int X, int Y, int Z) hearth, Vec3i at) {
    var cell = Cell(hearth, at);
    var left = Others(cell, hearth).ToArray();
    if (left.Length > 0)
      _cells[cell] = left;
    else
      _cells.TryRemove(cell, out _);
  }

  private IEnumerable<(
    (EnumAppSide Side, int X, int Y, int Z) Hearth,
    T Value
  )> Others(
    (EnumAppSide Side, int X, int Y, int Z) cell,
    (EnumAppSide Side, int X, int Y, int Z) hearth
  ) =>
    _cells.TryGetValue(cell, out var claims)
      ? claims.Where(c => c.Hearth != hearth)
      : [];

  private static (EnumAppSide Side, int X, int Y, int Z) Cell(
    (EnumAppSide Side, int X, int Y, int Z) hearth,
    Vec3i at
  ) => (hearth.Side, hearth.X + at.X, hearth.Y + at.Y, hearth.Z + at.Z);

  private static (EnumAppSide Side, int X, int Y, int Z) Key(
    EnumAppSide side,
    BlockPos pos
  ) => (side, pos.X, pos.InternalY, pos.Z);
}
