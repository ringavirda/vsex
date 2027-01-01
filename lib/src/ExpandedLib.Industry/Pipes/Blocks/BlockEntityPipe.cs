using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Pipes;

/// <summary>
/// Block entity for all pipe blocks. Implements <see cref="IPipeNode"/> by delegating to the
/// owning <see cref="PipeNetwork"/> - the BE holds no network state and never broadcasts directly.
/// </summary>
[BlockEntityRegister]
public class BlockEntityPipe : BlockEntityNetworkNode, IPipeNode {
  /// <summary>The network type this cell joins. A subclass answering a type other than "pipe" leaves
  /// its cell out of every lumped run.</summary>
  public override string NetworkType {
    get => "pipe";
    set { }
  }

  /// <summary>Gas temperature ( deg C) of this pipe's network, cached from the last broadcast; every pipe
  /// in a run reports the same value.</summary>
  public float Temperature { get; protected set; }

  /// <summary>Current medium of this pipe's network ("Air"/"Steam"/"Exhaust"/"Water", or
  /// "" when empty), cached from the last network broadcast.</summary>
  public string Medium { get; protected set; } = "";

  /// <summary>Whether this pipe's network currently carries water and not a gas.</summary>
  public bool IsLiquid => ExLiquids.Taxonomy.IsLiquid(Medium);

  /// <summary>Absolute pressure (atm, 1 = ambient) of this pipe's network, cached from the last broadcast - the volume
  /// ratio for a gas, or the pump-set pressure for a water line.</summary>
  public float Pressure { get; protected set; }

  /// <summary>Client-synced gas volume (L) in this pipe's network.</summary>
  public float Volume => _clientVolume;

  /// <summary>Client-synced maximum volume (L) of this pipe's network at its current node count.</summary>
  public float MaxVolume => _clientMaxVolume;

  /// <summary>Client-synced flow (L/s) through this pipe's network, smoothed over a few seconds.</summary>
  public float FlowRate => _clientFlowRate;

  /// <summary>Client-synced count of open ends this pipe's network leaks from.</summary>
  public int OpenEnds => _openingsCount;

  // Client-side display data populated from network broadcasts.
  protected float _clientVolume;
  protected float _clientMaxVolume;
  protected int _openingsCount;
  protected float _clientFlowRate;
  private float _clientHeldPressure;
  private float _clientPassedFlow;

  // The run last synced; null before the first broadcast.
  private PipeNetworkState? _lastSync;

  /// <summary>The run as this pipe last synced it, what its readout prints.</summary>
  protected PipeNetworkState ShownRun =>
    new() {
      Volume = _clientVolume,
      MaxVolume = _clientMaxVolume,
      Temperature = Temperature,
      MediumType = Medium,
      OpeningsCount = _openingsCount,
      FlowRate = _clientFlowRate,
      Pressure = Pressure,
      HeldPressure = _clientHeldPressure,
      PassedFlow = _clientPassedFlow,
    };

  #region IPipeNode

  /// <inheritdoc/>
  public virtual bool TryProduce(
    float volume,
    float temperature,
    string gasType = "Air",
    float maxOutputPressure = 1.0f,
    bool bypassLeakCap = false
  ) {
    if (NetworkSystem?.GetNetworkAt(Pos) is not PipeNetwork gasNet)
      return false;
    return gasNet.TryProduceGas(
      volume,
      temperature,
      gasType,
      Api.World.BlockAccessor,
      maxOutputPressure: maxOutputPressure,
      bypassLeakCap: bypassLeakCap
    );
  }

  /// <inheritdoc/>
  public virtual float TryConsume(float requestedVolume) =>
    NetworkSystem?.GetNetworkAt(Pos) is not PipeNetwork pipeNet
      ? 0f
      : pipeNet.TryConsumeGas(requestedVolume, Api.World.BlockAccessor);

  #endregion

  #region Ambient sound

  private const double AmbientChance = 0.08;
  private long _ambientTickId;
  private long _ambientSoundMs;
  private ExSoundLoop? _drawLoop;
  private BlockPos? _chimneyPos;
  private long _drawLoopTickId;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // Client ambience for pressurised gas (lava-like bubble) or water (creek-like trickle).
    if (api.Side != EnumAppSide.Client)
      return;
    _ambientTickId = RegisterGameTickListener(OnAmbientTick, 1000);
    if (Block is IChimneyVentable) {
      _drawLoop = new ExSoundLoop(ExSounds.Fire, 0.3f, 20f);
      _chimneyPos = Pos.UpCopy();
      _drawLoopTickId = RegisterGameTickListener(OnDrawLoopTick, 250);
    }
  }

  /// <summary>Whether a vented piece is drawing its run up a chimney: it is
  /// <see cref="IChimneyVentable"/>, open on top under a chimney, carries a gas, and the run's
  /// synced flow is above zero.</summary>
  internal static bool DrawsUpChimney(
    bool ventable,
    bool topConnector,
    Block? above,
    bool liquid,
    float flowRate
  ) =>
    ventable
    && topConnector
    && ChimneyVent.IsChimney(above)
    && !liquid
    && flowRate > 0f;

  private void OnDrawLoopTick(float dt) =>
    _drawLoop?.Update(
      Api,
      _chimneyPos!,
      DrawsUpChimney(
        true,
        HasConnectorAt(BlockFacing.UP),
        Api.World.BlockAccessor.GetBlock(_chimneyPos!),
        IsLiquid,
        _clientFlowRate
      )
    );

  private void DisposeDrawLoop() {
    if (_drawLoopTickId != 0) {
      UnregisterGameTickListener(_drawLoopTickId);
      _drawLoopTickId = 0;
    }
    _drawLoop?.Dispose();
  }

  /// <summary>Whether a run plays the lava-like bubble: a gas other than air above 1 atm.</summary>
  internal static bool BubblesUnderPressure(
    bool liquid,
    float pressure,
    string medium
  ) =>
    !liquid
    && pressure > 1f
    && !string.Equals(medium, "Air", StringComparison.OrdinalIgnoreCase);

  /// <summary>Sparse per-pipe ambience: each pipe has a small chance to play each second at short
  /// range, and never while its previous clip is still playing.</summary>
  private void OnAmbientTick(float dt) {
    var world = Api.World;
    if (world.Rand.NextDouble() >= AmbientChance)
      return;
    if (BubblesUnderPressure(IsLiquid, Pressure, Medium))
      ExSounds.PlayLoop(
        world,
        Pos,
        ExSounds.Lava,
        ref _ambientSoundMs,
        ExSounds.ClipLengthMs(ExSounds.Lava),
        0.25f,
        7f
      );
    if (IsLiquid && (_clientVolume > 0.01f || _clientFlowRate > 0.01f))
      ExSounds.PlayLoop(
        world,
        Pos,
        ExSounds.Creek,
        ref _ambientSoundMs,
        ExSounds.ClipLengthMs(ExSounds.Creek),
        0.25f,
        7f
      );
  }

  public override void OnBlockRemoved() {
    if (_ambientTickId != 0)
      UnregisterGameTickListener(_ambientTickId);
    DisposeDrawLoop();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    if (_ambientTickId != 0)
      UnregisterGameTickListener(_ambientTickId);
    DisposeDrawLoop();
    base.OnBlockUnloaded();
  }

  #endregion

  #region Leak particles

  /// <summary>Emits a gas wisp from each open-ended connector while the pool bleeds;
  /// <paramref name="intensity"/> (0..1) scales density with the leak rate.</summary>
  public void SpawnGasLeak(BlockFacing[] openFaces, float intensity) =>
    SpawnGasLeakAt(Api.World, Pos, openFaces, intensity);

  internal static void SpawnGasLeakAt(
    IWorldAccessor world,
    BlockPos pos,
    BlockFacing[] openFaces,
    float intensity
  ) {
    if (openFaces.Length == 0)
      return;

    foreach (var face in openFaces)
      ExParticles.GasLeak(world, pos, face, intensity);

    // Sound for pressurised gas escaping an open pipe end.
    ExSounds.PlayAt(world, pos, ExSounds.Swoosh, range: 24f, volume: 0.6f);
  }

  /// <summary>Sprays water out of each open-ended connector while the pool leaks (density scaled by
  /// <paramref name="intensity"/> 0..1).</summary>
  public void SpawnLiquidLeak(BlockFacing[] openFaces, float intensity = 1f) {
    if (openFaces.Length == 0)
      return;

    foreach (var face in openFaces)
      ExParticles.WaterJet(Api.World, Pos, face, intensity);

    ExSounds.SplashSound(Api.World, Pos);
  }

  /// <summary>Routes leak feedback to the liquid or gas effect for the medium in the network.</summary>
  public override void OnLeak(
    BlockFacing[] leakingFaces,
    bool isLiquid,
    float intensity
  ) {
    if (isLiquid)
      SpawnLiquidLeak(leakingFaces, intensity);
    else
      SpawnGasLeak(leakingFaces, intensity);
  }

  #endregion

  #region Network updates

  public override void OnNetworkUpdate(object? state) {
    base.OnNetworkUpdate(state);

    PipeNetworkState run = state is PipeNetworkState broadcast
      ? PipeReadout.Copy(broadcast)
      : new() {
        Temperature = IndustryValues.PipeAmbientTemperature,
        MediumType = "",
      };
    Temperature = run.Temperature;
    Medium = run.MediumType;
    Pressure = run.Pressure;

    if (PipeReadout.Differs(_lastSync, run)) {
      _clientVolume = run.Volume;
      _clientMaxVolume = run.MaxVolume;
      _openingsCount = run.OpeningsCount;
      _clientFlowRate = run.FlowRate;
      _clientHeldPressure = run.HeldPressure;
      _clientPassedFlow = run.PassedFlow;
      _lastSync = run;
      MarkDirty();
    }
  }

  #endregion

  #region Persistence hooks

  protected override bool IsNetworkStateMeaningful(object? state) =>
    state is PipeNetworkState s && (s.Volume > 0f || s.FlowRate > 0f);

  protected override object? DeserializeNetworkState(ITreeAttribute tree) {
    float vol = tree.GetFloat("vol");
    if (vol <= 0f)
      return null;
    return new PipeNetworkState {
      Volume = vol,
      MaxVolume = tree.GetFloat("max"),
      Temperature = tree.GetFloat("temp", 20f),
      MediumType = tree.GetString("medium", ""),
      OpeningsCount = tree.GetInt("openings"),
      FlowRate = tree.GetFloat("flow"),
      Pressure = tree.GetFloat("pressure"),
      FeedPressure = tree.GetFloat("feedPressure"),
    };
  }

  protected override void SerializeNetworkState(
    ITreeAttribute tree,
    object? state
  ) {
    if (state is PipeNetworkState s) {
      tree.SetFloat("vol", s.Volume);
      tree.SetFloat("max", s.MaxVolume);
      tree.SetFloat("temp", s.Temperature);
      tree.SetString("medium", s.MediumType);
      tree.SetInt("openings", s.OpeningsCount);
      tree.SetFloat("flow", s.FlowRate);
      tree.SetFloat("pressure", s.Pressure);
      tree.SetFloat("feedPressure", s.FeedPressure);
      tree.SetFloat("held", s.HeldPressure);
      tree.SetFloat("passed", s.PassedFlow);
    }
  }

  #endregion

  #region Caps

  private int _capKey;

  private IReadOnlyList<BlockFacing> CappedFaces() =>
    GetBehavior<BEBehaviorAssembled>() is { } assembled
      ? [.. BlockFacing.ALLFACES.Where(face => assembled.CapAt(face) != null)]
      : [];

  /// <summary>The mesh key of the faces this piece is capped on, 0 when none (<see cref="PipeCapOverlays.Key"/>).</summary>
  internal int CapKey => PipeCapOverlays.Key(CappedFaces());

  /// <summary>The cap overlays this piece draws, one per capped face.</summary>
  internal IReadOnlyList<PipeCapOverlay> CapOverlays() =>
    PipeCapOverlays.For(CappedFaces());

  /// <inheritdoc/>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Block is BlockPipe pipe && Api is ICoreClientAPI capi)
      foreach (MeshData mesh in pipe.CapMeshes(capi, tesselator, CappedFaces()))
        mesher.AddMeshData(mesh);
    return base.OnTesselation(mesher, tesselator);
  }

  #endregion

  #region Serialization

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    // Keeps the synced display fields present even when _savedNetworkState is null (empty network).
    tree.SetFloat("temp", Temperature);
    tree.SetString("medium", Medium);
    tree.SetFloat("pressure", Pressure);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving); // calls DeserializeNetworkState -> _savedNetworkState

    // Populate client display fields from the same tree keys for rendering.
    _clientVolume = tree.GetFloat("vol");
    _clientMaxVolume = tree.GetFloat("max");
    Temperature = tree.GetFloat("temp", 20f);
    Medium = tree.GetString("medium", "");
    _openingsCount = tree.GetInt("openings");
    _clientFlowRate = tree.GetFloat("flow");
    _clientHeldPressure = tree.GetFloat("held");
    _clientPassedFlow = tree.GetFloat("passed");
    Pressure = tree.GetFloat("pressure");

    if (Api?.Side == EnumAppSide.Client && CapKey != _capKey) {
      _capKey = CapKey;
      MarkDirty(true);
    }
  }

  #endregion

  #region HUD

  /// <summary>Appends the run's readout, each line only where the block's <c>infoLines</c> allow it.
  /// The leaking line shows only while the run has open ends
  /// and holds air to lose, the condition under which <see cref="PipeNetwork"/> sprays leak particles; an empty open
  /// run shows none. A block that answers <see cref="BlockPipe.WriteRunInfo"/> writes the readout instead.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    foreach (var behavior in Behaviors) {
      try {
        behavior.GetBlockInfo(forPlayer, dsc);
      } catch { }
    }

    if (Block is BlockPipe written && written.WriteRunInfo(this, dsc))
      return;

    PipeReadout.Append(this, dsc, ShownRun);
  }

  #endregion
}
