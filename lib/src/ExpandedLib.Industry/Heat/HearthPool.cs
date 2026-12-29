using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Heat;

/// <summary>What a pool segment is made of.</summary>
public enum PoolMaterial {
  Iron,
  Slag,
}

/// <summary>What one stripe of a pool window draws.</summary>
public enum PoolLayer {
  Sand,
  LiquidIron,
  LiquidSlag,
  SetIron,
  SetSlag,
  Coke,
  Charcoal,
}

/// <summary>A layer of the hearth pool.</summary>
/// <param name="Material">Iron or slag.</param>
/// <param name="Units">Units the layer holds across every pool cell.</param>
/// <param name="Temperature">Layer temperature, in degrees C.</param>
/// <param name="Set">True once the layer has frozen where it lies.</param>
public readonly record struct PoolSegment(
  PoolMaterial Material,
  int Units,
  float Temperature,
  bool Set
);

/// <summary>A stripe of consecutive layers a window draws as one slab.</summary>
/// <param name="Layer">What the stripe draws.</param>
/// <param name="Bands">Stripe height in bands, fractional at the top of the pool.</param>
/// <param name="Temperature">Hottest layer of the stripe, in degrees C; 0 for the sand bottom.</param>
public readonly record struct PoolBandRun(
  PoolLayer Layer,
  double Bands,
  float Temperature = 0f
);

/// <summary>
/// The liquid in a shaft furnace's crucible: one layered column across every pool cell, floor first.
/// Pure data, no Api or BlockPos.
/// </summary>
public sealed class HearthPool {
  private const string MaterialsKey = "poolMaterials";
  private const string UnitsKey = "poolUnits";
  private const string TempsKey = "poolTemps";
  private const string SetKey = "poolSet";

  private readonly List<PoolSegment> _segments = [];
  private readonly ReadOnlyCollection<PoolSegment> _readOnlySegments;

  /// <summary>Starts an empty pool.</summary>
  /// <param name="unitsPerBand">Units one band holds in one cell; above 0.</param>
  /// <param name="floorBand">Band over the crucible course's floor where the pool starts; the sand bottom fills the bands under it.</param>
  public HearthPool(int unitsPerBand, int floorBand) {
    UnitsPerBand = Math.Max(1, unitsPerBand);
    FloorBand = Math.Max(0, floorBand);
    _readOnlySegments = _segments.AsReadOnly();
  }

  /// <summary>Units one band holds in one cell.</summary>
  public int UnitsPerBand { get; }

  /// <summary>Band over the crucible course's floor where the pool starts.</summary>
  public int FloorBand { get; }

  /// <summary>The layers, floor first; read-only.</summary>
  public IReadOnlyList<PoolSegment> Segments => _readOnlySegments;

  /// <summary>Everything the pool holds, in units.</summary>
  public int TotalUnits {
    get {
      int total = 0;
      foreach (PoolSegment segment in _segments)
        total += segment.Units;
      return total;
    }
  }

  /// <summary>Whether the pool holds nothing.</summary>
  public bool IsEmpty => _segments.Count == 0;

  /// <summary>Units of liquid iron.</summary>
  public int LiquidIronUnits => LiquidUnits(PoolMaterial.Iron);

  /// <summary>Units of liquid slag.</summary>
  public int LiquidSlagUnits => LiquidUnits(PoolMaterial.Slag);

  /// <summary>Adds molten metal to its own layer, mixing its heat in by units; iron lands under any liquid slag.</summary>
  /// <param name="material">Iron or slag.</param>
  /// <param name="units">Units to add; nothing happens at 0 or below.</param>
  /// <param name="temperature">Temperature of what is added, in degrees C.</param>
  public void AddLiquid(PoolMaterial material, int units, float temperature) {
    if (units <= 0)
      return;

    int at = LiquidIndex(material);
    if (at >= 0) {
      PoolSegment joined = _segments[at];
      int sum = joined.Units + units;
      float mixed =
        ((joined.Temperature * joined.Units) + (temperature * units)) / sum;
      _segments[at] = joined with { Units = sum, Temperature = mixed };
      return;
    }

    var added = new PoolSegment(material, units, temperature, false);
    int slag = LiquidIndex(PoolMaterial.Slag);
    if (material == PoolMaterial.Iron && slag >= 0)
      _segments.Insert(slag, added);
    else
      _segments.Add(added);
  }

  /// <summary>Takes liquid iron off the bottom of the liquid stack.</summary>
  /// <param name="units">Most units to take.</param>
  /// <returns>What came off, with the layer's temperature; 0 units when no liquid iron stands.</returns>
  public PoolSegment DrainIronFromBottom(int units) =>
    TakeLiquid(PoolMaterial.Iron, units);

  /// <summary>Liquid slag standing above a notch.</summary>
  /// <param name="notchBand">Band over the crucible course's floor; slag under it stays.</param>
  /// <param name="cells">Pool cells the level is spread over; above 0.</param>
  /// <returns>Units of liquid slag above the notch; 0 when the pool's top is at or under it.</returns>
  public int LiquidSlagAbove(int notchBand, int cells) {
    long below =
      (long)Math.Max(0, notchBand - FloorBand)
      * Math.Max(1, cells)
      * UnitsPerBand;
    long above = Math.Max(0, TotalUnits - below);
    return (int)Math.Min(LiquidSlagUnits, Math.Min(above, int.MaxValue));
  }

  /// <summary>Units of liquid iron standing above <paramref name="notchBand"/>.</summary>
  /// <param name="notchBand">Band over the crucible floor to measure from.</param>
  /// <param name="cells">Pool cells the column spreads across; below 1 counts as 1.</param>
  /// <returns>0 when the iron's top is at or under the band.</returns>
  public int LiquidIronAbove(int notchBand, int cells) {
    double above =
      (IronTopBand(cells) - notchBand)
      * Math.Max(1, cells)
      * (double)UnitsPerBand;
    return (int)Math.Max(0, Math.Min(LiquidIronUnits, Math.Floor(above)));
  }

  /// <summary>Takes liquid slag standing above a notch.</summary>
  /// <param name="notchBand">Band over the crucible course's floor; slag under it stays.</param>
  /// <param name="cells">Pool cells the level is spread over; above 0.</param>
  /// <param name="units">Most units to take.</param>
  /// <returns>What came off, with the layer's temperature; 0 units when no slag stands above the notch.</returns>
  public PoolSegment DrainSlagAbove(int notchBand, int cells, int units) =>
    TakeLiquid(
      PoolMaterial.Slag,
      Math.Min(units, LiquidSlagAbove(notchBand, cells))
    );

  /// <summary>Sets the temperature of a liquid layer, as its heat is read back from the furnace.</summary>
  /// <param name="material">The layer to set; nothing happens when it is not liquid.</param>
  /// <param name="temperature">Layer temperature, in degrees C.</param>
  public void SetTemperature(PoolMaterial material, float temperature) {
    int at = LiquidIndex(material);
    if (at >= 0)
      _segments[at] = _segments[at] with { Temperature = temperature };
  }

  /// <summary>Sets the temperature of one layer, liquid or set, as its heat is read back from the furnace.</summary>
  /// <param name="index">Position in <see cref="Segments"/>; nothing happens when out of range.</param>
  /// <param name="temperature">Layer temperature, in degrees C.</param>
  public void SetSegmentTemperature(int index, float temperature) {
    if (index >= 0 && index < _segments.Count)
      _segments[index] = _segments[index] with { Temperature = temperature };
  }

  /// <summary>Band the top of the liquid iron stands at, counting everything set under it; the floor of the liquid when no iron is liquid.</summary>
  /// <param name="cells">Pool cells the level is spread over; above 0.</param>
  public double IronTopBand(int cells) {
    int at = LiquidIndex(PoolMaterial.Iron);
    int through = 0;
    int last = at >= 0 ? at : FirstLiquidIndex() - 1;
    for (int i = 0; i <= last && i < _segments.Count; i++)
      through += _segments[i].Units;
    return BandOf(through, cells);
  }

  /// <summary>Band the top of the whole pool stands at.</summary>
  /// <param name="cells">Pool cells the level is spread over; above 0.</param>
  public double TopBand(int cells) => BandOf(TotalUnits, cells);

  /// <summary>Freezes every liquid layer where it lies.</summary>
  public void SetAll() {
    for (int i = 0; i < _segments.Count; i++)
      _segments[i] = _segments[i] with { Set = true };
    Coalesce();
  }

  /// <summary>Freezes one liquid layer where it lies.</summary>
  /// <param name="material">The layer to freeze; nothing happens when it is not liquid.</param>
  public void SetLayer(PoolMaterial material) {
    int at = LiquidIndex(material);
    if (at < 0)
      return;
    _segments[at] = _segments[at] with { Set = true };
    Coalesce();
  }

  /// <summary>Melts one set layer back to liquid; it joins the liquid layer of its material when one stands, mixing its heat in by units.</summary>
  /// <param name="index">Position in <see cref="Segments"/>; nothing happens when out of range or the layer is not set.</param>
  public void ThawLayer(int index) {
    if (index < 0 || index >= _segments.Count || !_segments[index].Set)
      return;

    PoolSegment thawed = _segments[index];
    int into = LiquidIndex(thawed.Material);
    if (into < 0) {
      _segments[index] = thawed with { Set = false };
      return;
    }

    PoolSegment joined = _segments[into];
    int sum = joined.Units + thawed.Units;
    float mixed =
      (
        (joined.Temperature * joined.Units)
        + (thawed.Temperature * thawed.Units)
      ) / sum;
    _segments[into] = joined with { Units = sum, Temperature = mixed };
    _segments.RemoveAt(index);
  }

  /// <summary>What the window of a <c>Pool</c> cell draws, floor first: the sand bottom, then each stripe of layers.</summary>
  /// <param name="cells">Pool cells the level is spread over; above 0.</param>
  /// <returns>Stripes with their heights in bands; the sand bottom is first and always drawn.</returns>
  public List<PoolBandRun> BandRuns(int cells) {
    var runs = new List<PoolBandRun>();
    if (FloorBand > 0)
      runs.Add(new PoolBandRun(PoolLayer.Sand, FloorBand));

    double perBand = (double)Math.Max(1, cells) * UnitsPerBand;
    foreach (PoolSegment segment in _segments) {
      PoolLayer layer = LayerOf(segment);
      double bands = segment.Units / perBand;
      if (runs.Count > 0 && runs[^1].Layer == layer)
        runs[^1] = runs[^1] with {
          Bands = runs[^1].Bands + bands,
          Temperature = Math.Max(runs[^1].Temperature, segment.Temperature),
        };
      else
        runs.Add(new PoolBandRun(layer, bands, segment.Temperature));
    }
    return runs;
  }

  /// <summary>Units one break-out use takes from the set layers.</summary>
  public const int BreakOutUnits = 320;

  /// <summary>Takes one break-out use out of the set layers: <see cref="BreakOutUnits"/> from the top set layer down, across layers when the top one holds less.</summary>
  /// <returns>The set layers' cuts, floor first; empty when nothing is set. Liquid layers are never touched.</returns>
  public List<PoolSegment> SpliceSetUse() {
    var taken = new List<PoolSegment>();
    int left = BreakOutUnits;
    for (int i = _segments.Count - 1; i >= 0 && left > 0; i--) {
      PoolSegment segment = _segments[i];
      if (!segment.Set)
        continue;

      int cut = Math.Min(left, segment.Units);
      taken.Insert(0, segment with { Units = cut });
      _segments[i] = segment with { Units = segment.Units - cut };
      left -= cut;
    }
    _segments.RemoveAll(s => s.Units <= 0);
    Coalesce();
    return taken;
  }

  /// <summary>Takes one window's share out of every liquid layer: the layer's units over the cell count, rounded up.</summary>
  /// <param name="cells">Pool cells the liquid layers are shared among; above 0.</param>
  /// <returns>The liquid layers' shares, iron first; empty when nothing is liquid.</returns>
  public List<PoolSegment> SpliceLiquidShare(int cells) {
    var taken = new List<PoolSegment>();
    int divisor = Math.Max(1, cells);
    for (int i = 0; i < _segments.Count; i++) {
      PoolSegment segment = _segments[i];
      if (segment.Set)
        continue;

      int share = Math.Min(
        segment.Units,
        (int)(((long)segment.Units + divisor - 1) / divisor)
      );
      taken.Add(segment with { Units = share });
      _segments[i] = segment with { Units = segment.Units - share };
    }
    _segments.RemoveAll(s => s.Units <= 0);
    Coalesce();
    return taken;
  }

  /// <summary>Whether a set layer stands across a band, so a tap whose notch is there is frozen shut.</summary>
  /// <param name="band">Band over the crucible course's floor, the notch's.</param>
  /// <param name="cells">Pool cells the level is spread over; above 0.</param>
  /// <returns>True when a set layer's span includes the band from its bottom up to, not including, its top.</returns>
  public bool SetCoversBand(int band, int cells) {
    int below = 0;
    foreach (PoolSegment segment in _segments) {
      double from = BandOf(below, cells);
      below += segment.Units;
      if (segment.Set && from <= band && band < BandOf(below, cells))
        return true;
    }
    return false;
  }

  #region Serialization

  /// <summary>Writes the pool into tree as four parallel arrays; always writes, even for an empty pool.</summary>
  public void ToTree(ITreeAttribute tree) {
    int count = _segments.Count;
    var materials = new int[count];
    var units = new int[count];
    var temperatures = new float[count];
    var set = new int[count];

    for (int i = 0; i < count; i++) {
      PoolSegment segment = _segments[i];
      materials[i] = (int)segment.Material;
      units[i] = segment.Units;
      temperatures[i] = segment.Temperature;
      set[i] = segment.Set ? 1 : 0;
    }

    tree[MaterialsKey] = new IntArrayAttribute(materials);
    tree[UnitsKey] = new IntArrayAttribute(units);
    tree[TempsKey] = new FloatArrayAttribute(temperatures);
    tree[SetKey] = new IntArrayAttribute(set);
  }

  /// <summary>Replaces the pool with what tree holds; reads only as far as the arrays agree and skips layers with no units.</summary>
  public void FromTree(ITreeAttribute tree) {
    _segments.Clear();

    int[] materials = (tree[MaterialsKey] as IntArrayAttribute)?.value ?? [];
    int[] units = (tree[UnitsKey] as IntArrayAttribute)?.value ?? [];
    float[] temperatures = (tree[TempsKey] as FloatArrayAttribute)?.value ?? [];
    int[] set = (tree[SetKey] as IntArrayAttribute)?.value ?? [];

    int count = Math.Min(materials.Length, units.Length);
    for (int i = 0; i < count; i++) {
      if (units[i] <= 0 || !Enum.IsDefined(typeof(PoolMaterial), materials[i]))
        continue;

      _segments.Add(
        new PoolSegment(
          (PoolMaterial)materials[i],
          units[i],
          i < temperatures.Length ? temperatures[i] : 0f,
          i < set.Length && set[i] != 0
        )
      );
    }
  }

  #endregion

  private static PoolLayer LayerOf(PoolSegment segment) =>
    (segment.Material, segment.Set) switch {
      (PoolMaterial.Iron, false) => PoolLayer.LiquidIron,
      (PoolMaterial.Iron, true) => PoolLayer.SetIron,
      (PoolMaterial.Slag, false) => PoolLayer.LiquidSlag,
      _ => PoolLayer.SetSlag,
    };

  private double BandOf(int units, int cells) =>
    FloorBand + ((double)units / (Math.Max(1, cells) * (double)UnitsPerBand));

  private int LiquidUnits(PoolMaterial material) {
    int at = LiquidIndex(material);
    return at < 0 ? 0 : _segments[at].Units;
  }

  private int LiquidIndex(PoolMaterial material) {
    for (int i = 0; i < _segments.Count; i++)
      if (!_segments[i].Set && _segments[i].Material == material)
        return i;
    return -1;
  }

  private int FirstLiquidIndex() {
    for (int i = 0; i < _segments.Count; i++)
      if (!_segments[i].Set)
        return i;
    return _segments.Count;
  }

  private PoolSegment TakeLiquid(PoolMaterial material, int units) {
    int at = LiquidIndex(material);
    if (at < 0 || units <= 0)
      return new PoolSegment(material, 0, 0f, false);

    PoolSegment segment = _segments[at];
    int taken = Math.Min(units, segment.Units);
    if (taken == segment.Units)
      _segments.RemoveAt(at);
    else
      _segments[at] = segment with { Units = segment.Units - taken };
    return segment with { Units = taken };
  }

  // Adjacent set layers of one material are one layer.
  private void Coalesce() {
    for (int i = _segments.Count - 1; i > 0; i--) {
      PoolSegment upper = _segments[i];
      PoolSegment lower = _segments[i - 1];
      if (!upper.Set || !lower.Set || upper.Material != lower.Material)
        continue;

      int sum = lower.Units + upper.Units;
      float mixed =
        ((lower.Temperature * lower.Units) + (upper.Temperature * upper.Units))
        / sum;
      _segments[i - 1] = lower with { Units = sum, Temperature = mixed };
      _segments.RemoveAt(i);
    }
  }
}
