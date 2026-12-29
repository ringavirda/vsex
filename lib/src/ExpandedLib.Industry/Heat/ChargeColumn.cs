using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Heat;

/// <summary>The composition of a burden stack, or of one <see cref="ChargeSegment"/>: the
/// relative parts of iron ore, flux (lime) and fuel (carbon).</summary>
public readonly record struct BurdenMix(float Iron, float Flux, float Fuel) {
  public float Sum => Iron + Flux + Fuel;
  public bool HasContent => Sum > 0.0001f;

  public float IronFrac => HasContent ? Iron / Sum : 0f;
  public float FluxFrac => HasContent ? Flux / Sum : 0f;
  public float FuelFrac => HasContent ? Fuel / Sum : 0f;

  /// <summary>Whether the mix holds iron or flux; fuel alone has no grade.</summary>
  public bool HasBurden => Iron + Flux > 0.0001f;

  /// <summary>Flux over iron and flux together, fuel left out; 0 without burden.</summary>
  public float FluxShare => HasBurden ? Flux / (Iron + Flux) : 0f;
}

/// <summary>A band of one material in a shaft column, identified by item code rather than ItemStack.</summary>
/// <param name="Material">Item code of the charged material.</param>
/// <param name="Units">Units of material the band holds.</param>
/// <param name="Temperature">Band temperature, in degrees C.</param>
/// <param name="Mix">Burden composition; default for fuel bands.</param>
/// <param name="Round">The charging round the band was laid in; bands only merge within one round.</param>
/// <param name="Ore">Item code of the ore a kiln-charge band was laid from; empty on every other band.</param>
public readonly record struct ChargeSegment(
  string Material,
  int Units,
  float Temperature,
  BurdenMix Mix,
  int Round = 0,
  string Ore = ""
);

/// <summary>A run-length-encoded stripe of consecutive bands drawing the same material and mix.</summary>
/// <param name="Material">Item code the run draws.</param>
/// <param name="Mix">Burden composition of the segment it came from; default for fuel.</param>
/// <param name="Bands">How many consecutive bands the run covers.</param>
public readonly record struct ChargeBandRun(
  string Material,
  BurdenMix Mix,
  int Bands
);

/// <summary>
/// The charge in one shaft column: an ordered list of segments, index 0 at the raceway end. Pure
/// data, no Api or BlockPos.
/// </summary>
public sealed class ChargeColumn {
  /// <summary>How far two temperatures may differ and still count as the same band, in degrees C.</summary>
  public const float TempMergeEpsilon = 1f;

  /// <summary>Bands one charge block draws; fixed to the block's 16 voxel layers.</summary>
  public const int BandsPerBlock = 16;

  /// <summary>Fuel items one charge block holds; a fuel item takes 1/16 of a block, as in the coal pile.</summary>
  public const int FuelItemsPerBlock = 16;

  /// <summary>Charge units one fuel item takes in a furnace whose block holds <paramref name="unitsPerBlock"/>; at least 1.</summary>
  public static int FuelUnitsPerItem(int unitsPerBlock) =>
    Math.Max(1, (int)Math.Round(unitsPerBlock / (float)FuelItemsPerBlock));

  private const string MaterialsKey = "segMaterials";
  private const string UnitsKey = "segUnits";
  private const string TempsKey = "segTemps";
  private const string MixKey = "segMix";
  private const string RoundsKey = "segRounds";
  private const string OresKey = "segOres";

  private readonly List<ChargeSegment> _segments = [];
  private readonly ReadOnlyCollection<ChargeSegment> _readOnlySegments;

  public ChargeColumn() {
    // Cached: read every frame by the renderer.
    _readOnlySegments = _segments.AsReadOnly();
  }

  /// <summary>The bands, raceway end first; read-only.</summary>
  public IReadOnlyList<ChargeSegment> Segments => _readOnlySegments;

  /// <summary>Everything the column holds, summed on each read rather than cached.</summary>
  public int TotalUnits {
    get {
      int total = 0;
      foreach (ChargeSegment segment in _segments)
        total += segment.Units;
      return total;
    }
  }

  /// <summary>What is lying on top, or null when the column is empty.</summary>
  public string? TopMaterial =>
    _segments.Count == 0 ? null : _segments[^1].Material;

  #region Charging and descent

  /// <summary>Lays units of material on top, merging into the top band when material, mix, round and
  /// temperature (within <see cref="TempMergeEpsilon"/>) match.</summary>
  /// <param name="round">The charging round the units belong to.</param>
  /// <param name="ore">Item code of the ore a kiln-charge band was laid from; bands merge only when it matches.</param>
  public void Push(
    string material,
    int units,
    float temperature,
    BurdenMix mix,
    int round = 0,
    string ore = ""
  ) {
    if (units <= 0 || string.IsNullOrEmpty(material))
      return;

    Append(
      _segments,
      new ChargeSegment(material, units, temperature, mix, round, ore)
    );
  }

  /// <summary>Removes units from the bottom and returns what came off, raceway end first; never
  /// more than the column holds.</summary>
  public List<ChargeSegment> Take(int units) {
    List<ChargeSegment> taken = LowestUnits(units);

    int remaining = 0;
    foreach (ChargeSegment segment in taken)
      remaining += segment.Units;

    int spent = 0;
    while (spent < _segments.Count && remaining > 0) {
      ChargeSegment segment = _segments[spent];
      if (segment.Units > remaining) {
        // The boundary band survives, shorter and at the same temperature.
        _segments[spent] = segment with {
          Units = segment.Units - remaining,
        };
        remaining = 0;
      } else {
        remaining -= segment.Units;
        spent++;
      }
    }

    if (spent > 0)
      _segments.RemoveRange(0, spent);
    return taken;
  }

  /// <summary>Removes units from the top and returns what came off, stockline end first; clamped
  /// like <see cref="Take"/>.</summary>
  public List<ChargeSegment> TakeTop(int units) {
    List<ChargeSegment> taken = HighestUnits(units);

    int remaining = 0;
    foreach (ChargeSegment segment in taken)
      remaining += segment.Units;

    int spent = 0;
    while (spent < _segments.Count && remaining > 0) {
      int at = _segments.Count - 1 - spent;
      ChargeSegment segment = _segments[at];
      if (segment.Units > remaining) {
        // The boundary band survives, shorter and at the same temperature.
        _segments[at] = segment with {
          Units = segment.Units - remaining,
        };
        remaining = 0;
      } else {
        remaining -= segment.Units;
        spent++;
      }
    }

    if (spent > 0)
      _segments.RemoveRange(_segments.Count - spent, spent);
    return taken;
  }

  /// <summary>Removes the units units beginning fromUnit units above the raceway end, raceway-first;
  /// what falls above the gap is laid back onto the column.</summary>
  public List<ChargeSegment> TakeSpan(int fromUnit, int units) {
    var taken = new List<ChargeSegment>();
    if (units <= 0 || _segments.Count == 0)
      return taken;

    int from = Math.Max(0, fromUnit);
    int to = from + units; // exclusive

    var kept = new List<ChargeSegment>(_segments.Count + 2);
    int at = 0; // unit offset of the current band's raceway-end edge

    foreach (ChargeSegment segment in _segments) {
      int start = at;
      int end = at + segment.Units;
      at = end;

      if (end <= from || start >= to) {
        Append(kept, segment);
        continue;
      }

      // The part below the cut survives where it is.
      if (start < from)
        Append(kept, segment with { Units = from - start });

      int cutFrom = Math.Max(start, from);
      int cutTo = Math.Min(end, to);
      Append(taken, segment with { Units = cutTo - cutFrom });

      // The part above the cut falls onto what remains beneath.
      if (end > to)
        Append(kept, segment with { Units = end - to });
    }

    _segments.Clear();
    _segments.AddRange(kept);
    return taken;
  }

  /// <summary>The highest units the column holds, stockline end first, without removing them;
  /// mirrors <see cref="LowestUnits"/>.</summary>
  public List<ChargeSegment> HighestUnits(int units) {
    var highest = new List<ChargeSegment>();
    int remaining = units;
    for (int i = _segments.Count - 1; i >= 0 && remaining > 0; i--) {
      ChargeSegment segment = _segments[i];
      int part = Math.Min(segment.Units, remaining);
      highest.Add(segment with { Units = part });
      remaining -= part;
    }
    return highest;
  }

  /// <summary>The lowest units the column holds, raceway end first, without removing them; clamped
  /// like <see cref="Take"/>.</summary>
  public List<ChargeSegment> LowestUnits(int units) {
    var lowest = new List<ChargeSegment>();
    int remaining = units;
    for (int i = 0; i < _segments.Count && remaining > 0; i++) {
      ChargeSegment segment = _segments[i];
      int part = Math.Min(segment.Units, remaining);
      lowest.Add(segment with { Units = part });
      remaining -= part;
    }
    return lowest;
  }

  /// <summary>Rewrites the column one block at a time: each segment is split at block boundaries and
  /// passed to rewrite with its block index. A piece rewritten to Units &lt;= 0 is dropped.</summary>
  /// <param name="unitsPerBlock">The block quantum to split on; clamped to at least 1.</param>
  /// <param name="rewrite">Given a piece and its block index (0 at the floor), returns what
  /// replaces it.</param>
  public void Rewrite(
    int unitsPerBlock,
    Func<ChargeSegment, int, ChargeSegment> rewrite
  ) {
    if (_segments.Count == 0)
      return;

    int perBlock = Math.Max(1, unitsPerBlock);
    var rewritten = new List<ChargeSegment>(_segments.Count);
    int offset = 0;

    foreach (ChargeSegment segment in _segments) {
      int remaining = segment.Units;
      while (remaining > 0) {
        int blockIndex = offset / perBlock;
        // Room remaining in the block the offset currently sits in.
        int room = ((blockIndex + 1) * perBlock) - offset;
        int part = Math.Min(remaining, room);

        ChargeSegment piece = rewrite(
          segment with {
            Units = part,
          },
          blockIndex
        );
        if (piece.Units > 0 && !string.IsNullOrEmpty(piece.Material))
          Append(rewritten, piece);

        offset += part;
        remaining -= part;
      }
    }

    _segments.Clear();
    _segments.AddRange(rewritten);
  }

  /// <summary>Rewrites the lowest units in place, splitting the band the boundary falls in and
  /// leaving the rest untouched. Pieces rewritten to Units &lt;= 0 are dropped.</summary>
  public void RewriteLowest(
    int units,
    Func<ChargeSegment, ChargeSegment> rewrite
  ) {
    if (_segments.Count == 0 || units <= 0)
      return;

    var rewritten = new List<ChargeSegment>(_segments.Count);
    int left = units;

    foreach (ChargeSegment segment in _segments) {
      if (left <= 0) {
        Append(rewritten, segment);
        continue;
      }

      int inside = Math.Min(segment.Units, left);
      left -= inside;

      ChargeSegment piece = rewrite(segment with { Units = inside });
      if (piece.Units > 0 && !string.IsNullOrEmpty(piece.Material))
        Append(rewritten, piece);

      // The far side of the boundary band is untouched.
      if (inside < segment.Units)
        Append(rewritten, segment with { Units = segment.Units - inside });
    }

    _segments.Clear();
    _segments.AddRange(rewritten);
  }

  /// <summary>The merge half of <see cref="Push"/>, shared by every path that lays segments
  /// down.</summary>
  private static void Append(List<ChargeSegment> into, ChargeSegment segment) {
    if (into.Count > 0) {
      ChargeSegment top = into[^1];
      if (
        top.Material == segment.Material
        && top.Mix == segment.Mix
        && top.Round == segment.Round
        && top.Ore == segment.Ore
        && Math.Abs(top.Temperature - segment.Temperature) <= TempMergeEpsilon
      ) {
        int merged = top.Units + segment.Units;
        into[^1] = top with {
          Units = merged,
          Temperature =
            (
              (top.Temperature * top.Units)
              + (segment.Temperature * segment.Units)
            ) / merged,
        };
        return;
      }
    }

    into.Add(segment);
  }

  #endregion

  #region Counter-current

  // Counter-current: gas from the raceway (index 0) rises and warms every band above it.

  /// <summary>Top bands (of the resolution's size) a column must stand taller than before a top sink acts on it; a shorter
  /// column's top is still its melting zone.</summary>
  public const int MinBandsForTopSink = 3;

  /// <summary>Passes hot gas up from the raceway end, warming every band cooler than it; a band in the top band the sink
  /// reaches also gives heat back to a cooler gas. Returns the gas temperature at the top, in degrees C.</summary>
  /// <param name="gasTemp">Flame temperature leaving the raceway, in degrees C.</param>
  /// <param name="gasHeatCapacityUnits">Charge units this step's gas could warm by one degree
  /// for each degree it falls.</param>
  /// <param name="transferFraction">Share of the gas's remaining excess one unit of charge absorbs.</param>
  /// <param name="resolutionUnits">Tallest piece of charge allowed to be one temperature.</param>
  /// <param name="topSinkFraction">Share (0 to 1) of the gas's excess over <paramref name="sinkFloorTemp"/> the charge's drying and
  /// preheat take out of it on entering the top <paramref name="resolutionUnits"/> units; that heat leaves with the top gas. Applies
  /// only to a column taller than <see cref="MinBandsForTopSink"/> of those bands; 0 or less is none.</param>
  /// <param name="sinkFloorTemp">Temperature the sink cannot take the gas below, in degrees C.</param>
  public float RiseGasThrough(
    float gasTemp,
    float gasHeatCapacityUnits,
    float transferFraction,
    int resolutionUnits,
    float topSinkFraction = 0f,
    float sinkFloorTemp = 0f
  ) {
    // `!(x > 0)` also rejects NaN, unlike `x <= 0`.
    if (
      _segments.Count == 0
      || !float.IsFinite(gasTemp)
      || !(gasHeatCapacityUnits > 0f)
      || !(transferFraction > 0f)
    )
      return gasTemp;

    float capacity = gasHeatCapacityUnits;
    float retained = 1f - Math.Min(1f, transferFraction);
    int resolution = Math.Max(1, resolutionUnits);
    float gas = gasTemp;
    int sinkFrom =
      TotalUnits > MinBandsForTopSink * resolution
        ? TotalUnits - resolution
        : int.MaxValue;
    float sink = Math.Clamp(topSinkFraction, 0f, 1f);
    bool inSink = false;
    int at = 0;

    var warmed = new List<ChargeSegment>(_segments.Count);
    foreach (ChargeSegment segment in _segments) {
      int left = segment.Units;
      float start = segment.Temperature;
      while (left > 0) {
        int piece = Math.Min(left, resolution);
        left -= piece;

        if (sink > 0f && at + piece > sinkFrom) {
          gas -= sink * Math.Max(0f, gas - sinkFloorTemp);
          sink = 0f;
          inSink = true;
        }
        at += piece;

        float equilibrium =
          ((capacity * gas) + (piece * start)) / (capacity + piece);
        float absorbed = 1f - MathF.Pow(retained, piece);
        float change = capacity * (gas - start) * absorbed / piece;
        // Toward the gas, never past it.
        float rise =
          gas >= start ? Math.Max(0f, Math.Min(change, equilibrium - start))
          : inSink ? Math.Min(0f, Math.Max(change, equilibrium - start))
          : 0f;

        // Laid down through Push's merge rule; identical pieces fold back together.
        Append(
          warmed,
          segment with {
            Units = piece,
            Temperature = start + rise,
          }
        );
        gas -= rise * piece / capacity;
      }
    }

    _segments.Clear();
    _segments.AddRange(warmed);
    return gas;
  }

  /// <summary>The hottest band overlapping units [fromUnit, fromUnit + units), in degrees C, or 0
  /// where the span holds nothing.</summary>
  public float PeakTemperature(int fromUnit, int units) {
    if (units <= 0)
      return 0f;

    int from = Math.Max(0, fromUnit);
    long to = (long)from + units;
    float peak = 0f;
    bool any = false;
    int at = 0;

    foreach (ChargeSegment segment in _segments) {
      int end = at + segment.Units;
      if (end > from && at < to) {
        if (!any || segment.Temperature > peak)
          peak = segment.Temperature;
        any = true;
      }
      at = end;
      if (at >= to)
        break;
    }

    return any ? peak : 0f;
  }

  #endregion

  #region Materialisation

  // Pure functions of the segment list and a band size; no config read.

  /// <summary>How many charge blocks tall a column of units units stands, at unitsPerBlock units
  /// per block, rounded up.</summary>
  public static int BlocksTall(int units, int unitsPerBlock) {
    if (units <= 0)
      return 0;
    long perBlock = Math.Max(1, unitsPerBlock);
    return (int)(((units - 1) / perBlock) + 1);
  }

  /// <summary>What the charge block at height index blockIndex draws: bands blockIndex*16 to
  /// (blockIndex+1)*16 of the column, raceway end first, run-length encoded.</summary>
  public List<ChargeBandRun> BandsAt(int blockIndex, int unitsPerBlock) {
    var runs = new List<ChargeBandRun>();
    if (blockIndex < 0)
      return runs;

    long perBlock = Math.Max(1, unitsPerBlock);
    int total = TotalUnits;

    // Walks forward with ascending bands; a segment already passed is never revisited.
    int seg = 0;
    int segBase = 0;

    for (int i = 0; i < BandsPerBlock; i++) {
      // Long avoids an int overflow in this multiply at large blockIndex.
      long band = ((long)blockIndex * BandsPerBlock) + i;
      long lowUnits = (band * perBlock) / BandsPerBlock;
      if (lowUnits >= total)
        break;
      long highUnits = ((band + 1) * perBlock) / BandsPerBlock;
      // Both narrowings are safe: 0 <= lowUnits < total <= int.MaxValue, and high is clamped to total.
      int low = (int)lowUnits;
      int high = (int)Math.Min(highUnits, total);

      while (seg < _segments.Count && segBase + _segments[seg].Units <= low) {
        segBase += _segments[seg].Units;
        seg++;
      }
      if (seg >= _segments.Count)
        break;

      string material = _segments[seg].Material;
      BurdenMix mix = _segments[seg].Mix;
      int best = 0;
      for (int s = seg, at = segBase; s < _segments.Count && at < high; s++) {
        ChargeSegment segment = _segments[s];
        int end = at + segment.Units;
        int overlap = Math.Min(end, high) - Math.Max(at, low);
        // Strictly greater: an exact tie keeps the lower segment.
        if (overlap > best) {
          best = overlap;
          material = segment.Material;
          mix = segment.Mix;
        }
        at = end;
      }

      if (
        runs.Count > 0
        && runs[^1].Material == material
        && runs[^1].Mix == mix
      )
        runs[^1] = runs[^1] with { Bands = runs[^1].Bands + 1 };
      else
        runs.Add(new ChargeBandRun(material, mix, 1));
    }

    return runs;
  }

  #endregion

  #region Serialization

  /// <summary>Writes the column into tree as six parallel arrays; always writes, even for an
  /// empty column.</summary>
  public void ToTree(ITreeAttribute tree) {
    int count = _segments.Count;
    var materials = new string[count];
    var units = new int[count];
    var temperatures = new float[count];
    var mix = new float[count * 3];
    var rounds = new int[count];
    var ores = new string[count];

    for (int i = 0; i < count; i++) {
      ChargeSegment segment = _segments[i];
      materials[i] = segment.Material;
      units[i] = segment.Units;
      rounds[i] = segment.Round;
      ores[i] = segment.Ore;
      temperatures[i] = segment.Temperature;
      mix[(i * 3) + 0] = segment.Mix.Iron;
      mix[(i * 3) + 1] = segment.Mix.Flux;
      mix[(i * 3) + 2] = segment.Mix.Fuel;
    }

    tree[MaterialsKey] = new StringArrayAttribute(materials);
    tree[UnitsKey] = new IntArrayAttribute(units);
    tree[TempsKey] = new FloatArrayAttribute(temperatures);
    tree[MixKey] = new FloatArrayAttribute(mix);
    tree[RoundsKey] = new IntArrayAttribute(rounds);
    tree[OresKey] = new StringArrayAttribute(ores);
  }

  /// <summary>Replaces the column with what tree holds; reads only as far as the arrays
  /// agree.</summary>
  /// <param name="tree">The column's subtree, as <see cref="ToTree"/> wrote it.</param>
  /// <param name="keep">Asked of each band's material; a band it refuses is left out of the column. Null
  /// keeps every band.</param>
  public void FromTree(
    ITreeAttribute tree,
    System.Func<string, bool>? keep = null
  ) {
    _segments.Clear();

    int[] units = (tree[UnitsKey] as IntArrayAttribute)?.value ?? [];
    string[] materials =
      (tree[MaterialsKey] as StringArrayAttribute)?.value ?? [];
    float[] temperatures = (tree[TempsKey] as FloatArrayAttribute)?.value ?? [];
    float[] mix = (tree[MixKey] as FloatArrayAttribute)?.value ?? [];
    int[] rounds = (tree[RoundsKey] as IntArrayAttribute)?.value ?? [];
    string[] ores = (tree[OresKey] as StringArrayAttribute)?.value ?? [];

    int count = Math.Min(units.Length, materials.Length);
    for (int i = 0; i < count; i++) {
      // Guards against a negative or zero unit count, which a normal push never produces.
      if (units[i] <= 0 || string.IsNullOrEmpty(materials[i]))
        continue;
      if (keep != null && !keep(materials[i]))
        continue;

      _segments.Add(
        new ChargeSegment(
          materials[i],
          units[i],
          i < temperatures.Length ? temperatures[i] : 0f,
          (i * 3) + 2 < mix.Length
            ? new BurdenMix(mix[i * 3], mix[(i * 3) + 1], mix[(i * 3) + 2])
            : default,
          i < rounds.Length ? rounds[i] : 0,
          i < ores.Length ? ores[i] ?? "" : ""
        )
      );
    }
  }

  #endregion
}
