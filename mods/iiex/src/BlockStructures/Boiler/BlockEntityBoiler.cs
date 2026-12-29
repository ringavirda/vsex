using System;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Boiler;

/// <summary>Shared base for the steam boilers: a mega-block drawn through the animator once <c>RightClickConstructable</c> finishes it.</summary>
public abstract partial class BlockEntityBoiler : BlockEntityProductionMachine {
  // Owns the RCC-suppressed-mesh animator triad shared by every constructed mega-block.
  private ConstructedAnimator? _animator;

  // Client-side in-vessel water surface renderer and its refresh tick.
  private BoilerWaterRenderer? _waterRenderer;
  private long _clientTickId;

  // The boiling hum at the man hatch while the water boils. Client only.
  private readonly ExSoundLoop _boilHum = new(ExSounds.Lava, 0.4f);

  #region Per-variant stats

  /// <summary>Total internal capacity (L) shared between water and steam.</summary>
  protected abstract float Capacity { get; }

  /// <summary>Minimum water (L) before the boiler will start heating/boiling.</summary>
  protected abstract float MinBoilWater { get; }

  /// <summary>Maximum water (L) the boiler will hold/boil - the rest of the capacity is steam space.</summary>
  protected abstract float MaxBoilWater { get; }

  /// <summary>Water (L) the automatic pump intake tops up to; manual pouring can still reach <see cref="MaxBoilWater"/>.</summary>
  protected virtual float MaxWaterIntakeFill =>
    Capacity * IiexValues.BoilerWaterIntakeFillFraction;

  /// <summary>Steam (L/s) produced while boiling at full tilt.</summary>
  protected abstract float SteamPerSecond { get; }

  /// <summary>Steam pressure (atm) the boiler chokes its output network at.</summary>
  protected abstract float MaxOutputPressure { get; }

  protected abstract int ExplosionRadius { get; }

  #endregion

  /// <summary>True once the player has finished the construction stages.</summary>
  public bool IsConstructed => _animator?.IsConstructed ?? false;

  /// <summary>A finished vessel is an operable one; construction readiness is the only gate.</summary>
  protected override bool CanRunProduction => true;

  /// <summary>Operating phase. Heating advances on a timer, not on a modelled temperature.</summary>
  public enum BoilerState {
    Idle,
    Heating,
    Boiling,
  }

  #region Operating state (serialized)

  /// <summary>Water held in the boiler (L).</summary>
  [Persist("waterVolume")]
  private float _waterVolume;

  /// <summary>Steam held internally (L); drives the internal pressure.</summary>
  [Persist("steamVolume")]
  private float _steamVolume;

  /// <summary>Current operating phase.</summary>
  [Persist("boilerState")]
  private BoilerState _state = BoilerState.Idle;

  /// <summary>Seconds spent in the Heating phase (boils once it reaches the heat-up time).</summary>
  [Persist("heatingSeconds")]
  private float _heatingSeconds;

  /// <summary>Seconds the boiler has been running without fire / with water out of range (drives the shutdown grace).</summary>
  [Persist("shutdownSeconds")]
  private float _shutdownSeconds;

  /// <summary>Whether the main (firing) hatch is open: the bed takes fuel and a light through it.</summary>
  [Persist("mainHatchOpen")]
  public bool MainHatchOpen { get; private set; }

  /// <summary>Whether the man hatch is open (held animation + venting + bucket fill).</summary>
  [Persist("manHatchOpen")]
  public bool ManHatchOpen { get; private set; }

  /// <summary>Whether the fire is lit. The bed itself carries no lit state.</summary>
  [Persist("lit")]
  private bool _lit;

  /// <summary>Seconds of burn credited against the charged fuel's own duration, carried between ticks.</summary>
  [Persist("fuelSeconds")]
  private float _fuelSeconds;

  /// <summary>Whether a lever safety valve sits on its seat.</summary>
  [Persist("safetyValveFitted")]
  public bool SafetyValveFitted { get; private set; }

  /// <summary>Notch the valve's ball is hung at, 0 at <see cref="IiexValues.SafetyValveLowestPressure"/>.</summary>
  [Persist("safetyValveNotch")]
  public int SafetyValveNotch { get; private set; }

  /// <summary>Whether the valve is lifted: set at its setting, held until the pressure falls <see cref="IiexValues.SafetyValveBlowdown"/> under it.</summary>
  [Persist("safetyValveOpen")]
  private bool _safetyValveOpen;

  /// <summary>Steam (L/s) the valve blew off on the last production tick; 0 when seated.</summary>
  [Persist("safetyValveRate")]
  private float _safetyValveRate;

  /// <summary>Transient, not serialized: set once a held right-click has acted on the main hatch this hold.</summary>
  public bool MainHatchToggled { get; set; }

  /// <summary>Transient counterpart of <see cref="MainHatchToggled"/> for the man hatch.</summary>
  public bool ManHatchToggled { get; set; }

  #endregion

  /// <summary>
  /// Internal pressure (atm): steam over the tank space not occupied by water.
  /// e.g. 400 L steam, 400 L water, 1200 L vessel = 400 / (1200-400) = 0.5 atm.
  /// </summary>
  public float InternalPressure =>
    _steamVolume / Math.Max(1f, Capacity - _waterVolume);

  /// <summary>Highest notch whose setting does not pass <see cref="MaxOutputPressure"/>.</summary>
  public int SafetyValveMaxNotch =>
    Math.Max(
      0,
      (int)
        Math.Floor(
          (MaxOutputPressure - IiexValues.SafetyValveLowestPressure)
            / IiexValues.SafetyValveNotchPressure
            + 1e-4f
        )
    );

  /// <summary>Pressure (atm) the fitted valve lifts at.</summary>
  public float SafetyValveSetting =>
    IiexValues.SafetyValveLowestPressure
    + SafetyValveNotch * IiexValues.SafetyValveNotchPressure;

  /// <summary>True while boiling at or above 90% of choke pressure.</summary>
  public bool InDangerZone =>
    _state == BoilerState.Boiling
    && InternalPressure >= 0.9f * MaxOutputPressure;

  /// <summary>Heating progress 0..1 (for the HUD); only meaningful in the Heating phase. Shares <see cref="EffectiveHeatUpSeconds"/> with the Heating-to-Boiling gate.</summary>
  public float HeatProgress =>
    GameMath.Clamp(_heatingSeconds / EffectiveHeatUpSeconds, 0f, 1f);

  // In-game day stamp for natural water evaporation; unloaded time is not charged.
  private double _lastEvapDays = -1;

  // Client-display mirror, synced via the tree.
  [Persist("burning")]
  private bool _burning;

  /// <summary>Set server-side when steam is escaping the outlet with no pipe attached;
  /// synced to drive the leak particle plume.</summary>
  [Persist("steamLeaking")]
  private bool _steamLeaking;

  #region Lifecycle

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // The animator resolves on both sides; it only builds and poses on the client.
    _animator = new ConstructedAnimator(
      this,
      () => AnimCacheKey,
      SwapBoilerRenderer,
      () => this,
      DrawnElements
    );
    _animator.Initialize(ApplyPose);

    if (api is ICoreClientAPI capi) {
      InitWaterRenderer(capi);
      // Keeps the water level and glow current despite push-based state syncing.
      _clientTickId = RegisterGameTickListener(OnClientTick, 250);
    }
  }

  private BlockBoiler? BoilerBlock => Block as BlockBoiler;

  /// <summary>Per-variant animator cache key (also the shape selector); unique per block code + side.</summary>
  protected virtual string AnimCacheKey => Block.Code.Path;

  /// <summary>The valve seat's fitting while no valve is fitted.</summary>
  internal const string SafetyValveBlankElements = "SvBlank/*";

  /// <summary>The valve seat's fitting once a valve is fitted.</summary>
  internal const string SafetyValveElements = "SvValve/*";

  /// <summary>What the animator draws, given the element set <paramref name="built"/> the construction stages have raised:
  /// the bed's courses over it and, on a boiler with a valve seat, the seat's fitting. Null when nothing is raised.</summary>
  internal string[]? DrawnElements(string[]? built) {
    string[]? drawn = Bed?.ComposeOver(built) ?? built;
    if (drawn == null || BoilerBlock?.HasSafetyValve != true)
      return drawn;
    return
    [
      .. drawn,
      SafetyValveFitted ? SafetyValveElements : SafetyValveBlankElements,
    ];
  }

  /// <summary>The element set the animator is currently rendering, at the construction stage it stands at.</summary>
  internal string[]? DrawnElements() =>
    DrawnElements(_animator?.Rcc?.shape?.SelectiveElements);

  public override void OnBlockRemoved() {
    _animator?.Dispose();
    DisposeClient();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    _animator?.Dispose();
    DisposeClient();
    base.OnBlockUnloaded();
  }

  private void DisposeClient() {
    if (_clientTickId != 0) {
      UnregisterGameTickListener(_clientTickId);
      _clientTickId = 0;
    }
    _waterRenderer?.Dispose();
    _waterRenderer = null;
    _boilHum.Dispose();
  }

  /// <summary>Swaps vanilla's renderer for one that lights the vessel from a body cell (see <see cref="BoilerAnimatableRenderer"/>).</summary>
  private void SwapBoilerRenderer(
    BlockEntityAnimationUtil util,
    MeshData meshData
  ) {
    if (Api is not ICoreClientAPI capi || BoilerBlock == null)
      return;

    util.renderer?.Dispose();
    util.renderer = new BoilerAnimatableRenderer(
      capi,
      Pos.ToVec3d(),
      new Vec3f(0, Block.Shape.rotateY, 0),
      util.animator!,
      util.activeAnimationsByAnimCode,
      meshData
    ) {
      LightPos = BoilerBlock.LightSampleWorldPos(Pos).ToVec3d(),
      // Legacy ctors leave ShouldRender false; seeded here from whether a pose is already running.
      ShouldRender = util.activeAnimationsByAnimCode.Count > 0,
    };
  }

  /// <summary>Clip that holds the main (firing) hatch open. A vessel whose art draws one door under
  /// another name overrides this.</summary>
  protected virtual string MainHatchAnimation => "mainhatchopen";

  /// <summary>Clip that holds the man hatch open.</summary>
  protected virtual string ManHatchAnimation => "manhatchopen";

  /// <summary>Clip that holds the vessel at rest, yielded to the hatch clips while one is open.</summary>
  private const string IdleAnimation = "idle";

  private void ApplyPose() =>
    _animator?.Pose(util => {
      // One clip is always held; a closed hatch sits at the shape's authored rest pose.
      HoldClip(util, MainHatchAnimation, MainHatchOpen);
      HoldClip(util, ManHatchAnimation, ManHatchOpen);
      HoldClip(util, IdleAnimation, !MainHatchOpen && !ManHatchOpen);
      HoldGauge(util, PressureGaugeAnimation);
      HoldGauge(util, WaterGaugeAnimation);
      PoseGauges();
    });

  /// <summary>Runs <paramref name="code"/> while <paramref name="running"/>, stops it when not; safe to call on every repose.</summary>
  private static void HoldClip(
    BlockEntityAnimationUtil util,
    string code,
    bool running
  ) {
    if (!running) {
      util.StopAnimation(code);
      return;
    }
    util.StartAnimation(
      new AnimationMetaData {
        Animation = code,
        Code = code,
        AnimationSpeed = 1f,
        EaseInSpeed = 6f,
        EaseOutSpeed = 6f,
      }.Init()
    );
  }

  #endregion

  #region Production

  /// <summary>Grace timer: how long the boiler has sat at its output ceiling while still boiling (drives the explosion).</summary>
  private GraceTimer _overpressure;

  /// <summary>Grace timer: how long the boiler has sat choked - fire lit but its exhaust outlet backed up (drives snuffing the fuel pile).</summary>
  private GraceTimer _chokeTimer;

  /// <summary>Whether the boiler is currently choked (can't expel exhaust). Synced for the HUD line.</summary>
  [Persist("choked")]
  private bool _choked;

  protected override void OnProductionTick(float dt) {
    if (!IsConstructed)
      return;

    var ba = Api.World.BlockAccessor;

    ApplyEvaporation();

    BlockPos fuelPos = BoilerBlock?.FuelWorldPos(Pos) ?? Pos;
    bool fireOn =
      Bed != null ? _lit && Bed.Units > 0 : PileIsBurning(ba, fuelPos);

    PipeNetwork? exhaustNet = ExhaustNetwork();
    // The fire draws only through a chimney or a stack on its exhaust run; an unpiped exhaust and
    // open ends give no draught. An exhaust run backed up to the vent cap blocks it as well.
    bool draughtBlocked =
      exhaustNet == null
      || (exhaustNet.State?.Pressure ?? 0f)
        >= IiexValues.ExhaustMaxOutputPressure
      || !exhaustNet.HasDraught(ba);
    bool burning = fireOn && !draughtBlocked;

    if (burning)
      BurnBedDown(dt);

    // Fire lit with no draught is choked.
    _choked = fireOn && draughtBlocked;
    if (
      _chokeTimer.Update(_choked, dt, IiexValues.BoilerChokeExtinguishSeconds)
    ) {
      Snuff(ba, fuelPos);
      ExSounds.Play(Api, fuelPos, ExSounds.Extinguish, 0.7f);
      _choked = false;
    }

    PipeNetwork? waterNet = BoilerBlock is { } boiler
      ? this.ConnectedNetworkAt<PipeNetwork>(
        boiler.FeedwaterWorldPos(Pos),
        boiler.FeedwaterWorldFace
      )
      : this.ConnectedNetwork<PipeNetwork>(BlockFacing.DOWN);
    if (waterNet != null && _waterVolume < MaxWaterIntakeFill) {
      float feedPressure = waterNet.State?.Pressure ?? 0f;
      // Caps the draw at the intake rate; a piped supply trickles in over multiple ticks.
      float request = Math.Min(
        MaxWaterIntakeFill - _waterVolume,
        IiexValues.BoilerWaterIntakeRate * dt
      );
      float drawn = waterNet.TryConsumeLiquid(request, ba);
      _waterVolume += drawn;

      // Gated on the same ceiling as BoilStep: the only other path that can lift steam past MaxOutputPressure.
      if (
        drawn > 0f
        && feedPressure > 1f
        && _state == BoilerState.Boiling
        && InternalPressure < MaxOutputPressure
      )
        _steamVolume +=
          drawn * (feedPressure - 1f) * IiexValues.WaterPressureSteamBoost;
    }

    // Only a lower water bound gates boiling; the fill paths already cap water at MaxBoilWater.
    bool enoughWater = _waterVolume >= MinBoilWater;
    float grace = IiexValues.BoilerShutdownDelaySeconds;

    switch (_state) {
      case BoilerState.Idle:
        CondenseInternal(dt);
        if (burning && enoughWater) {
          _state = BoilerState.Heating;
          _heatingSeconds = 0f;
          _shutdownSeconds = 0f;
        }
        break;

      case BoilerState.Heating:
        if (!burning || !enoughWater) {
          _shutdownSeconds += dt;
          if (_shutdownSeconds >= grace)
            ShutDown();
        } else {
          _shutdownSeconds = 0f;
          _heatingSeconds += dt;
          // A cool fire (low FuelRateMultiplier) stretches the heat-up the same way it throttles boiling.
          if (_heatingSeconds >= EffectiveHeatUpSeconds)
            _state = BoilerState.Boiling;
        }
        break;

      case BoilerState.Boiling:
        if (burning && enoughWater)
          _shutdownSeconds = 0f;
        else {
          _shutdownSeconds += dt;
          if (_shutdownSeconds >= grace) {
            ShutDown();
            break;
          }
        }

        if (
          enoughWater
          && (burning || _shutdownSeconds < grace)
          && InternalPressure < MaxOutputPressure
        )
          BoilStep(dt);
        break;
    }

    float clipped = CapSteamToCeiling();

    _burning = burning && _state != BoilerState.Idle;

    if (ManHatchOpen) {
      VentExcessSteam(dt);
      _safetyValveRate = 0f;
      _safetyValveOpen = false;
      _overpressure.Reset();
      _steamLeaking = false;
    } else {
      // PushSteam reports true when the outlet is open to air and jetting steam drives the leak particles.
      _steamLeaking = _state != BoilerState.Idle && PushSteam(ba, dt);
      bool valveOutrun = BlowSafetyValve(dt) && clipped > 0f;

      bool overPressure =
        _state == BoilerState.Boiling
        && burning
        && (InternalPressure >= MaxOutputPressure || valveOutrun);
      if (
        _overpressure.Update(
          overPressure,
          dt,
          IiexValues.BoilerOverpressureSeconds
        )
      ) {
        Explode();
        return;
      }
    }

    if (burning && exhaustNet != null)
      exhaustNet.TryProduceGas(
        IiexValues.BoilerExhaustPerSecond * dt,
        SteamTemperature() * 0.6f,
        "Exhaust",
        ba,
        maxOutputPressure: IiexValues.ExhaustMaxOutputPressure
      );

    MarkDirty(true);
  }

  #endregion

  #region Fire

  /// <summary>The exhaust network the flue gas leaves through: across the port face, or at the outlet cell for a real node block.</summary>
  private PipeNetwork? ExhaustNetwork() {
    if (BoilerBlock is not { } block)
      return null;
    BlockPos outlet = block.ExhaustOutletWorldPos(Pos);
    return block.ExhaustWorldFace is { } face
      ? this.ConnectedNetworkAt<PipeNetwork>(outlet, face)
      : this.NetworkAt<PipeNetwork>(outlet);
  }

  /// <summary>Whether the vanilla coal pile in the firebox cell is alight and still holds fuel.</summary>
  private static bool PileIsBurning(IBlockAccessor ba, BlockPos fuelPos) =>
    ba.GetBlockEntity(fuelPos)
      is BlockEntityCoalPile { IsBurning: true, inventory: { Count: > 0 } } pile
    && !pile.inventory[0].Empty;

  /// <summary>Puts the fire out, whichever model this vessel burns.</summary>
  private void Snuff(IBlockAccessor ba, BlockPos fuelPos) {
    if (Bed != null) {
      _lit = false;
      return;
    }
    (ba.GetBlockEntity(fuelPos) as BlockEntityCoalPile)?.Extinguish();
  }

  /// <summary>Draws the bed down by the whole units this tick's burn has paid for, at the fuel's own seconds-per-unit rate.</summary>
  private void BurnBedDown(float dt) {
    if (Bed is not { Units: > 0 })
      return;
    _fuelSeconds += dt;
    float perUnit = Math.Max(1f, BurnSecondsPerUnit);
    while (_fuelSeconds >= perUnit && Bed is { Units: > 0 }) {
      Bed.Consume(1);
      _fuelSeconds -= perUnit;
    }
    if (Bed is { Units: <= 0 }) {
      _lit = false;
      _fuelSeconds = 0f;
    }
  }

  // One stack of the charged fuel, cached against the code it was built for.
  private string? _bedStackCode;
  private ItemStack? _bedStack;

  // Set once a code has been looked up; an unresolvable code is also answered from the cache.
  private bool _bedStackResolved;

  /// <summary>The stack the bed is holding, or null when it is empty or its code fails to resolve.</summary>
  private ItemStack? BedStack {
    get {
      string? code = Bed?.FuelCode;
      if (code == null || Api == null) {
        _bedStackCode = null;
        _bedStackResolved = false;
        return _bedStack = null;
      }
      if (_bedStackResolved && _bedStackCode == code)
        return _bedStack;
      var loc = new AssetLocation(code);
      CollectibleObject? collectible =
        Api.World.GetItem(loc) ?? (CollectibleObject?)Api.World.GetBlock(loc);
      _bedStackCode = code;
      _bedStackResolved = true;
      return _bedStack =
        collectible == null ? null : new ItemStack(collectible);
    }
  }

  /// <summary>Seconds one unit of the charged fuel burns for, from its own combustibleProps.</summary>
  private float BurnSecondsPerUnit =>
    BEBehaviorFuelBed.BurnDurationOf(BedStack);

  /// <summary>Flame temperature (C) of the charged fuel, or 0 when the bed is empty or unlit.</summary>
  protected float BedBurnTemperature =>
    _lit ? BEBehaviorFuelBed.BurnTemperatureOf(BedStack) : 0f;

  #endregion

  #region Production arithmetic

  /// <summary>The boiler's feed liquid, keyed against <see cref="ExLiquids.Taxonomy"/>.</summary>
  private const string FeedLiquid = "Water";

  /// <summary>The gas the feed water boils into, read from <see cref="ExLiquids.Taxonomy"/>. <paramref name="expansionFactor"/> is the vaporisation volume multiplier.</summary>
  private static string BoiledMedium(out float expansionFactor) {
    if (
      ExLiquids.Taxonomy.VaporisationTarget(
        FeedLiquid,
        out string gas,
        out float factor
      )
      && gas.Length > 0
    ) {
      expansionFactor = factor > 0f ? factor : IiexValues.SteamExpansionFactor;
      return gas;
    }
    expansionFactor = IiexValues.SteamExpansionFactor;
    return "Steam";
  }

  /// <summary>Converts water to steam for one tick, at the taxonomy's water-vaporisation expansion factor.</summary>
  private void BoilStep(float dt) {
    BoiledMedium(out float expansion);
    float rate = SteamPerSecond * FuelRateMultiplier;
    float waterUse = Math.Min(_waterVolume, rate * dt / expansion);
    if (waterUse <= 0f)
      return;
    _waterVolume -= waterUse;
    _steamVolume += waterUse * expansion;
  }

  /// <summary>How much of the vessel's rated output the burning fuel supports, 0..1; 1 with no bed or an unlit one.</summary>
  public float FuelRateMultiplier {
    get {
      float flame = BedBurnTemperature;
      if (flame <= 0f)
        return 1f;
      float sat = SteamTemperature();
      float head = Math.Max(1f, IiexValues.BoilerFuelDesignTemp - sat);
      return GameMath.Clamp((flame - sat) / head, 0f, 1f);
    }
  }

  /// <summary>Seconds this bed's fire needs to reach Boiling: <see cref="IiexValues.BoilerHeatUpSeconds"/> stretched by <see cref="FuelRateMultiplier"/>.</summary>
  private float EffectiveHeatUpSeconds =>
    IiexValues.BoilerHeatUpSeconds / FuelRateMultiplier;

  /// <summary>Saturated-steam temperature (C): T = boiling point x absolutePressure^exponent, with gauge pressure converted to absolute.</summary>
  private float SteamTemperature() {
    float absPressure = Math.Max(0f, InternalPressure) + 1f;
    return IiexValues.BoilingPoint
      * (float)Math.Pow(absPressure, IiexValues.SteamSaturationExponent);
  }

  /// <summary>Pushes internal steam into the steam network, capped at the choke pressure; returns true while the outlet leaks to atmosphere unpiped.</summary>
  private bool PushSteam(IBlockAccessor ba, float dt) {
    if (BoilerBlock is not { } block || _steamVolume <= 0f)
      return false;

    // The steam connector's port face is read off the footprint, the same way ExhaustNetwork reads the outlet's.
    BlockFacing? face = block.SteamWorldFace;
    BlockPos? pipePos =
      face == null ? null : block.SteamPipeWorldPos(Pos).AddCopy(face);

    bool pipeAttached =
      pipePos != null
      && ba.GetBlock(pipePos) is BlockNetworkNode steamPipe
      && steamPipe.HasConnectorAt(face!.Opposite);

    if (!pipeAttached) {
      // Open neck: steam jets to atmosphere, not building pressure.
      float leaked = Math.Min(
        _steamVolume,
        IiexValues.BoilerSteamLeakRate * dt
      );
      _steamVolume = Math.Max(0f, _steamVolume - leaked);
      return leaked > 0f;
    }

    PipeNetwork? steamNet = this.NetworkAt<PipeNetwork>(pipePos!);
    if (steamNet == null)
      return false;

    // A freshly built run has no PipeNetworkState; treated as an empty network at full node capacity.
    var st = steamNet.State;
    float netVolume = st?.Volume ?? 0f;
    float netMaxVolume =
      st?.MaxVolume ?? steamNet.Nodes.Count * IndustryValues.LitresPerPipe;
    if (netMaxVolume <= 0f)
      return false;

    // Connected vessels: steam moves until pressures equalise. Free vessel space F, pipe capacity V:
    //   eqP = (Sboiler + Spipe) / (F + V);  transfer = Sboiler - eqP*F.
    float freeSpace = Math.Max(1f, Capacity - _waterVolume);
    float eqPressure = (_steamVolume + netVolume) / (freeSpace + netMaxVolume);
    float transfer = _steamVolume - eqPressure * freeSpace;
    if (transfer <= 0.001f)
      return false;

    float accepted = steamNet.ProduceGasMeasured(
      transfer,
      SteamTemperature(),
      BoiledMedium(out _),
      ba,
      maxOutputPressure: InternalPressure
    );
    if (accepted > 0f)
      _steamVolume = Math.Max(0f, _steamVolume - accepted);
    return false;
  }

  /// <summary>Lets a fitted valve lift at its setting and blow at up to <see cref="IiexValues.SafetyValveVentRate"/> until the pressure is <see cref="IiexValues.SafetyValveBlowdown"/> under it, where it reseats; true when it vented its full rate.</summary>
  private bool BlowSafetyValve(float dt) {
    _safetyValveRate = 0f;
    if (!SafetyValveFitted) {
      _safetyValveOpen = false;
      return false;
    }
    float setting = SafetyValveSetting;
    float reseat = setting - IiexValues.SafetyValveBlowdown;
    if (InternalPressure >= setting)
      _safetyValveOpen = true;
    else if (InternalPressure <= reseat)
      _safetyValveOpen = false;
    if (!_safetyValveOpen)
      return false;

    float floor = reseat * Math.Max(1f, Capacity - _waterVolume);
    float vent = Math.Min(
      Math.Max(0f, _steamVolume - floor),
      IiexValues.SafetyValveVentRate * dt
    );
    _steamVolume -= vent;
    _safetyValveRate = vent / dt;
    if (InternalPressure <= reseat)
      _safetyValveOpen = false;
    return vent >= IiexValues.SafetyValveVentRate * dt;
  }

  /// <summary>Hard-caps steam at <see cref="MaxOutputPressure"/> worth of <see cref="InternalPressure"/>; runs every production tick. Returns the litres clipped.</summary>
  private float CapSteamToCeiling() {
    float steamCeiling =
      MaxOutputPressure * Math.Max(1f, Capacity - _waterVolume);
    float clipped = Math.Max(0f, _steamVolume - steamCeiling);
    _steamVolume -= clipped;
    return clipped;
  }

  /// <summary>Bleeds steam through the open lid at <see cref="IiexValues.BoilerLidVentRate"/>, to 1 atm while running or 0 atm once idle.</summary>
  private void VentExcessSteam(float dt) {
    float floor =
      _state == BoilerState.Idle ? 0f : Math.Max(0f, Capacity - _waterVolume);
    if (_steamVolume <= floor)
      return;
    float vent = Math.Min(
      _steamVolume - floor,
      IiexValues.BoilerLidVentRate * dt
    );
    _steamVolume = Math.Max(floor, _steamVolume - vent);
  }

  /// <summary>Condenses leftover internal steam back into water after a shutdown, capped at <see cref="MaxBoilWater"/>.</summary>
  private void CondenseInternal(float dt) {
    if (_steamVolume <= 0f)
      return;
    // Above the expansion factor, condensing concentrates the remainder and raises pressure.
    if (InternalPressure >= IiexValues.SteamExpansionFactor)
      return;
    float waterRoom = MaxBoilWater - _waterVolume;
    if (waterRoom <= 0f)
      return;
    float cond = Math.Min(
      Math.Min(_steamVolume, IiexValues.BoilerShutdownCondenseRate * dt),
      waterRoom * IiexValues.SteamExpansionFactor
    );
    _steamVolume -= cond;
    _waterVolume += cond / IiexValues.SteamExpansionFactor;
  }

  /// <summary>Shuts the boiler down: back to Idle, reset timers (leftover steam condenses in Idle).</summary>
  private void ShutDown() {
    _state = BoilerState.Idle;
    _heatingSeconds = 0f;
    _shutdownSeconds = 0f;
    _burning = false;
  }

  /// <summary>Natural water evaporation, measured in in-game days; time the chunk spent unloaded is not charged.</summary>
  private void ApplyEvaporation() {
    if (Api.World.Calendar == null)
      return;
    double nowDays = GameTime.NowHours(Api.World) / 24.0;
    if (_lastEvapDays >= 0 && _waterVolume > 0f) {
      float evap = (float)(
        IndustryValues.EvaporationLitresPerDay * (nowDays - _lastEvapDays)
      );
      if (evap > 0f)
        _waterVolume = Math.Max(0f, _waterVolume - evap);
    }
    _lastEvapDays = nowDays;
  }

  #region Safety valve handling

  /// <summary>Pressure (atm) below which the valve can be fitted or taken off by hand.</summary>
  public const float SafetyValveHandlePressure = 0.5f;

  /// <summary>Fits the valve held in <paramref name="slot"/>, taking one, when none is fitted and the boiler is under <see cref="SafetyValveHandlePressure"/>. Server side.</summary>
  /// <returns>True when the valve was fitted; false when the stack is no valve or one is fitted. Above the limit the player gets the blow-down error and the result is false.</returns>
  public bool TryFitSafetyValve(IPlayer byPlayer, ItemSlot slot) {
    if (
      SafetyValveFitted || !SafetyValveItemDefinitions.IsValve(slot.Itemstack)
    )
      return false;
    if (InternalPressure >= SafetyValveHandlePressure) {
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-safetyvalve-blowdown");
      return false;
    }
    slot.TakeOut(1);
    slot.MarkDirty();
    SafetyValveFitted = true;
    MarkDirty(true);
    return true;
  }

  /// <summary>Hangs the fitted valve's ball one notch out (<paramref name="outward"/>) or in. Server side.</summary>
  /// <returns>True when the notch changed; false with none fitted, at notch 0, or past <see cref="SafetyValveMaxNotch"/> (the player gets the limit error).</returns>
  public bool TryMoveSafetyValveNotch(IPlayer byPlayer, bool outward) {
    if (!SafetyValveFitted)
      return false;
    int next = SafetyValveNotch + (outward ? 1 : -1);
    if (next < 0)
      return false;
    if (next > SafetyValveMaxNotch) {
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-safetyvalve-limit");
      return false;
    }
    SafetyValveNotch = next;
    MarkDirty(true);
    return true;
  }

  /// <summary>Takes the fitted valve off into the player's inventory, or at the player's feet when it is full, when the boiler is under <see cref="SafetyValveHandlePressure"/>. Server side.</summary>
  /// <returns>True when the valve came off; false with none fitted or above the limit (the player gets the blow-down error).</returns>
  public bool TryRemoveSafetyValve(IPlayer byPlayer) {
    if (!SafetyValveFitted)
      return false;
    if (InternalPressure >= SafetyValveHandlePressure) {
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-safetyvalve-blowdown");
      return false;
    }
    ItemStack? valve = TakeSafetyValve();
    if (valve == null)
      return false;
    Api.World.GiveOrDrop(
      byPlayer,
      valve,
      byPlayer.Entity?.Pos.XYZ ?? Pos.ToVec3d().Add(0.5, 0.5, 0.5)
    );
    return true;
  }

  /// <summary>Spawns the fitted valve, if any, at the boiler's cell.</summary>
  public void DropSafetyValve() {
    if (TakeSafetyValve() is { } valve)
      Api.World.SpawnItemEntity(valve, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
  }

  private ItemStack? TakeSafetyValve() {
    Item? item = Api.World.GetItem(
      new AssetLocation("iiex:" + SafetyValveItemDefinitions.Code)
    );
    if (!SafetyValveFitted || item == null)
      return null;
    SafetyValveFitted = false;
    _safetyValveOpen = false;
    _safetyValveRate = 0f;
    MarkDirty(true);
    return new ItemStack(item);
  }

  #endregion

  private void Explode() {
    DropSafetyValve();
    BlockPos pos = Pos.Copy();
    var world = Api.World;
    // Centres the blast on the vessel body, not the master cell.
    BlockPos center = BoilerBlock?.ExplosionCenterPos(pos) ?? pos;

    if (BoilerBlock != null) {
      // A burst skips the structure's normal break path; drops are pulled straight from RightClickConstructable.
      foreach (
        var ds in ConstructionMaterialDrops(IiexValues.BoilerExplosionDropRatio)
      )
        world.SpawnItemEntity(ds, pos.ToVec3d().Add(0.5, 0.5, 0.5));
      BoilerBlock.RemoveStructure(world, pos);
    }
    world.BlockAccessor.SetBlock(0, pos);

    // The built-in explosion spares low-resistance machinery; fragile blocks are flattened first.
    float r = ExplosionRadius;
    ShatterFragileBlocks(
      world,
      center,
      r,
      IiexValues.BoilerBlastResistanceThreshold
    );
    (world as IServerWorldAccessor)?.CreateExplosion(
      center,
      EnumBlastType.EntityBlast,
      r,
      r + 2f
    );
  }

  /// <summary>The build materials this boiler drops at <paramref name="ratio"/> (0..1) of every consumed stack;
  /// empty if the behavior is missing.</summary>
  private ItemStack[] ConstructionMaterialDrops(float ratio) =>
    _animator?.Rcc?.GetWreckDrops(ratio, Api.World.Rand) ?? [];

  /// <summary>Breaks every block within <paramref name="radius"/> of <paramref name="center"/> whose resistance is below <paramref name="maxResistance"/>.</summary>
  private static void ShatterFragileBlocks(
    IWorldAccessor world,
    BlockPos center,
    float radius,
    float maxResistance
  ) {
    var ba = world.BlockAccessor;
    int ri = (int)Math.Ceiling(radius);
    float r2 = radius * radius;
    for (int dx = -ri; dx <= ri; dx++)
      for (int dy = -ri; dy <= ri; dy++)
        for (int dz = -ri; dz <= ri; dz++) {
          if (dx * dx + dy * dy + dz * dz > r2)
            continue;
          BlockPos p = center.AddCopy(dx, dy, dz);
          Block block = ba.GetBlock(p);
          if (block.Id == 0 || block.Resistance >= maxResistance)
            continue;
          ba.BreakBlock(p, null, 0.25f);
        }
  }

  #endregion

  #region Hatches, firing and manual fill

  /// <summary>Swings the main (firing) hatch.</summary>
  public void ToggleMainHatch() {
    MainHatchOpen = !MainHatchOpen;
    PlayHatchSound(BoilerBlock?.MainHatchWorldPos(Pos), MainHatchOpen);
    MarkDirty(true);
  }

  /// <summary>Swings the man hatch, through which the vessel is filled by hand and vented.</summary>
  public void ToggleManHatch() {
    ManHatchOpen = !ManHatchOpen;
    PlayHatchSound(BoilerBlock?.ManHatchWorldPos(Pos), ManHatchOpen);
    MarkDirty(true);
  }

  // Reuses the coke-oven door's hatch open/close sound.
  private void PlayHatchSound(BlockPos? at, bool opening) =>
    ExSounds.PlayAt(
      Api.World,
      at ?? Pos,
      opening ? ExSounds.CokeOvenDoorOpen : ExSounds.CokeOvenDoorClose,
      null,
      range: 32f
    );

  /// <summary>Whether the next empty-handed hold at the main hatch lights the fire: an open door over an unlit bed holding any fuel.</summary>
  public bool CanLightBed => MainHatchOpen && !_lit && Bed is { Units: > 0 };

  /// <summary>Lights the bed. Does nothing when <see cref="CanLightBed"/> is false.</summary>
  public void LightBed() {
    if (!CanLightBed)
      return;
    _lit = true;
    _fuelSeconds = 0f;
    ExSounds.Play(Api, BoilerBlock?.FuelWorldPos(Pos) ?? Pos, ExSounds.Ignite);
    MarkDirty(true);
  }

  /// <summary>Charges the bed from <paramref name="slot"/> and deducts what it took; refuses with a firebox-style error on a mismatch.</summary>
  public bool TryChargeBed(IPlayer byPlayer, ItemSlot? slot) {
    if (Bed is not { } bed || slot?.Itemstack is not { } stack)
      return false;

    if (!bed.Burns(stack)) {
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-firebox-notfuel");
      return true;
    }

    int taken = bed.TryAdd(stack, bed.Free);
    if (taken == 0) {
      (byPlayer as IServerPlayer)?.SendIngameError(
        bed.Accepts(stack) ? "iiex-firebox-full" : "iiex-firebox-wrongfuel"
      );
      return true;
    }

    slot.TakeOut(taken);
    slot.MarkDirty();
    MarkDirty(true);
    return true;
  }

  /// <summary>Pours water from a held liquid container into the boiler, capped by the boil-water ceiling.</summary>
  public bool TryManualFill(IPlayer byPlayer, ItemSlot slot) {
    if (slot.Itemstack?.Collectible is not BlockLiquidContainerBase cont)
      return false;

    ItemStack? content = cont.GetContent(slot.Itemstack);
    if (content?.Collectible?.Code?.Path?.Contains("water") != true)
      return false;

    float space = MaxBoilWater - _waterVolume;
    if (space < 0.01f)
      return false;

    // Amount moved is measured as a litre delta, to keep transfer-size rounding from desyncing the two sides.
    float before = cont.GetCurrentLitres(slot.Itemstack);
    if (before <= 0f)
      return false;

    cont.TryTakeLiquid(slot.Itemstack, Math.Min(before, space));
    float removed = before - cont.GetCurrentLitres(slot.Itemstack);
    if (removed <= 0f)
      return false;
    slot.MarkDirty();

    _waterVolume += removed;

    BlockPos pourPos = BoilerBlock?.ManHatchWorldPos(Pos) ?? Pos;
    ExSounds.PlayAt(Api.World, pourPos, ExSounds.WaterPour, null, range: 16f);

    MarkDirty(true);
    return true;
  }

  /// <summary>Bails water out of the boiler into a held liquid container; only water above <see cref="MinBoilWater"/> is reachable.</summary>
  public bool TryManualDrain(IPlayer byPlayer, ItemSlot slot) {
    if (slot.Itemstack?.Collectible is not BlockLiquidContainerBase cont)
      return false;

    ItemStack? content = cont.GetContent(slot.Itemstack);
    if (
      content != null
      && content.Collectible?.Code?.Path?.Contains("water") != true
    )
      return false;

    float reachable = _waterVolume - MinBoilWater;
    if (reachable < 0.01f)
      return false;

    float before = cont.GetCurrentLitres(slot.Itemstack);
    float space = cont.CapacityLitres - before;
    if (space < 0.01f)
      return false;

    float want = Math.Min(reachable, space);
    var waterStack = new ItemStack(
      Api.World.GetItem(new AssetLocation("game:waterportion"))
    );
    // TryPutLiquid caps the transfer at the source stack size too; int.MaxValue leaves `want` as the only bound.
    waterStack.StackSize = int.MaxValue;
    cont.TryPutLiquid(slot.Itemstack, waterStack, want);
    float added = cont.GetCurrentLitres(slot.Itemstack) - before;
    if (added <= 0f)
      return false;
    slot.MarkDirty();

    _waterVolume -= added;

    BlockPos drainPos = BoilerBlock?.ManHatchWorldPos(Pos) ?? Pos;
    ExSounds.PlayAt(Api.World, drainPos, ExSounds.WaterPour, null, range: 16f);

    MarkDirty(true);
    return true;
  }

  #endregion

  #region Serialization

  // GraceTimer.ToTree/FromTree write one flat float under the key given, not a nested sub-tree.
  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "overpressure",
      tree => _overpressure.ToTree(tree, "overpressure"),
      (tree, _) => _overpressure.FromTree(tree, "overpressure")
    );

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    // Taken before the base fan-out, which is where the bed reads its own charge off the same tree.
    string? prevFuel = Bed?.FuelCode;
    int prevCourses = Bed?.LayerCount ?? 0;
    bool prevMain = MainHatchOpen;
    bool prevMan = ManHatchOpen;
    bool prevValve = SafetyValveFitted;

    base.FromTreeAttributes(tree, worldForResolving);

    if (Api?.Side == EnumAppSide.Client) {
      // A charge, a burn-down or a valve fitted or taken off only changes the tree; rebuilds the mesh here to pick it up.
      if (
        prevFuel != Bed?.FuelCode
        || prevCourses != (Bed?.LayerCount ?? 0)
        || prevValve != SafetyValveFitted
      )
        _animator?.Refresh();
      // Hatch poses are push-based: replayed whenever a synced state flips.
      else if (prevMain != MainHatchOpen || prevMan != ManHatchOpen)
        ApplyPose();
    }
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(
    IPlayer forPlayer,
    System.Text.StringBuilder dsc
  ) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;

    if (Bed is { } bed) {
      dsc.AppendLine(FuelBedText.InfoLine(bed));
      if (_burning)
        dsc.AppendLine(Lang.Get("iiex:firebox-burning"));
      else if (_lit && bed.Units > 0)
        dsc.AppendLine(Lang.Get("iiex:firebox-lit"));
    }

    dsc.AppendLine(
      Lang.Get(
        "iiex:boiler-info-water",
        ExMeasure.VolumeRange(_waterVolume, MaxBoilWater)
      )
    );
    dsc.AppendLine(
      Lang.Get(
        "iiex:boiler-info-steam",
        ExMeasure.Volume(_steamVolume),
        ExMeasure.Pressure(InternalPressure)
      )
    );

    if (_state == BoilerState.Boiling)
      dsc.AppendLine(
        Lang.Get(
          "iiex:boiler-info-boiling",
          // The rate actually being made, not the vessel's rated ceiling.
          ExMeasure.FlowRate(SteamPerSecond * FuelRateMultiplier, "F0"),
          ExMeasure.Temperature(SteamTemperature())
        )
      );
    else if (_state == BoilerState.Heating)
      dsc.AppendLine(Lang.Get("iiex:boiler-info-heating", HeatProgress * 100f));
    else if (_waterVolume < MinBoilWater)
      dsc.AppendLine(
        Lang.Get("iiex:boiler-info-needswater", ExMeasure.Volume(MinBoilWater))
      );
    else
      dsc.AppendLine(Lang.Get("iiex:boiler-info-idle"));

    if (MainHatchOpen)
      dsc.AppendLine(Lang.Get("iiex:boiler-info-mainhatchopen"));

    if (ManHatchOpen)
      dsc.AppendLine(Lang.Get("iiex:boiler-info-manhatchopen"));

    if (_choked)
      dsc.AppendLine(Lang.Get("iiex:boiler-info-choked"));

    if (BoilerBlock?.HasSafetyValve == true) {
      if (SafetyValveFitted)
        dsc.AppendLine(
          Lang.Get(
            "iiex:boiler-info-safetyvalve",
            ExMeasure.Pressure(SafetyValveSetting),
            SafetyValveNotch + 1,
            SafetyValveMaxNotch + 1
          )
        );
      else
        dsc.AppendLine(Lang.Get("iiex:boiler-info-safetyvalveblank"));
    }

    if (_safetyValveRate > 0f)
      dsc.AppendLine(
        Lang.Get(
          "iiex:boiler-info-blowingoff",
          ExMeasure.FlowRate(_safetyValveRate, "F0")
        )
      );

    if (_overpressure.IsCounting)
      dsc.AppendLine(
        Lang.Get(
          "iiex:boiler-info-overpressure",
          _overpressure.Remaining(IiexValues.BoilerOverpressureSeconds)
        )
      );
  }

  #endregion
}
