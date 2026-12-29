using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Machines;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>
/// A furnace whose charge stands in a vertical column over the raceway and descends through it,
/// blown through tuyeres, pooling a molten product poured out through two taps. Covers the cold
/// and hot blast furnaces and the cupola.
/// </summary>
public abstract class BlockEntityShaftFurnace : BlockEntityFurnaceCore {
  /// <summary>Fractional charge unit carried between ticks, in charge units.</summary>
  private float _meltCarry;

  /// <summary>
  /// Carbon the raceways burned this tick, in charge units; not saved. <see cref="CirculateGas"/>
  /// must run before <see cref="SmeltCycle"/>.
  /// </summary>
  private float _carbonBurnedThisTick;

  /// <summary>The carbon the raceways took this tick before whole charge units are burned out of the columns, so it does
  /// not step with them; 0 when the tick burned nothing.</summary>
  private float _carbonConsumedThisTick;
  private bool _drainedThisTick;

  /// <summary>Carbon each column's zone has spent but not yet drawn off whole units, in carbon units.</summary>
  private readonly Dictionary<(int X, int Z), float> _carbonCarry = [];

  /// <summary>Burden each column's zone has been planned to melt but not yet drawn off whole units, in charge units.</summary>
  private readonly Dictionary<(int X, int Z), float> _burdenCarry = [];

  /// <summary>Burden units each column is to melt this tick, planned by <see cref="CirculateGas"/> before the carbon burns.</summary>
  private readonly Dictionary<(int X, int Z), float> _meltPlan = [];

  /// <summary>Whether this tick burned the melting zone's last carbon, so the zone's warm burden goes with it.</summary>
  private bool _zoneEndsThisTick;

  /// <summary>The melting zone's round as <see cref="CirculateGas"/> read it, kept for the melt that follows the burn in the same tick.</summary>
  private int _tickZoneRound = int.MaxValue;

  #region Tunables

  protected override float MeltingPoint => IiexValues.BfIronMeltingPoint;

  /// <summary>Zero: unused on this branch, whose campaign ends when the shaft's carbon is gone.</summary>
  protected sealed override float MaxFuelBurnHours => 0f;

  /// <summary>Zero on this branch: the counter-current model already warms the charge band by band.</summary>
  protected sealed override float MeltStartDelayHours => 0f;

  /// <summary>Zero and unused: <see cref="MeltsPerTick"/> is true here.</summary>
  protected sealed override float MeltIntervalHours => 0f;

  /// <summary>The share of the raceway's carbon that is coke, 1 when the raceway holds no fuel; the rest is charcoal.</summary>
  protected float RacewayCokeShare(object chargeHandle) {
    float coke = 0f;
    float charcoal = 0f;
    var columns = ColumnsOf(chargeHandle);
    int zone = ZoneRoundOf(columns);
    foreach (ChargeColumn column in columns.Values)
      foreach (ChargeSegment segment in ZoneOf(column, zone)) {
        if (!IsFuelCode(segment.Material))
          continue;
        float carbon = segment.Units * CarbonPerUnit(segment.Material);
        if (FuelBedRegistry.For(segment.Material)?.As == FuelKind.Charcoal)
          charcoal += carbon;
        else
          coke += carbon;
      }
    float total = coke + charcoal;
    return total > 0f ? coke / total : 1f;
  }

  /// <summary>Blast resistance between charcoal's <see cref="IiexConfig.BfBlastDemandKCharcoal"/> and coke's
  /// <see cref="IiexConfig.BfBlastDemandKCoke"/>, by the carbon at the raceway, times one more for every
  /// <see cref="IiexConfig.BfTightSpanC"/> the flame stands over the melt point by <see cref="IiexConfig.BfTightMarginC"/>.</summary>
  protected override float BlastDemandK(object chargeHandle) =>
    Mix(
      IiexValues.BfBlastDemandKCharcoal,
      IiexValues.BfBlastDemandKCoke,
      RacewayCokeShare(chargeHandle)
    )
    * (
      1f
      + Math.Max(
        0f,
        _internalTemp
          - (IiexValues.BfIronMeltingPoint + IiexValues.BfTightMarginC)
      ) / Math.Max(1f, IiexValues.BfTightSpanC)
    );

  /// <summary>Air need between charcoal's <see cref="IiexConfig.BfBlastNeedCharcoal"/> and coke's
  /// <see cref="IiexConfig.BfBlastNeedCoke"/>, by the carbon at the raceway.</summary>
  protected override float BlastNeedLps(object chargeHandle) =>
    Mix(
      IiexValues.BfBlastNeedCharcoal,
      IiexValues.BfBlastNeedCoke,
      RacewayCokeShare(chargeHandle)
    );

  private static float Mix(float charcoal, float coke, float cokeShare) =>
    charcoal + (coke - charcoal) * cokeShare;

  /// <summary>Charge capacity: chargeable cell count times the block quantum.</summary>
  protected sealed override int ChargeCapacityUnits =>
    ChargeableCells.Count * Math.Max(1, ChargeUnitsPerBlock);

  /// <summary>The charge stands in a column and descends in layers.</summary>
  protected sealed override bool ShaftHoldsLayeredCharge => true;

  // Product identity and per-cycle tunables are virtual; the cupola overrides them for cast iron.

  /// <summary>Metal token the lower tap pours, resolved through <see cref="MetalRegistry"/>.</summary>
  protected virtual string MetalProductCode => "pigiron";

  /// <summary>Molten product (units) rendered per charge unit of a band carrying <paramref name="mix"/>: a burden item's laid items over its charge units.</summary>
  protected virtual float ProductPerUnit(BurdenMix mix) =>
    LaidIronPerUnit(mix) * (1f - BurdenFlux.IronLost(mix, FluxCokeShare));

  private float LaidIronPerUnit(BurdenMix mix) =>
    IiexValues.BfIronPerOreUnit * LaidItemsPerChargeUnit * OreShareOf(mix);

  /// <summary>Iron (units) a charge unit of <paramref name="mix"/> sends to the slag for want of flux; 0 on the
  /// cupola.</summary>
  private float SlaggedIronPerUnit(BurdenMix mix) =>
    ReadsMeltingZone
      ? LaidIronPerUnit(mix) * BurdenFlux.IronLost(mix, FluxCokeShare)
      : 0f;

  // The client burns nothing, so it reads the share off its columns.
  private float FluxCokeShare =>
    Api?.Side == EnumAppSide.Client
      ? RacewayCokeShare(ShaftColumns)
      : _racewayCokeShare;

  /// <inheritdoc/>
  protected override float FluxHeatLoss(bool meltingZone) {
    if (!ReadsMeltingZone)
      return 0f;
    var columns = ShaftColumns;
    if (!meltingZone)
      return BurdenFlux.HeatLoss(
        columns.Values.SelectMany(column => column.Segments),
        RacewayCokeShare(columns)
      );
    int zone = ZoneRoundOf(columns);
    return BurdenFlux.HeatLoss(
      columns.Values.SelectMany(column => ZoneOf(column, zone)),
      _racewayCokeShare
    );
  }

  /// <summary>Molten slag (units) rendered per charge unit of a band carrying <paramref name="mix"/>.</summary>
  protected virtual float SlagPerUnit(BurdenMix mix) =>
    Mix(
      IiexValues.BfSlagPerOreUnitCharcoal,
      IiexValues.BfSlagPerOreUnit,
      _racewayCokeShare
    )
    * LaidItemsPerChargeUnit
    * (OreShareOf(mix) + BurdenFlux.ExcessSlag(mix, FluxCokeShare));

  /// <summary>The grade of the melting zone's burden by the band of the fuel burning there; while the zone is all
  /// fuel, of the burden in the oldest round that holds any. The whole charge's on the cupola.</summary>
  public override string BurdenGradeKey {
    get {
      if (!ReadsMeltingZone)
        return base.BurdenGradeKey;
      var columns = ShaftColumns;
      int zone = ZoneRoundOf(columns);
      var burden = columns
        .Values.SelectMany(column => ZoneOf(column, zone))
        .Where(segment => !IsFuelCode(segment.Material))
        .ToList();
      if (burden.Count == 0)
        burden =
          columns
            .Values.SelectMany(column => column.Segments)
            .Where(segment => !IsFuelCode(segment.Material))
            .GroupBy(segment => segment.Round)
            .MinBy(round => round.Key)
            ?.ToList()
          ?? burden;

      float iron = 0f;
      float flux = 0f;
      float fuel = 0f;
      foreach (ChargeSegment segment in burden)
        Accumulate(segment, ref iron, ref flux, ref fuel);
      return Structures.BeddingFloor.Burden.ProfileLangKey(
        new BurdenMix(iron, flux, 0f),
        RacewayCokeShare(columns)
      );
    }
  }

  /// <summary>Laid ore and lime items one charge unit of burden stands for.</summary>
  private float LaidItemsPerChargeUnit =>
    IiexValues.BurdenLaidItemsPerItem
    / (float)ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock);

  /// <summary>Whether an item of <paramref name="material"/> takes a fuel item's volume in a column: every fuel and the burden item.</summary>
  protected override bool TakesFuelVolume(string? material) =>
    base.TakesFuelVolume(material)
    || Structures.BeddingFloor.Burden.IsCode(material);

  /// <summary>
  /// Charge-unit scale: how many of this furnace's charge units one blast-furnace charge item is
  /// worth.
  /// </summary>
  protected float ChargeUnitScale =>
    Math.Max(
      1f,
      ChargeUnitsPerBlock
        / (float)
          Math.Max(
            1,
            IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock
          )
    );

  private const string CharcoalCode = "game:charcoal";
  private const string CokeCode = "game:coke";

  /// <summary>Period seconds of air a machine second counts: a game hour is 120 machine seconds and burns the period hour's 3600 s of air.</summary>
  private const float PeriodSecondsPerMachineSecond = 30f;

  // The blast furnace's wall and charge, J/K; over its 63 W/K wall loss and the 30 it gives ShaftBankTauHours.
  private const double ShaftHeatCapacity = 125e6;

  // kg of free air a m3, kg of furnace gas a kg of air, and that gas's specific heat in J/(kg K).
  private const double AirDensity = 1.29;
  private const double GasPerAir = 1.17;
  private const double GasSpecificHeat = 1250;

  /// <summary>Fuel burned per m3 of period air, in carbon units, at the raceway's mix of charcoal and coke.</summary>
  private float CarbonPerAirM3(float cokeShare) =>
    Mix(
      IiexValues.BfFuelPerUnitCharcoal
        * IiexValues.BfMakePerAirCharcoal
        * CarbonPerItem(CharcoalCode),
      IiexValues.BfFuelPerUnitCoke
        * IiexValues.BfMakePerAirCoke
        * CarbonPerItem(CokeCode),
      cokeShare
    );

  /// <summary>
  /// Carbon the raceways want this tick, in charge units: the blast air taken
  /// (<see cref="BlockEntityFurnaceCore.BlastFlowLps"/>) times the fuel the air burns, counted per machine second.
  /// A blast furnace under the banked rate burns that rate instead and makes nothing from it.
  /// </summary>
  protected virtual float RacewayCarbonWanted(object chargeHandle, float dt) =>
    CarbonForAir(chargeHandle, BlastFlowLps, dt);

  /// <summary>The carbon the raceways took this tick over what the furnace's full air need takes over the same span.</summary>
  protected override float BurnFraction(object chargeHandle, float dt) {
    float full = CarbonForAir(chargeHandle, BlastNeedLps(chargeHandle), dt);
    return full > 0f ? Math.Clamp(_carbonConsumedThisTick / full, 0f, 1f) : 0f;
  }

  /// <summary>Carbon, in charge units, that <paramref name="flowLps"/> of free air burns over <paramref name="dt"/> real seconds.</summary>
  private float CarbonForAir(object chargeHandle, float flowLps, float dt) =>
    flowLps
    / 1000f
    * PeriodSecondsPerMachineSecond
    * dt
    * CarbonPerAirM3(RacewayCokeShare(chargeHandle))
    * ChargeUnitScale;

  private readonly BankCurve _bank = new();

  // Game hours a lit furnace has had no air running. Not saved, and not known to the client.
  private float _airlessHours;

  private const float AirlessHoursToOut = 1f;

  /// <summary>Whether the shaft is banked: whole, with no blast arriving. A breached shaft is not banked; it burns on at its natural draught.</summary>
  private bool Banked => StructureComplete && BlastFlowLps <= 0f;

  /// <summary>Whether the fire is lit and banked, so its fuel bands draw no embers. Readable on the client.</summary>
  public bool EmbersBanked => State != FurnaceState.Idle && Banked;

  /// <summary>
  /// Carbon a lit, banked shaft burns this tick, in charge units: the leak of its air need at <see cref="IiexConfig.BankLeakFrac"/>
  /// (a breached one at <see cref="IiexConfig.BreachDraughtFrac"/>), for heat only. On the cupola it is the same rate, taken only while no blast arrives.
  /// </summary>
  private float BankedCarbonWanted(object chargeHandle, float dt) =>
    ReadsMeltingZone || BlastFlowLps <= 0f
      ? CarbonForAir(
        chargeHandle,
        BlastNeedLps(chargeHandle)
          * (
            StructureComplete
              ? IiexValues.BankLeakFrac
              : IiexValues.BreachDraughtFrac
          ),
        dt
      )
      : 0f;

  /// <summary>The unit-weighted ore share of the burden at the raceway, the default grade's when it holds none.</summary>
  private float RacewayOreShare(object chargeHandle) {
    float ore = 0f;
    int units = 0;
    var columns = ColumnsOf(chargeHandle);
    int zone = ZoneRoundOf(columns);
    foreach (ChargeColumn column in columns.Values)
      foreach (ChargeSegment segment in ZoneOf(column, zone)) {
        if (IsFuelCode(segment.Material))
          continue;
        ore += segment.Units * OreShareOf(segment.Mix);
        units += segment.Units;
      }
    return units > 0 ? ore / units : OreShareOf(default);
  }

  /// <summary>
  /// Units of burden rendered per unit of carbon burned: the burden units the melting zone holds over its carbon
  /// units, as laid. 0 when the zone carries no carbon.
  /// </summary>
  protected virtual float MeltBurdenPerCarbon(object chargeHandle) {
    var columns = ColumnsOf(chargeHandle);
    ZoneAmounts(
      columns,
      ZoneRoundOf(columns),
      out float carbon,
      out float burden
    );
    return carbon > 0f ? burden / carbon : 0f;
  }

  /// <summary>
  /// The melting zone's carbon (carbon units) and burden (charge units) over every column, less what the zone has
  /// spent or been planned to melt and not yet drawn off whole units: the amounts the heat law and the melt read, which
  /// shrink smoothly while the units come off in steps.
  /// </summary>
  public void ZoneAmounts(
    IReadOnlyDictionary<(int X, int Z), ChargeColumn> columns,
    int zoneRound,
    out float carbon,
    out float burden
  ) {
    carbon = 0f;
    burden = 0f;
    foreach (var (key, column) in columns) {
      (float c, float b) = ColumnZoneAmounts(key, column, zoneRound);
      carbon += c;
      burden += b;
    }
  }

  /// <summary>The round of the melting zone: the oldest still holding fuel in any column, <see cref="int.MaxValue"/> when the shaft holds none.</summary>
  public int MeltingZoneRound => ZoneRoundOf(ShaftColumns);

  /// <summary>The melting zone's carbon over every column, as <see cref="ZoneAmounts"/> reads it.</summary>
  public float ZoneCarbonUnits {
    get {
      ZoneAmounts(
        ShaftColumns,
        ZoneRoundOf(ShaftColumns),
        out float carbon,
        out _
      );
      return carbon;
    }
  }

  /// <summary>The melting zone's burden over every column, as <see cref="ZoneAmounts"/> reads it.</summary>
  public float ZoneBurdenUnits {
    get {
      ZoneAmounts(
        ShaftColumns,
        ZoneRoundOf(ShaftColumns),
        out _,
        out float burden
      );
      return burden;
    }
  }

  /// <summary>The burden of every layer of every shaft column, in charge units, split from the fuel as <see cref="ZoneBurdenUnits"/> splits the zone.</summary>
  public float ShaftBurdenUnits {
    get {
      float burden = 0f;
      foreach (var (key, column) in ShaftColumns)
        burden += SegmentAmounts(key, column.Segments).Burden;
      return burden;
    }
  }

  private (float Carbon, float Burden) ColumnZoneAmounts(
    (int X, int Z) key,
    ChargeColumn column,
    int zoneRound
  ) => SegmentAmounts(key, ZoneOf(column, zoneRound));

  private (float Carbon, float Burden) SegmentAmounts(
    (int X, int Z) key,
    IEnumerable<ChargeSegment> segments
  ) {
    float carbon = 0f;
    float burden = 0f;
    foreach (ChargeSegment segment in segments)
      if (IsFuelCode(segment.Material))
        carbon += segment.Units * CarbonPerUnit(segment.Material);
      else
        burden += segment.Units;
    if (ReadsMeltingZone) {
      carbon = Math.Max(0f, carbon - _carbonCarry.GetValueOrDefault(key));
      burden = Math.Max(0f, burden - _burdenCarry.GetValueOrDefault(key));
    }
    return (carbon, burden);
  }

  /// <summary>Whether the blast furnace's heat law applies: the per-fuel reference, the loss over the burn. The cupola keeps its own.</summary>
  protected virtual bool ReratedHeatLaw => true;

  /// <summary>The raceway's coke share at the last <see cref="CombustionMix"/> read; 1 before any.</summary>
  private float _racewayCokeShare = 1f;

  /// <inheritdoc/>
  protected override float ReferenceFuelFrac =>
    ReratedHeatLaw
      ? Mix(
        IiexValues.BfReferenceFuelFracCharcoal,
        IiexValues.BfReferenceFuelFracCoke,
        _racewayCokeShare
      )
      : base.ReferenceFuelFrac;

  /// <inheritdoc/>
  protected override bool LitFuelReadHolds => true;

  /// <inheritdoc/>
  protected override float CombustionAirFactor(
    float airFactor,
    float blastSupplyFrac
  ) =>
    ReratedHeatLaw && blastSupplyFrac > 0f
      ? airFactor
        + (1f - airFactor)
          * Math.Clamp(
            blastSupplyFrac / Math.Max(0.0001f, _starvationSupplyFrac),
            0f,
            1f
          )
      : airFactor;

  /// <inheritdoc/>
  protected override float RadiationLoss(
    float blastSupplyFrac,
    float natural
  ) =>
    ReratedHeatLaw && blastSupplyFrac > 0f
      ? IiexValues.BfRadiationLossBase
        / Math.Max(0.01f, GameMath.Clamp(blastSupplyFrac, natural, 1f))
      : base.RadiationLoss(blastSupplyFrac, natural);

  /// <summary>The ore share of a band. Must agree with <see cref="Accumulate"/>'s fallback.</summary>
  private static float OreShareOf(BurdenMix mix) =>
    mix.HasContent
      ? mix.IronFrac
      : Math.Max(
        0f,
        1f - IiexValues.BfDefaultFuelFrac - IiexValues.BfDefaultFluxFrac
      );

  private HearthPool _pool = new(0, 0);

  /// <summary>The liquid and set metal standing in the crucible, one column across every pool cell. Rebuilt with its layers when the band size or floor config changes.</summary>
  public HearthPool Pool {
    get {
      int unitsPerBand = Math.Max(1, IiexValues.HearthUnitsPerBand);
      int floorBand = Math.Max(0, IiexValues.HearthIronNotchBand);
      if (_pool.UnitsPerBand != unitsPerBand || _pool.FloorBand != floorBand) {
        var layers = new TreeAttribute();
        _pool.ToTree(layers);
        _pool = new HearthPool(unitsPerBand, floorBand);
        _pool.FromTree(layers);
      }
      return _pool;
    }
  }

  /// <summary>Band over the crucible course's floor the lowest tuyere sits at, from the layout's roles; a block high when the layout marks no tuyere or pool cell.</summary>
  private int TuyereBand {
    get {
      IReadOnlyList<BlockPos> tuyeres = CellsWithRole(FurnaceCellRoles.Tuyere);
      IReadOnlyList<BlockPos> pool = PoolCells;
      if (tuyeres.Count == 0 || pool.Count == 0)
        return ChargeColumn.BandsPerBlock;

      int lowestTuyere = int.MaxValue;
      foreach (BlockPos pos in tuyeres)
        lowestTuyere = Math.Min(lowestTuyere, pos.Y);
      int floor = int.MaxValue;
      foreach (BlockPos pos in pool)
        floor = Math.Min(floor, pos.Y);
      return Math.Max(1, lowestTuyere - floor) * ChargeColumn.BandsPerBlock;
    }
  }

  /// <summary>Units of iron the crucible holds from the pool's floor to the slag notch, across every pool cell.</summary>
  public virtual int IronCapacityUnits =>
    BandsToUnits(IiexValues.HearthSlagSpoutBand - Pool.FloorBand);

  /// <summary>Units the whole crucible holds from the pool's floor to the tuyeres, across every pool cell.</summary>
  public int PoolCapacityUnits => BandsToUnits(TuyereBand - Pool.FloorBand);

  private int BandsToUnits(int bands) =>
    Math.Max(0, bands) * PoolCells.Count * Pool.UnitsPerBand;

  /// <summary>Units of iron in the pool, liquid and set.</summary>
  public int PooledMetalUnits => PooledUnits(PoolMaterial.Iron);

  /// <summary>Units of slag in the pool, liquid and set.</summary>
  public int PooledSlagUnits => PooledUnits(PoolMaterial.Slag);

  private int PooledUnits(PoolMaterial material) {
    int total = 0;
    foreach (PoolSegment segment in Pool.Segments)
      if (segment.Material == material)
        total += segment.Units;
    return total;
  }

  private int LiquidUnits(PoolMaterial material) =>
    LiquidLayer(material)?.Units ?? 0;

  #endregion

  #region Initialization

  /// <summary>Re-reads the product and charge tunables alongside the core's.</summary>
  protected override void CacheAttributes() {
    base.CacheAttributes();
  }

  #endregion

  #region Molten stack construction

  private ItemStack? CreateMoltenStack(string metalCode, int units, float temp) {
    // MetalRegistry.MoltenItemOf resolves the short token, falling back to game:ingot-<code>.
    AssetLocation loc = MetalRegistry.MoltenItemOf(metalCode);

    Item? item = Api.World.GetItem(loc);
    if (item == null)
      return null;

    var stack = new ItemStack(item, units);
    item.SetTemperature(Api.World, stack, temp, false);
    return stack;
  }

  #endregion

  // Foreign matter is refused by IsChargeCode; there is no separate family accept list.

  #region Charge identity

  /// <summary>A shaft counts fuel as charge as well as burden.</summary>
  public override bool IsChargeItem(ItemStack? stack) =>
    base.IsChargeItem(stack) || IsFuelStack(stack);

  /// <inheritdoc cref="IsChargeItem"/>
  public override bool IsChargeCode(string? material) =>
    base.IsChargeCode(material) || IsFuelCode(material);

  #endregion

  #region Charge hooks

  /// <summary>The shaft's charge is its columns.</summary>
  protected sealed override object CollectCharge() => ShaftColumns;

  /// <summary>The handle type <see cref="CollectCharge"/> hands out.</summary>
  private static IReadOnlyDictionary<(int X, int Z), ChargeColumn> ColumnsOf(
    object chargeHandle
  ) => (IReadOnlyDictionary<(int X, int Z), ChargeColumn>)chargeHandle;

  /// <summary>
  /// Totals the charge in the shaft and sums its unit-weighted composition over every segment.
  /// </summary>
  protected override int ReadChargeMix(
    object chargeHandle,
    out bool isFull,
    out BurdenMix mix,
    out int rejectedCount
  ) {
    int totalMix = 0;
    int rejected = 0;
    float iron = 0f;
    float flux = 0f;
    float fuel = 0f;

    foreach (ChargeColumn column in ColumnsOf(chargeHandle).Values) {
      foreach (ChargeSegment segment in column.Segments) {
        // Unrecognised matter is counted and rejected on top, never skipped.
        if (!IsChargeCode(segment.Material))
          rejected += segment.Units;

        totalMix += segment.Units;
        Accumulate(segment, ref iron, ref flux, ref fuel);
      }
    }

    mix = new BurdenMix(iron, flux, fuel);
    // isFull means loaded to capacity only; the core's ignition gate never reads it on this branch.
    isFull = totalMix >= ChargeCapacityUnits;
    rejectedCount = rejected;
    return totalMix;
  }

  /// <summary>
  /// Adds one band's contribution to a running unit-weighted composition. Carbon comes from fuel
  /// bands only, never a burden's stamped fuel share.
  /// </summary>
  protected static void Accumulate(
    ChargeSegment segment,
    ref float iron,
    ref float flux,
    ref float fuel
  ) =>
    Accumulate(
      segment,
      IsFuelCode(segment.Material) ? CarbonPerUnit(segment.Material) : null,
      ref iron,
      ref flux,
      ref fuel
    );

  /// <summary>As the overload without it, <paramref name="carbonPerUnit"/> being the band's
  /// <see cref="BlockEntityFurnaceCore.CarbonPerUnit"/>, or null for a band that is not fuel.</summary>
  protected static void Accumulate(
    ChargeSegment segment,
    float? carbonPerUnit,
    ref float iron,
    ref float flux,
    ref float fuel
  ) {
    int units = segment.Units;
    if (carbonPerUnit is { } carbon) {
      // Weighted by the fuel's own carbon: CarbonPerUnit is 0.5 for coke, 0.14 for charcoal.
      fuel += units * carbon;
      return;
    }

    if (segment.Mix.HasContent) {
      iron += segment.Mix.IronFrac * units;
      flux += segment.Mix.FluxFrac * units;
      return;
    }

    // Unstamped charge reads at the standard grade's ore and flux shares, with no fuel.
    iron +=
      Math.Max(
        0f,
        1f - IiexValues.BfDefaultFuelFrac - IiexValues.BfDefaultFluxFrac
      ) * units;
    flux += IiexValues.BfDefaultFluxFrac * units;
  }

  /// <summary>Whether the shaft will catch: every column holds charge and carries fuel at the raceway.</summary>
  protected override bool TryIgniteCharge(object chargeHandle) {
    var columns = ColumnsOf(chargeHandle);
    if (columns.Count == 0)
      return false;

    int perBand = UnitsPerBand;
    foreach (ChargeColumn column in columns.Values)
      if (!RacewayIsLightable(column, perBand))
        return false;
    return true;
  }

  private int UnitsPerBand =>
    Math.Max(1, ChargeUnitsPerBlock / ChargeColumn.BandsPerBlock);

  /// <summary>How many columns hold no fuel at the raceway: the empty ones and the ones with burden at their
  /// bottom, which more coke on top does not mend.</summary>
  public int ColumnsWithoutRacewayFuel =>
    ShaftColumns.Values.Count(column =>
      !RacewayIsLightable(column, UnitsPerBand)
    );

  /// <summary>Carbon in the fuel the shaft's columns hold, in coke units.</summary>
  public float ShaftCarbonUnits =>
    ShaftColumns
      .Values.SelectMany(column => column.Segments)
      .Where(segment => IsFuelCode(segment.Material))
      .Sum(segment => segment.Units * CarbonPerUnit(segment.Material));

  /// <summary>Game hours the shaft's fuel lasts at the blast it takes now and the raceway's mix of fuels.</summary>
  /// <returns>Null while the furnace is not blown in, takes no blast or holds no fuel.</returns>
  public float? BurnGameHours {
    get {
      if (!BlownIn)
        return null;
      float perSecond = CarbonForAir(CollectCharge(), BlastFlowLps, 1f);
      float carbon = ShaftCarbonUnits;
      return perSecond > 0f && carbon > 0f
        ? carbon / perSecond / GameTime.MachineSecondsPerHour
        : null;
    }
  }

  /// <summary>The round of the bed's fuel in a column's crucible cells: older than every charging round, so
  /// the melting zone is that fuel alone until it has burned and no burden melts over it.</summary>
  public const int CrucibleRound = -1;

  /// <summary>How many times faster than the blast calls for the melting zone burns while it is the
  /// <see cref="CrucibleRound"/> fuel and the flame is under the melt point. Under a flame that reaches it, the fuel burns with the
  /// hearth's climb: each tick the share of the way to the melt point the hearth covers, all of it from there on.
  /// The blast furnace only; the cupola burns by its slice.</summary>
  public const float CrucibleBurnFactor = PeriodSecondsPerMachineSecond;

  // The hearth before the tick's chase and the flame it chased, degrees C.
  private float _tickStartTemp;
  private float _tickFlameTemp;

  /// <summary>The share of the crucible fuel this tick burns, 0 to 1; null where the flame is under the melt point.</summary>
  private float? CrucibleShare() {
    if (_tickFlameTemp < _ironMeltingPoint)
      return null;
    if (_internalTemp >= _ironMeltingPoint)
      return 1f;
    return Math.Clamp(
      (_internalTemp - _tickStartTemp) / (_ironMeltingPoint - _tickStartTemp),
      0f,
      1f
    );
  }

  /// <summary>Units the crucible cells of column <c>(<paramref name="localX"/>, <paramref name="localZ"/>)</c> hold: the cells
  /// the drawing marks both pool and chargeable, a block each. 0 for a column with none.</summary>
  public int CrucibleUnits(int localX, int localZ) {
    IReadOnlyList<Vec3i> cells = Shaft.CellsOf(localX, localZ);
    int crucible = 0;
    foreach (BlockPos pool in PoolCells) {
      Vec3i local = LocalOf(pool);
      if (
        local.X == localX
        && local.Z == localZ
        && cells.Any(cell => cell.Y == local.Y)
      )
        crucible++;
    }
    return crucible * Math.Max(1, ChargeUnitsPerBlock);
  }

  /// <summary>As the base; before the blow-in, fuel laid on a column still short of its crucible's volume takes
  /// <see cref="CrucibleRound"/>.</summary>
  public override int RoundFor(string? material, ChargeColumn column) =>
    RoundFor(material, column, false);

  /// <summary>As the base; before the blow-in, bed fuel, and other fuel laid on a column still short of its crucible's
  /// volume, takes <see cref="CrucibleRound"/>, so the whole bed burns out at the crucible's pace.</summary>
  public override int RoundFor(string? material, ChargeColumn column, bool bed) {
    int round = RoundFor(material);
    if (BlownIn || !IsFuelCode(material))
      return round;
    if (bed)
      return CrucibleRound;
    foreach (var ((x, z), candidate) in ShaftColumns)
      if (ReferenceEquals(candidate, column))
        return column.TotalUnits < CrucibleUnits(x, z) ? CrucibleRound : round;
    return round;
  }

  /// <summary>Coke boxes the bed still needs: how many whole boxes, dripped as the door drips them, each item onto the lowest
  /// column (<see cref="BlockEntityFurnaceCore.NextChargeColumn(string?, out int)"/>, fuel on fuel), it takes until
  /// every column holds charge. The door's load counts first, laid the same way. The hearth's floor slopes, so the bed
  /// also fills the low columns up to the high ones' floors. 0 once blown in or once no column is empty; at most <see cref="BedBoxesCap"/>.</summary>
  public int BedBoxesLeft {
    get {
      if (BlownIn)
        return 0;
      var columns = ShaftColumns
        .OrderBy(kv => kv.Key.X)
        .ThenBy(kv => kv.Key.Z)
        .ToList();
      int perBlock = Math.Max(1, ChargeUnitsPerBlock);
      double[] surface =
      [
        .. columns.Select(kv =>
          (ColumnFloorY(kv.Key.X, kv.Key.Z) ?? 0)
          + ((double)kv.Value.TotalUnits / perBlock)
        ),
      ];
      bool[] empty = [.. columns.Select(kv => kv.Value.TotalUnits <= 0)];
      int open = empty.Count(e => e);
      double perItem =
        ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock) / (double)perBlock;
      foreach (ItemStack tank in ChargeDoorEntity?.TankLoads ?? []) {
        double perTankItem = ChargeUnitsOf(tank) / (double)perBlock;
        for (int left = tank.StackSize; left > 0 && open > 0; left--) {
          int lowest = Array.IndexOf(surface, surface.Min());
          surface[lowest] += perTankItem;
          if (empty[lowest]) {
            empty[lowest] = false;
            open--;
          }
        }
      }
      int boxes = 0;
      while (open > 0 && boxes < BedBoxesCap) {
        boxes++;
        for (int left = ItemChargingBox.ItemMeasure; left > 0; left--) {
          int lowest = Array.IndexOf(surface, surface.Min());
          surface[lowest] += perItem;
          if (empty[lowest]) {
            empty[lowest] = false;
            open--;
          }
        }
      }
      return boxes;
    }
  }

  // Where the first charging round is burden with no fuel over the bed, the top of the bed becomes that round's fuel,
  // by the bed fuel's burden boxes to a fuel box. Every unit stays where it lies.
  private void GiveFirstRoundItsFuel() {
    var segments = ShaftColumns.Values.SelectMany(c => c.Segments).ToList();
    var charged = segments.Where(s => s.Round > CrucibleRound).ToList();
    if (charged.Count == 0)
      return;
    int first = charged.Min(s => s.Round);
    if (charged.Any(s => s.Round == first && IsFuelCode(s.Material)))
      return;

    static int Bed(ChargeColumn column) =>
      column.Segments.Where(s => s.Round == CrucibleRound).Sum(s => s.Units);
    int perBlock = Math.Max(1, ChargeUnitsPerBlock);
    int perItem = ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock);
    int boxes = BlockEntityTunnelDoor.BurdenBoxesFor(
      segments.LastOrDefault(s => s.Round == CrucibleRound).Material
    );
    int burden = charged.Where(s => s.Round == first).Sum(s => s.Units);
    int due = Math.Min(
      (int)Math.Round(burden / (double)(boxes * perItem)) * perItem,
      ShaftColumns.Values.Sum(Bed)
    );
    while (due > 0) {
      var ((x, z), column) = ShaftColumns
        .Where(kv => Bed(kv.Value) > 0)
        .OrderByDescending(kv =>
          (ColumnFloorY(kv.Key.X, kv.Key.Z) ?? 0)
          + (double)Bed(kv.Value) / perBlock
        )
        .ThenBy(kv => kv.Key)
        .First();
      int step = Math.Min(Math.Min(due, perItem), Bed(column));
      var above = column.TakeTop(column.TotalUnits - Bed(column) + step);
      foreach (ChargeSegment s in Enumerable.Reverse(above))
        column.Push(
          s.Material,
          s.Units,
          s.Temperature,
          s.Mix,
          s.Round == CrucibleRound ? first : s.Round,
          s.Ore
        );
      due -= step;
    }
  }

  /// <summary>The most boxes <see cref="BedBoxesLeft"/> counts.</summary>
  public const int BedBoxesCap = 64;

  private static bool RacewayIsLightable(ChargeColumn column, int perBand) {
    if (column.TotalUnits <= 0)
      return false; // this column's raceway is empty - the course is not complete

    // A fuel band, never a burden's stamped coke: the stamp is not a carbon supply.
    foreach (ChargeSegment segment in column.LowestUnits(perBand))
      if (IsFuelCode(segment.Material))
        return true;
    return false;
  }

  /// <summary>Degrees C per game hour an out shaft furnace falls toward ambient.</summary>
  protected sealed override float CoolRatePerHour =>
    IiexValues.ShaftCoolRatePerHour;

  /// <summary>False: the shaft keeps real ticks, blown from the blast main; its carbon, raceway and melt count the tick's real seconds.</summary>
  protected sealed override bool PacedByGameTime => false;

  /// <summary>False: an out shaft melts and burns nothing, however hot its chamber stays.</summary>
  protected sealed override bool WorksWhileOut => false;

  /// <summary>Melting is evaluated every tick, not on a cycle.</summary>
  protected sealed override bool MeltsPerTick => true;

  /// <summary>
  /// Burden rendered this tick. The blast furnace melts what <see cref="CirculateGas"/> planned for each column; the
  /// cupola the carbon burned times <see cref="MeltBurdenPerCarbon"/>. dt is already inside the carbon figure and must
  /// not be applied again.
  /// </summary>
  protected override void SmeltCycle(object chargeHandle, float dt) {
    if (ReadsMeltingZone) {
      MeltZone(ColumnsOf(chargeHandle));
      return;
    }

    float budget =
      (_carbonBurnedThisTick * MeltBurdenPerCarbon(chargeHandle)) + _meltCarry;
    int units = (int)budget;
    _meltCarry = budget - units;
    if (units > 0)
      ConsumeForMelting(ColumnsOf(chargeHandle), units);
  }

  /// <summary>
  /// One tick's melt over the melting zone: each column melts its planned share of burden, the whole warm zone when
  /// the tick burned the zone's last carbon.
  /// </summary>
  private void MeltZone(
    IReadOnlyDictionary<(int X, int Z), ChargeColumn> columns
  ) {
    float product = 0f;
    float slag = 0f;
    foreach (var key in Ordered(columns.Keys)) {
      if (!_meltPlan.TryGetValue(key, out float share))
        continue;

      ChargeColumn column = columns[key];
      int depth = ZoneDepth(column, _tickZoneRound);
      int want;
      if (_zoneEndsThisTick) {
        want = depth;
        _burdenCarry.Remove(key);
      } else {
        float budget = share + _burdenCarry.GetValueOrDefault(key);
        want = (int)budget;
        _burdenCarry[key] = budget - want;
      }
      int melted = MeltBurden(column, depth, want, ref product, ref slag);
      if (!_zoneEndsThisTick)
        _burdenCarry[key] += want - melted;
    }

    BankMelt(product, slag);
  }

  /// <summary>
  /// One tick's melt: renders up to <paramref name="unitsToConsume"/> units of burden out of the
  /// columns' raceway slices and banks what it made.
  /// </summary>
  private void ConsumeForMelting(
    IReadOnlyDictionary<(int X, int Z), ChargeColumn> columns,
    int unitsToConsume
  ) {
    // No per-segment acceptance filter: the tick blocks the whole melt cycle while ConversionBlocked.
    var ordered = new List<ChargeColumn>();
    foreach (var key in Ordered(columns.Keys))
      ordered.Add(columns[key]);

    float product = 0f;
    float slag = 0f;
    int remaining = unitsToConsume;
    while (remaining > 0) {
      var live = new List<ChargeColumn>();
      foreach (ChargeColumn column in ordered)
        if (column.TotalUnits > 0)
          live.Add(column);
      if (live.Count == 0)
        break;

      // At least 1: keeps the loop progressing even when the remainder is thinner than the column count.
      int each = Math.Max(1, remaining / live.Count);
      bool progressed = false;
      foreach (ChargeColumn column in live) {
        if (remaining <= 0)
          break;
        int want = Math.Min(each, Math.Min(remaining, column.TotalUnits));
        int melted = MeltBurden(
          column,
          RacewayDepthUnits,
          want,
          ref product,
          ref slag
        );
        if (melted <= 0)
          continue; // this column is chilled, or holds only coke - it hangs while the others descend
        remaining -= melted;
        progressed = true;
      }

      // Every live column is hung; without this the loop spins forever on a stalled furnace.
      if (!progressed)
        break;
    }

    BankMelt(product, slag);
  }

  /// <summary>Redraws the shrunk columns and pools what the melt made, carrying the fractions.</summary>
  private void BankMelt(float product, float slag) {
    // Blocks disappear as the columns shorten, and every surviving pile republishes its snapshot.
    SyncChargeBlocks();

    _productCarry += product;
    _slagCarry += slag;
    int wholeProduct = (int)_productCarry;
    int wholeSlag = (int)_slagCarry;
    _productCarry -= wholeProduct;
    _slagCarry -= wholeSlag;

    PoolIntoHearth(wholeProduct, wholeSlag);
  }

  /// <summary>Fractions of a unit rendered but not yet poolable, carried to the next cycle.</summary>
  private float _productCarry;
  private float _slagCarry;

  /// <summary>
  /// Puts liquid iron and slag into the pool at the furnace's current internal temperature, after cooling
  /// the pool to now. Mutates the pool's layers and its stamp and redraws the pool windows on the server;
  /// does nothing on a client, with no pool cells, or when both amounts are zero or less.
  /// </summary>
  /// <param name="product">Liquid iron to add, in units; zero or less adds none.</param>
  /// <param name="slag">Liquid slag to add, in units; zero or less adds none.</param>
  public void PoolIntoHearth(int product, int slag) {
    if (Api.Side != EnumAppSide.Server || (product <= 0 && slag <= 0))
      return;

    if (PoolCells.Count == 0)
      return;

    CoolPool();
    IronMade |= product > 0;
    Pool.AddLiquid(PoolMaterial.Iron, product, _internalTemp);
    Pool.AddLiquid(PoolMaterial.Slag, slag, _internalTemp);
    StampPool();
    SyncPoolBlocks(Pool);
  }

  /// <summary>Redraws the pool's windows: places or removes them to match the pool and republishes what they show.</summary>
  public void SyncPool() => SyncPoolBlocks(Pool);

  /// <summary>One window's share of a pool layer, taken out of the pool.</summary>
  /// <param name="Layer">The layer's units and temperature at the cut.</param>
  /// <param name="MetalCode">Molten item code of the layer's metal.</param>
  public readonly record struct PoolShare(PoolSegment Layer, string MetalCode);

  /// <summary>Cuts one window's share out of every liquid layer of the pool, lowering the level for all windows, and
  /// redraws them. Server only; returns nothing off the server.</summary>
  /// <returns>The shares taken, iron first; empty when the pool holds no liquid.</returns>
  public List<PoolShare> SplicePoolShare() =>
    Splice(() => Pool.SpliceLiquidShare(PoolCells.Count));

  /// <summary>Cuts one break-out use out of the set layers of the pool, <see cref="HearthPool.BreakOutUnits"/> from the
  /// top set layer down, and redraws the windows. Server only; returns nothing off the server.</summary>
  /// <returns>The cuts taken, floor first; empty when the pool holds nothing set.</returns>
  public List<PoolShare> SplicePoolUse() => Splice(Pool.SpliceSetUse);

  private List<PoolShare> Splice(Func<List<PoolSegment>> cut) {
    var shares = new List<PoolShare>();
    if (Api.Side != EnumAppSide.Server)
      return shares;

    List<PoolSegment> taken = cut();
    foreach (PoolSegment layer in taken)
      shares.Add(
        new PoolShare(
          layer,
          MetalRegistry.MoltenItemOf(LayerCode(layer.Material)).ToString()
        )
      );
    if (taken.Count > 0) {
      SyncPoolBlocks(Pool);
      MarkDirty(true);
    }
    return shares;
  }

  /// <summary>One molten stack per pool segment, in segment order; its temperature is the segment's, cooling on
  /// game time. <c>Written</c> is the segment temperature the stack was last matched to.</summary>
  private List<(
    PoolMaterial Material,
    ItemStack? Stack,
    float Written
  )> _layerStacks = [];

  private string LayerCode(PoolMaterial material) =>
    material == PoolMaterial.Iron ? MetalProductCode : "slag";

  private PoolSegment? LiquidLayer(PoolMaterial material) {
    foreach (PoolSegment segment in Pool.Segments)
      if (!segment.Set && segment.Material == material)
        return segment;
    return null;
  }

  /// <summary>Game hours the last temperature step covered, taken by the next <see cref="CoolPool"/>.</summary>
  private float _poolHours;

  /// <summary>Brings the pool to its hearth. A lit hearth heats every layer to its own heat at once and a layer above it falls
  /// to it no faster than <see cref="CoolRatePerHour"/>; an out or breached one still above ambient lets no layer stand above
  /// it and warms none; at ambient each layer cools on game time. A liquid layer under its metal's melting point sets; a set
  /// one at or over it thaws only while the furnace is lit.</summary>
  private void CoolPool() {
    float fall = CoolRatePerHour * _poolHours;
    _poolHours = 0f;
    if (Pool.IsEmpty) {
      _layerStacks.Clear();
      return;
    }

    StampPool();
    byte glowBefore = PoolGlowLevel(_litGlow);
    bool lit = State != FurnaceState.Idle && StructureComplete;
    var setting = new List<PoolMaterial>();
    var thawing = new List<int>();
    bool rebanded = false;
    for (int i = 0; i < Pool.Segments.Count; i++) {
      PoolSegment segment = Pool.Segments[i];
      if (_layerStacks[i].Stack is not { } stack)
        continue;

      float temperature;
      if (lit)
        temperature = Math.Max(segment.Temperature - fall, _internalTemp);
      else if (_internalTemp > _ambientTemp)
        temperature = Math.Min(segment.Temperature, _internalTemp);
      else {
        MoltenMetal.SyncCooldownSpeed(Api.World, stack);
        temperature = MoltenMetal.GetTemperature(Api.World, stack);
      }
      bool molten = temperature >= MoltenMetal.MeltingPointOf(Api.World, stack);
      if (!segment.Set && !molten)
        setting.Add(segment.Material);
      else if (segment.Set && molten && lit)
        thawing.Add(i);
      rebanded |=
        HeatGlow.Band(temperature) != HeatGlow.Band(segment.Temperature);
      Pool.SetSegmentTemperature(i, temperature);
    }

    foreach (PoolMaterial material in setting)
      Pool.SetLayer(material);
    for (int t = thawing.Count - 1; t >= 0; t--)
      Pool.ThawLayer(thawing[t]);
    StampPool();
    if (
      setting.Count > 0
      || thawing.Count > 0
      || rebanded
      || glowBefore != PoolGlowLevel(_litGlow)
    )
      MarkDirty(true);
  }

  private byte PoolGlowLevel(byte lit = 0) {
    float? hottest = null;
    foreach (PoolSegment segment in Pool.Segments)
      if (hottest == null || segment.Temperature > hottest)
        hottest = segment.Temperature;
    return hottest is { } heat ? HeatGlow.Light(heat, lit) : (byte)0;
  }

  #region Tap light

  private readonly GlowHold _glow = new();
  private byte _litGlow;
  private int _litOpen;

  /// <summary>The world cells of the furnace's tap-holes; an open one shows the glow of the pool's hottest layer,
  /// liquid or set. Empty for a furnace with no tap-holes.</summary>
  public virtual IReadOnlyList<BlockPos> TapGlowCells => [];

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _litGlow;

  /// <summary>Block-light value (0-24) the open tap-holes emit, in <see cref="HeatGlow.Light"/>'s steps: the
  /// pool's hottest layer while any tap-hole stands open; 0 otherwise.</summary>
  public byte GlowLightLevel =>
    OpenTaps() != 0 ? PoolGlowLevel(_litGlow) : (byte)0;

  /// <summary>The glow a filler cell of the principal at <paramref name="principalPos"/> emits.</summary>
  /// <returns>0 for a cell that is not an open tap-hole of a furnace there, or while the pool glows nothing.</returns>
  public static byte FillerGlow(
    IBlockAccessor accessor,
    BlockPos principalPos,
    BlockPos fillerPos
  ) {
    if (accessor.GetBlockEntity(principalPos) is not BlockEntityShaftFurnace f)
      return 0;
    int open = f.OpenTaps();
    for (int i = 0; i < f.TapGlowCells.Count; i++)
      if ((open >> i & 1) != 0 && f.TapGlowCells[i].Equals(fillerPos))
        return f.LitGlow;
    return 0;
  }

  // Bit i is set when the tap-hole at TapGlowCells[i] stands open.
  private int OpenTaps() {
    int open = 0;
    for (int i = 0; i < TapGlowCells.Count; i++)
      if (TapAt(TapGlowCells[i]) is { IsPlugged: false })
        open |= 1 << i;
    return open;
  }

  private void ApplyGlow(byte before, int openBefore, byte after, int openAfter) {
    for (int i = 0; i < TapGlowCells.Count; i++) {
      byte old = (openBefore >> i & 1) != 0 ? before : (byte)0;
      byte now = (openAfter >> i & 1) != 0 ? after : (byte)0;
      if (Api.Side == EnumAppSide.Client)
        GlowRelight.Follow(this, old, now, TapGlowCells[i]);
      else
        GlowRelight.Apply(Api.World.BlockAccessor, old, now, TapGlowCells[i]);
    }
  }

  /// <summary>Lights the open tap-hole cells to <see cref="GlowLightLevel"/>, a fall held by
  /// <see cref="GlowHold"/>, taking out the light the cells showed; server only.</summary>
  private void RelightGlow() {
    if (Api?.Side != EnumAppSide.Server)
      return;
    byte before = _litGlow;
    int openBefore = _litOpen;
    _litGlow = _glow.Held(this, GlowLightLevel, before, RecheckGlow);
    _litOpen = OpenTaps();
    ApplyGlow(before, openBefore, _litGlow, _litOpen);
  }

  private void RecheckGlow() {
    byte before = _litGlow;
    RelightGlow();
    if (_litGlow != before)
      MarkDirty();
  }

  /// <summary>Takes out the light the tap-hole cells showed before the furnace goes; a chunk unload leaves it.</summary>
  public override void OnBlockRemoved() {
    GlowRelight.Clear(
      this,
      _glow,
      ref _litGlow,
      [.. TapGlowCells.Where((_, i) => (_litOpen >> i & 1) != 0)]
    );
    _litOpen = 0;
    base.OnBlockRemoved();
  }

  #endregion

  /// <summary>Whether every set layer has cooled under its metal's hardened threshold, so a chisel can bite.</summary>
  public bool PoolHardened {
    get {
      bool any = false;
      foreach (PoolSegment segment in Pool.Segments) {
        if (!segment.Set)
          continue;
        any = true;
        ItemStack? stack = MoltenMetal.CreateStack(
          Api.World,
          MetalRegistry.MoltenItemOf(LayerCode(segment.Material)).ToString(),
          segment.Temperature
        );
        if (stack == null || !MoltenMetal.IsHardened(Api.World, stack))
          return false;
      }
      return any;
    }
  }

  /// <summary>Matches the stacks to the pool's segments: a stack whose segment changed (joined, spliced, shifted) is
  /// made again at the segment's temperature.</summary>
  private void StampPool() {
    var next =
      new List<(PoolMaterial Material, ItemStack? Stack, float Written)>();
    for (int i = 0; i < Pool.Segments.Count; i++) {
      PoolSegment segment = Pool.Segments[i];
      if (
        i < _layerStacks.Count
        && _layerStacks[i].Material == segment.Material
        && _layerStacks[i].Written == segment.Temperature
      ) {
        next.Add(_layerStacks[i]);
        continue;
      }

      next.Add(
        (
          segment.Material,
          MoltenMetal.CreateStack(
            Api.World,
            MetalRegistry.MoltenItemOf(LayerCode(segment.Material)).ToString(),
            segment.Temperature
          ),
          segment.Temperature
        )
      );
    }
    _layerStacks = next;
  }

  /// <inheritdoc/>
  protected override void OnProductionTick(float dt) {
    _drainedThisTick = false;
    base.OnProductionTick(dt);
    if (Api.Side != EnumAppSide.Server)
      return;
    if (!Pool.IsEmpty) {
      CoolPool();
      if (!_drainedThisTick)
        DrainOpenTaps();
      SyncPoolBlocks(Pool);
    } else if (!_drainedThisTick)
      EndPours();
    RelightGlow();
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte before = _litGlow;
    int openBefore = _litOpen;
    _glow.Load(tree, out _litGlow);
    if (Api?.Side != EnumAppSide.Client)
      return;
    _litOpen = OpenTaps();
    ApplyGlow(before, openBefore, _litGlow, _litOpen);
    foreach (BlockPos pos in PoolCells)
      if (
        Api.World.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityHearthMetal window
      )
        window.OnPoolChanged();
  }

  /// <inheritdoc/>
  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _litGlow);
  }

  /// <summary>A furnace that is out still cools its pool, drains through an open tap and keeps its windows in step.</summary>
  protected override void OnIdleProductionTick(float dt) {
    FlushReplayRedraw();
    base.OnIdleProductionTick(dt);
    if (Api.Side != EnumAppSide.Server)
      return;
    if (!Pool.IsEmpty) {
      CoolPool();
      DrainOpenTaps();
      SyncPoolBlocks(Pool);
    } else
      EndPours();
    RelightGlow();
  }

  /// <summary>
  /// Melts up to <paramref name="want"/> units of burden out of the lowest <paramref name="depth"/> units of
  /// <paramref name="column"/> and returns how much went.
  /// </summary>
  private int MeltBurden(
    ChargeColumn column,
    int depth,
    int want,
    ref float product,
    ref float slag
  ) {
    if (want <= 0)
      return 0;

    int budget = want;
    int melted = 0;
    bool chilled = false;
    float made = 0f;
    float cinder = 0f;

    column.RewriteLowest(
      depth,
      segment => {
        if (chilled || budget <= 0 || IsFuelCode(segment.Material))
          return segment;

        if (segment.Temperature < _ironMeltingPoint) {
          chilled = true;
          return segment;
        }

        int take = Math.Min(segment.Units, budget);
        budget -= take;
        melted += take;
        made += take * ProductPerUnit(segment.Mix);
        cinder +=
          take * (SlagPerUnit(segment.Mix) + SlaggedIronPerUnit(segment.Mix));
        return segment with { Units = segment.Units - take };
      }
    );

    product += made;
    slag += cinder;
    return melted;
  }

  /// <summary>
  /// Column keys in ascending <c>(x, z)</c>, the deterministic order every walk over the shaft
  /// shares.
  /// </summary>
  private static List<(int X, int Z)> Ordered(IEnumerable<(int X, int Z)> keys) {
    var ordered = new List<(int X, int Z)>(keys);
    ordered.Sort(
      (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z)
    );
    return ordered;
  }

  #endregion

  #region The raceway

  // All the coke burns at the bottom of each column; the gas it makes rises and warms the burden above.

  /// <summary>
  /// Gas temperature leaving the top of the shaft, in degrees C. Not saved: recomputed from the
  /// columns.
  /// </summary>
  private float _stackGasTemp = 20f;

  /// <summary>How deep into a column the raceway reaches, in charge units: one block. The cupola's slice.</summary>
  protected virtual int RacewayDepthUnits => Math.Max(1, ChargeUnitsPerBlock);

  /// <summary>True on the blast furnace, which reads and melts the melting zone; false on the cupola, which keeps the raceway slice and its own melt figure.</summary>
  protected virtual bool ReadsMeltingZone => true;

  /// <summary>
  /// The oldest round that still holds fuel in any column, <see cref="int.MaxValue"/> when the shaft holds none, so
  /// the whole charge reads as the zone of a shaft with no carbon.
  /// </summary>
  private static int ZoneRoundOf(
    IReadOnlyDictionary<(int X, int Z), ChargeColumn> columns
  ) {
    int oldest = int.MaxValue;
    foreach (ChargeColumn column in columns.Values)
      foreach (ChargeSegment segment in column.Segments)
        if (IsFuelCode(segment.Material)) {
          oldest = Math.Min(oldest, segment.Round);
          break;
        }
    return oldest;
  }

  /// <summary>
  /// How deep the melting zone reaches into <paramref name="column"/>, in charge units: every band laid in
  /// <paramref name="zoneRound"/> or an older round, which are the column's lowest, as bands lie in charging order.
  /// Burden left in an older round with no carbon of its own belongs to the zone. The cupola's is its raceway slice.
  /// </summary>
  protected virtual int ZoneDepth(ChargeColumn column, int zoneRound) {
    if (!ReadsMeltingZone)
      return RacewayDepthUnits;

    int depth = 0;
    foreach (ChargeSegment segment in column.Segments) {
      if (segment.Round > zoneRound)
        break;
      depth += segment.Units;
    }
    return depth;
  }

  private List<ChargeSegment> ZoneOf(ChargeColumn column, int zoneRound) =>
    column.LowestUnits(ZoneDepth(column, zoneRound));

  /// <summary>
  /// The composition actually burning: a unit-weighted mix over the melting zone of every column.
  /// </summary>
  protected override BurdenMix CombustionMix(
    object chargeHandle,
    BurdenMix shaftMix
  ) {
    float iron = 0f;
    float flux = 0f;
    float fuel = 0f;
    bool any = false;

    var columns = ColumnsOf(chargeHandle);
    int zone = ZoneRoundOf(columns);
    foreach (var (key, column) in columns) {
      float ironHere = 0f;
      float fluxHere = 0f;
      float fuelHere = 0f;
      float burdenHere = 0f;
      foreach (ChargeSegment segment in ZoneOf(column, zone)) {
        any = true;
        Accumulate(segment, ref ironHere, ref fluxHere, ref fuelHere);
        if (!IsFuelCode(segment.Material))
          burdenHere += segment.Units;
      }

      if (ReadsMeltingZone) {
        (float carbon, float burden) = ColumnZoneAmounts(key, column, zone);
        float scale = burdenHere > 0f ? burden / burdenHere : 1f;
        ironHere *= scale;
        fluxHere *= scale;
        fuelHere = carbon;
      }
      iron += ironHere;
      flux += fluxHere;
      fuel += fuelHere;
    }

    _racewayCokeShare = RacewayCokeShare(chargeHandle);

    // An empty raceway returns the default mix; the caller applies its own fallback.
    return any ? new BurdenMix(iron, flux, fuel) : default;
  }

  /// <summary>While blast arrives a cupola takes the raceway flame in the tick. A blast furnace that has made no iron and stands under
  /// the melt point climbs toward a hotter one as <see cref="ShaftHeatCapacity"/> takes the arriving air's gas,
  /// <see cref="PeriodSecondsPerMachineSecond"/> times faster than the air alone; after that it too takes it in the tick. Toward a cooler one
  /// it falls on the bank curve's law (<see cref="IiexConfig.ShaftBankTauHours"/>), never under the flame; with no blast it never rises and
  /// falls at <see cref="CoolRatePerHour"/>, <paramref name="hours"/> being real seconds there. A banked, hot hearth reads the bank curve.</summary>
  protected sealed override void ApplyProcessTemperature(
    float targetTemp,
    float hours
  ) {
    float gameHours = hours / GameTime.MachineSecondsPerHour;
    _tickStartTemp = _internalTemp;
    _tickFlameTemp = targetTemp;
    if (Banked && _internalTemp >= IiexValues.BankOutTemp) {
      float lift = RacewayHoldsCarbon(CollectCharge())
        ? IiexValues.BankLeakLiftC
        : 0f;
      _internalTemp = ReadBank(gameHours, lift);
      _poolHours = _bank.Gap;
      _airlessHours += _poolHours;
      return;
    }
    _poolHours = gameHours;
    _airlessHours = _blastPassing ? 0f : _airlessHours + gameHours;
    if (!_blastPassing)
      _internalTemp = HeatCooling.Cool(
        _internalTemp,
        targetTemp,
        CoolRatePerHour,
        gameHours
      );
    else if (
      !ReadsMeltingZone
      || (
        targetTemp > _internalTemp
        && (IronMade || _internalTemp >= _ironMeltingPoint)
      )
    )
      _internalTemp = targetTemp;
    else if (targetTemp > _internalTemp)
      _internalTemp = (float)
        HeatFlow.Approach(
          _internalTemp,
          targetTemp,
          ShaftHeatCapacity,
          BlastFlowLps
            / 1000.0
            * AirDensity
            * GasPerAir
            * GasSpecificHeat
            * PeriodSecondsPerMachineSecond
            * 3600,
          gameHours
        );
    else
      _internalTemp = Math.Max(
        targetTemp,
        (float)
          HeatFlow.Approach(
            _internalTemp,
            _ambientTemp + IiexValues.BankLeakLiftC,
            IiexValues.ShaftBankTauHours,
            1,
            gameHours
          )
      );
  }

  /// <summary>An out shaft's hearth reads the bank curve to ambient, and rests there once within half a degree.</summary>
  protected sealed override float OutTemperature(float gameHours) {
    float cooled = ReadBank(gameHours, 0f);
    if (cooled - _ambientTemp >= 0.5f)
      return cooled;
    _bank.Rest(_ambientTemp);
    return _ambientTemp;
  }

  /// <summary>The hearth's temperature on the bank curve now (<see cref="BankCurve.Read"/>), at
  /// <see cref="IiexConfig.ShaftBankTauHours"/> and <see cref="IiexConfig.BankOutTemp"/>. The caller puts it on the hearth.</summary>
  /// <param name="tickHours">Game hours this call's tick covers.</param>
  /// <param name="liftC">Degrees over ambient the curve rests at now; 0 for an out hearth or one whose zone holds no carbon.</param>
  private float ReadBank(float tickHours, float liftC) =>
    _bank.Read(
      _body,
      GameTime.NowHours(Api.World),
      tickHours,
      liftC,
      IiexValues.ShaftBankTauHours,
      IiexValues.BankOutTemp
    );

  /// <summary>Degrees C an hour the banked hearth falls now: its distance from where the curve rests (ambient plus the leak's lift), over the time constant. 0 unless the fire is lit and banked.</summary>
  public float BankedCoolingRatePerHour =>
    EmbersBanked
      ? (_internalTemp - (_ambientTemp + _bank.Lift))
        / IiexValues.ShaftBankTauHours
      : 0f;

  /// <summary>Game hours until the banked hearth falls under <see cref="IiexConfig.BankOutTemp"/> on the bank curve; 0 from under it and unless the fire is lit and banked.</summary>
  public float BankedOutHours =>
    EmbersBanked
      ? (float)
        BankCurve.OutHoursFrom(
          _internalTemp,
          _ambientTemp + _bank.Lift,
          IiexValues.ShaftBankTauHours,
          IiexValues.BankOutTemp
        )
      : 0f;

  /// <summary>Cools every band of a banked or out shaft on its own curve toward ambient: the tuyere band's time constant is
  /// <see cref="IiexConfig.ShaftBankTauHours"/>, the stockline band's <see cref="IiexConfig.BankTopTauFrac"/> of it, linear in
  /// height. No band stands above the hearth. Redraws the charge.</summary>
  /// <param name="gameHours">Game hours to cool for when the hearth's bank curve was not read this tick; the hours that read covered otherwise.</param>
  private void CoolBands(float gameHours) {
    float bankGap = _bank.TakeGap();
    if (bankGap > 0f)
      gameHours = bankGap;
    if (ShaftBox is not { } box)
      return;

    int yMin = Math.Min(box.min.Y, box.max.Y);
    int yMax = Math.Max(box.min.Y, box.max.Y);
    float span = Math.Max(1, yMax - yMin);
    foreach (var (key, column) in ShaftColumns) {
      IReadOnlyList<Vec3i> cells = Shaft.CellsOf(key.X, key.Z);
      if (cells.Count == 0)
        continue;

      column.Rewrite(
        ChargeUnitsPerBlock,
        (segment, blockIndex) => {
          Vec3i cell = cells[Math.Min(blockIndex, cells.Count - 1)];
          float height = GameMath.Clamp((cell.Y - yMin) / span, 0f, 1f);
          float tau =
            IiexValues.ShaftBankTauHours
            * GameMath.Lerp(1f, IiexValues.BankTopTauFrac, height);
          float cooled = (float)
            HeatFlow.Approach(
              segment.Temperature,
              _ambientTemp,
              tau,
              1.0,
              gameHours
            );
          return segment with {
            Temperature = Math.Min(
              Math.Min(cooled, segment.Temperature),
              _internalTemp
            ),
          };
        }
      );
    }
    SyncChargeBlocks();
  }

  /// <summary>An out shaft's bands keep falling with its hearth.</summary>
  protected override void CoolingTick(object chargeHandle, float gameHours) =>
    CoolBands(gameHours);

  /// <summary>One tick's counter-current pass: gas climbs every column holding charge, the carbon burned follows the air taken
  /// (<see cref="RacewayCarbonWanted"/>) over each unhung zone column in proportion to its zone carbon, and the burden each
  /// melts is planned before the burn. A blast under the banked rate burns at the banked rate and plans no melt. A zone
  /// every column of which is hung burns its carbon at the banked rate; while blast passes and the charge is accepted it
  /// melts its burden here with that carbon, at the flame's temperature, otherwise it melts none.</summary>
  protected override void CirculateGas(object chargeHandle, float dt) {
    _carbonBurnedThisTick = 0f;
    _carbonConsumedThisTick = 0f;
    _meltPlan.Clear();
    _zoneEndsThisTick = false;

    var columns = ColumnsOf(chargeHandle);
    if (columns.Count == 0)
      return;

    var ordered = Ordered(columns.Keys);
    int zoneRound = _tickZoneRound = ZoneRoundOf(columns);

    var amounts =
      new Dictionary<(int X, int Z), (float Carbon, float Burden)>();
    float unhungCarbon = 0f;
    float unhungBurden = 0f;
    float zoneCarbon = 0f;
    foreach ((int X, int Z) key in ordered) {
      ChargeColumn column = columns[key];
      (float carbon, float burden) = ColumnZoneAmounts(key, column, zoneRound);
      amounts[key] = (carbon, burden);
      zoneCarbon += carbon;
      if (IsHungAt(column, zoneRound))
        continue;
      unhungCarbon += carbon;
      unhungBurden += burden;
    }

    bool smouldering = unhungCarbon <= 0f && zoneCarbon > 0f;
    if (smouldering) {
      unhungCarbon = zoneCarbon;
      unhungBurden = 0f;
      if (BlastFlowLps > 0f && !ConversionBlocked)
        foreach (var (_, burden) in amounts.Values)
          unhungBurden += burden;
    }

    if (unhungCarbon <= 0f) {
      _carbonCarry.Clear();
      _burdenCarry.Clear();
    } else {
      bool crucible = ReadsMeltingZone && zoneRound == CrucibleRound;
      float? share = crucible ? CrucibleShare() : null;
      float rate = crucible && share is null ? CrucibleBurnFactor : 1f;
      float blown =
        smouldering ? 0f
        : share is { } climbed ? unhungCarbon * climbed
        : RacewayCarbonWanted(chargeHandle, dt) * rate;
      float banked = BankedCarbonWanted(chargeHandle, dt) * rate;
      // The furnace reads Firing with every column hung, so SmeltCycle does not run.
      bool hungMelt = smouldering && unhungBurden > 0f;
      bool banking = banked > blown && !hungMelt;
      float consumed = Math.Min(Math.Max(blown, banked), unhungCarbon);
      _carbonConsumedThisTick = consumed;
      bool zoneSpent = consumed >= unhungCarbon * (1f - 1e-5f);
      float fraction = consumed / unhungCarbon;
      float spent = 0f;
      foreach ((int X, int Z) key in ordered) {
        ChargeColumn column = columns[key];
        (float carbon, float burden) = amounts[key];
        if (!smouldering && IsHungAt(column, zoneRound))
          continue;

        if (carbon > 0f) {
          int depth = ZoneDepth(column, zoneRound);
          float owed =
            _carbonCarry.GetValueOrDefault(key) + (carbon * fraction);
          float burned = BurnCarbon(
            column,
            depth,
            zoneSpent ? float.MaxValue : owed
          );
          spent += burned;
          BurnPastZone(column, depth, burned);
          _carbonCarry[key] = zoneSpent ? 0f : owed - burned;
        }
        if (burden > 0f && !banking)
          _meltPlan[key] =
            consumed * unhungBurden / unhungCarbon * burden / unhungBurden;
      }
      _carbonBurnedThisTick = spent;

      float remaining = 0f;
      foreach ((int X, int Z) key in ordered)
        foreach (ChargeSegment segment in ZoneOf(columns[key], zoneRound))
          if (IsFuelCode(segment.Material))
            remaining += segment.Units * CarbonPerUnit(segment.Material);
      _zoneEndsThisTick = zoneSpent && remaining <= 0f;
      if (hungMelt)
        MeltZone(columns);
    }

    if (Banked) {
      CoolBands(dt / GameTime.MachineSecondsPerHour);
      float stockline = _ambientTemp;
      foreach (ChargeColumn column in columns.Values)
        if (column.Segments.Count > 0)
          stockline = Math.Max(stockline, column.Segments[^1].Temperature);
      _stackGasTemp = stockline;
      return;
    }

    float gasPerColumn = RacewayGasWanted(chargeHandle, dt) / ordered.Count;
    float hottest = _ambientTemp;
    bool moved = false;
    foreach ((int X, int Z) key in ordered) {
      ChargeColumn column = columns[key];
      if (column.TotalUnits <= 0)
        continue;

      float stack = column.RiseGasThrough(
        _internalTemp,
        gasPerColumn,
        // Per unit: scales inversely with the unit size, see ChargeUnitScale.
        ShaftGasTransferFrac / ChargeUnitScale,
        ChargeUnitsPerBlock,
        TopHeatSinkFraction,
        _ambientTemp
      );
      hottest = Math.Max(hottest, stack);
      moved = true;
    }

    if (!moved)
      return;
    _stackGasTemp = hottest;
    // The glow is push-based: a column whose temperature moved must be told to redraw via SyncChargeBlocks.
    SyncChargeBlocks();
  }

  /// <summary>Burns fuel standing above the zone of <paramref name="column"/> in step with the zone's burn of
  /// <paramref name="burned"/> carbon units this tick. The shaft burns nothing there.</summary>
  /// <param name="depth">The zone's depth in the column, in charge units.</param>
  protected virtual void BurnPastZone(
    ChargeColumn column,
    int depth,
    float burned
  ) { }

  /// <summary>Share of the rising gas's remaining excess temperature one charge unit absorbs, before the scale by unit
  /// size.</summary>
  protected virtual float ShaftGasTransferFrac =>
    IiexValues.BfShaftGasTransferFrac;

  /// <summary>Share of the rising gas's heat above ambient the fresh charge takes in the top band.</summary>
  protected virtual float TopHeatSinkFraction => IiexValues.BfTopHeatSinkFrac;

  /// <summary>Gas heat capacity the raceways make this tick, in charge units per degree, shared by the columns. Over the
  /// furnace's air need it grows with the blast taken.</summary>
  protected virtual float RacewayGasWanted(object chargeHandle, float dt) =>
    IiexValues.BfRacewayGasPerSecond
    * _lastHeatBalance.AirFactor
    * Math.Max(1f, BlastFlowLps / BlastNeedLps(chargeHandle))
    * dt;

  /// <summary>
  /// Spends up to <paramref name="want"/> units of carbon out of the lowest <paramref name="depth"/> units of one
  /// column and returns what it actually got.
  /// </summary>
  private float BurnCarbon(ChargeColumn column, int depth, float want) {
    if (want <= 0f || column.TotalUnits <= 0)
      return 0f;

    float left = want;
    float burned = 0f;
    column.RewriteLowest(
      depth,
      segment => {
        // Fuel bands only; a burden band's stamped coke is not a carbon supply.
        float carbon = CarbonPerUnit(segment.Material);
        if (left <= 0f || carbon <= 0f)
          return segment;

        // Conversion happens per segment: a zone can span both a coke and a charcoal course.
        int burn = (int)Math.Min(segment.Units, left / carbon);
        left -= burn * carbon;
        burned += burn * carbon;
        return segment with { Units = segment.Units - burn };
      }
    );

    return burned;
  }

  /// <summary>The gas temperature the columns actually vented.</summary>
  protected override float ExhaustTemperature => _stackGasTemp;

  /// <summary>The shaft's state is recomputed from the charge every tick: Idle, Melting or Firing.</summary>
  protected sealed override bool DerivesState => true;

  #region Flame and smoke

  private const int FlameIntervalMs = 150;

  /// <summary>Structure-local y of the chimney's top edge, where the flame and smoke leave.</summary>
  public virtual int ChimneyTopY => 13;

  /// <inheritdoc/>
  protected override bool IsFlameCell(BlockPos cell) =>
    State != FurnaceState.Idle
    && (
      cell.Equals(GlobalOf(new Vec3i(0, ChimneyTopY - 1, 0)))
      || cell.Equals(GlobalOf(new Vec3i(0, ChimneyTopY, 0)))
    );

  /// <summary>The tunnel-head charging door standing in this furnace's door cell: the drawn door cell or the one a
  /// quarter, half or three quarters turn of it about the throat above the principal reaches, wherever the top part
  /// stands; null when the drawing has none or no such cell holds a door.</summary>
  public BlockEntityTunnelDoor? ChargeDoorEntity {
    get {
      if (
        Api is null
        || CellsWithRole(FurnaceCellRoles.ChargeDoor) is not [var drawn]
      )
        return null;
      for (int quarter = 0; quarter < 4; quarter++) {
        Vec3i around = ExOrientation.RotateOffset(
          drawn.X - Pos.X,
          0,
          drawn.Z - Pos.Z,
          quarter * 90
        );
        BlockPos cell = new(
          Pos.X + around.X,
          drawn.Y,
          Pos.Z + around.Z,
          drawn.dimension
        );
        if (
          Api.World.BlockAccessor.GetBlockEntity(cell)
          is BlockEntityTunnelDoor door
        )
          return door;
      }
      return null;
    }
  }

  /// <summary>Whether the charging door's shutter stands lifted.</summary>
  public bool ChargeDoorOpen => ChargeDoorEntity is { IsOpen: true };

  /// <summary>The open door costs the top its <see cref="IiexConfig.BfOpenDoorTopLoss"/>.</summary>
  protected override float OpenDoorTopLoss =>
    ChargeDoorOpen ? IiexValues.BfOpenDoorTopLoss : 0f;

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _litOpen = OpenTaps();
    _glow.Resume(this, RecheckGlow);
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(_ => EmitFlame(), FlameIntervalMs);
  }

  /// <summary>Spawns faint air from the stock surface up one of the <see cref="ThroatMouths"/> and more of it leaving the chimney there, while blast flows through the furnace, lit or not, and with it one burst of flame and smoke drifting with the flame, both scaled from zero by the carbon the last tick burned (none when the fire is out), out of the same mouth while the furnace is blown in, and one from inside the shaft behind the door, out through <see cref="DoorMouthFace"/>, while the door stands open. Client only.</summary>
  internal void EmitFlame() {
    if (Api is null)
      return;

    if (!BlastPassing && !BlownIn)
      return;

    IReadOnlyList<ThroatMouth> mouths = ThroatMouths();
    ThroatMouth mouth = mouths[_throatTurn++ % mouths.Count];
    if (BlastPassing) {
      LeavingAir(mouth);
      ExParticles.Spawn(
        Api.World,
        ExParticles.AirTint,
        mouth.Min,
        mouth.Max,
        mouth.MinVel,
        mouth.MaxVel,
        1,
        2,
        mouth.Life,
        mouth.Gravity,
        0.25f,
        0.5f,
        EnumParticleModel.Quad,
        new EvolvingNatFloat(EnumTransformFunction.LINEAR, -70f),
        new EvolvingNatFloat(EnumTransformFunction.LINEAR, 0.6f)
      );
    }
    if (!BlownIn)
      return;

    float burn = Math.Clamp(_lastBurnFrac, 0f, 1f);
    if (burn <= 0f)
      return;
    Flame(
      mouth.Min,
      mouth.Max,
      mouth.MinVel,
      mouth.MaxVel,
      mouth.Life,
      ThroatFlameMinSize,
      ThroatFlameMaxSize,
      ThroatFlameMinBurst * burn,
      ThroatFlameMaxBurst * burn,
      mouth.Gravity
    );
    var blow = new Vec3f(
      (mouth.MinVel.X + mouth.MaxVel.X) / 2f,
      0f,
      (mouth.MinVel.Z + mouth.MaxVel.Z) / 2f
    );
    if (mouth.Vent is { } vent)
      Vented(vent, burn);
    else
      Plume(
        mouth.SmokeMin ?? mouth.Min,
        mouth.SmokeMax ?? mouth.Max,
        burn,
        blow
      );

    if (!ChargeDoorOpen || DoorMouthFace is not { } face)
      return;
    Vec3d door = ExParticles
      .FaceCenter(ChargeDoorEntity!.Pos, face)
      .AddCopy(-face.Normali.X, 0, -face.Normali.Z);
    Spawn(
      door.AddCopy(-0.25, -0.25, -0.25),
      door.AddCopy(0.25, 0.25, 0.25),
      ExParticles.OutVel(face, 1.0f, 0f),
      ExParticles.OutVel(face, 2.0f, 0f),
      burn
    );
  }

  /// <summary>The size range of a throat flame quad, in blocks.</summary>
  private const float ThroatFlameMinSize = 1f;
  private const float ThroatFlameMaxSize = 2f;

  /// <summary>The quads of a throat burst when the carbon burns at the full-blast rate, scaled down with the burn.</summary>
  private const float ThroatFlameMinBurst = 6f;
  private const float ThroatFlameMaxBurst = 10f;

  /// <summary>Where the throat's flame leaves, world coordinates, and the flame's velocity range in blocks a second.</summary>
  /// <param name="Life">How long a flame quad lives, in seconds.</param>
  /// <param name="SmokeMin">Low corner of the box the smoke leaves; null leaves it from <paramref name="Min"/>.</param>
  /// <param name="SmokeMax">High corner of the box the smoke leaves; null leaves it from <paramref name="Max"/>.</param>
  /// <param name="Gravity">The gravity effect on the flame; negative lifts it.</param>
  /// <param name="Vent">The gap under a cap the smoke and the tongues of flame leave by; null where nothing covers the
  /// chimney.</param>
  public readonly record struct ThroatMouth(
    Vec3d Min,
    Vec3d Max,
    Vec3f MinVel,
    Vec3f MaxVel,
    float Life = 0.7f,
    Vec3d? SmokeMin = null,
    Vec3d? SmokeMax = null,
    float Gravity = -0.02f,
    GapVent? Vent = null
  );

  // Which of the throat's mouths the next burst leaves by; client only.
  private int _throatTurn;

  /// <summary>The mouths the throat's flame and smoke leave by, one burst a flame tick taking each in turn: one at the
  /// stock surface of the throat column, its flame climbing the shaft to the chimney top and no higher while its
  /// smoke starts just inside it. Never empty.</summary>
  public virtual IReadOnlyList<ThroatMouth> ThroatMouths() {
    BlockPos top = GlobalOf(new Vec3i(0, ChimneyTopY, 0));
    double surface = StockSurfaceY();
    double rise = Math.Max(0.5, top.Y - surface);
    const float life = 1.2f;
    float speed = (float)(rise / life);
    return
    [
      new(
        new Vec3d(top.X + 0.2, surface, top.Z + 0.2),
        new Vec3d(top.X + 0.8, surface + 0.3, top.Z + 0.8),
        new Vec3f(-0.1f, speed * 0.9f, -0.1f),
        new Vec3f(0.1f, speed * 1.1f, 0.1f),
        life,
        new Vec3d(top.X + 0.3, top.Y - 0.4, top.Z + 0.3),
        new Vec3d(top.X + 0.7, top.Y - 0.1, top.Z + 0.7)
      ),
    ];
  }

  /// <summary>World height of the stock's upper surface in the throat column, in blocks.</summary>
  protected double StockSurfaceY() {
    Vec3i centre = ShaftCentre;
    int units = ShaftColumns.TryGetValue(
      (centre.X, centre.Z),
      out ChargeColumn? column
    )
      ? column.TotalUnits
      : 0;
    return GlobalOf(new Vec3i(0, ColumnFloorY(centre.X, centre.Z) ?? 0, 0)).Y
      + ((double)units / Math.Max(1, ChargeUnitsPerBlock));
  }

  /// <summary>The world face the charging door opens to, from its top part's drawing and turn; null when the door
  /// cell holds no shaft top.</summary>
  public BlockFacing? DoorMouthFace =>
    ChargeDoorEntity?.Block is BlockShaftTop top ? top.DoorFace : null;

  /// <summary>Dense black and grey smoke rising out of the box from <paramref name="min"/> to <paramref name="max"/>
  /// in the vanilla coal smoke's look: black quads and grey ones in step, quantity following
  /// <paramref name="air"/> (0 to 1), none at 0, drifting along <paramref name="blow"/>. Nothing while replaying.</summary>
  private void Plume(Vec3d min, Vec3d max, float air, Vec3f blow) {
    if (FastForward.Replaying)
      return;
    float a = Math.Clamp(air, 0f, 1f);
    float minQuantity = 3f * a;
    float maxQuantity = 5f * a;
    float minSize = 1f;
    float maxSize = 2.5f;
    PlumeQuads.Cap(ref minQuantity, ref maxQuantity, ref minSize, ref maxSize);
    foreach (int color in new[] { ExParticles.CoalSmoke, ExParticles.Smoke }) {
      ExParticles.Quads(
        Api!.World,
        color,
        min,
        max,
        new Vec3f(-0.1f + (blow.X * 0.3f), 0.5f, -0.1f + (blow.Z * 0.3f)),
        new Vec3f(0.1f + (blow.X * 0.9f), 1.2f, 0.1f + (blow.Z * 0.9f)),
        minQuantity,
        maxQuantity,
        4f,
        -0.025f / 4,
        minSize,
        maxSize,
        EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -4f),
        new EvolvingNatFloat(EnumTransformFunction.LINEAR, 0.5f),
        selfPropelled: true
      );
    }
  }

  // Faint air out of the chimney: under a cap round its edge, else a little way up from where the smoke starts.
  private void LeavingAir(ThroatMouth mouth) {
    if (mouth.Vent is { } vent)
      vent.Air(Api!.World, 2f, 3f);
    else
      ExParticles.Quads(
        Api!.World,
        ExParticles.AirTint,
        mouth.SmokeMin ?? mouth.Min,
        mouth.SmokeMax ?? mouth.Max,
        new Vec3f(-0.08f, 0.3f, -0.08f),
        new Vec3f(0.08f, 0.6f, 0.08f),
        2f,
        3f,
        0.8f,
        0f,
        0.25f,
        0.5f,
        new EvolvingNatFloat(EnumTransformFunction.LINEAR, -70f),
        new EvolvingNatFloat(EnumTransformFunction.LINEAR, 0.6f),
        selfPropelled: true
      );
  }

  // The plume's smoke led out under a cap, with flame licking out before it; both follow `air`, 0 to 1.
  private void Vented(GapVent vent, float air) {
    vent.Lick(Api!.World, 4f * air, 6f * air);
    foreach (int color in new[] { ExParticles.CoalSmoke, ExParticles.Smoke })
      vent.Smoke(Api.World, color, 15f * air, 25f * air);
  }

  private void Spawn(
    Vec3d min,
    Vec3d max,
    Vec3f minVel,
    Vec3f maxVel,
    float burn
  ) {
    Flame(min, max, minVel, maxVel, 0.7f, 0.4f, 0.9f, 2f * burn, 3f * burn);
    ExParticles.RisingPlume(
      Api!.World,
      ExParticles.Smoke,
      min,
      max,
      minVel,
      maxVel,
      2f * burn,
      3f * burn,
      2.5f,
      -0.04f,
      0.6f,
      1.6f,
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -80f),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, 1.5f)
    );
  }

  /// <summary>The flame quads pass through the lining: a quad collides as a box half its size wide, and one that
  /// overhangs the bore would stand under the throat.</summary>
  private void Flame(
    Vec3d min,
    Vec3d max,
    Vec3f minVel,
    Vec3f maxVel,
    float life,
    float minSize,
    float maxSize,
    float minQuantity,
    float maxQuantity,
    float gravity = -0.02f
  ) {
    if (FastForward.Replaying)
      return;
    PlumeQuads.Cap(ref minQuantity, ref maxQuantity, ref minSize, ref maxSize);
    ExParticles.Quads(
      Api!.World,
      ExParticles.GlowSpark,
      min,
      max,
      minVel,
      maxVel,
      minQuantity,
      maxQuantity,
      life,
      gravity,
      minSize,
      maxSize,
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -200f),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, 0.6f),
      128,
      terrainCollision: false
    );
  }

  #endregion

  /// <summary>Whether a player has lit this furnace, once per campaign.</summary>
  public bool BlownIn { get; private set; }

  /// <summary>Whether iron has pooled in the hearth since the furnace was blown in; false until its first burden has
  /// melted.</summary>
  public bool IronMade { get; private set; }

  /// <summary>Whether the pool's top stands at the tuyeres, where no fire holds.</summary>
  public bool IsFlooded =>
    PoolCells.Count > 0
    && !Pool.IsEmpty
    && Pool.TopBand(PoolCells.Count) >= TuyereBand;

  /// <summary>Why the furnace last went out; <see cref="OutCause.None"/> from the next light on and on a furnace
  /// never lit.</summary>
  public OutCause LastOut { get; private set; }

  /// <summary>Whether a flame at a tap would light the furnace now: not blown in, the pool under the tuyeres, every column's raceway holds fuel and the blast needed reaches it.</summary>
  public bool CanBlowIn => ChargeWouldCatch && !LacksBlast;

  /// <summary>Whether the charge alone would catch from a flame: not blown in, the pool under the tuyeres, every column's raceway holds fuel.</summary>
  internal bool ChargeWouldCatch =>
    !BlownIn && !IsFlooded && TryIgniteCharge(CollectCharge());

  /// <summary>Whether the furnace needs blast and none arrives while its chamber is under <see cref="IiexConfig.BankOutTemp"/>, where a fire lit would go out banked; read from <see cref="BlockEntityFurnaceCore.BlastPassing"/>, which an unlit furnace keeps too.</summary>
  internal bool LacksBlast =>
    RequiresBlast && !BlastPassing && _internalTemp < IiexValues.BankOutTemp;

  /// <summary>Lights the furnace from a tap; the tap has already checked ownership and that it is open. Refused when it is lit already, the pool stands at the tuyeres, any column's raceway lacks fuel or no blast arrives at a cold chamber.</summary>
  public override bool TryLightFromTap(BlockPos tapPos) {
    if (!CanBlowIn)
      return false;

    BlownIn = true;
    LastOut = OutCause.None;
    _airlessHours = 0f;
    if (ReadsMeltingZone)
      GiveFirstRoundItsFuel();
    ExSounds.Play(Api, tapPos, ExSounds.Ignite, 1f, 32f);
    MarkDirty(true);
    return true;
  }

  /// <summary>Going out ends the blow-in along with everything else it ends, and burns out the charge unless the fire went out banked or flooded, when it stands as it was.</summary>
  protected override void ExtinguishResidue() {
    LastOut =
      IsFlooded ? OutCause.Flooded
      : IsChoked ? OutCause.Choked
      : Banked && _internalTemp < IiexValues.BankOutTemp ? OutCause.Banked
      : OutCause.CokeGone;
    BlownIn = false;
    IronMade = false;
    _carbonBurnedThisTick = 0f;
    _carbonConsumedThisTick = 0f;
    _carbonCarry.Clear();
    _burdenCarry.Clear();
    if (LastOut is OutCause.CokeGone or OutCause.Choked)
      base.ExtinguishResidue();
  }

  protected sealed override FurnaceState DeriveState(object chargeHandle) {
    if (IsChoked || !RacewayHoldsCarbon(chargeHandle))
      return FurnaceState.Idle;

    // Nobody has put a flame in it: the one bit of shaft state that is not derived.
    if (!BlownIn)
      return FurnaceState.Idle;

    // A banked fire is out once its hearth is under charcoal's glow and it has had no air for a game hour.
    if (
      State != FurnaceState.Idle
      && Banked
      && _internalTemp < IiexValues.BankOutTemp
      && _airlessHours >= AirlessHoursToOut
    )
      return FurnaceState.Idle;

    // A breached furnace keeps burning but can never be re-lit.
    if (!StructureComplete && State == FurnaceState.Idle)
      return FurnaceState.Idle;

    // A shaft holding wrong-family charge reads Firing however hot it is, and one with no blast arriving melts nothing.
    return
      !ConversionBlocked
      && BlastFlowLps > 0f
      && AtMeltingTemperature(chargeHandle)
      ? FurnaceState.Melting
      : FurnaceState.Firing;
  }

  /// <summary>Whether the melting zone holds carbon in any column.</summary>
  private bool RacewayHoldsCarbon(object chargeHandle) {
    var columns = ColumnsOf(chargeHandle);
    int zone = ZoneRoundOf(columns);
    foreach (ChargeColumn column in columns.Values)
      foreach (ChargeSegment segment in ZoneOf(column, zone))
        if (IsFuelCode(segment.Material))
          return true;
    return false;
  }

  /// <summary>
  /// A shaft is melting when the flame is over the line and at least one column offers burden the
  /// raceway can take.
  /// </summary>
  protected sealed override bool AtMeltingTemperature(object chargeHandle) {
    if (!base.AtMeltingTemperature(chargeHandle))
      return false;

    var columns = ColumnsOf(chargeHandle);
    int zone = ZoneRoundOf(columns);
    foreach (ChargeColumn column in columns.Values)
      if (
        RacewayBurden(column, zone) is { } burden
        && burden.Temperature >= _ironMeltingPoint
      )
        return true;
    return false;
  }

  #endregion

  #region The chill

  /// <summary>The first burden band inside the melting zone, or null when the zone is all fuel.</summary>
  private ChargeSegment? RacewayBurden(ChargeColumn column, int zoneRound) {
    foreach (ChargeSegment segment in ZoneOf(column, zoneRound))
      if (!IsFuelCode(segment.Material))
        return segment;
    return null;
  }

  /// <summary>Whether <paramref name="column"/> holds zone burden that cannot melt: the lowest of it is under the melt point, or the flame is. Always false on the cupola, whose carbon burns on.</summary>
  private bool IsHungAt(ChargeColumn column, int zoneRound) =>
    ReadsMeltingZone
    && RacewayBurden(column, zoneRound) is { } burden
    && (
      burden.Temperature < _ironMeltingPoint
      || _internalTemp < _ironMeltingPoint
    );

  /// <summary>
  /// Whether the column at <c>(<paramref name="localX"/>, <paramref name="localZ"/>)</c> is hung:
  /// zone burden that cannot melt, too cold itself or under a flame below the melt point.
  /// </summary>
  public bool IsHung(int localX, int localZ) =>
    State != FurnaceState.Idle
    && ChargeColumnAt(localX, localZ) is { } column
    && IsHungAt(column, ZoneRoundOf(ShaftColumns));

  /// <summary>How many of this shaft's columns are hung right now; 0 on any idle furnace.</summary>
  public int HungColumnCount {
    get {
      if (State == FurnaceState.Idle)
        return 0;
      int hung = 0;
      foreach (var (x, z) in ShaftColumns.Keys)
        if (IsHung(x, z))
          hung++;
      return hung;
    }
  }

  /// <summary>The line of a shaft over the melt line whose melting zone holds no burden and nor does the shaft above
  /// it.</summary>
  protected virtual string NoBurdenInZoneKey => IiexLang.BfInfoNoburden;

  /// <summary>The line of a shaft over the melt line whose melting zone holds no burden while burden stands above
  /// it.</summary>
  protected virtual string BurdenAboveZoneKey => IiexLang.BfInfoBurdenabove;

  /// <summary>A shaft has no countdown to melting: it melts while its zone offers hot burden.</summary>
  protected sealed override bool ShowsMeltProgress => false;

  /// <summary>The lang key naming an empty melting zone: <see cref="NoBurdenInZoneKey"/>, or <see cref="BurdenAboveZoneKey"/>
  /// while burden stands higher in any column. Null while any column's zone holds burden, whose cold names itself in
  /// <see cref="ChillLine"/>.</summary>
  private string? NotMeltingKey() {
    var columns = ShaftColumns;
    int zone = ZoneRoundOf(columns);
    bool above = false;
    foreach (ChargeColumn column in columns.Values) {
      if (RacewayBurden(column, zone) is not null)
        return null;
      foreach (ChargeSegment segment in column.Segments)
        above |= !IsFuelCode(segment.Material);
    }
    return above ? BurdenAboveZoneKey : NoBurdenInZoneKey;
  }

  /// <summary>A shaft states a melt rate only once iron has pooled.</summary>
  protected override bool ShowsMeltRate => IronMade;

  /// <summary>Units of product the blast furnace makes in a game hour at the blast it takes: the carbon the blast
  /// burns, as <see cref="BlockEntityFurnaceCore.BlastMeanLps"/> over the last game hour reads it, times the product the
  /// melting zone's unhung columns lay per unit of carbon. 0 while the mean blast is under the banked rate, the zone
  /// holds no burden or carbon, or every column is hung.</summary>
  public virtual float MakePerHour {
    get {
      var columns = ShaftColumns;
      int zone = ZoneRoundOf(columns);
      float carbon = 0f;
      float product = 0f;
      foreach (var (key, column) in columns) {
        if (IsHungAt(column, zone))
          continue;
        foreach (ChargeSegment segment in ZoneOf(column, zone))
          if (IsFuelCode(segment.Material))
            carbon += segment.Units * CarbonPerUnit(segment.Material);
          else
            product += segment.Units * ProductPerUnit(segment.Mix);
      }
      if (carbon <= 0f)
        return 0f;

      object handle = CollectCharge();
      float blown = CarbonForAir(handle, BlastMeanLps, 1f);
      if (blown < BankedCarbonWanted(handle, 1f))
        return 0f;
      return blown * GameTime.MachineSecondsPerHour * product / carbon;
    }
  }

  /// <summary>Product units the charge standing in the shaft will make once melted, from every column's burden or metal;
  /// fuel counts nothing.</summary>
  public int ChargedProductUnits {
    get {
      float product = 0f;
      foreach (ChargeColumn column in ShaftColumns.Values)
        foreach (ChargeSegment segment in column.Segments)
          if (!IsFuelCode(segment.Material))
            product += segment.Units * ProductPerUnit(segment.Mix);
      return (int)Math.Round(product);
    }
  }

  #endregion

  #region Extinguish residue

  /// <summary>
  /// Burns the column out by height, retaining more carbon toward the top. Iron and flux survive
  /// verbatim.
  /// </summary>
  protected override void BurnOutCharge() {
    if (ShaftBox is not { } box)
      return;

    int yMin = Math.Min(box.min.Y, box.max.Y);
    int yMax = Math.Max(box.min.Y, box.max.Y);
    float span = Math.Max(1, yMax - yMin);
    int perBlock = ChargeUnitsPerBlock;
    float retainedBottom = IiexValues.BfBurnoutFuelRetainedBottom;
    float retainedTop = IiexValues.BfBurnoutFuelRetainedTop;
    // The shares ReadChargeMix assumes for unstamped charge.
    float legacyIron = Math.Max(
      0f,
      1f - IiexValues.BfDefaultFuelFrac - IiexValues.BfDefaultFluxFrac
    );

    foreach (var (key, column) in ShaftColumns) {
      IReadOnlyList<Vec3i> cells = Shaft.CellsOf(key.X, key.Z);
      if (cells.Count == 0)
        continue;

      column.Rewrite(
        perBlock,
        (segment, blockIndex) => {
          // Clamps to the top cell for a column charged past its own roof.
          Vec3i cell = cells[Math.Min(blockIndex, cells.Count - 1)];
          float height = GameMath.Clamp((cell.Y - yMin) / span, 0f, 1f);
          float retained = GameMath.Lerp(retainedBottom, retainedTop, height);

          // A fuel band is carbon: retention applies to the band itself, rounded down.
          if (IsFuelCode(segment.Material))
            return segment with { Units = (int)(segment.Units * retained) };

          // Burden: strip the stamped carbon, keep the ore and flux.
          if (segment.Mix.HasContent)
            return segment with {
              Mix = segment.Mix with { Fuel = segment.Mix.Fuel * retained },
            };

          if (!Structures.BeddingFloor.Burden.IsCode(segment.Material))
            return segment;

          // Burden laid with no stamp takes the standard-grade shares.
          return segment with {
            Mix = new BurdenMix(
              legacyIron,
              IiexValues.BfDefaultFluxFrac,
              IiexValues.BfDefaultFuelFrac * retained
            ),
          };
        }
      );
    }

    // The columns are shorter where fuel bands burned away; the world reflects it.
    SyncChargeBlocks();
  }

  #endregion

  #region Products: capacity, drain, residue

  /// <summary>Melting never stalls on the pool; it is bounded by the drawing, not by a cap.</summary>
  protected sealed override bool LiquidCapacityReached => false;

  /// <inheritdoc/>
  protected override void CoupleOutputs() {
    if (MetalTapPos is { } iron)
      TapAt(iron)?.CoupleOutput();
    if (SlagTapPos is { } slag)
      TapAt(slag)?.CoupleOutput();
  }

  /// <summary>The tap-hole whose cell is <paramref name="pos"/>.</summary>
  /// <returns>Null when no tap-hole stands there.</returns>
  public abstract IFurnaceTap? TapAt(BlockPos pos);

  protected override void DrainProducts(ref bool dirty) {
    _drainedThisTick = true;
    DrainIronTap(ref dirty);
    if (IronAtSlagNotch(ref dirty) && IronPoursFirst())
      PourOverflowIron(ref dirty);
    else
      DrainSlagTap(ref dirty);
    ChillFloodedTuyeres(ref dirty);
    SyncPoolBlocks(Pool);
  }

  /// <summary>An open tap drains whatever the furnace state, so an out furnace is tapped before its pool sets.</summary>
  private void DrainOpenTaps() {
    bool dirty = false;
    DrainProducts(ref dirty);
    if (dirty)
      MarkDirty(true);
  }

  private void EndPours() {
    if (MetalTapPos is { } iron)
      TapAt(iron)?.EndPour();
    if (SlagTapPos is { } slag)
      TapAt(slag)?.EndPour();
  }

  /// <summary>
  /// When the liquid iron reaches the slag notch it forces the slag plug out with a sound, and the slag tap stays open
  /// until fire clay plugs it. The iron above the notch then pours out of
  /// the slag tap like a tapping: into a ladle, canal start or ladle support under the spout, else by the spill rule.
  /// </summary>
  /// <returns>Whether the iron is at the notch, so the slag tap stays open this tick.</returns>
  private bool IronAtSlagNotch(ref bool dirty) {
    int cells = PoolCells.Count;
    int notch = IiexValues.HearthSlagSpoutBand;
    if (
      cells == 0
      || Pool.LiquidIronUnits <= 0
      || Pool.IronTopBand(cells) < notch
      || Pool.SetCoversBand(notch, cells)
      || SlagTapPos is not { } tapPos
      || TapAt(tapPos) is not { } tap
    )
      return false;

    if (tap.IsPlugged) {
      tap.SetPlugged(false);
      ExSounds.Play(Api, tapPos, ExSounds.CeramicBreak, 1f, 32f);
      dirty = true;
    }
    return true;
  }

  // The tap runs one metal a tick. Slag takes the tick once it fills the tap's draw, so the little each melt adds never
  // holds the iron back.
  private bool IronPoursFirst() {
    int cells = PoolCells.Count;
    int notch = IiexValues.HearthSlagSpoutBand;
    return Pool.LiquidIronAbove(notch, cells) > 0
      && Pool.LiquidSlagAbove(notch, cells) < IiexValues.TapDrainPerTick;
  }

  private void PourOverflowIron(ref bool dirty) {
    int cells = PoolCells.Count;
    if (
      SlagTapPos is not { } tapPos
      || TapAt(tapPos) is not { } tap
      || LiquidLayer(PoolMaterial.Iron) is not { } layer
    )
      return;

    int units = Math.Min(
      IiexValues.TapDrainPerTick,
      Pool.LiquidIronAbove(IiexValues.HearthSlagSpoutBand, cells)
    );
    if (units <= 0)
      return;
    ItemStack? stack = CreateMoltenStack(
      LayerCode(PoolMaterial.Iron),
      (int)Math.Ceiling(units * IiexValues.TapIronStackFactor),
      layer.Temperature
    );
    if (stack == null)
      return;

    int accepted = tap.TryPourMetal(stack, layer.Temperature);
    if (accepted > 0) {
      Pool.DrainIronFromBottom(accepted);
      dirty = true;
    }
  }

  /// <summary>A pool whose top reaches the tuyere band puts the furnace out; the pool then cools and drains like any other.</summary>
  private void ChillFloodedTuyeres(ref bool dirty) {
    if (!IsFlooded)
      return;

    if (State != FurnaceState.Idle || BlownIn) {
      Extinguish();
      dirty = true;
    }
  }

  /// <summary>Whether the furnace's slag has no notch of its own and leaves by the iron tap once no iron is
  /// liquid.</summary>
  protected virtual bool SlagLeavesByIronTap => false;

  /// <summary>Whether liquid slag is what the iron tap offers now, in a furnace with no slag notch; it then needs
  /// no canal or ladle and falls to the floor.</summary>
  internal bool SlagRunsAtIronTap =>
    SlagLeavesByIronTap
    && Pool.LiquidIronUnits <= 0
    && LiquidUnits(PoolMaterial.Slag) > 0;

  private void DrainIronTap(ref bool dirty) {
    // The drain point comes from the layout, not a literal position.
    if (MetalTapPos is not { } lowerTapPos)
      return;
    if (TapAt(lowerTapPos) is not { } lowerTap)
      return;
    PoolMaterial material =
      Pool.LiquidIronUnits > 0 ? PoolMaterial.Iron : PoolMaterial.Slag;
    if (
      !(lowerTap.HasSinkBelow() || SlagRunsAtIronTap)
      || !lowerTap.IsPouring
      || LiquidLayer(material) is not { } layer
      || Pool.SetCoversBand(Pool.FloorBand, PoolCells.Count)
    ) {
      lowerTap.EndPour();
      return;
    }

    int units = Math.Min(IiexValues.TapDrainPerTick, layer.Units);
    float factor =
      material == PoolMaterial.Iron
        ? IiexValues.TapIronStackFactor
        : IiexValues.TapSlagStackFactor;
    ItemStack? stack = CreateMoltenStack(
      LayerCode(material),
      (int)Math.Ceiling(units * factor),
      layer.Temperature
    );
    if (stack == null)
      return;

    int accepted = lowerTap.TryPourMetal(stack, layer.Temperature);
    if (accepted > 0) {
      if (material == PoolMaterial.Iron)
        Pool.DrainIronFromBottom(accepted);
      else
        Pool.DrainSlagAbove(Pool.FloorBand, PoolCells.Count, accepted);
      dirty = true;
      ExSounds.PlayThrottled(
        Api,
        lowerTapPos,
        ExSounds.MoltenMetal,
        ref _lastTapSoundMs,
        ExSounds.ClipLengthMs(ExSounds.MoltenMetal),
        0.5f
      );
    }
  }

  private void DrainSlagTap(ref bool dirty) {
    if (SlagTapPos is not { } higherTapPos)
      return;
    if (TapAt(higherTapPos) is not { } higherTap)
      return;
    int above = Pool.LiquidSlagAbove(
      IiexValues.HearthSlagSpoutBand,
      PoolCells.Count
    );
    if (
      !higherTap.IsPouring
      || above <= 0
      || LiquidLayer(PoolMaterial.Slag) is not { } layer
      || Pool.SetCoversBand(IiexValues.HearthSlagSpoutBand, PoolCells.Count)
    ) {
      higherTap.EndPour();
      return;
    }

    int units = Math.Min(IiexValues.TapDrainPerTick, above);
    ItemStack? slagStack = CreateMoltenStack(
      "slag",
      (int)Math.Ceiling(units * IiexValues.TapSlagStackFactor),
      layer.Temperature
    );
    if (slagStack == null)
      return;

    int accepted = higherTap.TryPourMetal(slagStack, layer.Temperature);
    if (accepted > 0) {
      Pool.DrainSlagAbove(
        IiexValues.HearthSlagSpoutBand,
        PoolCells.Count,
        accepted
      );
      dirty = true;
      ExSounds.PlayThrottled(
        Api,
        higherTapPos,
        ExSounds.MoltenMetal,
        ref _lastTapSoundMs,
        ExSounds.ClipLengthMs(ExSounds.MoltenMetal),
        0.5f
      );
    }
  }

  // The residue mechanism itself is the core's; this branch supplies only what its pool was made of.

  protected override AssetLocation SolidProductBlock { get; } =
    new("iiex", "hearthmetal-pigiron");

  #endregion

  #region Break drops

  /// <summary>A player's break or an explosion drops each column's unburned charge, coke and burden (see
  /// <see cref="BlockEntityFurnaceCore.DropCharge"/>). What is molten in the well is lost. A call after the
  /// columns are empty drops nothing more.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    DropCharge(byPlayer);
    base.OnBlockBroken(byPlayer);
  }

  #endregion

  #region Serialization

  // Calls base.DeclareState first; the base call declares internalTemp/heat-balance/shaft-column state.
  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    // Old moltenIron/moltenSlag keys and the hearth blocks' cells are dropped, not migrated.
    state.Tree(
      "hearthPool",
      tree => {
        var sub = new TreeAttribute();
        Pool.ToTree(sub);
        tree["hearthPool"] = sub;
      },
      (tree, _) => {
        Pool.FromTree(
          tree.GetTreeAttribute("hearthPool") ?? new TreeAttribute()
        );
        _layerStacks.Clear();
      }
    );
    // Defaults to the furnace's own state: a save missing the key reads as still doing whatever it was.
    state.Tree("meltCarry", WriteMeltCarry, (tree, _) => ReadMeltCarry(tree));
    _bank.Declare(state, "bank");
    state.Tree(
      "blownIn",
      tree => tree.SetBool("blownIn", BlownIn),
      (tree, _) => BlownIn = tree.GetBool("blownIn", State != FurnaceState.Idle)
    );
    state.Int("lastOut", () => (int)LastOut, v => LastOut = (OutCause)v);
    state.Tree(
      "ironMade",
      tree => tree.SetBool("ironMade", IronMade),
      (tree, _) => IronMade = tree.GetBool("ironMade", PooledMetalUnits > 0)
    );
  }

  private void WriteMeltCarry(ITreeAttribute tree) {
    var sub = new TreeAttribute();
    sub.SetFloat("melt", _meltCarry);
    sub.SetFloat("product", _productCarry);
    sub.SetFloat("slag", _slagCarry);
    WriteColumnCarry(sub, "burden", _burdenCarry);
    WriteColumnCarry(sub, "carbon", _carbonCarry);
    tree["meltCarry"] = sub;
  }

  /// <summary>Reads the carries back; a save without them starts every carry at zero.</summary>
  private void ReadMeltCarry(ITreeAttribute tree) {
    ITreeAttribute sub =
      tree.GetTreeAttribute("meltCarry") ?? new TreeAttribute();
    _meltCarry = sub.GetFloat("melt");
    _productCarry = sub.GetFloat("product");
    _slagCarry = sub.GetFloat("slag");
    ReadColumnCarry(sub, "burden", _burdenCarry);
    ReadColumnCarry(sub, "carbon", _carbonCarry);
  }

  private static void WriteColumnCarry(
    ITreeAttribute tree,
    string name,
    Dictionary<(int X, int Z), float> carry
  ) {
    var sub = new TreeAttribute();
    foreach (var ((x, z), value) in carry)
      sub.SetFloat(
        string.Create(CultureInfo.InvariantCulture, $"{x}_{z}"),
        value
      );
    tree[name] = sub;
  }

  private static void ReadColumnCarry(
    ITreeAttribute tree,
    string name,
    Dictionary<(int X, int Z), float> carry
  ) {
    carry.Clear();
    if (tree.GetTreeAttribute(name) is not { } sub)
      return;
    foreach (var (key, _) in sub) {
      string[] parts = key.Split('_');
      if (
        parts.Length == 2
        && int.TryParse(
          parts[0],
          NumberStyles.Integer,
          CultureInfo.InvariantCulture,
          out int x
        )
        && int.TryParse(
          parts[1],
          NumberStyles.Integer,
          CultureInfo.InvariantCulture,
          out int z
        )
      )
        carry[(x, z)] = sub.GetFloat(key);
    }
  }

  #endregion

  #region Info

  // The info reads in six groups, in this order, each left out when it has nothing to say: state and temperature;
  // the one thing wrong or to be done; the hearth; the taps; the charge; the rate and heat.

  /// <summary>The taps of a built hearth part; null while the structure holds none.</summary>
  protected virtual (FurnaceTapHole Iron, FurnaceTapHole? Slag)? Taps => null;

  /// <summary>The control ids of the iron tap and the slag notch, by which the info picks the tap looked at; null
  /// where the taps have no control boxes and each tap's cell stands for it.</summary>
  protected virtual (string Iron, string Slag)? TapControls => null;

  /// <inheritdoc/>
  protected override FurnaceTapHole? TapLookedAt(IPlayer? forPlayer) {
    if (Taps is not { } taps)
      return null;
    if (TapControls is { } ids) {
      string? aimed = ControlHit.LookedAt(Block, Api.World, Pos, forPlayer).Id;
      return aimed == ids.Iron ? taps.Iron
        : aimed == ids.Slag ? taps.Slag
        : null;
    }
    return forPlayer?.CurrentBlockSelection?.Position is { } cell
      ? cell.Equals(taps.Iron.Pos)
        ? taps.Iron
        : taps.Slag is { } slag && cell.Equals(slag.Pos)
          ? slag
          : null
      : null;
  }

  /// <summary>The coke standing in the bed, in boxes, for the charge line; null where the furnace keeps no bed to
  /// count.</summary>
  protected virtual float? BedBoxesShown => null;

  /// <summary>A line naming why a lit furnace's bed is wrong for its work, which outranks the stall lines after it;
  /// null for none.</summary>
  protected virtual string? BedProblemLine => null;

  /// <summary>The line of a board naming what a lit furnace waits for; null for none.</summary>
  protected virtual string? BoardWaitLine => null;

  /// <summary>Whether the board calls a box, which stands in for the line that the furnace is ready to light.</summary>
  protected virtual bool BoardBoxDue => false;

  /// <inheritdoc/>
  protected override void BuildInfo(
    StringBuilder sb,
    FurnaceTapHole? tap,
    bool board
  ) {
    if (!StructureComplete) {
      base.BuildInfo(sb, tap, board);
      return;
    }
    AppendStateLine(sb, ProblemLine(tap, board));
    if (board) {
      AppendChargeLine(sb);
      AppendRunLines(sb, true, false);
    } else {
      AppendHearthLines(sb);
      AppendTapsLine(sb);
      if (WallPipeLine is { } wallPipe)
        sb.AppendLine(wallPipe);
      else
        AppendNotchLine(sb, tap);
      AppendRunLines(sb, false, true);
    }
  }

  /// <summary>The first line: the state and its temperature, with the one thing wrong after a colon when
  /// <paramref name="problem"/> is not null.</summary>
  private void AppendStateLine(StringBuilder sb, string? problem) {
    string temp = ExMeasure.Temperature(_internalTemp);
    string state;
    if (State != FurnaceState.Idle)
      state = Lang.Get(
        IiexLang.BfInfoStateline,
        Lang.Get(EmbersBanked ? IiexLang.BfStateBanked : StateLangKey),
        temp
      );
    else if (_internalTemp > _ambientTemp)
      state = Lang.Get(CoolingKey, temp);
    else
      state = Lang.Get(IiexLang.BfStateUnlit);
    sb.AppendLine(problem is null ? state : $"{state}: {problem}");
  }

  /// <summary>A line naming a lit furnace's hearth as close to putting it out, which outranks everything but the
  /// going-out countdown; null for none.</summary>
  protected virtual string? PoolWarningLine => null;

  /// <summary>A line naming a blast pipe in the furnace's wall that lets no air through, on the hearth; it takes
  /// the slag notch line's place. Null for none.</summary>
  protected virtual string? WallPipeLine => null;

  /// <summary>A line naming charged metal the hearth has no room for, on the board; null for none.</summary>
  protected virtual string? ChargeOverLine => null;

  // Slag running at an open iron tap, unless a ladle under it is waiting on something; null for none.
  private string? SlagRunningLine =>
    SlagRunsAtIronTap
    && Taps is { Iron: { IsPlugged: false } iron }
    && WaitingLine(iron) is null
      ? Lang.Get(IiexLang.CupolaInfoSlagrunning)
      : null;

  private string? ProblemLine(FurnaceTapHole? tap, bool board) =>
    State == FurnaceState.Idle
      ? OutHardLine()
        ?? SlagRunningLine
        ?? TapProblemLine(tap)
        ?? OutLine()
        ?? (board && BoardBoxDue ? null : ReadyLine(board))
      : LitProblemLine(tap, board);

  private string? BoardWaitLineOf(bool board) => board ? BoardWaitLine : null;

  private string? ReadyLine(bool board) =>
    Lang.Get(board ? IiexLang.CupolaInfoUnlit : IiexLang.BfInfoReady);

  /// <summary>What holds an unlit furnace out before any tap is read: the pool at the tuyeres, iron over the notch, a
  /// full exhaust; null for none.</summary>
  private string? OutHardLine() {
    if (IsFlooded)
      return Lang.Get(IiexLang.BfInfoFloodedtuyeres);
    if (IronAtNotch)
      return Lang.Get(IiexLang.BfInfoIronatnotch);
    return IsChoked ? Lang.Get(IiexLang.BfInfoExhaustfull) : null;
  }

  /// <summary>Why an unlit furnace is not working apart from <see cref="OutHardLine"/>: a blocked raceway, else a charge that waits for blast, else the
  /// cause it last went out of, else the lack of coke; null when it can be lit.</summary>
  private string? OutLine() {
    if (CanBlowIn)
      return null;
    if (RacewayBlocked)
      return Lang.Get(RacewayBlockedKey);
    if (ChargeWouldCatch)
      return Lang.Get("game:ingameerror-iiex-tapnoblast");
    string? cause = LastOut switch {
      OutCause.Choked => IiexLang.BfInfoOutchoked,
      OutCause.Banked => IiexLang.BfInfoOutbanked,
      OutCause.CokeGone => IiexLang.BfInfoOutcokegone,
      _ => null,
    };
    return Lang.Get(cause ?? "game:ingameerror-iiex-tapnocoke");
  }

  /// <summary>The worst of what stalls a lit furnace, with the problem of the tap looked at after the stalls that end
  /// the run and the board's wait line before the heating lines; null for none.</summary>
  /// <param name="tap">The tap looked at, or null.</param>
  /// <param name="board">Whether a control board reads it.</param>
  private string? LitProblemLine(FurnaceTapHole? tap, bool board) {
    if (_extinguishHours > 0) {
      int seconds = (int)
        Math.Max(
          0.0,
          (ExtinguishGraceHours - _extinguishHours)
            * 3600.0
            / GameSecondsPerRealSecond()
        );
      return Lang.Get(IiexLang.BfInfoExtinguishingin, seconds);
    }
    if (PoolWarningLine is { } warning)
      return warning;
    if (IronAtNotch)
      return Lang.Get(IiexLang.BfInfoIronatnotch);
    if (EmbersBanked)
      return SlagRunningLine ?? TapProblemLine(tap);
    if (_airStarved)
      return Lang.Get(IiexLang.BfInfoAirstarved);
    if ((SlagRunningLine ?? TapProblemLine(tap)) is { } tapLine)
      return tapLine;
    if (BedProblemLine is { } bed)
      return bed;
    if (_cachedRejectedCount > 0)
      return Lang.Get(IiexLang.BfInfoWrongburden, _cachedRejectedCount);
    if (IronMade && HungColumnCount > 0) {
      // A hung column burns at the banked rate at most, so a flame over the melt line warms it clear.
      if (_lastHeatBalance.TProcess >= _ironMeltingPoint)
        return Lang.Get(IiexLang.BfInfoChargeheating);
      int total = Math.Max(1, ShaftColumns.Count);
      return HungColumnCount >= total
        ? Lang.Get(IiexLang.BfInfoHungall)
        : Lang.Get(IiexLang.BfInfoHung, HungColumnCount, total);
    }
    if (BoardWaitLineOf(board) is { } waits)
      return waits;
    if (
      State == FurnaceState.Firing
      && _internalTemp >= _ironMeltingPoint
      && NotMeltingKey() is { } notMelting
    )
      return Lang.Get(notMelting);
    return IronMade ? null : ChillLine();
  }

  /// <summary>Whether the iron has risen over the slag notch and forced a closed notch open.</summary>
  private bool IronAtNotch =>
    Pool.IronTopBand(PoolCells.Count) >= IiexValues.HearthSlagSpoutBand
    && SlagTapPos is { } slagTap
    && TapAt(slagTap) is { IsPlugged: false };

  /// <summary>Before the first iron, the coldest zone burden's temperature against the melt line; null when no zone
  /// holds burden.</summary>
  private string? ChillLine() {
    int zone = ZoneRoundOf(ShaftColumns);
    float? coldest = null;
    foreach (ChargeColumn column in ShaftColumns.Values)
      if (RacewayBurden(column, zone) is { } burden)
        coldest = Math.Min(coldest ?? float.MaxValue, burden.Temperature);
    if (coldest is not { } heating)
      return null;
    return heating >= _ironMeltingPoint
      ? Lang.Get(IiexLang.BfInfoFirstmelting, ExMeasure.Temperature(heating))
      : Lang.Get(
        IiexLang.BfInfoFirstheating,
        ExMeasure.Temperature(heating),
        ExMeasure.Temperature(_ironMeltingPoint)
      );
  }

  /// <summary>What is wrong at the tap the player looks at: nothing under an open tap to take its metal, the ladle that
  /// takes none of what is offered, slag standing over the notch; null for none or no tap looked at.</summary>
  private string? TapProblemLine(FurnaceTapHole? hole) {
    if (hole is null)
      return null;
    if (!hole.IsPlugged && !hole.HasSinkBelow())
      return Lang.Get(IiexLang.TapErrNocanal);
    if (WaitingLine(hole) is { } waiting)
      return waiting;
    return
      hole.IsSlagTap
      && Pool.LiquidSlagAbove(IiexValues.HearthSlagSpoutBand, PoolCells.Count)
        > 0
      ? Lang.Get(IiexLang.BfInfoSlagready)
      : null;
  }

  /// <summary>For an open tap with a shank ladle or a ladle support under its spout, the line naming the metal the
  /// furnace offers there and why none of it goes in: another metal is held there, or it is full. Null for a plugged
  /// tap, a wet ladle, neither under the spout or nothing liquid to offer.</summary>
  private string? WaitingLine(FurnaceTapHole hole) {
    if (hole.IsPlugged || OfferedAt(hole) is not { } code)
      return null;
    if (hole.Support is { } support)
      return support.TapWaitingLine(code);
    if (hole.Ladle is not { IsWet: false } ladle)
      return null;
    string offered = MoltenMetal.DisplayName(code);
    if (ladle.RefusesMetal(code))
      return Lang.Get(
        IiexLang.LadleWaitsFurnaceMetal,
        offered,
        MoltenMetal.DisplayName(ladle.MetalContent!.Collectible.Code.ToString())
      );
    return ladle.IsFull
      ? Lang.Get(IiexLang.LadleWaitsFurnaceFull, offered)
      : null;
  }

  // Item code of what the tap pours now: at the slag notch the slag above it; at the iron tap iron while any is
  // liquid, else slag.
  private string? OfferedAt(FurnaceTapHole hole) {
    if (hole.IsSlagTap) {
      int above = Pool.LiquidSlagAbove(
        IiexValues.HearthSlagSpoutBand,
        PoolCells.Count
      );
      return above > 0
        ? MetalRegistry.MoltenItemOf(LayerCode(PoolMaterial.Slag)).ToString()
        : null;
    }
    PoolMaterial material =
      Pool.LiquidIronUnits > 0 ? PoolMaterial.Iron : PoolMaterial.Slag;
    return LiquidUnits(material) > 0
      ? MetalRegistry.MoltenItemOf(LayerCode(material)).ToString()
      : null;
  }

  private void AppendHearthLines(StringBuilder sb) {
    AppendIronLine(sb);
    AppendSlagLine(sb);
  }

  /// <summary>The iron of the hearth against its capacity, with what has set; the pool window reads it beside the pool.</summary>
  public override void AppendMoltenMetalInfo(StringBuilder sb) {
    if (StructureComplete)
      AppendIronLine(sb);
  }

  /// <summary>The slag of the hearth, with what has set; the pool window reads it beside the pool.</summary>
  public override void AppendMoltenSlagInfo(StringBuilder sb) {
    if (StructureComplete)
      AppendSlagLine(sb);
  }

  private void AppendIronLine(StringBuilder sb) {
    if (State != FurnaceState.Melting && Pool.IsEmpty)
      return;
    int iron = PooledMetalUnits;
    int set = iron - LiquidUnits(PoolMaterial.Iron);
    sb.AppendLine(
      set > 0
        ? Lang.Get(
          IiexLang.BfInfoHearthset,
          (float)iron,
          (float)IronCapacityUnits,
          (float)set
        )
        : Lang.Get(IiexLang.BfInfoHearth, (float)iron, (float)IronCapacityUnits)
    );
  }

  private void AppendSlagLine(StringBuilder sb) {
    int slag = PooledSlagUnits;
    if (slag <= 0)
      return;
    int slagSet = slag - LiquidUnits(PoolMaterial.Slag);
    sb.AppendLine(
      slagSet > 0
        ? Lang.Get(IiexLang.BfInfoSlagset, (float)slag, (float)slagSet)
        : Lang.Get(IiexLang.BfInfoMoltenslag, (float)slag)
    );
  }

  private void AppendTapsLine(StringBuilder sb) {
    if (Taps is not { } taps)
      return;
    string iron = Lang.Get(
      taps.Iron.IsPlugged ? IiexLang.TapClosed : IiexLang.TapOpen
    );
    sb.AppendLine(
      taps.Slag is { } slag
        ? Lang.Get(
          IiexLang.BfInfoTaps,
          iron,
          Lang.Get(slag.IsPlugged ? IiexLang.TapClosed : IiexLang.TapOpen)
        )
        : Lang.Get(IiexLang.CupolaInfoTap, iron)
    );
  }

  /// <summary>At the slag notch, the liquid slag standing over it that runs once it is open, or that the pool stands
  /// under it; nothing at another tap, over an empty pool of an idle furnace, or while a set layer covers the notch.</summary>
  private void AppendNotchLine(StringBuilder sb, FurnaceTapHole? tap) {
    if (
      tap is not { IsSlagTap: true }
      || (Pool.IsEmpty && State == FurnaceState.Idle)
    )
      return;
    int notch = IiexValues.HearthSlagSpoutBand;
    int cells = PoolCells.Count;
    if (Pool.SetCoversBand(notch, cells))
      return;
    int above = Pool.LiquidSlagAbove(notch, cells);
    if (above > 0)
      sb.AppendLine(
        Lang.Get(
          tap.IsPlugged ? IiexLang.BfInfoNotchruns : IiexLang.BfInfoNotchstands,
          above
        )
      );
    else if (Pool.TopBand(cells) <= notch)
      sb.AppendLine(Lang.Get(IiexLang.BfInfoNotchunder));
  }

  private void AppendChargeLine(StringBuilder sb) {
    int units = ChargedProductUnits;
    float? bed = BedBoxesShown;
    if (units <= 0 && !(bed > 0f) && State != FurnaceState.Melting)
      return;
    sb.AppendLine(
      bed is { } boxes
        ? Lang.Get(IiexLang.BfInfoChargedbed, units, boxes)
        : Lang.Get(IiexLang.BfInfoCharged, units)
    );
    if (ChargeOverLine is { } over)
      sb.AppendLine(over);
  }

  /// <summary>The lines of a lit furnace's run: the make rate, then the heat with the melt line it
  /// falls under joined on.</summary>
  /// <param name="rate">Whether the make rate is written.</param>
  /// <param name="heat">Whether the heat and the banked line are written.</param>
  private void AppendRunLines(StringBuilder sb, bool rate, bool heat) {
    if (State == FurnaceState.Idle)
      return;
    if (EmbersBanked) {
      if (heat) {
        string cooling = ExMeasure.TemperatureDelta(
          BankedCoolingRatePerHour,
          "F1"
        );
        // Under AirlessHoursToOut the server's count can put the fire out later than the cooling does.
        sb.AppendLine(
          BankedOutHours < AirlessHoursToOut
            ? Lang.Get(IiexLang.BfInfoBankedHour, cooling)
            : Lang.Get(IiexLang.BfInfoBanked, cooling, BankedOutHours)
        );
      }
      return;
    }
    if (rate && State == FurnaceState.Melting && IronMade)
      sb.AppendLine(
        Lang.Get(IiexLang.BfInfoMakerate, (int)Math.Round(MakePerHour))
      );
    if (!heat)
      return;
    string heatLine = Lang.Get(
      IiexLang.BfInfoHeat,
      ExMeasure.Temperature(_lastHeatBalance.TIn),
      ExMeasure.Temperature(_lastHeatBalance.TLoss)
    );
    if (_internalTemp >= _ironMeltingPoint) {
      sb.AppendLine(heatLine);
      return;
    }
    string stall = Lang.Get(
      LedgerKeys.HeatStall,
      ExMeasure.Temperature(_ironMeltingPoint)
    );
    sb.AppendLine(Lang.Get(IiexLang.BfInfoJoined, heatLine, stall));
  }

  /// <summary>Whether a column's lowest band holds charge and no fuel, which fuel on top does not mend.</summary>
  private bool RacewayBlocked =>
    ShaftColumns.Values.Any(column =>
      column.TotalUnits > 0 && !RacewayIsLightable(column, UnitsPerBand)
    );

  /// <summary>The line of a charge with no fuel under it.</summary>
  protected virtual string RacewayBlockedKey => IiexLang.BfInfoBurdenattuyeres;

  /// <summary>An idle-but-ready shaft reads plainly ready.</summary>
  protected override void AppendReadyInfo(StringBuilder sb) =>
    sb.AppendLine(Lang.Get(IiexLang.BfInfoReady));

  #endregion
}
