using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.BeddingFloor;

/// <summary>What a bedding layer is for: it counts toward the ore, the flux or the kiln fuel of the stamp. Flint is
/// the kiln bed's ore and counts as ore. Burden and kiln charge are laid-back stock that joins the mix by its
/// stamp; a lump is stored and never mixed.</summary>
public enum BedRole {
  Ore = 0,
  Flux = 1,
  KilnFuel = 2,
  Flint = 3,
  Burden = 4,
  KilnCharge = 5,
  Lump = 6,
}

/// <summary>What a bed makes, set by its first layer that is not ore.</summary>
public enum BedKind {
  /// <summary>Only ore is laid, or nothing; the next layer sets the kind.</summary>
  Open = 0,

  /// <summary>Flux or burden was laid first: the bed digs <c>iiex:burden</c>.</summary>
  Burden = 1,

  /// <summary>Kiln fuel, flint or kiln charge was laid first: the bed digs <c>iiex:kilncharge</c>.</summary>
  Kiln = 2,

  /// <summary>An ore lump or furnace scrap was laid first: a store that digs back what was laid.</summary>
  Lumps = 3,
}

/// <summary>One course of a bed: a collectible code, how many laid items it holds (a burden item is
/// <see cref="IiexConfig.BurdenLaidItemsPerItem"/> of them), its role and the stamp it carries. <see cref="Value"/> is
/// the heat value per item against bituminous coal's 1.0, for kiln fuel and kiln charge. <see cref="Share"/> is a
/// burden layer's ore share. <see cref="ChargeOre"/> is a kiln charge layer's ore code.</summary>
public readonly record struct BedLayer(
  string Code,
  int Count,
  BedRole Role,
  float Value = 1f,
  float Share = 0f,
  string? ChargeOre = null
);

/// <summary>One dig out of a cut bed: <see cref="Units"/> burden items, stamped at the ratio of the ore and
/// flux counts frozen at the cut. <see cref="Returned"/> is the laid items the last dig gives back; null on every other.
/// A kiln bed's dig is kiln charge items, with <see cref="Fuel"/> the laid fuel's heat value and <see cref="OreCode"/> the
/// bed's first ore.</summary>
public readonly record struct BedDig(
  int Units,
  float Ore,
  float Flux,
  IReadOnlyList<BedLayer>? Returned = null,
  float Fuel = 0f,
  string? OreCode = null,
  bool Kiln = false
) {
  /// <summary>Fuel heat value (bituminous = 1.0) per ore unit; 0 with no ore.</summary>
  public float FuelPerOreUnit => Ore > 0 ? Fuel / Ore : 0f;

  /// <summary>The stamp every dig of one bed carries; fuel is always 0.</summary>
  public BurdenMix Mix {
    get {
      float total = Math.Max(1, Ore + Flux);
      return new BurdenMix(Ore / total, Flux / total, 0f);
    }
  }
}

/// <summary>
/// The bedding floor's bed as pure state: layers laid bottom first, then cut once and dug out in
/// fixed-size digs, or, with no ore laid, stored and taken back from the top. Holds no world, block or entity.
/// </summary>
public sealed class BeddingBed : IPersistable {
  /// <summary>Items one bed holds: 24 000 vx3 of floor at 192 items per 4096 vx3.</summary>
  public const int Capacity = 1125;

  /// <summary>The item code of roasted ore, whose iron share reads <see cref="IiexConfig.BfIronPerRoastedOreUnit"/>.</summary>
  public const string RoastedOreCode = "iiex:roasted-ironstone";

  /// <summary>The item code of flint, the kiln bed's ore on a flint bed.</summary>
  public const string FlintCode = "game:flint";

  /// <summary>The item code a flint band comes out as at or above <see cref="IiexConfig.KilnCalcineC"/>.</summary>
  public const string CalcinedFlintCode = "game:calcined-flint";

  /// <summary>Burden items one dig takes at most.</summary>
  public static int DigItems => IiexValues.BeddingFloorDigItems;

  private readonly List<BedLayer> _layers = [];
  private bool _cut;
  private float _oreAtCut;
  private float _fluxAtCut;
  private int _left;

  /// <summary>The layers, bottom first.</summary>
  public IReadOnlyList<BedLayer> Layers => _layers;

  /// <summary>Laid items across all layers; a burden item counts as <see cref="IiexConfig.BurdenLaidItemsPerItem"/>.</summary>
  public int Total => _layers.Sum(l => l.Count);

  /// <summary>Laid-item equivalents of ore: ore and flint layers, a burden layer's ore share and a kiln charge's
  /// ore items.</summary>
  public float Ore => _layers.Sum(OreOf);

  private static float OreOf(BedLayer l) =>
    l.Role switch {
      BedRole.Ore or BedRole.Flint or BedRole.KilnCharge => l.Count,
      BedRole.Burden => l.Count * l.Share,
      _ => 0f,
    };

  private static float FluxOf(BedLayer l) =>
    l.Role switch {
      BedRole.Flux => l.Count,
      BedRole.Burden => l.Count * (1f - l.Share),
      _ => 0f,
    };

  private static bool IsFlintLayer(BedLayer l) =>
    l.Role == BedRole.Flint
    || (l.Role == BedRole.KilnCharge && l.ChargeOre == FlintCode);

  private static bool IsCrushedOreLayer(BedLayer l) =>
    l.Role == BedRole.Ore
    || (l.Role == BedRole.KilnCharge && l.ChargeOre != FlintCode);

  /// <summary>Whether the bed's ore is flint: a flint layer or a flint kiln charge was laid.</summary>
  public bool IsFlint => _layers.Any(IsFlintLayer);

  /// <summary>Whether crushed ore, or a kiln charge laid from it, is laid.</summary>
  public bool HasCrushedOre => _layers.Any(IsCrushedOreLayer);

  /// <summary>Laid-item equivalents of flux, a burden layer's flux share included.</summary>
  public float Flux => _layers.Sum(FluxOf);

  /// <summary>Items laid in kiln fuel layers.</summary>
  public int Fuel =>
    _layers.Where(l => l.Role == BedRole.KilnFuel).Sum(l => l.Count);

  /// <summary>The laid kiln fuel's heat value, each item at its layer's value (bituminous = 1.0); a kiln charge
  /// layer brings the fuel it carries.</summary>
  public float FuelHeat =>
    _layers
      .Where(l => l.Role is BedRole.KilnFuel or BedRole.KilnCharge)
      .Sum(l => l.Count * l.Value);

  /// <summary>Items of burden laid back, whole items.</summary>
  public int LaidBackBurden =>
    _layers.Where(l => l.Role == BedRole.Burden).Sum(l => l.Count) / BurdenLaid;

  /// <summary>Items of kiln charge laid back.</summary>
  public int LaidBackCharge =>
    _layers.Where(l => l.Role == BedRole.KilnCharge).Sum(l => l.Count);

  /// <summary>What the bed makes: the first layer that is not ore sets it. Flux or burden make a burden bed; kiln
  /// fuel, flint or kiln charge a kiln bed; a lump a lump bed.</summary>
  public BedKind Kind {
    get {
      foreach (BedLayer layer in _layers)
        switch (layer.Role) {
          case BedRole.Ore:
            continue;
          case BedRole.Flux:
          case BedRole.Burden:
            return BedKind.Burden;
          case BedRole.Lump:
            return BedKind.Lumps;
          default:
            return BedKind.Kiln;
        }
      return BedKind.Open;
    }
  }

  /// <summary>Whether the bed holds ore, and so is cut into a mix at the next dig. A bed with none is a store.</summary>
  public bool Mixes => Kind != BedKind.Lumps && Ore > 0f;

  /// <summary>Whether a layer of <paramref name="role"/> belongs on this bed. Lumps go on an empty or a lump bed and
  /// nothing else goes on a lump bed. Flux and burden are refused on a kiln bed, kiln fuel on a burden bed, flint on a
  /// burden bed or over crushed ore, and crushed ore over flint. A kiln charge follows its ore: flint
  /// <paramref name="chargeOre"/> as flint, any other as crushed ore.</summary>
  public bool Accepts(BedRole role, string? chargeOre = null) {
    if (role == BedRole.Lump)
      return IsEmpty || Kind == BedKind.Lumps;
    if (Kind == BedKind.Lumps)
      return false;
    return role switch {
      BedRole.Flux or BedRole.Burden => Kind != BedKind.Kiln,
      BedRole.KilnFuel => Kind != BedKind.Burden,
      BedRole.Flint => Kind != BedKind.Burden && !HasCrushedOre,
      BedRole.Ore => !IsFlint,
      BedRole.KilnCharge => Kind != BedKind.Burden
        && (chargeOre == FlintCode ? !HasCrushedOre : !IsFlint),
      _ => true,
    };
  }

  /// <summary>Degrees C a band of this mix reaches: the fuel heat per ore unit at
  /// <see cref="IiexConfig.KilnHeatPerFuelUnit"/>; 0 with no ore.</summary>
  public float KilnHeat =>
    Ore > 0 ? FuelHeat * IiexValues.KilnHeatPerFuelUnit / Ore : 0f;

  /// <summary>The lang key of the kiln mix: <c>iiex:beddingfloor-kiln-lean</c> below <see cref="IiexConfig.KilnRoastC"/>,
  /// <c>-rich</c> at or above <see cref="IiexConfig.KilnClinkerC"/>, else <c>-right</c>. A flint bed reads
  /// <c>-flint-lean</c> below <see cref="IiexConfig.KilnCalcineC"/>, else <c>-flint-right</c>.</summary>
  public string KilnGradeKey =>
    IsFlint
      ? (
        KilnHeat < IiexValues.KilnCalcineC
          ? "iiex:beddingfloor-kiln-flint-lean"
          : "iiex:beddingfloor-kiln-flint-right"
      )
      : KilnGradeKeyAt(KilnHeat);

  /// <summary>The lang key of the kiln mix for a band that reaches <paramref name="heatC"/> degrees C, graded as
  /// <see cref="KilnGradeKey"/>.</summary>
  public static string KilnGradeKeyAt(float heatC) =>
    heatC < IiexValues.KilnRoastC ? "iiex:beddingfloor-kiln-lean"
    : heatC >= IiexValues.KilnClinkerC ? "iiex:beddingfloor-kiln-rich"
    : "iiex:beddingfloor-kiln-right";

  /// <summary>Iron units the blast furnace recovers per laid ore item: <see cref="IiexConfig.BfIronPerRoastedOreUnit"/>
  /// for roasted ore, <see cref="IiexConfig.BfIronPerOreUnit"/> for every other and for the ore a burden layer carries,
  /// averaged over the ore laid.</summary>
  public float IronPerOreUnit {
    get {
      float ore = Ore;
      if (ore <= 0f)
        return IiexValues.BfIronPerOreUnit;
      float iron = _layers.Sum(l =>
        l.Role switch {
          BedRole.Ore => l.Count
            * (
              l.Code == RoastedOreCode
                ? IiexValues.BfIronPerRoastedOreUnit
                : IiexValues.BfIronPerOreUnit
            ),
          BedRole.Burden => l.Count * l.Share * IiexValues.BfIronPerOreUnit,
          _ => 0f,
        }
      );
      return iron / ore;
    }
  }

  /// <summary>Whether the bed has been cut; a cut bed takes nothing until it is dug out.</summary>
  public bool IsCut => _cut;

  /// <summary>Whether no more can be laid.</summary>
  public bool IsFull => Total >= Capacity;

  /// <summary>Whether nothing is laid.</summary>
  public bool IsEmpty => _layers.Count == 0;

  /// <summary>The ore frozen at the cut, less the laid items under the last burden item; 0 before it.</summary>
  public float OreAtCut => _oreAtCut;

  /// <summary>The flux frozen at the cut, less the laid items under the last burden item; 0 before it.</summary>
  public float FluxAtCut => _fluxAtCut;

  /// <summary>The laid items the digs of this cut carry; 0 before it.</summary>
  public int TotalAtCut => (int)MathF.Round(_oreAtCut + _fluxAtCut);

  /// <summary>Items the cut gave; 0 before it. Burden items, <see cref="TotalAtCut"/> over
  /// <see cref="IiexConfig.BurdenLaidItemsPerItem"/>, or on a kiln bed one kiln charge item per ore item.</summary>
  public int BurdenAtCut =>
    Kind == BedKind.Kiln
      ? (int)MathF.Round(_oreAtCut)
      : TotalAtCut / BurdenLaid;

  /// <summary>Items still to dig; 0 before the cut.</summary>
  public int Left => _left;

  private static int BurdenLaid =>
    Math.Max(1, IiexValues.BurdenLaidItemsPerItem);

  /// <summary>Laid items one item of <paramref name="role"/> counts as: a burden item is
  /// <see cref="IiexConfig.BurdenLaidItemsPerItem"/>, every other one.</summary>
  public static int LaidPer(BedRole role) =>
    role == BedRole.Burden ? BurdenLaid : 1;

  // The laid items under the last burden item, split into ore and flux by the raw layers' ratio, the ore rounded.
  private (int Ore, int Flux) RestParts() {
    if (Kind is BedKind.Kiln or BedKind.Lumps)
      return (0, 0);
    int rest = Total % BurdenLaid;
    int rawOre = _layers.Where(l => l.Role == BedRole.Ore).Sum(l => l.Count);
    int rawFlux = _layers.Where(l => l.Role == BedRole.Flux).Sum(l => l.Count);
    if (rest == 0 || rawOre + rawFlux == 0)
      return (0, 0);
    int ore = (int)MathF.Round(rest * (float)rawOre / (rawOre + rawFlux));
    return (ore, rest - ore);
  }

  /// <summary>
  /// The laid items under the last burden item, given back as ore and flux by the raw layers' ratio, the ore rounded;
  /// empty before the cut, on a kiln bed (its fuel rides in the stamp) and when the laid count divides whole. Each role
  /// comes back as the code of its thickest layer.
  /// </summary>
  public IReadOnlyList<BedLayer> Returned() {
    if (!_cut)
      return [];
    (int ore, int flux) = RestParts();
    var back = new List<BedLayer>();
    if (ore > 0 && ThickestOf(BedRole.Ore) is { } oreCode)
      back.Add(new BedLayer(oreCode, ore, BedRole.Ore));
    if (flux > 0 && ThickestOf(BedRole.Flux) is { } fluxCode)
      back.Add(new BedLayer(fluxCode, flux, BedRole.Flux));
    return back;
  }

  private string? ThickestOf(BedRole role) =>
    _layers
      .Where(l => l.Role == role)
      .GroupBy(l => l.Code)
      .OrderByDescending(g => g.Sum(l => l.Count))
      .Select(g => g.Key)
      .FirstOrDefault();

  /// <summary>
  /// Lays <paramref name="count"/> laid items on the top layer when it is the same material (burden: the same grade
  /// band, blending the share by count; kiln charge: the same stamp), else as a new layer. Takes only what fits
  /// under <see cref="Capacity"/>, burden in whole items.
  /// </summary>
  /// <param name="value">Heat value per item (kiln fuel, kiln charge).</param>
  /// <param name="share">Ore share of a burden layer, 0 to 1.</param>
  /// <param name="chargeOre">The ore code a kiln charge was laid from.</param>
  /// <returns>The laid items laid, 0 when the bed is cut, full or <paramref name="count"/> is not positive.</returns>
  public int Lay(
    string code,
    BedRole role,
    int count,
    float value = 1f,
    float share = 0f,
    string? chargeOre = null
  ) {
    if (_cut)
      return 0;
    int unit = LaidPer(role);
    int laid = Math.Min(count, Capacity - Total) / unit * unit;
    if (laid <= 0)
      return 0;

    int top = _layers.Count - 1;
    if (
      top >= 0
      && SameMaterial(_layers[top], code, role, value, share, chargeOre)
    ) {
      BedLayer layer = _layers[top];
      int sum = layer.Count + laid;
      _layers[top] = layer with {
        Count = sum,
        Share =
          role == BedRole.Burden
            ? (layer.Share * layer.Count + share * laid) / sum
            : layer.Share,
      };
    } else
      _layers.Add(new BedLayer(code, laid, role, value, share, chargeOre));
    return laid;
  }

  private static bool SameMaterial(
    BedLayer top,
    string code,
    BedRole role,
    float value,
    float share,
    string? chargeOre
  ) {
    if (top.Code != code || top.Role != role)
      return false;
    return role switch {
      BedRole.Burden => BandOf(top.Share) == BandOf(share),
      BedRole.KilnCharge => top.Value == value && top.ChargeOre == chargeOre,
      _ => true,
    };
  }

  private static string BandOf(float share) =>
    Burden.ProfileLangKey(new BurdenMix(share, 1f - share, 0f));

  /// <summary>Takes up to <paramref name="max"/> laid items back off the top layer, removing the layer when
  /// it empties. A burden layer gives whole items only.</summary>
  /// <returns>The items taken with their code, role and stamp, or null when the bed is cut, empty or
  /// <paramref name="max"/> is not positive.</returns>
  public BedLayer? TakeBack(int max) {
    if (_cut || _layers.Count == 0 || max <= 0)
      return null;

    int top = _layers.Count - 1;
    BedLayer layer = _layers[top];
    int unit = LaidPer(layer.Role);
    int taken = Math.Min(max, layer.Count) / unit * unit;
    if (taken <= 0)
      return null;
    if (taken == layer.Count)
      _layers.RemoveAt(top);
    else
      _layers[top] = layer with { Count = layer.Count - taken };
    return layer with { Count = taken };
  }

  /// <summary>Cuts the bed: freezes the ore and flux, less the laid items under the last burden item, and sets
  /// <see cref="Left"/> to <see cref="BurdenAtCut"/>.</summary>
  /// <returns>False when the bed is already cut, or does not <see cref="Mixes"/>: it holds no ore, so it has nothing
  /// to cut.</returns>
  public bool Cut() {
    if (_cut || !Mixes)
      return false;
    (_oreAtCut, _fluxAtCut) = Stamped();
    _cut = true;
    _left = BurdenAtCut;
    return true;
  }

  private (float Ore, float Flux) Stamped() {
    (int restOre, int restFlux) = RestParts();
    return (Ore - restOre, Flux - restFlux);
  }

  /// <summary>
  /// Digs <c>min(<see cref="DigItems"/>, <see cref="Left"/>)</c> items at the counts frozen at the cut, cutting an
  /// uncut bed first; a kiln bed digs as many charge items as <see cref="DigItems"/> burden items lay. The dig that
  /// takes the last item empties the bed and carries <see cref="Returned"/>.
  /// </summary>
  /// <param name="limit">Most items the dig may take, below the usual size; at least 1.</param>
  /// <returns>The dig, or null on a bed that does not <see cref="Mixes"/>.</returns>
  public BedDig? Dig(int limit = int.MaxValue) {
    Cut();
    if (!_cut)
      return null;

    int size = Kind == BedKind.Kiln ? DigItems * BurdenLaid : DigItems;
    int units = Math.Min(Math.Min(size, Math.Max(1, limit)), _left);
    _left -= units;
    BedDig dig = Frozen(units, _left == 0 ? Returned() : null);
    if (_left == 0)
      Reset();
    return dig;
  }

  /// <summary>The stamp a dig of this bed carries: from the counts frozen at the cut, or the laid counts before it.</summary>
  public BurdenMix DigMix {
    get {
      (float ore, float flux) = _cut ? (_oreAtCut, _fluxAtCut) : Stamped();
      return new BedDig(0, ore, flux).Mix;
    }
  }

  /// <summary>A dig of <paramref name="units"/> items at the counts and fuel frozen at the cut.</summary>
  public BedDig Frozen(int units, IReadOnlyList<BedLayer>? returned = null) =>
    new(
      units,
      _oreAtCut,
      _fluxAtCut,
      returned,
      FuelHeat,
      _layers
        .Where(l => l.Role is BedRole.Ore or BedRole.Flint)
        .Select(l => l.Code)
        .Concat(
          _layers
            .Where(l => l.Role == BedRole.KilnCharge)
            .Select(l => l.ChargeOre ?? "")
        )
        .FirstOrDefault(),
      Kind == BedKind.Kiln
    );

  /// <summary>
  /// One stack of <c>iiex:burden</c> of <paramref name="units"/> burden items stamped from the ore and flux
  /// counts. The fuel fraction is always 0: the furnace reads carbon from the charge column's fuel
  /// bands and nowhere else.
  /// </summary>
  public static ItemStack MakeBurden(
    Item item,
    int units,
    float ore,
    float flux
  ) {
    var stack = new ItemStack(item, units);
    Burden.Write(stack, new BedDig(units, ore, flux).Mix);
    return stack;
  }

  private void Reset() {
    _layers.Clear();
    _cut = false;
    _oreAtCut = 0;
    _fluxAtCut = 0;
    _left = 0;
  }

  /// <inheritdoc/>
  public void ToTree(ITreeAttribute tree) {
    var layers = new TreeAttribute();
    for (int i = 0; i < _layers.Count; i++) {
      var row = new TreeAttribute();
      row.SetString("code", _layers[i].Code);
      row.SetInt("count", _layers[i].Count);
      row.SetInt("role", (int)_layers[i].Role);
      row.SetFloat("value", _layers[i].Value);
      row.SetFloat("share", _layers[i].Share);
      if (_layers[i].ChargeOre is { } chargeOre)
        row.SetString("chargeOre", chargeOre);
      layers[i.ToString()] = row;
    }
    tree["layers"] = layers;
    tree.SetBool("cut", _cut);
    tree.SetFloat("oreAtCut", _oreAtCut);
    tree.SetFloat("fluxAtCut", _fluxAtCut);
    tree.SetInt("left", _left);
  }

  /// <inheritdoc/>
  /// <remarks>A layer whose code no longer names an item or block in <paramref name="world"/> is dropped and
  /// logged; a null world keeps every layer.</remarks>
  public void FromTree(ITreeAttribute tree, IWorldAccessor world) =>
    FromTreeKeeping(tree, ExTree.CodeFilter(world, "a bedding bed's layer"));

  /// <summary>Replaces the bed with what <paramref name="tree"/> holds, leaving out each layer whose code
  /// <paramref name="keep"/> refuses.</summary>
  internal void FromTreeKeeping(
    ITreeAttribute tree,
    System.Func<string?, bool> keep
  ) {
    Reset();
    if (tree.GetTreeAttribute("layers") is { } layers)
      for (int i = 0; layers.GetTreeAttribute(i.ToString()) is { } row; i++)
        if (keep(row.GetString("code")))
          _layers.Add(
            new BedLayer(
              row.GetString("code"),
              row.GetInt("count"),
              (BedRole)row.GetInt("role"),
              row.GetFloat("value", 1f),
              row.GetFloat("share"),
              row.GetString("chargeOre")
            )
          );
    _cut = tree.GetBool("cut");
    _oreAtCut = tree.GetFloat("oreAtCut", tree.GetInt("oreAtCut"));
    _fluxAtCut = tree.GetFloat("fluxAtCut", tree.GetInt("fluxAtCut"));
    _left = tree.GetInt("left");
  }
}
