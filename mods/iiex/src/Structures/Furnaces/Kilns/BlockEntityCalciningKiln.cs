using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.Kilns;

/// <summary>
/// The calcining kiln: a shaft of eight columns round a central pillar, roasting ironstone for the
/// blast furnace. Each open column burns the fuel stamped in its kiln charge, a band at a time from the
/// bottom, and the band comes out roasted, as its ore, or fused to clinker by the heat it reached.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCalciningKiln : BlockEntityRetortFurnace {
  #region Geometry

  /// <summary>The core under the cone; the shaft is the ring of columns round the pillar above it.</summary>
  protected override Vec3i ShaftCentre => new(0, 0, 0);

  /// <summary>The shaft column whose lowest cell a draw eye adjoins.</summary>
  /// <param name="eye">The eye's world cell, in the placed structure.</param>
  /// <returns>The column's structure-local (X, Z), the key in <see cref="BlockEntityFurnaceCore.ShaftColumns"/>.</returns>
  public (int X, int Z) ColumnOfEye(BlockPos eye) {
    Vec3i local = LocalOf(eye);
    return Math.Abs(local.X) == 2
      ? (local.X - Math.Sign(local.X), local.Z)
      : (local.X, local.Z - Math.Sign(local.Z));
  }

  /// <summary>The cell of the draw eye of column <paramref name="column"/>, structure-local; the inverse of <see cref="ColumnOfEye"/>.</summary>
  private static Vec3i EyeCellOf((int X, int Z) column) =>
    Math.Abs(column.Z) == 1
      ? new Vec3i(column.X, 1, 2 * column.Z)
      : new Vec3i(2 * column.X, 1, 0);

  private BlockEntityKilnEye? EyeOf((int X, int Z) column) =>
    Api?.World.BlockAccessor.GetBlockEntity(GlobalOf(EyeCellOf(column)))
    as BlockEntityKilnEye;

  /// <summary>Whether the draw eye of <paramref name="column"/> stands open; a missing eye reads as shut.</summary>
  /// <param name="column">The column's structure-local (X, Z), a key of <see cref="BlockEntityFurnaceCore.ShaftColumns"/>.</param>
  public bool ColumnOpen((int X, int Z) column) =>
    EyeOf(column) is { IsVenting: true };

  /// <summary>The share of an open eye's air that <paramref name="column"/> draws: all of it with the door open, <see cref="IiexConfig.KilnRegisterAirFactor"/> of it with the door shut and the register open, none otherwise.</summary>
  private float ColumnAir((int X, int Z) column) =>
    EyeOf(column) switch {
      { IsVenting: true } => 1f,
      { RegisterOpen: true } => IiexValues.KilnRegisterAirFactor,
      _ => 0f,
    };

  #endregion

  #region Charge

  /// <summary>Whether <paramref name="stack"/> is the kiln charge; raw ore, coal and the kiln's own products are not.</summary>
  public override bool IsChargeItem(ItemStack? stack) => KilnCharge.Is(stack);

  /// <summary>Whether <paramref name="material"/> may stand in a column: the kiln charge and what it becomes -
  /// roasted ironstone, clinker, flint, calcined flint and the ore a lean band returns.</summary>
  public override bool IsChargeCode(string? material) =>
    material is { Length: > 0 }
    && (
      material == ChargeMaterial
      || material == ClinkerMaterial
      || material == BeddingBed.RoastedOreCode
      || material == BeddingBed.FlintCode
      || material == BeddingBed.CalcinedFlintCode
      || material == KilnItemDefinitions.ClinkerCrushesTo
      || IronOreCompat.IsCrushedIronOre(material)
    );

  /// <summary>Reads every band toward the total and the fill; no band is rejected, so a product never stalls the kiln.</summary>
  protected override int ReadChargeMix(
    object chargeHandle,
    out bool isFull,
    out BurdenMix mix,
    out int rejectedCount
  ) {
    int total = ShaftColumns.Values.Sum(column => column.TotalUnits);
    mix = new BurdenMix(0f, 0f, total);
    isFull = total >= ChargeCapacityUnits;
    rejectedCount = 0;
    return total;
  }

  #endregion

  #region Tunables

  protected override float MeltingPoint => IiexValues.KilnLightC;

  /// <summary>The roast starts at lighting, with no wait above <see cref="MeltingPoint"/>.</summary>
  protected override float MeltStartDelayHours => 0f;

  /// <summary>No floor: a kiln of any fill stays lit while a column burns.</summary>
  protected override int DisruptionMixFloor => 0;

  #endregion

  #region Roast

  private const string ChargeMaterial =
    $"iiex:{KilnItemDefinitions.ChargeCode}";
  private const string ClinkerMaterial =
    $"iiex:{KilnItemDefinitions.ClinkerCode}";

  // Fuel heat value per ore unit at or below which a band counts as spent.
  private const float FuelEpsilon = 1e-6f;

  /// <summary>Whether each column burned fuel in its last cycle, by structure-local (X, Z).</summary>
  private readonly Dictionary<(int X, int Z), bool> _burning = [];

  /// <summary>The columns a flame has lit and that have not gone out, by structure-local (X, Z).</summary>
  private readonly HashSet<(int X, int Z)> _lit = [];

  // Machine seconds each lit column has gone with no fuel in its fire zone; a column holding fuel has no entry.
  private readonly Dictionary<(int X, int Z), float> _fuelless = [];

  /// <summary>How many columns burned fuel in their last cycle.</summary>
  public int BurningColumns => _burning.Values.Count(burning => burning);

  /// <summary>How many columns a flame has lit and that have not gone out.</summary>
  public int LitColumns => _lit.Count;

  /// <summary>How many lit columns are banked: door and register shut, so no air reaches them.</summary>
  public int BankedColumns => _lit.Count(column => ColumnAir(column) <= 0f);

  /// <summary>Whether a flame held to the eye of <paramref name="column"/> would light it: the structure stands, the eye is open, the column is not already lit and its bottom band is kiln charge.</summary>
  /// <param name="column">The column's structure-local (X, Z), a key of <see cref="BlockEntityFurnaceCore.ShaftColumns"/>.</param>
  public bool CanLightColumn((int X, int Z) column) =>
    StructureComplete
    && !_lit.Contains(column)
    && ColumnOpen(column)
    && ShaftColumns.TryGetValue(column, out ChargeColumn? charge)
    && charge.Segments.Count > 0
    && charge.Segments[0].Material == ChargeMaterial;

  /// <summary>Lights <paramref name="column"/> at any fill and, when the kiln is out, the core with it; the roast runs from this call.</summary>
  /// <param name="column">The column's structure-local (X, Z), a key of <see cref="BlockEntityFurnaceCore.ShaftColumns"/>.</param>
  /// <returns>False when <see cref="CanLightColumn"/> is false.</returns>
  public bool TryLightColumn((int X, int Z) column) {
    if (!CanLightColumn(column))
      return false;
    _lit.Add(column);
    _fuelless.Remove(column);
    if (State == FurnaceState.Idle)
      Ignite();
    MarkDirty(true);
    return true;
  }

  /// <summary>Lights the column of the open eye at <paramref name="tapPos"/>.</summary>
  public override bool TryLightFromTap(BlockPos tapPos) =>
    TryLightColumn(ColumnOfEye(tapPos));

  /// <summary>A hot kiln never catches on its own; only a flame at an eye lights it.</summary>
  protected override bool TryIgniteCharge(object chargeHandle) => false;

  /// <summary>The kiln is at heat while any column is lit.</summary>
  protected override bool AtMeltingTemperature(object chargeHandle) =>
    _lit.Count > 0;

  /// <summary>Roasts every lit column for <paramref name="dt"/> game hours: a column with its door open burns, with the register open alone it burns at <see cref="IiexConfig.KilnRegisterAirFactor"/>, with both shut it smoulders and cools. A lit column holding no fuel in its fire zone for <see cref="IiexConfig.KilnFireOutSec"/> goes out, and the kiln goes out with its last lit column or when the structure is incomplete; the charge stays.</summary>
  protected override void SmeltCycle(object chargeHandle, float dt) {
    if (Api is not { Side: EnumAppSide.Server } || dt <= 0f)
      return;

    if (!StructureComplete) {
      Extinguish();
      return;
    }

    float seconds = dt * GameTime.MachineSecondsPerHour;
    bool changed = false;
    foreach (var (key, column) in ShaftColumns) {
      bool lit = _lit.Contains(key);
      float air = lit ? ColumnAir(key) : 0f;
      changed |= RoastColumn(
        column,
        seconds,
        air,
        out bool burned,
        out bool holdsFuel,
        out bool smouldering
      );
      if (lit && air <= 0f && !smouldering) {
        _lit.Remove(key);
        changed = true;
      }
      _burning[key] = burned;

      if (!_lit.Contains(key)) {
        _fuelless.Remove(key);
        continue;
      }
      if (holdsFuel) {
        changed |= _fuelless.Remove(key);
        continue;
      }
      float fuelless = _fuelless.GetValueOrDefault(key) + seconds;
      changed = true;
      if (fuelless >= IiexValues.KilnFireOutSec) {
        _lit.Remove(key);
        _fuelless.Remove(key);
      } else
        _fuelless[key] = fuelless;
    }

    if (State != FurnaceState.Idle && _lit.Count == 0) {
      Extinguish();
      return;
    }

    if (!changed)
      return;
    SyncChargeBlocks();
    MarkDirty(true);
  }

  /// <summary>Cools the column's bands, then burns <paramref name="seconds"/> of fuel, scaled by <paramref name="air"/>, from its lowest fuelled band in the fire zone.</summary>
  /// <param name="holdsFuel">Whether the fire zone held fuel at the start or at the end of the step.</param>
  /// <param name="smouldering">With no air: whether the lowest fuelled band in the fire zone is still at or above <see cref="IiexConfig.KilnLightC"/> after cooling.</param>
  /// <returns>Whether the column's bands changed.</returns>
  private bool RoastColumn(
    ChargeColumn column,
    float seconds,
    float air,
    out bool burned,
    out bool holdsFuel,
    out bool smouldering
  ) {
    int band = Math.Max(1, IiexValues.ChargeItemsPerBand);
    int zone = IiexValues.KilnFireBlocks * Math.Max(1, ChargeUnitsPerBlock);
    float cooled = IiexValues.KilnCoolPerSecond * seconds;

    var bands = new List<ChargeSegment>(column.Segments.Count);
    foreach (ChargeSegment segment in column.Segments)
      bands.Add(
        air > 0f && IsFuelled(segment)
          ? segment
          : segment with {
            Temperature = Math.Max(_ambientTemp, segment.Temperature - cooled),
          }
      );

    burned = false;
    holdsFuel = LowestFuelled(bands, zone, out _) >= 0;
    float burn = IiexValues.KilnFuelBurnPerSecond * seconds * air;
    while (burn > 0f) {
      int at = LowestFuelled(bands, zone, out int start);
      if (at < 0)
        break;

      ChargeSegment lowest = bands[at];
      int units = Math.Min(Math.Min(band, lowest.Units), zone - start);
      if (units < lowest.Units) {
        bands.Insert(at + 1, lowest with { Units = lowest.Units - units });
        lowest = lowest with { Units = units };
      }
      bands[at] = Burn(lowest, ref burn);
      burned = true;
    }

    int burning = LowestFuelled(bands, zone, out _);
    holdsFuel |= burning >= 0;
    smouldering =
      burning >= 0 && bands[burning].Temperature >= IiexValues.KilnLightC;

    if (bands.SequenceEqual(column.Segments))
      return false;

    column.Take(column.TotalUnits);
    foreach (ChargeSegment segment in bands)
      column.Push(
        segment.Material,
        segment.Units,
        segment.Temperature,
        segment.Mix,
        segment.Round,
        segment.Ore
      );
    return true;
  }

  /// <summary>The index of the lowest fuelled band that starts inside the lowest <paramref name="zone"/> units, or -1; <paramref name="start"/> is the units under it.</summary>
  private static int LowestFuelled(
    List<ChargeSegment> bands,
    int zone,
    out int start
  ) {
    start = 0;
    for (int i = 0; i < bands.Count && start < zone; i++) {
      if (IsFuelled(bands[i]))
        return i;
      start += bands[i].Units;
    }
    return -1;
  }

  private static bool IsFuelled(ChargeSegment segment) =>
    segment.Material == ChargeMaterial && segment.Mix.Fuel > FuelEpsilon;

  /// <summary>Burns fuel from <paramref name="band"/> out of <paramref name="burn"/> (fuel heat value) and
  /// returns what the band is after it: still burning, clinker, roasted ore, or its own ore back; a flint band never fuses, its heat stops at <see cref="IiexConfig.KilnClinkerC"/> and it comes out calcined flint at or above <see cref="IiexConfig.KilnCalcineC"/>, else flint.</summary>
  private static ChargeSegment Burn(ChargeSegment band, ref float burn) {
    float heat = IiexValues.KilnHeatPerFuelUnit;
    float clinker = IiexValues.KilnClinkerC;
    float fuel = band.Mix.Fuel;

    float perUnit = Math.Min(fuel, burn / band.Units);
    float toClinker = Math.Max(0f, (clinker - band.Temperature) / heat);
    bool fused = toClinker <= perUnit;
    if (fused)
      perUnit = toClinker;
    bool spent = fuel - perUnit <= FuelEpsilon;

    burn = spent || fused ? burn - (perUnit * band.Units) : 0f;
    float temperature = fused ? clinker : band.Temperature + (perUnit * heat);

    bool flint = band.Ore == BeddingBed.FlintCode;
    if (fused && !flint)
      return band with {
        Material = ClinkerMaterial,
        Temperature = clinker,
        Mix = default,
        Ore = "",
      };
    if (spent || fused)
      return band with {
        Material =
          flint
            ? (
              temperature >= IiexValues.KilnCalcineC
                ? BeddingBed.CalcinedFlintCode
                : BeddingBed.FlintCode
            )
          : temperature >= IiexValues.KilnRoastC ? BeddingBed.RoastedOreCode
          : band.Ore.Length > 0 ? band.Ore
          : KilnItemDefinitions.ClinkerCrushesTo,
        Temperature = temperature,
        Mix = default,
        Ore = "",
      };
    return band with {
      Temperature = temperature,
      Mix = band.Mix with { Fuel = fuel - perUnit },
    };
  }

  /// <summary>The charge stays as it stands; <see cref="CoolBands"/> cools its bands over game time.</summary>
  protected override void BurnOutCharge() { }

  /// <summary>Clears the lit columns with the fire.</summary>
  protected override void ExtinguishResidue() {
    _lit.Clear();
    _burning.Clear();
    _fuelless.Clear();
    base.ExtinguishResidue();
  }

  protected override void OnProductionTick(float dt) {
    base.OnProductionTick(dt);
    if (Api is { Side: EnumAppSide.Server } && State == FurnaceState.Idle)
      CoolBands((float)TickGameHours * GameTime.MachineSecondsPerHour);
  }

  /// <summary>Cools every band of an out kiln toward ambient by <paramref name="seconds"/> of <see cref="IiexConfig.KilnCoolPerSecond"/>.</summary>
  private void CoolBands(float seconds) {
    float cooled = IiexValues.KilnCoolPerSecond * seconds;
    bool changed = false;
    foreach (ChargeColumn column in ShaftColumns.Values) {
      var bands = column
        .Segments.Select(segment =>
          segment with {
            Temperature = Math.Max(_ambientTemp, segment.Temperature - cooled),
          }
        )
        .ToList();
      if (bands.SequenceEqual(column.Segments))
        continue;
      column.Take(column.TotalUnits);
      foreach (ChargeSegment segment in bands)
        column.Push(
          segment.Material,
          segment.Units,
          segment.Temperature,
          segment.Mix,
          segment.Round,
          segment.Ore
        );
      changed = true;
    }
    if (!changed)
      return;
    SyncChargeBlocks();
    MarkDirty(true);
  }

  #endregion

  #region Draw

  /// <summary>The shaft column a charge cell of the kiln belongs to.</summary>
  /// <param name="cell">A world cell of the placed structure.</param>
  /// <returns>The column's structure-local (X, Z).</returns>
  public (int X, int Z) ColumnOfCell(BlockPos cell) {
    Vec3i local = LocalOf(cell);
    return (local.X, local.Z);
  }

  /// <summary>Where a band drawn from <paramref name="column"/> lands: the middle of its eye's cell.</summary>
  /// <param name="column">The column's structure-local (X, Z), a key of <see cref="BlockEntityFurnaceCore.ShaftColumns"/>.</param>
  public Vec3d EyeDropAt((int X, int Z) column) =>
    GlobalOf(EyeCellOf(column)).ToVec3d().Add(0.5, 0.5, 0.5);

  /// <summary>Lifts <see cref="IiexConfig.ChargeItemsPerBand"/> units off the bottom of <paramref name="column"/>, from its lowest material only, as one stack of whole items with its stamp; the heat is lost. Under one item of that material is taken and yields nothing.</summary>
  /// <param name="column">The column's structure-local (X, Z), a key of <see cref="BlockEntityFurnaceCore.ShaftColumns"/>.</param>
  /// <returns>The stack, or null when the column is empty, its bottom material resolves to no item or too little of it lies there.</returns>
  public ItemStack? DrawBand((int X, int Z) column) {
    if (
      Api?.World is not { } world
      || !ShaftColumns.TryGetValue(column, out ChargeColumn? charge)
    )
      return null;

    ItemStack? stack = BlockEntityChargePile.TakeItems(
      world,
      this,
      charge,
      0,
      charge.TotalUnits,
      IiexValues.ChargeItemsPerBand,
      fromBottom: true,
      out bool taken
    );
    if (!taken)
      return null;

    SyncChargeBlocks();
    MarkDirty(true);
    return stack;
  }

  #endregion

  #region Persistence

  // Calls base.DeclareState first; it declares the core's internalTemp, heat-balance and column state.
  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state.Tree(
      "kilnColumns",
      tree => {
        var keys = _burning.Keys.ToList();
        tree.SetInt("kilnColumns", keys.Count);
        for (int i = 0; i < keys.Count; i++) {
          tree.SetInt("kilnColumnX" + i, keys[i].X);
          tree.SetInt("kilnColumnZ" + i, keys[i].Z);
          tree.SetBool("kilnColumnBurning" + i, _burning[keys[i]]);
        }
        tree.SetInt("kilnLit", _lit.Count);
        int lit = 0;
        foreach (var (x, z) in _lit) {
          tree.SetInt("kilnLitX" + lit, x);
          tree.SetInt("kilnLitZ" + lit, z);
          tree.SetFloat(
            "kilnLitFuelless" + lit,
            _fuelless.GetValueOrDefault((x, z))
          );
          lit++;
        }
      },
      (tree, _) => {
        _burning.Clear();
        int count = tree.GetInt("kilnColumns");
        for (int i = 0; i < count; i++)
          _burning[
            (tree.GetInt("kilnColumnX" + i), tree.GetInt("kilnColumnZ" + i))
          ] = tree.GetBool("kilnColumnBurning" + i);
        _lit.Clear();
        _fuelless.Clear();
        int lit = tree.GetInt("kilnLit");
        for (int i = 0; i < lit; i++) {
          var key = (tree.GetInt("kilnLitX" + i), tree.GetInt("kilnLitZ" + i));
          _lit.Add(key);
          float fuelless = tree.GetFloat("kilnLitFuelless" + i);
          if (fuelless > 0f)
            _fuelless[key] = fuelless;
        }
      }
    );
  }

  #endregion

  #region HUD

  protected override void AppendReadyInfo(StringBuilder sb) =>
    sb.AppendLine(Lang.Get("iiex:kiln-ready"));

  /// <summary>An out kiln reads charged when it holds any charge and not lit when empty, with its fill.</summary>
  protected override void AppendNotLitInfo(StringBuilder sb) {
    if (ShaftColumns.Values.Sum(column => column.TotalUnits) > 0)
      AppendReadyInfo(sb);
    else
      sb.AppendLine(Lang.Get("iiex:kiln-notlit"));
    AppendFill(sb);
  }

  /// <summary>The columns burning and banked, of the columns the kiln has, and the fill.</summary>
  protected override void AppendHeatExtras(StringBuilder sb) {
    sb.AppendLine(
      Lang.Get("iiex:kiln-burning", BurningColumns, ShaftColumns.Count)
    );
    sb.AppendLine(Lang.Get("iiex:kiln-banked", BankedColumns));
    AppendFill(sb);
  }

  private void AppendFill(StringBuilder sb) =>
    sb.AppendLine(
      Lang.Get(
        "iiex:kiln-fill",
        ShaftColumns.Values.Sum(column => column.TotalUnits),
        ChargeCapacityUnits
      )
    );

  /// <summary>Appends what a draw eye tells of its column: the fire and its height above the eye, the bottom band and the roasted bands under the fire.</summary>
  /// <param name="column">The column's structure-local (X, Z), a key of <see cref="BlockEntityFurnaceCore.ShaftColumns"/>.</param>
  public void AppendColumnInfo(StringBuilder sb, (int X, int Z) column) {
    if (!ShaftColumns.TryGetValue(column, out ChargeColumn? charge))
      return;

    List<ChargeSegment> bands = [.. charge.Segments];
    int zone = IiexValues.KilnFireBlocks * Math.Max(1, ChargeUnitsPerBlock);
    int fire = LowestFuelled(bands, zone, out int start);
    if (!_lit.Contains(column) || fire < 0)
      sb.AppendLine(Lang.Get(IiexLang.KilneyeFireOut));
    else if (ColumnAir(column) <= 0f)
      sb.AppendLine(Lang.Get(IiexLang.KilneyeFireBanked));
    else {
      float heat = bands[fire].Temperature;
      sb.AppendLine(
        Lang.Get(IiexLang.KilneyeFire, Lang.Get(HeatWord(heat)), (int)heat)
      );
    }
    if (_lit.Contains(column) && fire >= 0)
      sb.AppendLine(
        Lang.Get(
          IiexLang.KilneyeFireHeight,
          start / (float)Math.Max(1, ChargeUnitsPerBlock)
        )
      );

    sb.AppendLine(
      bands.Count == 0
        ? Lang.Get(IiexLang.KilneyeBottomNone)
        : Lang.Get(IiexLang.KilneyeBottom, MaterialName(bands[0].Material))
    );

    int under = fire < 0 ? bands.Count : fire;
    int roasted = bands
      .Take(under)
      .Where(band =>
        band.Material
          is BeddingBed.RoastedOreCode
            or BeddingBed.CalcinedFlintCode
      )
      .Sum(band => band.Units);
    sb.AppendLine(
      Lang.Get(
        IiexLang.KilneyeRoasted,
        roasted / Math.Max(1, IiexValues.ChargeItemsPerBand)
      )
    );
  }

  private static string HeatWord(float heat) =>
    heat < IiexValues.KilnLightC ? IiexLang.KilneyeHeatDark
    : heat < IiexValues.KilnRoastC ? IiexLang.KilneyeHeatDullred
    : heat < IiexValues.KilnClinkerC ? IiexLang.KilneyeHeatRed
    : IiexLang.KilneyeHeatBright;

  private static string MaterialName(string material) {
    var code = new AssetLocation(material);
    return Lang.Get($"{code.Domain}:item-{code.Path}");
  }

  #endregion
}
