using System.Text;
using ExpandedLib;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using PipesAndPowerExpanded;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.Helpers;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SteelmakingExpanded.BlockStructures.CowperStove.BlockEntities;

/// <summary>
/// Block entity for the cowper-stove multiblock - a regenerative heat exchanger.
/// It absorbs heat from the furnace exhaust into its brick core (faster with a
/// burning coal pile below), then reheats air passing through into hot blast that
/// boosts the blast furnace.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCowperStove : BlockEntityMultiblockMachine {
  // Saved by value.
  private enum StoveState {
    Idle = 0,
    Mixing = 1,
    HeatingUp = 2,
    HeatingGas = 3,
    NoOutlet = 4,
  }

  private BlockFacing _connectorFace = BlockFacing.SOUTH;
  private float _internalTemperature = 20f;
  private StoveState _state = StoveState.Idle;

  // The gas last heated on its way through; named by the HeatingGas line.
  private string _heatedMedium = "";

  // Whether the last tick soaked up furnace exhaust; synced for the roar.
  private bool _soaking;

  // Low roar of the regenerator soaking up furnace exhaust (client only).
  private readonly ExSoundLoop _heatSound = new(ExSounds.Fire, 0.4f, 24f);

  // Cached config tunables (see SmexValues) - read once at init instead of
  // re-reading the static config every production tick.
  private float _factorAnthracite;
  private float _factorOtherCoal;
  private float _factorDefault;
  private float _coolingSpeedExhaust;
  private float _coolingSpeedAir;
  private float _idleCoolingSpeed;
  private float _maxTemperature;
  private float _ambientTemperature;
  private float _intakeVolume;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);

    CacheTunables();

    // The exhaust connector sits on the stove's local-south face, rotated with the block.
    _connectorFace = ExOrientation.RotateFacing(
      BlockFacing.SOUTH,
      ExOrientation.AngleFromSide(Block.Variant["side"])
    );
    UpdateHeatSound();
  }

  public override void OnBlockRemoved() {
    _heatSound.Dispose();
    if (Api?.Side == EnumAppSide.Server) {
      _internalTemperature = ExClimate.AmbientAt(this);
      UpdateHeatsinks();
    }
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    _heatSound.Dispose();
    base.OnBlockUnloaded();
  }

  /// <summary>Plays the roar while the synced stove soaks up exhaust, stops it otherwise. Client
  /// only.</summary>
  private void UpdateHeatSound() =>
    _heatSound.Update(Api, Pos, StructureComplete && _soaking);

  // Pulls the gameplay tunables off the live config. Re-run each production tick (not just at load)
  // so a `/exmod config smex ...` change applies immediately, not only after the chunk reloads.
  private void CacheTunables() {
    _factorAnthracite = SmexValues.CowperHeatingSpeedAnthracite;
    _factorOtherCoal = SmexValues.CowperHeatingSpeedOtherCoal;
    _factorDefault = SmexValues.CowperHeatingSpeedDefault;
    _coolingSpeedExhaust = SmexValues.CowperCoolingSpeedExhaust;
    _coolingSpeedAir = SmexValues.CowperCoolingSpeedAir;
    _idleCoolingSpeed = SmexValues.CowperIdleCoolingSpeed;
    _maxTemperature = SmexValues.CowperMaxTemperature;
    _ambientTemperature = ExClimate.AmbientAt(this);
    _intakeVolume = SmexValues.CowperIntakeVolume;
  }

  #region Abstract implementations

  protected override void UpdateStructureRotation() {
    if (Block == null)
      return;

    // The cowper's structure layout faces opposite its "side" variant (the same +180
    // convention as the boiler body).
    SetStructureAngle(
      (ExOrientation.AngleFromSide(Block.Variant["side"]) + 180) % 360
    );
  }

  protected override string GetIncompleteMessage(int missingCount) =>
    Lang.Get("smex:structure-incomplete-count", missingCount);

  protected override string GetCompleteMessage() =>
    Lang.Get("smex:cowperstove-complete");

  #endregion

  #region Production tick

  // A broken stove goes on ticking, idle, to lose its heat.
  protected override bool StopsProductionOnStructureLost => false;

  protected override bool AutoStartProduction => true;

  protected override void OnIdleProductionTick(float dt) {
    CacheTunables();
    LoseHeatToRoom(dt);
    UpdateHeatsinks();
  }

  protected override void OnProductionTick(float dt) {
    if (!StructureComplete)
      return;

    // Pick up any live `/exmod config` tunable change this tick.
    CacheTunables();

    // The stove is a fixed machine port: only draw from a run whose pipe actually
    // presents a connector back at the stove's exhaust face - a pipe merely routed
    // through the adjacent cell with its connectors pointing elsewhere is not
    // plumbed in (same reciprocity rule as the converter intake and the engines).
    PipeNetwork? exhaustNet = this.ConnectedNetwork<PipeNetwork>(
      _connectorFace
    );
    bool exhaustStands =
      exhaustNet?.State is { MediumType: "Exhaust", Volume: > 0f };

    float airTemp = _ambientTemperature;
    string inGasType = "Air";

    BlockPos passthroughPos = GetGlobalPos(0, 1, 2);
    var passthrough =
      Api.World.BlockAccessor.GetBlockEntity(passthroughPos)
      as BlockEntityPipePassthrough;

    float passthroughVol = passthrough is { IsLiquid: false }
      ? passthrough.Volume
      : 0f;
    if (passthroughVol > 0) {
      airTemp = passthrough!.Temperature;
      inGasType = passthrough.Medium;
    }

    var newState = StoveState.Idle;
    bool soaking = false;

    if (exhaustStands) {
      float exhaustTemp = exhaustNet!.State!.Temperature;
      bool mixing = passthroughVol > IndustryValues.LitresPerPipe;
      float tempDiff = mixing
        ? 0f
        : System.Math.Max(0f, exhaustTemp - _internalTemperature);
      float passed = PassExhaust(
        exhaustNet,
        exhaustTemp - tempDiff * _coolingSpeedExhaust * dt
      );

      if (passed <= 0f) {
        newState = StoveState.NoOutlet;
      } else if (mixing) {
        // A shut air valve leaves more than one pipe's worth standing in the passthrough. Let go, it
        // clears within a tick and the stove charges on the next; an open valve refills it.
        newState = StoveState.Mixing;
        passthrough!.TryConsume(passthroughVol);
      } else {
        newState = StoveState.HeatingUp;
        soaking = true;
        // The rates are a share of the difference a second at the rated intake.
        float flowShare = System.Math.Min(1f, passed / _intakeVolume);
        _internalTemperature = System.Math.Min(
          _internalTemperature + tempDiff * ChargeRate() * flowShare * dt,
          _maxTemperature
        );
        SpawnHeatingParticles();
      }
    } else if (passthroughVol > 0) {
      newState = StoveState.HeatingGas;
      float tempDiff = _internalTemperature - airTemp;
      if (tempDiff > 0)
        airTemp = _internalTemperature;

      // The stove offers the hot outlet everything standing in the passthrough and takes from the
      // passthrough exactly what the outlet accepted.
      float passed = 0f;
      BlockPos hotAirOutletPos = GetGlobalPos(0, 1, 0);
      if (
        Api.World.BlockAccessor.GetBlockEntity(hotAirOutletPos)
        is IPipeNode hotOutlet
      ) {
        // The ceiling is what the main is fed to and the stove's own draw over it, so the stove does not
        // hold its own outlet under the main.
        PipeNetwork? passthroughRun = this.NetworkAt<PipeNetwork>(
          passthroughPos
        );
        float inputPressure =
          passthrough != null
            ? GasLine.Supply(passthroughRun, _intakeVolume)
            : 1f;
        PipeNetwork? hotRun = this.NetworkAt<PipeNetwork>(hotAirOutletPos);
        float hotBefore = hotRun?.State?.Volume ?? 0f;
        hotOutlet.TryProduce(
          passthroughVol,
          airTemp,
          inGasType,
          maxOutputPressure: inputPressure > 1f ? inputPressure : 1f
        );
        passed = System.Math.Max(0f, (hotRun?.State?.Volume ?? 0f) - hotBefore);
        if (passed > 0f)
          passthrough!.TryConsume(passed);
      }

      if (tempDiff > 0) {
        // Scaled by the air that passed through the brickwork this second against the rated intake:
        // a full intake or more costs the rated heat, a trickle proportionally less, and a second
        // the outlet refused costs none.
        float drawn = System.Math.Min(passed, _intakeVolume);
        float flowShare = _intakeVolume > 0f ? drawn / _intakeVolume : 1f;
        _internalTemperature -= tempDiff * _coolingSpeedAir * flowShare * dt;
      }
    }

    LoseHeatToRoom(dt);

    if (
      _state != newState
      || _soaking != soaking
      || (newState == StoveState.HeatingGas && _heatedMedium != inGasType)
    ) {
      _state = newState;
      _heatedMedium = inGasType;
      _soaking = soaking;
      MarkDirty(true);
    }

    UpdateHeatsinks();
  }

  /// <summary>Moves up to one rated intake of exhaust from <paramref name="exhaustNet"/> to the run at the
  /// spent-exhaust outlet, which it fills to 1 atm at most.</summary>
  /// <param name="exhaustNet">The run at the intake, holding exhaust.</param>
  /// <param name="leavingTemp">Temperature of the exhaust behind the brickwork, deg C, before
  /// <see cref="SmexValues.CowperSpentExhaustTempFraction"/>.</param>
  /// <returns>Litres that left the intake's run; 0 with no run at the outlet, or one that takes
  /// nothing.</returns>
  private float PassExhaust(PipeNetwork exhaustNet, float leavingTemp) {
    if (this.NetworkAt<PipeNetwork>(GetGlobalPos(0, 0, 2)) is not { } spentNet)
      return 0f;

    IBlockAccessor accessor = Api.World.BlockAccessor;
    float taken = spentNet.ProduceGasMeasured(
      System.Math.Min(_intakeVolume, exhaustNet.State!.Volume),
      System.Math.Max(
        _ambientTemperature,
        leavingTemp * SmexValues.CowperSpentExhaustTempFraction
      ),
      "Exhaust",
      accessor
    );
    float drawn = exhaustNet.TryConsumeGas(taken, accessor);
    // The intake's narrowest pipe can give less than the outlet took.
    spentNet.TryConsumeGas(taken - drawn, accessor);
    return drawn;
  }

  // The share of the difference a second the core takes, by the pile burning below the intake.
  private float ChargeRate() {
    if (
      Api.World.BlockAccessor.GetBlockEntity(Pos.DownCopy())
      is not BlockEntityCoalPile { IsBurning: true } pile
    )
      return _factorDefault;

    string? fuel = pile.inventory[0].Itemstack?.Collectible?.Code?.Path;
    return fuel?.Contains("anthracite") == true
      ? _factorAnthracite
      : _factorOtherCoal;
  }

  private void LoseHeatToRoom(float dt) {
    _internalTemperature -=
      (_internalTemperature - _ambientTemperature) * _idleCoolingSpeed * dt;
    if (_internalTemperature < _ambientTemperature)
      _internalTemperature = _ambientTemperature;
  }

  private void SpawnHeatingParticles() {
    // Spawn the heat column over the central interior column (structure-local
    // (0, *, 1) - the heatsink stack), rotated the same way GetGlobalPos resolves
    // it. Mirrors InitForUse(_currentAngle) applied to (x:0, z:1).
    Vec3i d = ExOrientation.RotateOffset(0, 0, 1, _currentAngle);
    int dx = d.X,
      dz = d.Z;

    Vec3d minPos = new(Pos.X + dx + 0.1, Pos.Y + 0.1, Pos.Z + dz + 0.1);
    Vec3d maxPos = new(Pos.X + dx + 0.9, Pos.Y + 3.9, Pos.Z + dz + 0.9);

    ExParticles.RisingPlume(
      Api.World,
      ExParticles.GlowSpark,
      minPos,
      maxPos,
      new Vec3f(-0.2f, 0.5f, -0.2f),
      new Vec3f(0.2f, 1.5f, 0.2f),
      4,
      8,
      1f,
      -0.05f,
      0.2f,
      0.5f,
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -150f),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -0.2f)
    );
  }

  private void UpdateHeatsinks() {
    for (int y = 0; y <= 3; y++) {
      BlockPos hsPos = GetGlobalPos(0, y, 1);
      if (
        Api.World.BlockAccessor.GetBlockEntity(hsPos) is BlockEntityHeatSink hs
        && System.Math.Abs(hs.Temperature - _internalTemperature) > 1f
      ) {
        hs.Temperature = _internalTemperature;
        hs.MarkDirty(true);
      }
    }
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    if (!StructureComplete) {
      dsc.AppendLine(Lang.Get("smex:structure-incomplete"));
      return;
    }
    dsc.AppendLine(Lang.Get("smex:cowperstove-info-status", StatusText()));
  }

  private string StatusText() =>
    _state switch {
      StoveState.Mixing => Lang.Get("smex:cowperstove-status-exhaustmix"),
      StoveState.HeatingUp => Lang.Get("smex:cowperstove-status-heatingup"),
      StoveState.HeatingGas => Lang.Get(
        "smex:cowperstove-status-heating",
        Lang.Get("exlib:pipe-medium-" + _heatedMedium.ToLowerInvariant())
      ),
      StoveState.NoOutlet => Lang.Get("smex:cowperstove-status-nooutlet"),
      _ => Lang.Get("smex:cowperstove-status-idle"),
    };

  #endregion

  #region Serialization

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetFloat("internalTemperature", _internalTemperature);
    tree.SetInt("stoveState", (int)_state);
    tree.SetString("stoveMedium", _heatedMedium);
    tree.SetBool("soaking", _soaking);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _internalTemperature = tree.GetFloat("internalTemperature");
    _state = (StoveState)tree.GetInt("stoveState");
    _heatedMedium = tree.GetString("stoveMedium", "");
    _soaking = tree.GetBool("soaking");
    UpdateHeatSound();
  }

  #endregion
}
