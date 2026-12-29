using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>
/// Shared base for every furnace multiblock in the suite: the firing state machine, the heat balance and
/// internal temperature, the charge walk, exhaust venting, extinguish and residue, serialization and the HUD.
/// </summary>
public abstract class BlockEntityFurnaceCore : BlockEntityMultiblockMachine {
  /// <inheritdoc/>
  protected override FastForwardMode FastForwardMode =>
    PacedByGameTime ? FastForwardMode.Off : FastForwardMode.Replay;

  /// <summary>Whether the stored-state clocks (fuel budget, soak, cold-soak reversal, extinguish grace, melt cadence, hearth temperature chase) count the calendar hours of each tick rather than its real seconds. True by default.</summary>
  protected virtual bool PacedByGameTime => true;

  /// <summary>Longest slice, in game hours, one production call covers while <see cref="PacedByGameTime"/>; a longer span runs as several calls.</summary>
  protected override double GameStepHours => PacedByGameTime ? 0.25 : 0;

  // Floor of one melt period (one real second at the default day) and the most cycles one call runs.
  private const float MinMeltPeriodHours = 1f / 120f;
  private const int MaxMeltCyclesPerCall = 100;

  /// <summary>Whether the exhaust network is full, stalling production.</summary>
  [Persist("isChoked")]
  public bool IsChoked { get; protected set; }

  /// <summary>Current operating state, written only by the production tick.</summary>
  public FurnaceState State => _state;

  [Persist("bfState")]
  private FurnaceState _state = FurnaceState.Idle;

  [Persist("cachedMixCount")]
  protected int _cachedMixCount = 0;

  [Persist("cachedIsFull")]
  protected bool _cachedIsFull = false;

  // Blocks conversion to molten while present. Serialized: GetBlockInfo runs client-side.
  [Persist("cachedRejectedCount")]
  protected int _cachedRejectedCount = 0;

  // World cells, refreshed by ScanForOutlets.
  protected IReadOnlyList<BlockPos> _gasOutlets = [];
  protected IReadOnlyList<BlockPos> _tuyeres = [];

  /// <summary>The chamber's temperature and the air around it.</summary>
  protected readonly HeatBody _body = new();

  /// <summary>The chamber's temperature (C).</summary>
  protected float _internalTemp {
    get => _body.Temperature;
    set => _body.Set(value);
  }

  /// <summary>The temperature inside the furnace right now, driven by the heat balance each tick.</summary>
  public float InternalTemperature => _internalTemp;

  // Game hours while PacedByGameTime, real seconds otherwise. Accumulate the tick's span, independent of tick interval.
  [Persist("hoursAboveMelting")]
  protected float _hoursAboveMelting = 0;

  [Persist("meltHours")]
  protected float _meltHours = 0;

  [Persist("extinguishHours")]
  protected float _extinguishHours = 0;

  [Persist("belowMeltingHours")]
  protected float _belowMeltingHours = 0;

  [Persist("fuelBurnHours")]
  protected float _fuelBurnHours = 0;

  // Sound throttle, world-elapsed ms.
  protected long _lastTapSoundMs;

  private const float FireLoopVolume = 0.3f;
  private const float FireLoopRange = 16f;
  private const int FireLoopTickMs = 250;

  private readonly ExSoundLoop _fireLoop = new(
    ExSounds.Fire,
    FireLoopVolume,
    FireLoopRange
  );
  private long _fireLoopTickId;

  // Null until the next read rebuilds it.
  private string? _cachedInfoText;
  private long _lastInfoUpdate = 0;
  private (FurnaceTapHole? Tap, bool Board) _cachedInfoView;

  /// <summary>Last heat balance the tick computed, for the HUD and the client-side readout.</summary>
  protected HeatBalance _lastHeatBalance;

  /// <summary>Summed composition of the whole charge column, for the burden-grade readout.</summary>
  protected BurdenMix _chargeMix;

  // Cached at init; not reparsed from JSON per tick.
  protected float _ironMeltingPoint;
  protected float _maxFuelBurnHours;
  protected float _meltStartDelayHours;
  protected float _meltIntervalHours;
  protected float _starvationSupplyFrac;

  /// <summary>Outside air temperature (C) at the furnace, as <see cref="CacheAttributes"/> last read it.</summary>
  protected float _ambientTemp {
    get => _body.Ambient;
    set => _body.Ambient = value;
  }

  // Whether the fire is starving for air. Serialized: GetBlockInfo runs client-side.
  [Persist("airStarved")]
  protected bool _airStarved;

  /// <summary>The share of the blast need the last tick drew, 0 to 1. Serialized: GetBlockInfo runs client-side.</summary>
  [Persist("blastSupply")]
  protected float _lastBlastSupplyFrac;

  /// <summary>The carbon the last tick burned over what full blast burns, 0 to 1; 0 while the fire is out. Serialized: the chimney top reads it client-side.</summary>
  [Persist("burnFrac")]
  protected float _lastBurnFrac;

  /// <summary>Whether any air arrived through the tuyeres on the last tick, lit or not. Serialized: the chimney top reads it client-side.</summary>
  [Persist("blastPassing")]
  protected bool _blastPassing;

  /// <summary>The fuel fraction the last lit tick burned, or -1 before one; a lit furnace with no blast reads no more than it.</summary>
  private float _lastTickFuelFrac = -1f;

  /// <summary>Whether blast flows through the furnace; false once the air stops.</summary>
  public bool BlastPassing => _blastPassing;

  protected override int CompletionTickMs => 3000;

  #region Tunables

  /// <summary>Temperature at which the charge melts and the furnace can enter Melting.</summary>
  protected abstract float MeltingPoint { get; }

  /// <summary>Maximum Firing time (game hours) before the fuel burns out and the furnace extinguishes.</summary>
  protected abstract float MaxFuelBurnHours { get; }

  /// <summary>Soak time (game hours) above the melt point before transitioning to Melting.</summary>
  protected abstract float MeltStartDelayHours { get; }

  /// <summary>Interval (game hours) between melt cycles.</summary>
  protected abstract float MeltIntervalHours { get; }

  #region Blast demand

  /// <summary>The furnace's blast resistance <c>K</c> in kPa per (m3/s)^2 of free air, for the fuel at its raceway
  /// read off <paramref name="chargeHandle"/>; 0 on a branch that takes no blast.</summary>
  protected virtual float BlastDemandK(object chargeHandle) => 0f;

  /// <summary>Free air (L/s) at which the raceway runs at its full heat, for the fuel at its raceway read off
  /// <paramref name="chargeHandle"/>; 0 on a branch that takes no blast.</summary>
  protected virtual float BlastNeedLps(object chargeHandle) => 0f;

  /// <summary>Free air (L/s) the tuyeres took on the last tick; 0 while the furnace is idle or breached. Serialized: the make
  /// line of the block info reads it client-side.</summary>
  [Persist("blastFlowLps")]
  public float BlastFlowLps { get; private set; }

  /// <summary>The mean of <see cref="BlastFlowLps"/> over the last game hour, an exponential mean of one game hour's time
  /// constant; 0 while idle for an hour. Serialized: the make line of the block info reads it client-side.</summary>
  [Persist("blastMeanLps")]
  public float BlastMeanLps { get; private set; }

  /// <summary>The gauge (kPa) the tuyeres read on the last tick, <see cref="BlastOperatingPoint.PressureKPa"/> of the flow taken
  /// with the resistance scaled by the square of the tuyeres over those fed.</summary>
  public float BlastPressureKPa { get; private set; }

  #endregion

  /// <summary>Everything this furnace can hold, in whatever unit it counts charge in.</summary>
  protected abstract int ChargeCapacityUnits { get; }

  /// <summary>Internal temperature (C) a lighting raises the furnace to when it is cooler; a chamber already hotter keeps its heat.</summary>
  protected virtual float IgnitionTemp => 900f;

  /// <summary>Internal temperature (C) at or above which a firebox bed catches from the chamber with no flame held to it.</summary>
  protected virtual float CatchTemp => 600f;

  /// <summary>Mix floor below which a lit furnace counts a disruption toward extinguish.</summary>
  protected virtual int DisruptionMixFloor => 144;

  /// <summary>Heat (C) a full charge takes out of the fire, scaled linearly by how loaded it is.</summary>
  protected virtual float ChargeLossFull => IiexValues.BfChargeLossFull;

  /// <summary>Heat (C) the charge takes out of the fire at <paramref name="fill"/>, the charge's share of its capacity in 0..1; linear in the fill here.</summary>
  protected virtual float ChargeLossAt(float fill) => ChargeLossFull * fill;

  /// <summary>Height in m of the stack over the fire; zero on a furnace with no stack of its own.</summary>
  protected virtual float StackHeightMetres => 0f;

  /// <summary>Horizontal run in m from the fire to the foot of the stack; zero on a furnace with no stack of its own.</summary>
  protected virtual float FlueRunMetres => 0f;

  /// <summary>Least section of the gas path in m2; zero where there is no stack.</summary>
  protected virtual float FlueAreaM2 => 0f;

  /// <summary>Kilograms of fuel a game hour at which the furnace's air is fully supplied; zero where there is no stack.</summary>
  protected virtual float FiringKgPerHour => 0f;

  /// <summary>Grate and fuel-bed resistance of the draught path, in velocity heads.</summary>
  protected virtual float BedResistance => IiexValues.GrateResistance;

  /// <summary>The draught rule's rates as the player's config states them.</summary>
  internal static StackDraughtRates DraughtRates =>
    new(
      IiexValues.StackGasDensityRatio,
      IiexValues.FlueFriction,
      IiexValues.ChimneyAirPerFuelKg,
      IiexValues.FireboxTopAirFactor
    );

  /// <summary>The air factor the draught gives at the stated gas heat: the stack's mass of fuel over the furnace's need, or the flat draught of a furnace with no stack.</summary>
  /// <param name="gasC">Heat of the gas in the stack, in degrees C.</param>
  /// <param name="heightM">Stack height in m; 0 reads as no stack.</param>
  /// <param name="damperOpen">Whether the chimney damper stands open.</param>
  /// <param name="venting">Whether a door stands open, spilling the pull.</param>
  protected float NaturalDraughtAt(
    float gasC,
    float heightM,
    bool damperOpen,
    bool venting
  ) =>
    heightM <= 0f || FiringKgPerHour <= 0f
      ? DraughtShare(gasC, heightM, damperOpen, venting)
      : StackDraught.AirFactor(
        DraughtShare(gasC, heightM, damperOpen, venting),
        DraughtRates
      );

  /// <summary>The air the draught draws over the air the furnace needs, damper and door included and
  /// not capped, so a stack above its need reads above 1; a furnace with no stack reads its flat draught.</summary>
  /// <param name="gasC">Heat of the gas in the stack, in degrees C.</param>
  /// <param name="heightM">Stack height in m; 0 reads as no stack.</param>
  /// <param name="damperOpen">Whether the chimney damper stands open.</param>
  /// <param name="venting">Whether a door stands open, spilling the pull.</param>
  protected float DraughtShare(
    float gasC,
    float heightM,
    bool damperOpen,
    bool venting
  ) {
    if (heightM <= 0f || FiringKgPerHour <= 0f)
      return IiexValues.BfNaturalDraughtFactor
        * (damperOpen ? 1f : IiexValues.StackDamperShutFactor)
        * (venting ? IiexValues.StackVentingFactor : 1f);

    return FuelDrawKgPerHour(gasC, heightM, damperOpen, venting)
      / FiringKgPerHour;
  }

  /// <summary>Kilograms of fuel a game hour the stack draws air for at the stated gas heat, damper and door included.</summary>
  /// <param name="gasC">Heat of the gas in the stack, in degrees C.</param>
  /// <param name="heightM">Stack height in m.</param>
  /// <param name="damperOpen">Whether the chimney damper stands open.</param>
  /// <param name="venting">Whether a door stands open, spilling the pull.</param>
  /// <returns>0 where there is no stack or the furnace has no firing rate.</returns>
  protected float FuelDrawKgPerHour(
    float gasC,
    float heightM,
    bool damperOpen,
    bool venting
  ) {
    if (heightM <= 0f || FiringKgPerHour <= 0f)
      return 0f;
    return StackDraught.FuelKgPerHour(
        heightM,
        gasC,
        _ambientTemp,
        FlueAreaM2,
        FlueRunMetres + heightM,
        BedResistance,
        DraughtRates
      )
      * (damperOpen ? 1f : IiexValues.StackDamperShutFactor)
      * (venting ? IiexValues.StackVentingFactor : 1f);
  }

  /// <summary>The head in Pa the stack draws with at the stated gas heat against the outside air.</summary>
  /// <param name="gasC">Heat of the gas in the stack, in degrees C.</param>
  /// <param name="heightM">Stack height in m; 0 draws nothing.</param>
  protected float StackHeadPa(float gasC, float heightM) =>
    StackDraught.HeadPa(heightM, gasC, _ambientTemp, DraughtRates);

  /// <summary>Whether the chimney damper stands open. True where there is no damper to shut.</summary>
  protected virtual bool DamperOpen => true;

  /// <summary>Whether a door stands open, spilling the stack's pull into the room.</summary>
  protected virtual bool Venting => false;

  /// <summary>Heat (C) lost carrying the flame from the fire to the work; zero where they share a chamber.</summary>
  protected virtual float TransferLoss => 0f;

  /// <summary>Heat (C) the furnace's top loses while a charging door stands open; zero where no door opens onto the fire.</summary>
  protected virtual float OpenDoorTopLoss => 0f;

  /// <summary>Whether this furnace needs pressurised blast to stay lit.</summary>
  protected virtual bool RequiresBlast => true;

  /// <summary>Exhaust volume vented through each gas outlet per tick.</summary>
  protected virtual float ExhaustVolumePerTick => 24f;

  /// <summary>Factor applied to the internal temperature for vented exhaust temperature.</summary>
  protected virtual float ExhaustTempFactor => 0.8f;

  /// <summary>What the gas outlets vent at, in C.</summary>
  protected virtual float ExhaustTemperature =>
    _internalTemp * ExhaustTempFactor;

  /// <summary>Extinguish grace (game hours) with a single disruption.</summary>
  protected virtual float ExtinguishGraceHours => 0.25f;

  /// <summary>Extinguish grace (game hours) with two or more concurrent disruptions.</summary>
  protected virtual float ExtinguishGraceSevereHours => 0f;

  /// <summary>Cold-soak time (game hours) below the melt point before Melting reverts to Firing.</summary>
  protected virtual float BelowMeltingResetHours => 0.25f;

  #endregion

  #region Combustion seams

  // Three seams the shaft branch answers differently from every other furnace.

  /// <summary>The composition <see cref="ComputeHeatBalance"/> burns; everything the furnace holds by default.</summary>
  protected virtual BurdenMix CombustionMix(
    object chargeHandle,
    BurdenMix shaftMix
  ) => shaftMix;

  /// <summary>Heat (C) the charge's flux share takes off the hearth: the melting zone's when
  /// <paramref name="meltingZone"/>, else the whole charge's. 0 on a furnace whose flux costs nothing.</summary>
  protected virtual float FluxHeatLoss(bool meltingZone) => 0f;

  /// <summary>The fuel fraction the combustion gain is calibrated at; a fuel factor of 1 burns it.</summary>
  protected virtual float ReferenceFuelFrac => IiexValues.BfDefaultFuelFrac;

  /// <summary>The air share the combustion gain scales by, given the draught-blended <paramref name="airFactor"/> and the blast's supply fraction.</summary>
  protected virtual float CombustionAirFactor(
    float airFactor,
    float blastSupplyFrac
  ) => airFactor;

  /// <summary>Whether a lit furnace whose mix is empty reads a mix with no fuel rather than the default fraction, and holds its fuel fraction at the last tick's while no blast arrives.</summary>
  protected virtual bool LitFuelReadHolds => false;

  /// <summary>Degrees C the stack and walls radiate, given the blast's supply fraction and the natural draught's share.</summary>
  protected virtual float RadiationLoss(float blastSupplyFrac, float natural) =>
    IiexValues.BfRadiationLossBase;

  /// <summary>Degrees C per game hour the chamber falls, lit toward a lower process temperature and out toward ambient.</summary>
  protected virtual float CoolRatePerHour => IiexValues.FireboxCoolRatePerHour;

  /// <summary>Moves the furnace's own temperature toward <paramref name="targetTemp"/> at a first-order chase rate; <paramref name="hours"/> is the tick's game hours while <see cref="PacedByGameTime"/>, its real seconds otherwise.</summary>
  protected virtual void ApplyProcessTemperature(
    float targetTemp,
    float hours
  ) =>
    // Rates are per game hour, scaled by the span. No absolute clamp: TProcess is already floored at ambient.
    _body.Chase(
      targetTemp,
      IiexValues.FireboxHeatRatePerHour,
      CoolRatePerHour,
      hours
    );

  /// <summary>The chamber's temperature after an out furnace stands <paramref name="gameHours"/> more game hours: toward ambient at <see cref="CoolRatePerHour"/>, never under it. The chamber is not moved: the caller puts the value there.</summary>
  protected virtual float OutTemperature(float gameHours) =>
    Math.Max(
      _ambientTemp,
      HeatCooling.Cool(_internalTemp, _ambientTemp, CoolRatePerHour, gameHours)
    );

  /// <summary>Runs the products of combustion through whatever stands over the fire. No-op by default.</summary>
  protected virtual void CirculateGas(object chargeHandle, float dt) { }

  /// <summary>The carbon the tick just run by <see cref="CirculateGas"/> burned over what full blast burns in the same
  /// span, 0 to 1. 0 by default.</summary>
  protected virtual float BurnFraction(object chargeHandle, float dt) => 0f;

  private bool SetBurnFrac(float frac) {
    bool zeroed = frac == 0f && _lastBurnFrac != 0f;
    if (!zeroed && Math.Abs(_lastBurnFrac - frac) <= 0.01f)
      return false;
    _lastBurnFrac = frac;
    return true;
  }

  /// <summary>Whether the furnace is at melting temperature; the machine's own temperature by default.</summary>
  protected virtual bool AtMeltingTemperature(object chargeHandle) =>
    _internalTemp >= _ironMeltingPoint;

  /// <summary>Whether this branch recomputes <see cref="State"/> from the charge every tick. False by default.</summary>
  protected virtual bool DerivesState => false;

  /// <summary>This tick's state, computed from the charge. Only called when <see cref="DerivesState"/>; must be a pure read.</summary>
  protected virtual FurnaceState DeriveState(object chargeHandle) => State;

  /// <summary>Runs once a tick while a derived branch's spent fire leaves the chamber above ambient, after the chamber has moved. No-op by default.</summary>
  /// <param name="gameHours">Game hours the chamber has just cooled for.</param>
  protected virtual void CoolingTick(object chargeHandle, float gameHours) { }

  /// <summary>True while <see cref="SmeltCycle"/> runs on the out path, so work can tell a spent fire from a lit one.</summary>
  protected bool WorkingOut { get; private set; }

  /// <summary>Whether the furnace's work (the melt cycles, the bake) runs on while it is out and its chamber stays hot enough; <see cref="DerivesState"/> by default.</summary>
  protected virtual bool WorksWhileOut => DerivesState;

  /// <summary>Lights an unlit furnace of a branch that <see cref="DerivesState"/>, called before <see cref="DeriveState"/> each tick. False by default; true raises the chamber to <see cref="IgnitionTemp"/> when it is cooler and leaves a hotter one at its heat.</summary>
  protected virtual bool TryLight(object chargeHandle) => false;

  /// <summary>Burns the charge for <paramref name="span"/> game hours, called once a tick while lit, whatever the label. No-op by default.</summary>
  protected virtual void SpendFuel(object chargeHandle, float span) { }

  #endregion

  #region Structure geometry

  // ShaftCentre is a structure-local offset in the anchor's north frame; it must land inside the layout's
  // 'c' column. Everything else here answers through a CellRole: empty, or null for a [SingleCell] role.

  /// <summary>Structure-local cell at the middle of the shaft, and the centre of the charge walk.</summary>
  protected virtual Vec3i ShaftCentre => new(0, 3, 0);

  // Memoised only when non-empty: ShaftBounds() runs on every production tick.
  private (Vec3i Min, Vec3i Max)? _shaftBox;

  /// <summary>
  /// The bounding box, in structure-local coordinates, of the cells this furnace's drawing marks as fuel, or
  /// null when it marks none. Not the charge volume; callers needing the cells read <see cref="ChargeableCells"/>.
  /// </summary>
  protected (Vec3i min, Vec3i max)? ShaftBox {
    get {
      if (_shaftBox is { } cached)
        return (cached.Min, cached.Max);

      Vec3i? min = null;
      Vec3i? max = null;
      foreach (CellRole role in _fuelRoles)
        foreach (var (x, y, z) in LocalCellsWithRole(role)) {
          min = min is { } lo
            ? new Vec3i(Math.Min(lo.X, x), Math.Min(lo.Y, y), Math.Min(lo.Z, z))
            : new Vec3i(x, y, z);
          max = max is { } hi
            ? new Vec3i(Math.Max(hi.X, x), Math.Max(hi.Y, y), Math.Max(hi.Z, z))
            : new Vec3i(x, y, z);
        }

      if (min is not { } lowest || max is not { } highest)
        return null;

      _shaftBox = (lowest, highest);
      return (lowest, highest);
    }
  }

  /// <summary>The two roles a fuel cell can carry. A layout may declare either, never both.</summary>
  private static readonly CellRole[] _fuelRoles =
  [
    FurnaceCellRoles.Chargeable,
    FurnaceCellRoles.Firebox,
  ];

  /// <summary>Every world cell this furnace's layout marks as a liquid pool, for the placed facing.</summary>
  public IReadOnlyList<BlockPos> PoolCells =>
    CellsWithRole(FurnaceCellRoles.Pool);

  /// <summary>Every world cell this furnace's layout marks as a fuel bed, for the placed facing. Empty on a shaft furnace.</summary>
  public IReadOnlyList<BlockPos> FireboxCells =>
    CellsWithRole(FurnaceCellRoles.Firebox);

  /// <summary>Every world cell this furnace's layout marks as burden column, for the placed facing. Empty on a firebox.</summary>
  public IReadOnlyList<BlockPos> ChargeableCells =>
    CellsWithRole(FurnaceCellRoles.Chargeable);

  /// <summary>World cell of a structure-local offset for the placed rotation.</summary>
  protected BlockPos GlobalOf(Vec3i local) {
    EnsureStructureLoaded();
    return GetGlobalPos(local.X, local.Y, local.Z);
  }

  /// <summary>Structure-local offset of a world cell for the placed rotation; the inverse of <see cref="GlobalOf"/>.</summary>
  public Vec3i LocalOf(BlockPos world) {
    EnsureStructureLoaded();
    return ExOrientation.RotateOffset(
      world.X - Pos.X,
      world.Y - Pos.Y,
      world.Z - Pos.Z,
      -_currentAngle
    );
  }

  /// <summary>World cell of <see cref="ShaftCentre"/> for the placed rotation.</summary>
  protected BlockPos ShaftCentrePos => GlobalOf(ShaftCentre);

  /// <summary>The shaft box in world space for the placed rotation, corners re-sorted to a true min/max. Null per <see cref="ShaftBox"/>.</summary>
  protected (BlockPos min, BlockPos max)? ShaftBounds() {
    if (ShaftBox is not { } box)
      return null;

    BlockPos a = GlobalOf(box.min);
    BlockPos b = GlobalOf(box.max);
    return (
      new BlockPos(
        Math.Min(a.X, b.X),
        Math.Min(a.Y, b.Y),
        Math.Min(a.Z, b.Z),
        Pos.dimension
      ),
      new BlockPos(
        Math.Max(a.X, b.X),
        Math.Max(a.Y, b.Y),
        Math.Max(a.Z, b.Z),
        Pos.dimension
      )
    );
  }

  #endregion

  #region Shaft charge columns

  // Each chargeable (x, z) owns a ChargeColumn of the shaft.

  /// <summary>Whether this furnace's charge descends as layers in a vertical shaft.</summary>
  protected virtual bool ShaftHoldsLayeredCharge => false;

  /// <summary>Prefix of the column sub-trees: <see cref="ChargeColumn"/>'s own keys are fixed strings.</summary>
  private const string ColumnTreePrefix = "chargeCol";

  /// <summary>The charge columns and charging rounds of this furnace; no column on one with no layered charge.</summary>
  protected ChargeShaft Shaft { get; }

  /// <summary>Builds the furnace's charge shaft.</summary>
  protected BlockEntityFurnaceCore() {
    Shaft = new ChargeShaft(ShaftCells, () => ChargeUnitsPerBlock, IsFuelCode);
  }

  // Needs only Block, not Api: columns are read from the tree before Initialize.
  private IEnumerable<Vec3i> ShaftCells() =>
    ShaftHoldsLayeredCharge ? ChargeableCells.Select(LocalOf) : [];

  /// <summary>Every column of the shaft, keyed by its structure-local <c>(x, z)</c>. Empty on a furnace with no layered charge.</summary>
  public IReadOnlyDictionary<(int X, int Z), ChargeColumn> ShaftColumns =>
    Shaft.Columns;

  /// <summary>The column at structure-local <c>(<paramref name="localX"/>, <paramref name="localZ"/>)</c>, or null.</summary>
  public ChargeColumn? ChargeColumnAt(int localX, int localZ) =>
    Shaft.At(localX, localZ);

  /// <summary>The column under <paramref name="worldCell"/> and its block index (0 at the shaft floor), or null and -1.</summary>
  public ChargeColumn? ChargeColumnAt(BlockPos worldCell, out int blockIndex) {
    blockIndex = -1;
    if (!ShaftHoldsLayeredCharge || ShaftBox is not { } box)
      return null;

    Vec3i local = LocalOf(worldCell);
    int floorY = Math.Min(box.min.Y, box.max.Y);
    int roofY = Math.Max(box.min.Y, box.max.Y);
    if (local.Y < floorY || local.Y > roofY)
      return null;

    ChargeColumn? column = ChargeColumnAt(local.X, local.Z);
    if (column == null)
      return null;

    // The index is this cell's position in its own column's cell list, never `y` minus anything.
    IReadOnlyList<Vec3i> cells = Shaft.CellsOf(local.X, local.Z);
    for (int i = 0; i < cells.Count; i++)
      if (cells[i].Y == local.Y) {
        blockIndex = i;
        return column;
      }

    return null;
  }

  /// <summary>What one charge block of this furnace's column holds, in whatever unit this furnace counts charge in.</summary>
  public virtual int ChargeUnitsPerBlock =>
    IiexValues.ChargeItemsPerBand * ChargeColumn.BandsPerBlock;

  /// <summary>Units one item of <paramref name="stack"/> adds to a column: a fuel item's <see cref="ChargeColumn.FuelUnitsPerItem"/>, otherwise 1 unless the furnace counts what an item is worth.</summary>
  public virtual int ChargeUnitsOf(ItemStack? stack) =>
    TakesFuelVolume(stack?.Collectible?.Code?.ToString())
      ? ChargeColumn.FuelUnitsPerItem(ChargeUnitsPerBlock)
      : 1;

  /// <summary>Whether an item of <paramref name="material"/> takes a fuel item's volume in a column, 1/16 m3: every fuel does.</summary>
  protected virtual bool TakesFuelVolume(string? material) =>
    IsFuelCode(material);

  /// <summary>The structure-local <c>y</c> of the lowest chargeable cell in the column, or null when it has none.</summary>
  protected int? ColumnFloorY(int localX, int localZ) {
    IReadOnlyList<Vec3i> cells = Shaft.CellsOf(localX, localZ);
    return cells.Count == 0 ? null : cells[0].Y;
  }

  /// <summary>Everything the whole shaft holds, across every column - the left-hand number in the
  /// hopper's <c>27 of 36</c> readout.</summary>
  public int ShaftChargeUnits => Shaft.TotalUnits;

  /// <summary>
  /// The column a fresh load of <paramref name="material"/> should be laid on, and the room left in it, or
  /// null. The column whose stock surface (its floor plus units over
  /// <see cref="ChargeUnitsPerBlock"/>) is lowest first, ties broken on ascending <c>(x, z)</c>; fuel is refused onto fuel.
  /// </summary>
  public ChargeColumn? NextChargeColumn(string? material, out int room) =>
    NextChargeColumn(material, null, out room);

  /// <summary>
  /// The chargeable cells face-connected to <paramref name="cell"/> through chargeable cells, in world
  /// coordinates; empty when <paramref name="cell"/> is not chargeable. A diagonal step does not join cells.
  /// </summary>
  public IReadOnlyList<BlockPos> ChargeGroupOf(BlockPos cell) {
    var remaining = new HashSet<BlockPos>(ChargeableCells);
    if (!remaining.Remove(cell))
      return [];

    var group = new List<BlockPos> { cell.Copy() };
    for (int i = 0; i < group.Count; i++)
      foreach (BlockFacing facing in BlockFacing.ALLFACES) {
        BlockPos next = group[i].AddCopy(facing);
        if (remaining.Remove(next))
          group.Add(next);
      }
    return group;
  }

  /// <summary>
  /// As <see cref="NextChargeColumn(string?, out int)"/>, taken among the columns of
  /// <paramref name="within"/> (structure-local <c>(x, z)</c>) only; null <paramref name="within"/> takes every column.
  /// </summary>
  public ChargeColumn? NextChargeColumn(
    string? material,
    IReadOnlySet<(int X, int Z)>? within,
    out int room
  ) => NextChargeColumn(material, within, false, out room);

  /// <summary>
  /// As <see cref="NextChargeColumn(string?, IReadOnlySet{ValueTuple{int, int}}?, out int)"/>; with
  /// <paramref name="fuelOnFuel"/> true, fuel also lies on a column topped with fuel.
  /// </summary>
  public ChargeColumn? NextChargeColumn(
    string? material,
    IReadOnlySet<(int X, int Z)>? within,
    bool fuelOnFuel,
    out int room
  ) => Shaft.NextFor(material, within, fuelOnFuel, out room);

  /// <summary>The charging round a load of <paramref name="material"/> about to be laid on <paramref name="column"/>
  /// belongs to; as <see cref="RoundFor(string?)"/> unless the furnace stamps a column's first stock apart.</summary>
  /// <param name="material">Item code of the load about to be laid.</param>
  /// <param name="column">The column the load is laid on, one of <see cref="ShaftColumns"/>.</param>
  public virtual int RoundFor(string? material, ChargeColumn column) =>
    RoundFor(material);

  /// <summary>As <see cref="RoundFor(string?, ChargeColumn)"/>, for a load the charging door says is the furnace's bed.</summary>
  /// <param name="material">Item code of the load about to be laid.</param>
  /// <param name="column">The column the load is laid on, one of <see cref="ShaftColumns"/>.</param>
  /// <param name="bed">Whether the load is a bed box, outside the charging rounds.</param>
  public virtual int RoundFor(
    string? material,
    ChargeColumn column,
    bool bed
  ) => RoundFor(material, column);

  /// <summary>The charging round the next load of <paramref name="material"/> belongs to. The round count advances on
  /// the first fuel charged after burden; fuel after fuel and burden after burden stay in the round in hand. Saved.</summary>
  /// <param name="material">Item code of the load about to be laid.</param>
  public int RoundFor(string? material) => Shaft.RoundFor(material);

  /// <summary>The temperature freshly-charged material enters a column at: world ambient, rounded to the nearest 5 C.</summary>
  public float ChargeTemperature => MathF.Round(_ambientTemp / 5f) * 5f;

  /// <summary>
  /// Makes the world match the columns: places and removes <c>iiex:furnace-chargepile</c> so each column
  /// stands exactly <see cref="ChargeColumn.BlocksTall"/> blocks high from its own floor. Idempotent.
  /// </summary>
  public void SyncChargeBlocks() {
    if (!ShaftHoldsLayeredCharge || Api?.World is not { } world)
      return;

    // Null when the block is not registered.
    Block? pile = world.GetBlock(BlockChargePile.PileCode);
    if (pile == null)
      return;

    foreach (var (key, column) in ShaftColumns) {
      // Bottom-up, from the shared list ChargeColumnAt also indexes.
      IReadOnlyList<Vec3i> local = Shaft.CellsOf(key.X, key.Z);
      if (local.Count == 0)
        continue;

      int want = ChargeColumn.BlocksTall(
        column.TotalUnits,
        ChargeUnitsPerBlock
      );

      bool touched = false;
      // The piles standing when this call is done; collected during the walk.
      var standingPiles = new List<BlockPos>();
      for (int i = 0; i < local.Count; i++) {
        BlockPos pos = GlobalOf(local[i]);
        Block? standing = world.BlockAccessor.GetBlock(pos);
        bool has = standing?.BlockId == pile.BlockId;

        if (i < want && !has) {
          // Never write over a block that is neither air nor this furnace's own pile.
          if (standing != null && standing.BlockId != 0)
            continue;
          world.BlockAccessor.SetBlock(pile.BlockId, pos);
          standingPiles.Add(pos);
          touched = true;
        } else if (i >= want && has) {
          world.BlockAccessor.SetBlock(0, pos);
          touched = true;
        } else if (has)
          standingPiles.Add(pos);
      }

      // Redraw the whole column when anything about it moved, not only the cells written.
      if (!touched && !ColumnContentsMayHaveMoved)
        continue;
      if (FastForward.Replaying) {
        _columnRedrawDeferred = true;
        continue;
      }
      foreach (BlockPos pos in standingPiles)
        if (
          world.BlockAccessor.GetBlockEntity(pos)
          is BlockEntityChargePile pileBe
        )
          pileBe.OnColumnChanged();
    }
  }

  private bool _columnRedrawDeferred;
  private HearthPool? _poolRedrawDeferred;

  /// <summary>Runs the pile and pool redraws a replay put off, once. Called at the top of each live tick; nothing
  /// while a replay is stepping.</summary>
  protected void FlushReplayRedraw() {
    if (FastForward.Replaying)
      return;
    if (_columnRedrawDeferred) {
      _columnRedrawDeferred = false;
      SyncChargeBlocks();
    }
    if (_poolRedrawDeferred is { } pool) {
      _poolRedrawDeferred = null;
      SyncPoolBlocks(pool);
    }
  }

  /// <summary>Whether <see cref="SyncChargeBlocks"/> should redraw columns whose height did not change. True by default.</summary>
  protected virtual bool ColumnContentsMayHaveMoved => true;

  #endregion

  #region Charge family gate

  // A furnace burns one burden family. Wrong-family charge still burns but is never rendered as molten metal.
  // No per-family accept list: a furnace declares what it charges via IsChargeItem / IsChargeCode.

  /// <summary>Item-level charge identity, family-blind: anything the shaft counts as chargeable at all.</summary>
  public virtual bool IsChargeItem(ItemStack? stack) =>
    Structures.BeddingFloor.Burden.Is(stack);

  /// <summary><see cref="IsChargeItem"/> asked of a material code rather than a stack.</summary>
  public virtual bool IsChargeCode(string? material) =>
    Structures.BeddingFloor.Burden.IsCode(material);

  // Parsed once: the shaft asks for a band's code many times a tick.
  private static readonly ConcurrentDictionary<string, AssetLocation> _codes =
    new();

  private static AssetLocation CodeOf(string material) =>
    _codes.GetOrAdd(material, static m => new AssetLocation(m));

  /// <summary>Whether <paramref name="material"/> is a carbon reductant: coke or charcoal, the <c>fuel</c> material role.</summary>
  public static bool IsFuelCode(string? material) =>
    !string.IsNullOrEmpty(material)
    && MaterialRoleRegistry.IsRole(Roles.Fuel, CodeOf(material));

  /// <summary>Whether a stack is a carbon reductant: <see cref="IsFuelCode"/> asked of an item.</summary>
  public static bool IsFuelStack(ItemStack? stack) =>
    MaterialRoleRegistry.IsRole(Roles.Fuel, stack);

  /// <summary>How much carbon one fuel item of <paramref name="material"/> carries, in coke units.</summary>
  /// <returns>0 for a non-fuel.</returns>
  public static float CarbonPerItem(string? material) {
    if (!IsFuelCode(material))
      return 0f;
    float reference = Math.Max(0.01f, IiexValues.BfFuelCarbonReference);
    return MaterialRoleRegistry.ValueOf(Roles.Fuel, CodeOf(material!))
      / reference;
  }

  /// <summary>Mass in kg of one item of the fuel in a firebox bed.</summary>
  /// <param name="code">The fuel's item code, as the bed holds it.</param>
  /// <returns>The item's own <see cref="FuelBedData.Kg"/>; else the coke or coal mass for an item that burns as those; else the charcoal mass, the lightest, as for null.</returns>
  public static float FuelItemMassKg(string? code) {
    FuelBedData? data = FuelBedRegistry.For(code);
    return data?.Kg
      ?? data?.As switch {
        FuelKind.Coke => IiexValues.FuelItemMassCokeKg,
        FuelKind.Bituminous or FuelKind.Anthracite =>
          IiexValues.FuelItemMassCoalKg,
        _ => IiexValues.FuelItemMassCharcoalKg,
      };
  }

  /// <summary>How much carbon one charge unit of <paramref name="material"/> carries, in coke units: <see cref="CarbonPerItem"/> over the units a fuel item takes in a column.</summary>
  /// <returns>0 for a non-fuel.</returns>
  public static float CarbonPerUnit(string? material) =>
    CarbonPerItem(material)
    / Math.Max(
      1f,
      IiexValues.ChargeItemsPerBand
        * ChargeColumn.BandsPerBlock
        / (float)ChargeColumn.FuelItemsPerBlock
    );

  /// <summary>True while unrecognised charge is blocking the melt-to-molten conversion.</summary>
  protected bool ConversionBlocked => _cachedRejectedCount > 0;

  #endregion

  #region Abstract method implementations

  /// <summary>Reads the structure angle off the block's <c>side</c> variant. No stored yaw, no offset.</summary>
  protected override void UpdateStructureRotation() {
    if (Block == null)
      return;

    SetStructureAngle(ExOrientation.AngleFromSide(Block.Variant["side"]));
  }

  protected override void OnStructureCompleted() => ScanForOutlets();

  protected override void OnReadWhileStanding() {
    if (StructureComplete)
      ScanForOutlets();
  }

  /// <summary>Losing the walls does not put the fire out. See <see cref="CanRunProduction"/> for the other half.</summary>
  protected override void OnStructureLost() { }

  protected override string GetIncompleteMessage(int missingCount) =>
    Lang.Get("iiex:bf-error-incomplete", missingCount);

  protected override string GetCompleteMessage() =>
    Lang.Get("iiex:bf-error-complete");

  #endregion

  #region Initialization

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    CacheAttributes();
    if (api.Side == EnumAppSide.Server && StructureComplete)
      ScanForOutlets();
    if (api.Side != EnumAppSide.Client)
      return;
    _fireLoopTickId = RegisterGameTickListener(
      _ => _fireLoop.Update(Api, ShaftCentrePos, IsLit),
      FireLoopTickMs
    );
    RegisterDelayedCallback(_ => TellParts(), TellPartsMs);
  }

  // Delay, in milliseconds, after the client loads the furnace before the parts in its cells read it.
  private const int TellPartsMs = 500;

  // A part loaded before its furnace found none, and nothing else has it look again until the furnace syncs.
  private void TellParts() {
    foreach (BlockPos pos in ChargeableCells)
      if (
        Api.World.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityFurnacePart part
      )
        part.OnFurnaceLoaded();
  }

  /// <summary>Whether the fire is going: the state is Firing or Melting.</summary>
  protected bool IsLit =>
    State == FurnaceState.Firing || State == FurnaceState.Melting;

  /// <summary>Re-reads the tunables into the cached fields. Called at init and at the top of each production tick.</summary>
  protected virtual void CacheAttributes() {
    _ironMeltingPoint = MeltingPoint;
    _maxFuelBurnHours = MaxFuelBurnHours;
    _meltStartDelayHours = MeltStartDelayHours;
    _meltIntervalHours = MeltIntervalHours;
    _starvationSupplyFrac = IiexValues.BfStarvationSupplyFrac;
    _body.ReadAmbient(this, IiexValues.BfAmbientFallbackTemp);
  }

  #endregion

  #region Tick

  /// <summary>A burning furnace ticks even with its walls gone; an idle incomplete one does not.</summary>
  protected override bool CanRunProduction => TicksOut;

  /// <summary>Whether the production tick has anything to do: a standing structure, a lit furnace, or an out chamber still over ambient.</summary>
  private bool TicksOut =>
    StructureComplete
    || State != FurnaceState.Idle
    || _internalTemp > _ambientTemp + 1f;

  /// <summary>The furnace keeps its production listener when the walls come out. See <see cref="CanRunProduction"/>.</summary>
  protected override bool StopsProductionOnStructureLost => false;

  /// <summary>A furnace reloaded warm or lit with its walls gone still ticks, so it keeps cooling.</summary>
  protected override bool AutoStartProduction => TicksOut;

  private MultiblockStructure? _columnsOf;
  private BlockPos[] _layoutColumns = [];

  /// <summary>Whether a chunk column the layout reaches into is out of the loaded world. The furnace then stands
  /// as in an unloaded chunk, and catches up as after a load once the column is back.</summary>
  public bool IsPartlyUnloaded {
    get {
      EnsureStructureLoaded();
      if (!ReferenceEquals(_columnsOf, _structure)) {
        _columnsOf = _structure;
        _layoutColumns =
        [
          .. (_structure?.TransformedOffsets ?? [])
            .Select(o => Pos.AddCopy(o.X, 0, o.Z))
            .DistinctBy(p =>
              (p.X / GlobalConstants.ChunkSize, p.Z / GlobalConstants.ChunkSize)
            ),
        ];
      }
      foreach (BlockPos at in _layoutColumns)
        if (Api.World.BlockAccessor.GetChunkAtBlockPos(at) == null)
          return true;
      return false;
    }
  }

  /// <inheritdoc/>
  protected override bool StandsStill => IsPartlyUnloaded;

  private AirPort? _air;

  /// <inheritdoc/>
  protected override void OnIdleProductionTick(float dt) {
    base.OnIdleProductionTick(dt);
    BurnStandingPlayers();
  }

  /// <summary>Whether a player whose feet are in <paramref name="cell"/> stands over this furnace's open top and takes
  /// its flame. False on every furnace but a lit shaft.</summary>
  /// <param name="cell">World cell of the player's feet.</param>
  protected virtual bool IsFlameCell(BlockPos cell) => false;

  /// <summary>Burns each survival player standing on a charge pile whose hottest band is at or over
  /// <see cref="IiexValues.CokeOvenLightC"/>, or over the top of a lit furnace. A cell with no pile standing in it, and a
  /// column of cold stock, burn nothing. Server only; nothing while a replay steps.</summary>
  private void BurnStandingPlayers() {
    if (Api?.Side != EnumAppSide.Server || FastForward.Replaying)
      return;
    foreach (IPlayer player in Api.World.AllOnlinePlayers) {
      if (
        player.Entity is not { Alive: true } entity
        || player.WorldData?.CurrentGameMode
          is EnumGameMode.Creative
            or EnumGameMode.Spectator
      )
        continue;
      Vec3d at = entity.Pos.XYZ;
      var feet = new BlockPos(
        (int)Math.Floor(at.X),
        (int)Math.Floor(at.Y),
        (int)Math.Floor(at.Z),
        entity.Pos.Dimension
      );
      BlockPos under = feet.AddCopy(
        0,
        (int)Math.Floor(at.Y - 0.05) - feet.Y,
        0
      );
      if (StandsOnHotPile(under) || IsFlameCell(feet))
        FurnaceBurn.Apply(Api.World, entity, under);
    }
  }

  private bool StandsOnHotPile(BlockPos cell) {
    if (
      Api!.World.BlockAccessor.GetBlockEntity(cell) is not BlockEntityChargePile
      || ChargeColumnAt(cell, out int blockIndex) is not { } column
    )
      return false;
    int perBlock = ChargeUnitsPerBlock;
    return column.PeakTemperature(blockIndex * perBlock, perBlock)
      >= IiexValues.CokeOvenLightC;
  }

  protected override void OnProductionTick(float dt) {
    FlushReplayRedraw();
    BurnStandingPlayers();
    if (!TicksOut)
      return;

    // Re-read the tunables each tick so a live config change takes effect immediately.
    CacheAttributes();

    // The span the stored-state clocks advance by: this call's game hours, or the real seconds on a branch that keeps real ticks.
    float span = PacedByGameTime ? (float)TickGameHours : dt;

    bool dirty = false;
    string? drawnBefore = DrawnKey;

    bool failedAny = false;
    if (State != FurnaceState.Idle) {
      foreach (var pos in _gasOutlets) {
        if (Api.World.BlockAccessor.GetBlockEntity(pos) is IPipeNode outlet) {
          if (
            !outlet.TryProduce(
              ExhaustVolumePerTick,
              ExhaustTemperature,
              "Exhaust"
            )
          )
            failedAny = true;
        } else {
          ScanForOutlets();
        }
      }
    }

    if (IsChoked != failedAny) {
      IsChoked = failedAny;
      dirty = true;
    }

    // One scan of the charge per tick; the reads and writes below reuse this handle.
    object chargeHandle = CollectCharge();
    int mixCount = ReadChargeMix(
      chargeHandle,
      out bool isFull,
      out BurdenMix mix,
      out int rejectedCount
    );
    if (
      _cachedMixCount != mixCount
      || _cachedIsFull != isFull
      || _cachedRejectedCount != rejectedCount
    )
      dirty = true;
    _cachedMixCount = mixCount;
    _cachedIsFull = isFull;
    _cachedRejectedCount = rejectedCount;
    _chargeMix = mix;

    bool tuyeresReceiveExhaust = false;
    float blastTemp = _ambientTemp;

    // Air is a consumed reagent, drawn from the tuyere network. A standing furnace passes its blast lit or not; an unlit one burns none of it.
    float k =
      State == FurnaceState.Idle && !StructureComplete
        ? 0f
        : BlastDemandK(chargeHandle);
    float needLps =
      State == FurnaceState.Idle ? 0f : BlastNeedLps(chargeHandle);
    int tuyereCount = Math.Max(1, _tuyeres.Count);
    _air ??= new AirPort(this);
    _air.Read(this.NetworkSystem(), _tuyeres, k, _ambientTemp);
    foreach (var pos in _tuyeres) {
      var tuyere = this.BlockEntityAt<BlockEntity>(pos) as IPipeNode;
      if (State == FurnaceState.Idle)
        continue;
      if (tuyere == null) {
        if (this.NetworkSystem()?.GetNetworkAt(pos) is PipeNetwork member) {
          if (member.State?.MediumType == "Exhaust")
            tuyeresReceiveExhaust = true;
        } else {
          ScanForOutlets();
        }
      } else {
        if (tuyere is BlockEntityPipe pipe) {
          if (pipe.Medium == "Exhaust")
            tuyeresReceiveExhaust = true;
        } else {
          // A non-pipe intake node carries no pressure to read, so it is drawn on at the need.
          tuyere.TryConsume(needLps / tuyereCount * dt);
        }
      }
    }
    AirTaken air = _air.Draw(k, tuyereCount, dt);
    float blastSupplied = air.Litres;
    int tuyeresFed = air.CellsFed;
    if (tuyeresFed > 0)
      blastTemp = Math.Max(blastTemp, air.Temperature);

    CoupleOutputs();

    float blastFlowLps = dt > 0f ? blastSupplied / dt : 0f;
    BlastFlowLps =
      State == FurnaceState.Idle || !StructureComplete ? 0f : blastFlowLps;
    float blastMeanHours = PacedByGameTime
      ? span
      : span / GameTime.MachineSecondsPerHour;
    BlastMeanLps +=
      (BlastFlowLps - BlastMeanLps) * (1f - MathF.Exp(-blastMeanHours));
    float fedRatio = tuyeresFed > 0 ? tuyereCount / (float)tuyeresFed : 1f;
    BlastPressureKPa = BlastOperatingPoint.PressureKPa(
      k * fedRatio * fedRatio,
      blastFlowLps / 1000f
    );
    float blastSupplyFrac =
      needLps > 0f ? GameMath.Clamp(blastFlowLps / needLps, 0f, 1f) : 0f;

    // A breach is open to the air: the furnace runs on natural draught however good the blast main is.
    if (!StructureComplete)
      blastSupplyFrac = 0f;

    bool isLiquidCapacityReached = LiquidCapacityReached;

    // A lit furnace that needs blast is starving when the air arriving falls under the floor.
    bool airStarved =
      State != FurnaceState.Idle
      && RequiresBlast
      && blastSupplyFrac < _starvationSupplyFrac;
    if (_airStarved != airStarved) {
      _airStarved = airStarved;
      dirty = true;
    }
    bool blastPassing = blastSupplied > 0f;
    if (_blastPassing != blastPassing) {
      _blastPassing = blastPassing;
      dirty = true;
    }
    if (Math.Abs(_lastBlastSupplyFrac - blastSupplyFrac) > 0.01f) {
      _lastBlastSupplyFrac = blastSupplyFrac;
      dirty = true;
    }

    // A branch that derives its state has no ignition event, no extinguish countdown and no timers.
    if (DerivesState) {
      if (TryLight(chargeHandle)) {
        _internalTemp = System.Math.Max(_internalTemp, IgnitionTemp);
        dirty = true;
      }
      FurnaceState derived = DeriveState(chargeHandle);
      if (derived != State) {
        if (derived == FurnaceState.Idle)
          Shutdown(); // residue and sounds only; Shutdown does not set a state
        else if (State == FurnaceState.Idle)
          ExSounds.Play(Api, ShaftCentrePos, ExSounds.Ignite, 1f, 32f);
        _state = derived;
        dirty = true;
      }
    } else if (
        State == FurnaceState.Idle
        && StructureComplete
        && _cachedIsFull
        && !IsChoked
      ) {
      if (TryIgniteCharge(chargeHandle)) {
        Ignite();
        dirty = true;
      }
    }

    if (State != FurnaceState.Idle && !DerivesState) {
      int disruptionCount = 0;
      if (mixCount < DisruptionMixFloor)
        disruptionCount++;
      if (tuyeresReceiveExhaust)
        disruptionCount++;
      if (IsChoked)
        disruptionCount++;
      if (isLiquidCapacityReached)
        disruptionCount++;
      // Air starvation is one more disruption, counted through the same _extinguishHours counter.
      if (airStarved)
        disruptionCount++;

      if (disruptionCount > 0) {
        _extinguishHours += span;
        dirty = true;

        float extinguishThreshold =
          disruptionCount >= 2
            ? ExtinguishGraceSevereHours
            : ExtinguishGraceHours;

        if (_extinguishHours >= extinguishThreshold) {
          Extinguish();
          return;
        }
      } else {
        if (_extinguishHours != 0)
          dirty = true;
        _extinguishHours = 0;
      }
    }

    if (State == FurnaceState.Idle) {
      _lastTickFuelFrac = -1f;
      dirty |= SetBurnFrac(0f);
    }

    if (State == FurnaceState.Firing || State == FurnaceState.Melting) {
      // The furnace has no maximum temperature. CombustionMix, not _chargeMix: on a shaft they differ.
      _lastHeatBalance = BurdenFlux.Chill(
        ComputeHeatBalance(
          CombustionMix(chargeHandle, _chargeMix),
          blastSupplyFrac,
          blastTemp,
          mixCount
        ),
        FluxHeatLoss(meltingZone: true),
        _ambientTemp
      );

      _lastTickFuelFrac = _lastHeatBalance.FuelFrac;

      float oldTemp = _internalTemp;
      ApplyProcessTemperature(_lastHeatBalance.TProcess, span);
      if (Math.Abs(_internalTemp - oldTemp) > 0.1f)
        dirty = true;

      // The burn reads the new flame, so the melt reads it too. Going out waits for the next tick.
      if (DerivesState) {
        FurnaceState now = DeriveState(chargeHandle);
        if (now != FurnaceState.Idle && now != State) {
          _state = now;
          dirty = true;
        }
      }

      // After the temperature: the gas leaves the raceway at it.
      CirculateGas(chargeHandle, dt);
      dirty |= SetBurnFrac(BurnFraction(chargeHandle, dt));
      SpendFuel(chargeHandle, span);

      if (State == FurnaceState.Firing && !DerivesState) {
        _fuelBurnHours += span;
        if (_fuelBurnHours >= _maxFuelBurnHours) {
          Extinguish();
          return;
        }

        if (AtMeltingTemperature(chargeHandle)) {
          _hoursAboveMelting += span;
          dirty = true;
          // Rejected charge blocks the conversion: the furnace holds at heat but never crosses into Melting.
          if (_hoursAboveMelting >= _meltStartDelayHours && !ConversionBlocked) {
            TransitionToMelting();
            return;
          }
        } else {
          if (_hoursAboveMelting != 0)
            dirty = true;
          _hoursAboveMelting = 0;
        }
      } else if (State == FurnaceState.Melting) {
        // The cold-soak reversal is stored-state machinery: a derived branch reads Firing again by itself,
        // with nothing to reset.
        if (!DerivesState && !AtMeltingTemperature(chargeHandle)) {
          _belowMeltingHours += span;
          dirty = true;
          if (_belowMeltingHours >= BelowMeltingResetHours) {
            _state = FurnaceState.Firing;
            _hoursAboveMelting = 0;
            _belowMeltingHours = 0;
            _fuelBurnHours = 0;
            dirty = true;
          }
        } else {
          if (_belowMeltingHours != 0)
            dirty = true;
          _belowMeltingHours = 0;

          // ConversionBlocked also guards the melt cycle: new metal stops rendering while existing molten drains.
          if (!isLiquidCapacityReached && !ConversionBlocked) {
            if (MeltsPerTick) {
              // No cycle length: the raceway renders whatever descended past it this second, band by band.
              SmeltCycle(chargeHandle, dt);
              dirty = true;
            } else if (RunMeltCycles(chargeHandle, span))
              dirty = true;
          }

          DrainProducts(ref dirty);
        }
      }
    }

    // An out furnace leaves the chamber hot: it falls toward ambient and the work reads it.
    if (State == FurnaceState.Idle && _internalTemp > _ambientTemp) {
      float hours = PacedByGameTime
        ? span
        : span / GameTime.MachineSecondsPerHour;
      _internalTemp = OutTemperature(hours);
      dirty = true;
      if (WorksWhileOut) {
        if (_internalTemp >= _ironMeltingPoint && !ConversionBlocked) {
          WorkingOut = true;
          try {
            RunMeltCycles(chargeHandle, hours);
          } finally {
            WorkingOut = false;
          }
        } else
          _meltHours = 0;
      }
      CoolingTick(chargeHandle, hours);
    }

    if (dirty)
      MarkDirty(DrawnKey is not { } drawn || drawn != drawnBefore);
  }

  /// <summary>A key that changes exactly when the furnace's mesh changes, or null where the furnace does not
  /// track it. A tick that changes state but not this key syncs the block entity without a redraw
  /// packet; with null every changed tick redraws.</summary>
  protected virtual string? DrawnKey => null;

  #endregion

  #region Heat balance

  /// <summary>Accrues <paramref name="span"/> game hours on the melt clock and runs the whole cycles it has paid for.</summary>
  /// <returns>Whether any cycle ran.</returns>
  private bool RunMeltCycles(object chargeHandle, float span) {
    _meltHours += span;
    // Melt rate scales with how far past the melt line the blast runs.
    float period = Math.Max(
      MinMeltPeriodHours,
      _meltIntervalHours / MeltSpeedFactor()
    );
    int cycles = Math.Min((int)(_meltHours / period), MaxMeltCyclesPerCall);
    if (cycles == 0)
      return false;
    _meltHours -= cycles * period;
    for (int i = 0; i < cycles; i++)
      SmeltCycle(chargeHandle, period);
    return true;
  }

  /// <summary>Share, 0 to 1, of the standing natural draught's air factor that the fire burns by.</summary>
  protected virtual float FireShare => 1f;

  /// <summary>The furnace's dynamic heat balance: <c>T_process = T_in - T_loss</c>, floored at ambient.</summary>
  protected HeatBalance ComputeHeatBalance(
    BurdenMix charge,
    float blastSupplyFrac,
    float blastTemp,
    int mixCount
  ) =>
    ComputeHeatBalanceAt(
      charge,
      blastSupplyFrac,
      blastTemp,
      mixCount,
      NaturalDraughtAt(_internalTemp, StackHeightMetres, DamperOpen, Venting)
        * FireShare
    );

  /// <summary>The same balance at a stated natural draught rather than the one standing now.</summary>
  protected HeatBalance ComputeHeatBalanceAt(
    BurdenMix charge,
    float blastSupplyFrac,
    float blastTemp,
    int mixCount,
    float natural
  ) =>
    HeatBalanceWithDoor(
      charge,
      blastSupplyFrac,
      blastTemp,
      mixCount,
      natural,
      OpenDoorTopLoss
    );

  /// <summary>As <see cref="ComputeHeatBalanceAt"/> at a stated <see cref="OpenDoorTopLoss"/>, for a caller that
  /// takes many balances while the door stands still.</summary>
  protected HeatBalance HeatBalanceWithDoor(
    BurdenMix charge,
    float blastSupplyFrac,
    float blastTemp,
    int mixCount,
    float natural,
    float doorTopLoss
  ) {
    bool lit = LitFuelReadHolds && State != FurnaceState.Idle;
    float fuelFrac =
      charge.HasContent ? charge.FuelFrac
      : lit ? 0f
      : IiexValues.BfDefaultFuelFrac;
    if (lit && blastSupplyFrac <= 0f && _lastTickFuelFrac >= 0f)
      fuelFrac = Math.Min(fuelFrac, _lastTickFuelFrac);

    float reference = Math.Max(0.0001f, ReferenceFuelFrac);
    float fuelFactor = GameMath.Clamp(
      1f + IiexValues.BfCokeSensitivity * (fuelFrac - reference) / reference,
      IiexValues.BfMinFuelFactor,
      IiexValues.BfMaxFuelFactor
    );

    float airFactor =
      natural + (1f - natural) * GameMath.Clamp(blastSupplyFrac, 0f, 1f);

    float preheatGain =
      IiexValues.BfPreheatCoefficient * Math.Max(0f, blastTemp - _ambientTemp);

    float tIn =
      IiexValues.BfCombustionBaseTemp
      + IiexValues.BfCombustionCokeGain
        * fuelFactor
        * CombustionAirFactor(airFactor, blastSupplyFrac)
      + preheatGain;

    int requiredMix = Math.Max(1, ChargeCapacityUnits);
    float chargeLoss = ChargeLossAt(
      GameMath.Clamp((float)mixCount / requiredMix, 0f, 1f)
    );
    float ambientLoss =
      IiexValues.BfAmbientLossPerDegree
      * Math.Max(0f, IiexValues.BfAmbientReferenceTemp - _ambientTemp);
    float transferLoss = TransferLoss;

    float tLoss =
      RadiationLoss(blastSupplyFrac, natural)
      + chargeLoss
      + ambientLoss
      + transferLoss
      + doorTopLoss;

    // The floor at ambient and the record shape belong to the exlib helper.
    return HeatBalance.Compute(
      tIn,
      tLoss,
      _ambientTemp,
      fuelFrac,
      fuelFactor,
      airFactor,
      blastSupplyFrac > 0f,
      blastTemp,
      preheatGain,
      chargeLoss,
      ambientLoss,
      transferLoss
    );
  }

  /// <summary>Melt-cycle speed as a multiple of the nominal rate, from how far above the melt line the hearth runs.</summary>
  protected float MeltSpeedFactor() => MeltSpeedFactorAt(_internalTemp);

  /// <summary>The melt-cycle speed a hearth at <paramref name="temp"/> degrees C would run at.</summary>
  protected float MeltSpeedFactorAt(float temp) =>
    Math.Max(
      0.01f, // a retuned floor of 0 would divide the melt interval into infinity
      GameMath.Clamp(
        1f
          + IiexValues.BfMeltMarginGain
            * (temp - _ironMeltingPoint)
            / Math.Max(1f, IiexValues.BfMeltMarginReference),
        IiexValues.BfMeltSpeedMin,
        IiexValues.BfMeltSpeedMax
      )
    );

  #endregion

  #region State transitions

  /// <summary>Catches the charge: the state goes to Firing on a fresh fuel clock, the chamber is raised to <see cref="IgnitionTemp"/> when cooler and a hotter one is left as it stands, and the ignition sounds.</summary>
  protected void Ignite() {
    _state = FurnaceState.Firing;
    _fuelBurnHours = 0;
    _body.Raise(IgnitionTemp);
    MarkDirty(true);
    ExSounds.Play(Api, ShaftCentrePos, ExSounds.Ignite, 1f, 32f);
  }

  private void TransitionToMelting() {
    _state = FurnaceState.Melting;
    _meltHours = 0;
    _fuelBurnHours = 0;
    MarkDirty(true);
  }

  /// <summary>Puts the fire out: the sound, the residue, and the counters back to zero.</summary>
  protected void Extinguish() {
    _state = FurnaceState.Idle;
    Shutdown();
  }

  /// <summary>Everything going out does, minus setting the state: the sound, the residue and the counters. The chamber keeps its heat.</summary>
  private void Shutdown() {
    ExSounds.Play(Api, ShaftCentrePos, ExSounds.Extinguish, 1f, 32f);

    // A dead furnace is off, not starving.
    _airStarved = false;

    ExtinguishResidue();

    _hoursAboveMelting = 0;
    _meltHours = 0;
    _extinguishHours = 0;
    _belowMeltingHours = 0;
    _fuelBurnHours = 0;

    MarkDirty(true);
  }

  #endregion

  #region Furnace-specific hooks

  /// <summary>Re-reads the gas-outlet and tuyere world cells for the current rotation off the layout's role marks.</summary>
  protected virtual void ScanForOutlets() {
    _gasOutlets = CellsWithRole(FurnaceCellRoles.GasOutlet);
    _tuyeres = CellsWithRole(FurnaceCellRoles.Tuyere);
  }

  /// <summary>Walks the charge once and returns an opaque handle the other charge hooks consume.</summary>
  protected abstract object CollectCharge();

  /// <summary>Reads the charge in one walk of the shaft: total count, fullness, summed composition and rejected count.</summary>
  protected abstract int ReadChargeMix(
    object chargeHandle,
    out bool isFull,
    out BurdenMix mix,
    out int rejectedCount
  );

  /// <summary>Returns whether the charge is fully lit (all piles burning), igniting it as needed.</summary>
  protected abstract bool TryIgniteCharge(object chargeHandle);

  /// <summary>Consumes from the charge and accumulates molten product for <paramref name="dt"/> of melting: the cycle's game hours on a cadenced furnace, the tick's real seconds where <see cref="MeltsPerTick"/>.</summary>
  protected abstract void SmeltCycle(object chargeHandle, float dt);

  /// <summary>Whether melting is evaluated every tick rather than on a fixed cycle. False by default.</summary>
  protected virtual bool MeltsPerTick => false;

  /// <summary>Whether any molten product pool has reached its capacity. False for a furnace that pools
  /// nothing - it can never be backed up by its own output.</summary>
  protected virtual bool LiquidCapacityReached => false;

  /// <summary>Drains the molten products into their taps; sets <paramref name="dirty"/> when state changed.
  /// A no-op on a furnace with no pool and no taps.</summary>
  protected virtual void DrainProducts(ref bool dirty) { }

  /// <summary>Reads the taps, the canals under their spouts and the hearth cells every tick, idle or not, so the furnace shares a fast-forward group with the run its products take.</summary>
  protected virtual void CoupleOutputs() { }

  #endregion

  #region Extinguish residue

  // A dead furnace's burden is left as spent, salvageable charge.

  /// <summary>The window block drawn in each pool cell - pig iron for a blast furnace, cast iron for a cupola.
  /// Null on a furnace that melts nothing.</summary>
  protected virtual AssetLocation? SolidProductBlock => null;

  /// <summary>Residue behaviour shared by every furnace: the remaining burden is burned out by height, not destroyed.</summary>
  protected virtual void ExtinguishResidue() {
    BurnOutCharge();
  }

  /// <summary>Lights this furnace from a flame held into the tap at <paramref name="tapPos"/>. False on every furnace but a shaft.</summary>
  /// <returns>Whether the flame took.</returns>
  public virtual bool TryLightFromTap(BlockPos tapPos) => false;

  /// <summary>
  /// Makes the world match <paramref name="pool"/>: a <see cref="SolidProductBlock"/> window in every pool cell
  /// that is air or a charge pile while the pool holds anything (the column keeps a pile's units), none when it
  /// is empty, and every standing window redrawn. Any other block is skipped. Idempotent; a no-op off the server.
  /// </summary>
  /// <param name="pool">The pool the windows draw.</param>
  protected void SyncPoolBlocks(HearthPool pool) {
    if (
      Api?.Side != EnumAppSide.Server
      || SolidProductBlock is not { } windowCode
      || Api.World.GetBlock(windowCode) is not { } window
    )
      return;

    bool wanted = !pool.IsEmpty;
    bool removed = false;
    Block? pile = Api.World.GetBlock(BlockChargePile.PileCode);
    foreach (BlockPos pos in PoolCells) {
      int standingId = Api.World.BlockAccessor.GetBlock(pos).Id;
      bool standing = standingId == window.BlockId;
      if (standing && !wanted) {
        Api.World.BlockAccessor.SetBlock(0, pos);
        removed = true;
        continue;
      }
      if (
        !standing
        && wanted
        && (standingId == 0 || (pile != null && standingId == pile.BlockId))
      ) {
        Api.World.BlockAccessor.SetBlock(window.BlockId, pos);
        standing = true;
      }
      if (
        standing
        && Api.World.BlockAccessor.GetBlockEntity(pos)
          is BlockEntityHearthMetal hearth
      ) {
        if (FastForward.Replaying)
          _poolRedrawDeferred = pool;
        else
          hearth.OnPoolChanged();
      }
    }
    if (removed)
      SyncChargeBlocks();
  }

  /// <summary>Rewrites the remaining charge in place as spent charge instead of destroying it.</summary>
  protected abstract void BurnOutCharge();

  #endregion

  #region Block lifecycle

  /// <summary>Drops every column's charge as whole items and bits at that column's cells, split at stack size, and
  /// empties the columns. Does nothing off the server or for a creative player.</summary>
  /// <param name="byPlayer">Who broke the furnace; null for an explosion.</param>
  protected void DropCharge(IPlayer? byPlayer) {
    if (
      Api?.Side != EnumAppSide.Server
      || Api.World is not { } world
      || byPlayer?.WorldData.CurrentGameMode == EnumGameMode.Creative
    )
      return;

    foreach (var ((x, z), column) in ShaftColumns) {
      IReadOnlyList<Vec3i> cells = Shaft.CellsOf(x, z);
      int perBlock = Math.Max(1, ChargeUnitsPerBlock);
      foreach (
        var (stack, offset) in BlockEntityChargePile.WholeItems(
          world,
          this,
          column.Take(column.TotalUnits)
        )
      ) {
        Vec3i cell = cells[Math.Min(offset / perBlock, cells.Count - 1)];
        Vec3d at = GlobalOf(cell).ToVec3d().Add(0.5, 0.5, 0.5);
        for (int left = stack.StackSize; left > 0;) {
          int part = Math.Min(
            left,
            Math.Max(1, stack.Collectible.MaxStackSize)
          );
          ItemStack drop = stack.Clone();
          drop.StackSize = part;
          world.SpawnItemEntity(drop, at);
          left -= part;
        }
      }
    }
    SyncChargeBlocks();
  }

  /// <summary>Puts a running furnace out and clears its pool windows before the block goes. Removal-only: a chunk unload leaves it lit.</summary>
  public override void OnBlockRemoved() {
    if (Api?.Side == EnumAppSide.Server && State != FurnaceState.Idle)
      Extinguish();
    ClearPoolBlocks();
    ClearPiles();
    DisposeFireLoop();
    base.OnBlockRemoved();
  }

  /// <summary>Removes every <see cref="SolidProductBlock"/> window standing in a pool cell: the pool goes with
  /// its furnace. A no-op off the server.</summary>
  private void ClearPoolBlocks() {
    if (
      Api?.Side != EnumAppSide.Server
      || SolidProductBlock is not { } windowCode
      || Api.World.GetBlock(windowCode) is not { } window
    )
      return;
    foreach (BlockPos pos in PoolCells)
      if (Api.World.BlockAccessor.GetBlock(pos).Id == window.BlockId)
        Api.World.BlockAccessor.SetBlock(0, pos);
  }

  // The charge's piles go with their furnace. A no-op off the server.
  private void ClearPiles() {
    if (
      !ShaftHoldsLayeredCharge
      || Api?.Side != EnumAppSide.Server
      || Api.World.GetBlock(BlockChargePile.PileCode) is not { } pile
    )
      return;
    foreach ((int x, int z) in ShaftColumns.Keys)
      foreach (Vec3i cell in Shaft.CellsOf(x, z)) {
        BlockPos pos = GlobalOf(cell);
        if (Api.World.BlockAccessor.GetBlock(pos).Id == pile.BlockId)
          Api.World.BlockAccessor.SetBlock(0, pos);
      }
  }

  public override void OnBlockUnloaded() {
    DisposeFireLoop();
    base.OnBlockUnloaded();
  }

  private void DisposeFireLoop() {
    if (_fireLoopTickId != 0) {
      UnregisterGameTickListener(_fireLoopTickId);
      _fireLoopTickId = 0;
    }
    _fireLoop.Dispose();
  }

  #endregion

  #region Serialization

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    // An older save holds up to 20 C for a chamber never lit; the first lit tick fills the balance for good.
    if (_lastHeatBalance == default && _internalTemp <= 20f)
      _body.Reset();
    _cachedInfoText = null;
  }

  protected override void DeclareState(ExBlockState state) {
    _body.Declare(state, "internalTemp");
    // Compound entries: each spans several attributes the pair below builds/reads as one unit.
    state.Tree(
      "heatBalance",
      WriteHeatBalance,
      (tree, _) => ReadHeatBalance(tree)
    );
    Shaft.Declare(
      state,
      ColumnTreePrefix,
      "chargeRound",
      "burdenSinceFuel",
      () => $"{Block?.Code} at {Pos}"
    );
  }

  // The whole balance rides the tree: GetBlockInfo runs on the client, which never walks the charge.

  private void ReadHeatBalance(ITreeAttribute tree) {
    _lastHeatBalance = new HeatBalance(
      tree.GetFloat("hbIn"),
      tree.GetFloat("hbLoss"),
      tree.GetFloat("hbProcess", 20f),
      tree.GetFloat("hbFuelFrac"),
      tree.GetFloat("hbFuelFactor"),
      tree.GetFloat("hbAirFactor"),
      tree.GetBool("hbBlastSupplied"),
      tree.GetFloat("hbBlastTemp"),
      tree.GetFloat("hbPreheat"),
      tree.GetFloat("hbChargeLoss"),
      tree.GetFloat("hbAmbientLoss")
    );
    _chargeMix = new BurdenMix(
      tree.GetFloat("chargeIron"),
      tree.GetFloat("chargeFlux"),
      tree.GetFloat("chargeFuel")
    );
  }

  private void WriteHeatBalance(ITreeAttribute tree) {
    HeatBalance hb = _lastHeatBalance;
    tree.SetFloat("hbIn", hb.TIn);
    tree.SetFloat("hbLoss", hb.TLoss);
    tree.SetFloat("hbProcess", hb.TProcess);
    tree.SetFloat("hbFuelFrac", hb.FuelFrac);
    tree.SetFloat("hbFuelFactor", hb.FuelFactor);
    tree.SetFloat("hbAirFactor", hb.AirFactor);
    tree.SetBool("hbBlastSupplied", hb.BlastSupplied);
    tree.SetFloat("hbBlastTemp", hb.BlastTemp);
    tree.SetFloat("hbPreheat", hb.PreheatGain);
    tree.SetFloat("hbChargeLoss", hb.ChargeLoss);
    tree.SetFloat("hbAmbientLoss", hb.AmbientLoss);
    tree.SetFloat("chargeIron", _chargeMix.Iron);
    tree.SetFloat("chargeFlux", _chargeMix.Flux);
    tree.SetFloat("chargeFuel", _chargeMix.Fuel);
  }

  #endregion

  #region Component HUD slices

  // The furnace HUD is spread across its component blocks, each scanning up to this core for its own slice.

  /// <summary>How far a functional component scans to find its core, per axis.</summary>
  public const int ComponentScanHorizontal = 3;
  public const int ComponentScanBelow = 12;
  public const int ComponentScanAbove = 1;

  /// <summary>World cell of the lower (metal) tap for the placed rotation, or null when the drawing has none.</summary>
  public BlockPos? MetalTapPos => SingleCellWithRole(FurnaceCellRoles.MetalTap);

  /// <summary>World cell of the higher (slag) tap for the placed rotation, or <c>null</c> on a furnace
  /// whose drawing has no slag tap. See <see cref="MetalTapPos"/>.</summary>
  public BlockPos? SlagTapPos => SingleCellWithRole(FurnaceCellRoles.SlagTap);

  /// <summary>The one world cell a single-cell role names, or null when the layout does not mark it.</summary>
  private BlockPos? SingleCellWithRole(CellRole role) {
    IReadOnlyList<BlockPos> cells = CellsWithRole(role);
    return cells.Count == 1 ? cells[0] : null;
  }

  /// <summary>The charging tank's slice: burden loaded against the fire threshold, plus the mismatch warning.</summary>
  public void AppendShaftChargeInfo(StringBuilder sb) {
    if (!StructureComplete)
      return;

    // No separate "mix loaded" line: ignition is positional, not quantity-gated.

    // A shaft can read full and still refuse to make metal; name the mismatch beside the count.
    AppendWrongBurdenInfo(sb);

    // The three lines below are the charging readout; all three are derived, none persisted.
    if (!ShaftHoldsLayeredCharge)
      return;
    AppendCourseInfo(sb);
    AppendChargeVerdict(sb);
    sb.AppendLine(
      Lang.Get(
        "iiex:bf-info-shaftfull",
        ShaftChargeUnits,
        ChargeableCells.Count * Math.Max(1, ChargeUnitsPerBlock)
      )
    );
  }

  /// <summary>Branch hook for the chill line: what a hung stockline says about itself. No-op on the core.</summary>
  protected virtual void AppendChillInfo(StringBuilder sb) { }

  /// <summary>The course being laid, as bands: how much of the top block is fuel and how much is burden.</summary>
  public readonly record struct ChargeCourse(
    int FuelBands,
    int BurdenBands,
    int Bands,
    string? FuelMaterial
  );

  /// <summary>The top course of the column the next load lands on: the lowest column, ties on ascending <c>(x, z)</c>.</summary>
  public ChargeCourse TopCourse {
    get {
      ChargeColumn? target = null;
      (int X, int Z) key = default;
      foreach (var ((x, z), column) in ShaftColumns)
        if (
          target == null
          || column.TotalUnits < target.TotalUnits
          || (
            column.TotalUnits == target.TotalUnits
            && (x < key.X || (x == key.X && z < key.Z))
          )
        ) {
          target = column;
          key = (x, z);
        }

      if (target is not { TotalUnits: > 0 })
        return new ChargeCourse(0, 0, ChargeColumn.BandsPerBlock, null);

      int perBlock = Math.Max(1, ChargeUnitsPerBlock);
      int topBlock = Math.Max(
        0,
        ChargeColumn.BlocksTall(target.TotalUnits, perBlock) - 1
      );

      int fuel = 0;
      int burden = 0;
      AssetLocation? fuelCode = null;
      string? fuelMaterial = null;
      bool mixedFuel = false;
      foreach (ChargeBandRun run in target.BandsAt(topBlock, perBlock))
        if (IsFuelCode(run.Material)) {
          fuel += run.Bands;
          // The first fuel run names the course; a later run of a different fuel makes it unnameable.
          var code = new AssetLocation(run.Material);
          if (fuelCode == null)
            (fuelCode, fuelMaterial) = (code, run.Material);
          else if (!fuelCode.Equals(code))
            mixedFuel = true;
        } else
          burden += run.Bands;

      return new ChargeCourse(
        fuel,
        burden,
        ChargeColumn.BandsPerBlock,
        // Compared as AssetLocations rather than strings: a segment stores whatever code was pushed, and
        // `coke` and `game:coke` are the same fuel spelled two ways.
        mixedFuel ? null : fuelMaterial
      );
    }
  }

  private void AppendCourseInfo(StringBuilder sb) {
    ChargeCourse course = TopCourse;
    if (course.FuelBands + course.BurdenBands <= 0)
      return;
    sb.AppendLine(
      Lang.Get(
        CourseInfoKey,
        course.FuelBands,
        CourseFuelName(course),
        course.BurdenBands,
        course.Bands
      )
    );
  }

  /// <summary>The lang key of the top course line: fuel bands, fuel name, charge bands under the fuel, bands a
  /// course.</summary>
  protected virtual string CourseInfoKey => IiexLang.BfInfoCourse;

  /// <summary>What the course line calls its fuel: the item name, "mixed fuel", or "fuel" for none.</summary>
  private string CourseFuelName(in ChargeCourse course) {
    if (course.FuelBands <= 0)
      return Lang.Get(IiexLang.BfInfoCourseFuelnone);
    if (course.FuelMaterial is not { } material)
      return Lang.Get(IiexLang.BfInfoCourseFuelmixed);
    // An unresolvable code falls back to the generic word rather than rendering the raw code.
    return MaterialDisplayName(material)
      ?? Lang.Get(IiexLang.BfInfoCourseFuelnone);
  }

  /// <summary>Display name for a charge material code, or null when nothing resolves. Items first, then blocks.</summary>
  private string? MaterialDisplayName(string material) {
    if (Api?.World is not { } world || string.IsNullOrEmpty(material))
      return null;

    var code = new AssetLocation(material);
    if (world.GetItem(code) is { } item)
      return new ItemStack(item).GetName();
    if (world.GetBlock(code) is { } block)
      return new ItemStack(block).GetName();
    return null;
  }

  /// <summary>Whether this charge will melt, stated as the temperature it settles at against the melt line. Only a shaft furnace melts against a line; a retort core prints nothing.</summary>
  private void AppendChargeVerdict(StringBuilder sb) {
    if (_cachedMixCount <= 0 || this is not BlockEntityShaftFurnace)
      return;

    HeatBalance projected = BurdenFlux.Chill(
      ComputeHeatBalance(_chargeMix, 1f, _ambientTemp, _cachedMixCount),
      FluxHeatLoss(meltingZone: false),
      _ambientTemp
    );
    bool melts = projected.TProcess >= _ironMeltingPoint;
    sb.AppendLine(
      Lang.Get(
        melts ? "iiex:bf-info-chargemelts" : "iiex:bf-info-chargechills",
        (int)projected.TProcess,
        (int)_ironMeltingPoint
      )
    );
  }

  /// <summary>The lower tap's slice: the molten metal pool it drains. No-op on a furnace with no metal
  /// pool; <see cref="Structures.Furnaces.BlockEntityShaftFurnace"/> overrides it.</summary>
  public virtual void AppendMoltenMetalInfo(StringBuilder sb) { }

  /// <summary>The upper tap's slice: the molten slag pool it drains. See <see cref="AppendMoltenMetalInfo"/>.</summary>
  public virtual void AppendMoltenSlagInfo(StringBuilder sb) { }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    dsc.Append(InfoText(TapLookedAt(forPlayer), false));
  }

  /// <summary>The tap the player looks at, for the block info; null on a furnace with no taps or when none is looked at.</summary>
  /// <param name="forPlayer">The player reading the info; null when none is.</param>
  protected virtual FurnaceTapHole? TapLookedAt(IPlayer? forPlayer) => null;

  /// <summary>The furnace's block info as one text, rebuilt at most once a second and whenever the view changes.</summary>
  /// <param name="tap">The tap looked at, or null.</param>
  /// <param name="board">Whether a control board reads it, which adds its lines.</param>
  public string InfoText(FurnaceTapHole? tap, bool board) {
    long now = Api.World.ElapsedMilliseconds;
    if (
      _cachedInfoText is null
      || now - _lastInfoUpdate > 1000
      || _cachedInfoView != (tap, board)
    ) {
      StringBuilder sb = new StringBuilder();
      BuildInfo(sb, tap, board);
      _cachedInfoText = sb.ToString();
      _cachedInfoView = (tap, board);
      _lastInfoUpdate = now;
    }
    return _cachedInfoText;
  }

  /// <summary>Writes the info text of <see cref="InfoText"/>.</summary>
  protected virtual void BuildInfo(
    StringBuilder sb,
    FurnaceTapHole? tap,
    bool board
  ) {
    if (!StructureComplete) {
      sb.AppendLine(Lang.Get("iiex:bf-info-incomplete"));
      if (State != FurnaceState.Idle) {
        sb.AppendLine(Lang.Get("iiex:bf-info-state", Lang.Get(StateLangKey)));
        sb.AppendLine(Lang.Get(LedgerKeys.Temp, FormatTemp(_internalTemp)));
      } else if (_internalTemp > _ambientTemp)
        AppendCoolingInfo(sb);
    } else {
      // The core keeps only the temperature/threshold/heat-contributor ledger and the lit-state lines.
      if (State != FurnaceState.Idle) {
        sb.AppendLine(Lang.Get("iiex:bf-info-state", Lang.Get(StateLangKey)));
        AppendHeatBalanceInfo(sb);

        if (
          State == FurnaceState.Firing
          && _internalTemp >= _ironMeltingPoint
          // Suppressed while blocked: a blocked furnace never crosses into Melting.
          && !ConversionBlocked
        ) {
          if (ShowsMeltProgress) {
            // Progress toward the Melting phase as a percentage, matching the Bessemer converter's readout.
            int pct = (int)
              GameMath.Clamp(
                100f
                  * _hoursAboveMelting
                  / System.Math.Max(0.0001f, _meltStartDelayHours),
                0,
                100
              );
            sb.AppendLine(Lang.Get("iiex:bf-info-meltingin", pct));
          }
          AppendNotMeltingInfo(sb);
        }

        AppendAirInfo(sb);

        // The other stall a lit furnace can suffer, alongside air starvation: a hang from cold burden.
        AppendChillInfo(sb);

        if (_extinguishHours > 0) {
          int remainingSeconds = (int)
            System.Math.Max(
              0.0,
              (ExtinguishGraceHours - _extinguishHours)
                * 3600.0
                / GameSecondsPerRealSecond()
            );
          sb.AppendLine(
            Lang.Get("iiex:bf-info-extinguishingin", remainingSeconds)
          );
        }
      } else {
        if (_internalTemp > _ambientTemp)
          AppendCoolingInfo(sb);
        AppendNotLitInfo(sb);
      }
      AppendWorkInfo(sb);
    }
  }

  /// <summary>The state the block info names; <see cref="State"/> unless a branch folds one into another.</summary>
  protected virtual FurnaceState StateShown => State;

  /// <summary>The lang key of the state the block info names.</summary>
  protected string StateLangKey =>
    "iiex:bf-state-" + StateShown.ToString().ToLowerInvariant();

  /// <summary>The air line of a lit furnace: names the air-starved stall as the cause of the countdown that follows.</summary>
  protected virtual void AppendAirInfo(StringBuilder sb) {
    if (_airStarved)
      sb.AppendLine(Lang.Get(IiexLang.BfInfoAirstarved));
  }

  /// <summary>The line of an out furnace still over ambient: <see cref="CoolingKey"/> with the internal temperature.</summary>
  protected virtual void AppendCoolingInfo(StringBuilder sb) =>
    sb.AppendLine(Lang.Get(CoolingKey, ExMeasure.Temperature(_internalTemp)));

  /// <summary>Game seconds one real second makes at the calendar's current speed; 30 at the default day, and the fallback where the calendar reports none.</summary>
  protected double GameSecondsPerRealSecond() {
    IGameCalendar? calendar = Api?.World?.Calendar;
    double speed = calendar is null
      ? 0.0
      : calendar.SpeedOfTime * calendar.CalendarSpeedMul;
    return speed > 0.0 ? speed : 30.0;
  }

  /// <summary>Reports the heat balance: where the hearth is, where it needs to be, and which side is at fault.</summary>
  private void AppendHeatBalanceInfo(StringBuilder sb) {
    // Shared exlib formatter for the ledger; the melt rate below is the furnace's own.
    if (ShowsHeatBalance) {
      HeatBalanceHud.AppendLedger(
        sb,
        _lastHeatBalance,
        _internalTemp,
        _ironMeltingPoint,
        LedgerKeys,
        FormatTemp
      );
    } else {
      HeatBalanceLedgerKeys keys = LedgerKeys;
      sb.AppendLine(Lang.Get(keys.Temp, FormatTemp(_internalTemp)));
      sb.AppendLine(
        Lang.Get(
          _internalTemp >= _ironMeltingPoint ? keys.HeatOk : keys.HeatStall,
          FormatTemp(_ironMeltingPoint)
        )
      );
    }

    AppendHeatExtras(sb);

    if (ShowsMeltRate && State == FurnaceState.Melting)
      AppendRateInfo(sb);
  }

  /// <summary>The melting furnace's pace line: the melt-rate factor in percent under <see cref="MeltRateKey"/>.</summary>
  protected virtual void AppendRateInfo(StringBuilder sb) =>
    sb.AppendLine(
      Lang.Get(MeltRateKey, (int)System.Math.Round(MeltSpeedFactor() * 100f))
    );

  /// <summary>The lang key of the burden grade of the whole charge, the line the tally board prints; a shaft furnace
  /// that melts in a zone grades that zone.</summary>
  public virtual string BurdenGradeKey => Burden.ProfileLangKey(_chargeMix);

  /// <summary>The lang key of the line an out furnace still over ambient prints; its one placeholder is the internal
  /// temperature.</summary>
  protected virtual string CoolingKey => IiexLang.BfInfoCooling;

  /// <summary>Whether the block info carries the heat-in, heat-loss and blast lines beside the temperature and threshold lines.</summary>
  protected virtual bool ShowsHeatBalance => true;

  /// <summary>Whether a melting furnace's block info carries its melt rate.</summary>
  protected virtual bool ShowsMeltRate => true;

  /// <summary>The lang key of the melt-rate line; its one placeholder is the rate in percent.</summary>
  protected virtual string MeltRateKey => IiexLang.BfInfoMeltrate;

  /// <summary>Whether a firing furnace's block info carries the progress toward melting.</summary>
  protected virtual bool ShowsMeltProgress => true;

  /// <summary>A branch's line naming why it fires over the melt line and melts nothing; called only then, and never
  /// while conversion is blocked. No-op on the core.</summary>
  protected virtual void AppendNotMeltingInfo(StringBuilder sb) { }

  /// <summary>The lang keys of the shared heat ledger; a branch that has no hot blast words its own.</summary>
  protected virtual HeatBalanceLedgerKeys LedgerKeys => HeatLedgerKeys;

  // The furnace's lang keys for the shared ledger, and the measurement formatter it uses.
  protected static readonly HeatBalanceLedgerKeys HeatLedgerKeys = new(
    Temp: IiexLang.BfInfoTemp,
    HeatOk: IiexLang.BfInfoHeatok,
    HeatStall: IiexLang.BfInfoHeatstall,
    HeatIn: IiexLang.BfInfoHeatin,
    HeatLoss: IiexLang.BfInfoHeatloss,
    BlastNone: IiexLang.BfInfoNodraught,
    BlastHot: IiexLang.BfInfoBlasthot,
    BlastCold: ""
  );

  private static readonly System.Func<float, string> FormatTemp = t =>
    ExMeasure.Temperature(t);

  /// <summary>A branch's own heat-ledger lines, appended straight after the shared ledger.</summary>
  protected virtual void AppendHeatExtras(StringBuilder sb) { }

  /// <summary>A branch's own work lines, appended last to the info of a complete structure, lit or not.</summary>
  protected virtual void AppendWorkInfo(StringBuilder sb) { }

  /// <summary>Appends the not-lit status line; the subclass supplies the lit-readiness line via <see cref="AppendReadyInfo"/>.</summary>
  protected virtual void AppendNotLitInfo(StringBuilder sb) {
    if (IsChoked)
      sb.AppendLine(Lang.Get("iiex:bf-info-exhaustfull"));
    else if (!_cachedIsFull)
      sb.AppendLine(Lang.Get("iiex:bf-info-needsmix"));
    else
      AppendReadyInfo(sb);

    // No "burned out - re-coke it" line: fuel is not stamped on the burden item.
  }

  /// <summary>Names the stall: how many units in the shaft this furnace will not convert. Shown in every state.</summary>
  private void AppendWrongBurdenInfo(StringBuilder sb) {
    if (_cachedRejectedCount <= 0)
      return;
    sb.AppendLine(Lang.Get(IiexLang.BfInfoWrongburden, _cachedRejectedCount));
  }

  /// <summary>Appends the charge-ready status line (full but not yet lit). Furnace-specific.</summary>
  protected abstract void AppendReadyInfo(StringBuilder sb);

  #endregion
}
