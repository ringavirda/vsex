using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Heat;

/// <summary>
/// The charge columns of one shaft, a <see cref="ChargeColumn"/> at each structure-local <c>(x, z)</c> that has
/// a chargeable cell, with the count of charging rounds.
/// </summary>
/// <remarks>The host is asked for its cells when the columns are first used, which may be while its tree is read
/// and before it is initialized. Columns are built once, from the first answer that is not empty.</remarks>
public sealed class ChargeShaft {
  private readonly System.Func<IEnumerable<Vec3i>> _chargeableCells;
  private readonly System.Func<int> _unitsPerBlock;
  private readonly System.Func<string?, bool> _isFuel;

  // Each memoised only when non-empty, and assigned whole for readers off the main thread.
  private ReadOnlyDictionary<(int X, int Z), ChargeColumn>? _columns;
  private Dictionary<(int X, int Z), List<Vec3i>>? _cells;

  private int _round;
  private bool _burdenSinceFuel;

  /// <summary>A shaft over the host's cells and rules; all three are asked when needed, not here.</summary>
  /// <param name="chargeableCells">The structure-local cells charge may stand in, in any order; empty while the
  /// host has none. Must not change once it has answered with a cell.</param>
  /// <param name="unitsPerBlock">What one cell holds, in the host's charge units; under 1 counts as 1.</param>
  /// <param name="isFuel">Whether an item code is a fuel. It is asked with null for an empty column.</param>
  public ChargeShaft(
    System.Func<IEnumerable<Vec3i>> chargeableCells,
    System.Func<int> unitsPerBlock,
    System.Func<string?, bool> isFuel
  ) {
    _chargeableCells = chargeableCells;
    _unitsPerBlock = unitsPerBlock;
    _isFuel = isFuel;
  }

  /// <summary>Every column of the shaft, keyed by its structure-local <c>(x, z)</c>; empty while the host has no
  /// chargeable cell.</summary>
  public IReadOnlyDictionary<(int X, int Z), ChargeColumn> Columns {
    get {
      if (_columns is { } built)
        return built;
      Dictionary<(int X, int Z), ChargeColumn>? seen = null;
      foreach (Vec3i cell in _chargeableCells())
        (seen ??= []).TryAdd((cell.X, cell.Z), new ChargeColumn());
      if (seen is null)
        return ReadOnlyDictionary<(int X, int Z), ChargeColumn>.Empty;
      return _columns = new ReadOnlyDictionary<(int X, int Z), ChargeColumn>(
        seen
      );
    }
  }

  /// <summary>The column at structure-local <c>(<paramref name="x"/>, <paramref name="z"/>)</c>, or null.</summary>
  public ChargeColumn? At(int x, int z) => Columns.GetValueOrDefault((x, z));

  /// <summary>The chargeable cells of the column at <c>(<paramref name="x"/>, <paramref name="z"/>)</c>, ordered
  /// bottom-up; empty when it has none. Kept by the shaft: a caller must not change them.</summary>
  public IReadOnlyList<Vec3i> CellsOf(int x, int z) {
    if (_cells is not { } known) {
      Dictionary<(int X, int Z), List<Vec3i>>? built = null;
      foreach (Vec3i cell in _chargeableCells()) {
        built ??= [];
        if (!built.TryGetValue((cell.X, cell.Z), out List<Vec3i>? column))
          built[(cell.X, cell.Z)] = column = [];
        column.Add(cell);
      }
      if (built is null)
        return [];
      foreach (List<Vec3i> column in built.Values)
        column.Sort((a, b) => a.Y.CompareTo(b.Y));
      _cells = known = built;
    }
    return known.TryGetValue((x, z), out List<Vec3i>? cells) ? cells : [];
  }

  /// <summary>Most units the column at <c>(<paramref name="x"/>, <paramref name="z"/>)</c> can hold, or 0.</summary>
  public int Capacity(int x, int z) => CellsOf(x, z).Count * UnitsPerBlock;

  /// <summary>Everything the whole shaft holds, across every column.</summary>
  public int TotalUnits {
    get {
      int total = 0;
      foreach (ChargeColumn column in Columns.Values)
        total += column.TotalUnits;
      return total;
    }
  }

  /// <summary>
  /// The column a fresh load of <paramref name="material"/> should be laid on, and the room left in it. The
  /// column with room whose stock surface (its floor plus units over the units a cell holds) is lowest comes
  /// first, ties broken on ascending <c>(x, z)</c>.
  /// </summary>
  /// <param name="material">Item code of the load about to be laid.</param>
  /// <param name="within">The structure-local <c>(x, z)</c> to take among; null takes every column.</param>
  /// <param name="fuelOnFuel">Whether fuel may also lie on a column topped with fuel.</param>
  /// <param name="room">Units the column still takes; 0 when the result is null.</param>
  /// <returns>The column, or null when none takes the load or <paramref name="material"/> is null or
  /// empty.</returns>
  public ChargeColumn? NextFor(
    string? material,
    IReadOnlySet<(int X, int Z)>? within,
    bool fuelOnFuel,
    out int room
  ) {
    room = 0;
    if (string.IsNullOrEmpty(material))
      return null;

    bool isFuel = _isFuel(material);

    ChargeColumn? best = null;
    (int X, int Z) bestKey = default;
    int bestRoom = 0;
    double bestSurface = 0;

    foreach (var ((x, z), column) in Columns) {
      if (within != null && !within.Contains((x, z)))
        continue;
      int free = Capacity(x, z) - column.TotalUnits;
      if (free <= 0)
        continue;
      // Fuel is refused onto any fuel, not merely onto the same one.
      if (!fuelOnFuel && isFuel && _isFuel(column.TopMaterial))
        continue;

      double surface = SurfaceOf(x, z, column);
      if (
        best == null
        || surface < bestSurface
        || (
          surface == bestSurface
          && (x < bestKey.X || (x == bestKey.X && z < bestKey.Z))
        )
      ) {
        best = column;
        bestKey = (x, z);
        bestSurface = surface;
        bestRoom = free;
      }
    }

    room = bestRoom;
    return best;
  }

  /// <summary>The charging round the next load of <paramref name="material"/> belongs to. The round count
  /// advances on the first fuel charged after burden; fuel after fuel and burden after burden stay in the round
  /// in hand. Every call counts as a load laid.</summary>
  /// <param name="material">Item code of the load about to be laid.</param>
  public int RoundFor(string? material) {
    if (_isFuel(material)) {
      if (_burdenSinceFuel) {
        _round++;
        _burdenSinceFuel = false;
      }
    } else
      _burdenSinceFuel = true;
    return _round;
  }

  /// <summary>The round count the last load was laid in.</summary>
  public int Round => _round;

  /// <summary>Declares the rounds, then the columns, under the host's keys.</summary>
  /// <remarks>The round is an int under <paramref name="roundKey"/> and whether burden was charged since the last
  /// fuel a bool under <paramref name="burdenSinceFuelKey"/>. Each column is a subtree
  /// <c>{columnPrefix}_{x}_{z}</c>. A tree with no column key at all leaves the columns unchanged; in one that has
  /// any, a column without a key is emptied. A band whose code names no item or block is dropped and
  /// logged.</remarks>
  /// <param name="state">The host's declared state.</param>
  /// <param name="columnPrefix">Prefix of the column keys.</param>
  /// <param name="roundKey">Tree key of the round count.</param>
  /// <param name="burdenSinceFuelKey">Tree key of the burden flag.</param>
  /// <param name="owner">Names the host in the log line of a dropped band, asked at each read.</param>
  public void Declare(
    ExBlockState state,
    string columnPrefix,
    string roundKey,
    string burdenSinceFuelKey,
    System.Func<string> owner
  ) {
    state.Tree(
      roundKey,
      tree => {
        tree.SetInt(roundKey, _round);
        tree.SetBool(burdenSinceFuelKey, _burdenSinceFuel);
      },
      (tree, _) => {
        _round = tree.GetInt(roundKey);
        _burdenSinceFuel = tree.GetBool(burdenSinceFuelKey);
      }
    );
    state.Tree(
      columnPrefix,
      tree => Write(tree, columnPrefix),
      (tree, world) => Read(tree, columnPrefix, world, owner)
    );
  }

  private int UnitsPerBlock => Math.Max(1, _unitsPerBlock());

  /// <summary>Height of the column's stock surface, in structure-local blocks.</summary>
  private double SurfaceOf(int x, int z, ChargeColumn column) =>
    CellsOf(x, z)[0].Y + (double)column.TotalUnits / UnitsPerBlock;

  private static string ColumnKey(string prefix, int x, int z) =>
    string.Create(CultureInfo.InvariantCulture, $"{prefix}_{x}_{z}");

  private void Write(ITreeAttribute tree, string prefix) {
    foreach (var ((x, z), column) in Columns) {
      var sub = new TreeAttribute();
      column.ToTree(sub);
      tree[ColumnKey(prefix, x, z)] = sub;
    }
  }

  private void Read(
    ITreeAttribute tree,
    string prefix,
    IWorldAccessor? world,
    System.Func<string> owner
  ) {
    IReadOnlyDictionary<(int X, int Z), ChargeColumn> columns = Columns;

    int described = 0;
    foreach (var (x, z) in columns.Keys)
      if (tree.GetTreeAttribute(ColumnKey(prefix, x, z)) != null)
        described++;
    if (described == 0)
      return;

    System.Func<string?, bool> keep = ExTree.CodeFilter(
      world,
      $"{owner()} charge band"
    );
    foreach (var ((x, z), column) in columns)
      column.FromTree(
        tree.GetTreeAttribute(ColumnKey(prefix, x, z)) ?? new TreeAttribute(),
        keep
      );
  }
}
