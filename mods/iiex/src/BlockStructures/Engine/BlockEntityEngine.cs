using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Engine;

/// <summary>
/// Shared base for the steam engines: a mega-block raised via <c>RightClickConstructable</c> and
/// drawn through the animator, posed <c>idlepump</c> at rest and <c>cyclepump</c> while running.
/// </summary>
public abstract class BlockEntityEngine : BlockEntityProductionMachine {
  // Owns the animator and construction (RCC) lifecycle. Cache key is state-dependent (broken vs intact).
  private ConstructedAnimator? _animator;

  // Client-side stroke-sound + over-pressure-steam watch.
  private long _engineClientTickId;
  private float _lastCycleFrame = -1f;
  private long _overSteamMs;

  // Constant low planetary-gear hum from the gear housing while the engine runs (client only).
  private readonly ExSoundLoop _gearSound = new(ExSounds.PlanetaryGears) {
    Rank = SoundRank.Machine,
  };

  /// <summary>True while the engine runs its cycle animation.</summary>
  [Persist("running")]
  private bool _running;

  #region Per-variant stats

  /// <summary>Nominal maximum power (display reference; actual delivered power is <see cref="RunPower"/>).</summary>
  protected abstract float MaxPowerValue { get; }

  /// <summary>Inlet steam pressure (atm) at/above which the engine runs.</summary>
  protected abstract float EngagePressure { get; }

  /// <summary>Inlet pressure (atm) above which the engine wears toward a break.</summary>
  protected abstract float BreakPressure { get; }

  /// <summary>Steam (L/s) the engine draws while running at its current setting.</summary>
  protected abstract float RunSteamRate { get; }

  /// <summary>Power the engine delivers while running at its current setting.</summary>
  protected abstract float RunPower { get; }

  /// <summary>Hot condensed water (L/s) the engine spits out its outlet while running at its current setting.</summary>
  protected abstract float RunWaterOutput { get; }

  /// <summary>Particles vented out the cylinder top per power stroke; 0 suppresses the puff.</summary>
  protected virtual int CylinderSteamPuffCount => 2;

  /// <summary>Volume multiplier for the running sounds; 1 leaves them unchanged.</summary>
  protected virtual float SoundVolumeFactor => 1f;

  /// <summary>Pitch multiplier for the gear hum; 1 leaves it unchanged, below 1 deepens it.</summary>
  protected virtual float SoundPitchFactor => 1f;

  #endregion

  #region Break / repair

  /// <summary>Seconds the engine has run above its band; drives the break and resets when back in band.</summary>
  private GraceTimer _overPressure;

  /// <summary>True once the engine has burst from sustained over-pressure; it can't run until repaired.</summary>
  [Persist("broken")]
  public bool IsBroken { get; private set; }

  /// <summary>Seconds of over-pressure left before the engine breaks (for the HUD warning).</summary>
  public float OverPressureRemaining =>
    _overPressure.Remaining(IiexValues.EngineOverPressureSeconds);

  /// <summary>Clears the broken state (called by the block's wrench repair).</summary>
  public void Repair() {
    if (!IsBroken)
      return;
    IsBroken = false;
    _overPressure.Reset();
    MarkDirty(true);
  }

  /// <summary>Bursts the engine: it stops and stays inert until repaired.</summary>
  private void Break() {
    IsBroken = true;
    AvailablePower = 0f;
    _running = false;
    // Clears the timer: the client vent plume is gated on it.
    _overPressure.Reset();
    if (Api is { Side: EnumAppSide.Server }) {
      // Server particles replicate to clients.
      ExParticles.SteamPlume(Api.World, Pos, 120);
      // Smoke blasts out the cylinder top, where spent steam normally vents.
      Vec3d vent =
        EngineBlock?.CylinderVentPos(Pos).AddCopy(new Vec3d(0, -0.5, 0))
        ?? Pos.ToVec3d().Add(0.5, 0.5, 0.5);
      ExParticles.SmokeCloud(Api.World, vent, 80);
      ExSounds.PlayAt(
        Api.World,
        Pos,
        ExSounds.MediumExplosion,
        null,
        randomizePitch: false,
        range: 24f,
        volume: 0.5f
      );
    }
    MarkDirty(true);
  }

  #endregion

  /// <summary>True once the player has finished the construction stages.</summary>
  public bool IsConstructed => _animator?.IsConstructed ?? false;

  /// <summary>Available mechanical power (0..<see cref="MaxPower"/>), from inlet steam pressure.</summary>
  [Persist("availPower")]
  public float AvailablePower { get; private set; }

  /// <summary>Inlet steam pressure (atm) read last tick.</summary>
  [Persist("inletPressure")]
  public float InletPressure { get; private set; }

  /// <summary>Maximum power this engine can deliver at rated pressure.</summary>
  public float MaxPower => MaxPowerValue;

  private string ClockState =>
    InletPressure > BreakPressure ? "over"
    : InletPressure >= EngagePressure ? "nominal"
    : InletPressure > 0.01f ? "under"
    : "idle";

  // Defaults to 1x when absent, not a bare [Persist] float's 0 default.
  public float AnimationSpeed { get; private set; } = 1f;

  /// <summary>True while the engine is running.</summary>
  public bool IsRunning => _running;

  private BlockEngine? EngineBlock => Block as BlockEngine;

  /// <summary>Share of the rated power the engine's load asks for, 0..1; the engine draws no steam
  /// while it is 0, which holds until a refit fitted to the beam gives the engine a load.</summary>
  protected virtual float PowerDemand => 0f;

  /// <summary>The production tick runs once construction finishes; the gate is construction, not
  /// <see cref="IsRunning"/>.</summary>
  protected override bool CanRunProduction => true;

  #region Lifecycle

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // The cache key is state-dependent (see EngineCacheKey); the helper re-reads it on each build.
    _animator = new ConstructedAnimator(this, EngineCacheKey);
    _animator.Initialize(ApplyPose);
    _animator.WarmStages();

    if (api is ICoreClientAPI && _animator.AnimUtil != null) {
      // Loaded already broken: rebuild without the piston subtree and re-pose.
      if (IsBroken) {
        RebuildEngineAnimator();
        ApplyPose();
      }
      // Fast client tick: piston sounds at keyframe crossings, plus over-pressure steam.
      _engineClientTickId = RegisterGameTickListener(OnEngineClientTick, 50);
    }
    // The server production tick is registered by the base (BlockEntityProductionMachine).
  }

  #region Power

  protected override void OnProductionTick(float dt) {
    if (EngineBlock == null)
      return;

    var ba = Api.World.BlockAccessor;

    // A broken engine is inert until repaired.
    if (IsBroken) {
      AvailablePower = 0f;
      if (_running) {
        _running = false;
        MarkDirty(true);
      }
      return;
    }

    var inlet = this.ConnectedNetworkAt<PipeNetwork>(
      EngineBlock.SteamInletPos(Pos),
      EngineBlock.SteamInletFace
    );
    float pressure =
      inlet?.State?.MediumType == "Steam" ? inlet.State.Pressure : 0f;
    InletPressure = pressure;

    // Sustained over-band running wears the engine toward a burst; recovers back in band.
    bool overPressure = pressure > BreakPressure;
    bool wasCounting = _overPressure.IsCounting;
    if (
      _overPressure.Update(
        overPressure,
        dt,
        IiexValues.EngineOverPressureSeconds
      )
    ) {
      Break();
      return;
    }
    if (overPressure || wasCounting != _overPressure.IsCounting)
      MarkDirty(true); // refresh the HUD countdown / clear it on recovery

    // Fixed steam draw while engaged; power scales with what the network can actually supply.
    float demand = PowerDemand;
    bool engaged = pressure >= EngagePressure && demand > 0f;
    float power = 0f;

    if (engaged && inlet != null) {
      float want = RunSteamRate * demand * dt;
      float used = inlet.TryConsumeGas(want, ba);
      float frac = want > 0f ? used / want : 0f;
      power = RunPower * demand * frac;
      // Condensate is a fixed per-engine rate scaled by how hard the engine runs, not the raw
      // steam volume consumed.
      float waterOut = RunWaterOutput * demand * frac * dt;
      if (waterOut > 0f)
        OutputCondensate(waterOut, ba);
    }

    AvailablePower = power;
    bool run = power > 0.001f;

    float newSpeed = run ? 0.5f + power : 1f;
    if (run != _running || Math.Abs(newSpeed - AnimationSpeed) > 0.05f) {
      AnimationSpeed = newSpeed;
      _running = run;
      MarkDirty(true); // sync running + speed to clients for the cycle animation
    }
  }

  /// <summary>Sends condensed water out the outlet: a pipe network with room takes it, else it spills.</summary>
  private void OutputCondensate(float amount, IBlockAccessor ba) {
    var outNet = this.ConnectedNetwork<PipeNetwork>(
      EngineBlock!.WaterOutletFace
    );
    bool piped = outNet?.TryProduceLiquid(amount, 90f, 0f, ba) == true;
    if (!piped)
      SpawnWaterSpill();
  }

  /// <summary>Jets water out of the outlet when the condensate has nowhere to go.</summary>
  private void SpawnWaterSpill() {
    if (Api is { Side: EnumAppSide.Server }) {
      ExParticles.WaterJet(Api.World, Pos, EngineBlock!.WaterOutletFace);
      ExSounds.SplashSound(Api.World, Pos);
    }
  }

  #endregion

  /// <summary>Per-variant animator cache key (also the shape selector); unique per block code + side.</summary>
  protected virtual string AnimCacheKey => Block.Code.Path;

  /// <summary>Shared teardown for removal and unload.</summary>
  private void Cleanup() {
    _animator?.Dispose();
    if (_engineClientTickId != 0)
      UnregisterGameTickListener(_engineClientTickId);
    // The server production tick is owned and torn down by the base.
    DisposeGearHum();
  }

  public override void OnBlockRemoved() {
    Cleanup();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    Cleanup();
    base.OnBlockUnloaded();
  }

  protected override void DeclareState(ExBlockState state) {
    state.Tree(
      "animSpeed",
      tree => tree.SetFloat("animSpeed", AnimationSpeed),
      (tree, _) => AnimationSpeed = tree.GetFloat("animSpeed", 1f)
    );
    // GraceTimer.ToTree/FromTree write one flat float, not a nested sub-tree.
    state.Tree(
      "overPressure",
      tree => _overPressure.ToTree(tree, "overPressure"),
      (tree, _) => _overPressure.FromTree(tree, "overPressure")
    );
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool wasRunning = _running;
    bool wasBroken = IsBroken;
    float wasSpeed = AnimationSpeed;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api is ICoreClientAPI && _animator is { Ready: true }) {
      // Breaking/repairing swaps the rendered mesh (piston subtree on/off).
      if (wasBroken != IsBroken) {
        RebuildEngineAnimator();
        ApplyPose();
      }
      // Re-poses when the run state or speed changes (see ApplyPose).
      else if (
        wasRunning != _running
        || Math.Abs(wasSpeed - AnimationSpeed) > 0.05f
      )
        ApplyPose();
    }
  }

  public override void GetBlockInfo(
    IPlayer forPlayer,
    System.Text.StringBuilder dsc
  ) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;

    if (IsBroken) {
      dsc.AppendLine(Lang.Get(IiexLang.EngineInfoBroken));
      return;
    }

    // Inlet pressure against the operating band, plus the steam drawn while running.
    dsc.AppendLine(Lang.Get("iiex:engine-info-clock-" + ClockState));
    if (IsRunning)
      dsc.AppendLine(
        Lang.Get(
          "iiex:engine-info-steam",
          ExMeasure.FlowRate(RunSteamRate, "F0")
        )
      );
    if (_overPressure.IsCounting)
      dsc.AppendLine(
        Lang.Get("iiex:engine-info-overpressure", OverPressureRemaining)
      );
  }

  /// <summary>Animator cache key for the current state; a broken engine uses a distinct "-broken" key.</summary>
  private string EngineCacheKey() =>
    IsBroken ? AnimCacheKey + "-broken" : AnimCacheKey;

  /// <summary>Rebuilds the animator with the broken or intact selective-element set for <see cref="EngineCacheKey"/>.</summary>
  private void RebuildEngineAnimator() =>
    _animator?.Rebuild(
      IsBroken
        ? GetBrokenSelectiveElements()
        : _animator.Rcc?.shape?.SelectiveElements
    );

  /// <summary>Elements whose subtrees are hidden while the engine is broken (the piston and part of the cylinder).</summary>
  protected virtual string[] BrokenHiddenElements => ["Cube21", "Piston"];

  private string[]? _brokenSelectiveElements;

  /// <summary>Selective-element list rendering the whole engine except <see cref="BrokenHiddenElements"/>; cached.</summary>
  private string[]? GetBrokenSelectiveElements() {
    if (_brokenSelectiveElements != null)
      return _brokenSelectiveElements;
    if (Api is not ICoreClientAPI capi || Block.Shape?.Base == null)
      return null;

    Shape? shape = ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(Block));
    if (shape?.Elements == null)
      return null;

    var list = new List<string>();
    foreach (var root in shape.Elements)
      if (root.Name != null)
        CollectVisible(root, root.Name, list);
    _brokenSelectiveElements = [.. list];
    return _brokenSelectiveElements;
  }

  // Emits one "<path>/*" per maximal clean subtree, recursing under any ancestor of a hidden element.
  private void CollectVisible(
    ShapeElement el,
    string path,
    List<string> outList
  ) {
    if (BrokenHiddenElements.Any(broken => broken == el.Name))
      return;
    if (!BrokenHiddenElements.Any(broken => SubtreeContains(el, broken))) {
      outList.Add(path + "/*");
      return;
    }
    if (el.Children != null)
      foreach (var c in el.Children)
        if (c.Name != null)
          CollectVisible(c, path + "/" + c.Name, outList);
  }

  private static bool SubtreeContains(ShapeElement el, string name) {
    if (el.Name == name)
      return true;
    if (el.Children != null)
      foreach (var c in el.Children)
        if (SubtreeContains(c, name))
          return true;
    return false;
  }

  #endregion

  #region Pose

  /// <summary>Refreshes the engine pose. Call after the running state changes.</summary>
  public void RefreshPose() => ApplyPose();

  /// <summary>Sets whether the engine is actively running (drives the cycle animation).</summary>
  public void SetRunning(bool running) {
    if (_running == running)
      return;
    _running = running;
    ApplyPose();
  }

  private void ApplyPose() {
    _animator?.Pose(util => {
      util.StopAnimation("idlepump");
      util.StopAnimation("cyclepump");

      bool run = _running;
      float speed = AnimationSpeed;
      string code = run ? "cyclepump" : "idlepump";

      util.StartAnimation(
        new AnimationMetaData {
          Animation = code,
          Code = code,
          AnimationSpeed = run ? speed : 1f,
          EaseInSpeed = 3f,
          EaseOutSpeed = 3f,
        }.Init()
      );
    });
  }

  /// <summary>Current frame + total frames of the engine's running cycle animation (client-side).</summary>
  private (float frame, int total) ReadCycleFrame() {
    if (
      Api is not ICoreClientAPI
      || _animator?.AnimUtil?.animator is not { } animator
    )
      return (0f, 0);
    var st = animator.GetAnimationState("cyclepump");
    if (st?.Animation == null)
      return (0f, 0);
    return (st.CurrentFrame, st.Animation.QuantityFrames);
  }

  /// <summary>
  /// Fast client tick: fires per-stroke piston sounds as the cycle crosses its up/down keyframes,
  /// and vents cylinder steam while running above break pressure.
  /// </summary>
  private void OnEngineClientTick(float dt) {
    if (!_running) {
      _lastCycleFrame = -1f;
      StopGearHum();
    } else {
      StartGearHum();

      var (frame, total) = ReadCycleFrame();
      if (total > 1) {
        if (_lastCycleFrame >= 0f) {
          PistonCycleSounds.Fire(
            Api.World,
            Pos,
            _lastCycleFrame,
            frame,
            total,
            SoundVolumeFactor
          );
          if (
            _running
            && CylinderSteamPuffCount > 0
            && PistonCycleSounds.CrossedUpStroke(_lastCycleFrame, frame, total)
          )
            ExParticles.SteamPuff(
              Api.World,
              EngineBlock!.CylinderVentPos(Pos),
              CylinderSteamPuffCount
            );
        }
        _lastCycleFrame = frame;
      }
    }

    // Over break pressure: vents a constant plume, throttled to every 200ms.
    if (
      _overPressure.IsCounting
      && Api.World.ElapsedMilliseconds - _overSteamMs >= 200
    ) {
      _overSteamMs = Api.World.ElapsedMilliseconds;
      ExParticles.SteamPuff(Api.World, EngineBlock!.CylinderVentPos(Pos), 3);
    }
  }

  /// <summary>Starts the gear hum at the gear housing, or keeps it running.</summary>
  private void StartGearHum() {
    _gearSound.Volume = 0.5f * SoundVolumeFactor;
    // Pitched down to sit under the per-stroke piston sounds.
    _gearSound.Pitch = 0.65f * SoundPitchFactor;
    _gearSound.Update(Api, EngineBlock?.GearHousingPos(Pos) ?? Pos, true);
  }

  /// <summary>Stops the gear hum; it stays loaded to resume on restart.</summary>
  private void StopGearHum() => _gearSound.Update(Api, Pos, false);

  /// <summary>Stops and releases the gear hum on block removal/unload.</summary>
  private void DisposeGearHum() => _gearSound.Dispose();

  #endregion
}
