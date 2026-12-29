using System;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.ManualPump.BlockEntities;

/// <summary>
/// Hand-cranked fluid pump, worked by holding right-click; moves water from input to output at a
/// fixed 1 atm. The <see cref="BlockEntityFluidIntake"/> on the input network is the generator, not
/// the pump itself.
/// </summary>
[BlockEntityRegister]
public class BlockEntityManualFluidPump : ExBlockEntity {
  // --- Synced run state (server-authoritative, mirrored to clients for animation/sound) ---
  /// <summary>True while a player is actively cranking the pump (holding right-click).</summary>
  [Persist("pumping")]
  private bool _pumping;

  /// <summary>True while the pump has an active intake on its input line and is moving water.</summary>
  [Persist("drawingWater")]
  private bool _drawingWater;

  // Server-side watchdog: world ms of the last interaction step; the tick stops the pump if the
  // stop event was missed (teleport, death, disconnect mid-hold).
  private long _lastStepMs;

  // --- Client animation + sound ---
  private ToggleAnimator? _toggle;
  private bool _animPumping;
  private long _clientTickId;
  private readonly ExSoundLoop _grindSound = new(ExSounds.MetalGrinding, 0.35f);
  private readonly ExSoundLoop _waterSound = new(ExSounds.Watering);

  /// <summary>Horizontal placement angle (north 0, west 90, south 180, east 270).</summary>
  private int Angle => ExOrientation.AngleFromSide(Block.Variant["side"]);

  /// <summary>The input (water source) connector face - south in the north orientation.</summary>
  private BlockFacing InputFace =>
    ExOrientation.RotateFacing(BlockFacing.SOUTH, Angle);

  /// <summary>The output (delivery) connector face - north in the north orientation.</summary>
  private BlockFacing OutputFace =>
    ExOrientation.RotateFacing(BlockFacing.NORTH, Angle);

  public BlockEntityManualFluidPump() {
    Behaviors.Add(new BEBehaviorFastForward(this, OnServerTick, 1000));
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);

    if (api.Side == EnumAppSide.Server) {
      // Ignore persisted run state; nobody is holding the button right after load.
      _pumping = false;
      _drawingWater = false;
    } else {
      _toggle = new ToggleAnimator(this, BuildAnimator);
      _toggle.Initialize(() => ApplyAnim(_pumping));
      _animPumping = _pumping;
      _clientTickId = RegisterGameTickListener(OnClientTick, 250);
    }
  }

  #region Interaction (driven by the block / top filler)

  /// <summary>Begins (or keeps alive) a crank started by a right-click hold on the pump.</summary>
  public void OnPumpStart() {
    _lastStepMs = Api.World.ElapsedMilliseconds;
    if (_pumping)
      return;
    _pumping = true;
    if (Api.Side == EnumAppSide.Server)
      MarkDirty();
  }

  /// <summary>Keeps the crank alive while the button is held (refreshes the watchdog).</summary>
  public void OnPumpStep() => _lastStepMs = Api.World.ElapsedMilliseconds;

  /// <summary>Ends the crank when the button is released.</summary>
  public void OnPumpStop() => StopPumping();

  private void StopPumping() {
    if (!_pumping && !_drawingWater)
      return;
    _pumping = false;
    _drawingWater = false;
    if (Api.Side == EnumAppSide.Server)
      MarkDirty();
  }

  #endregion

  #region Server work

  private void OnServerTick(float dt) {
    if (FastForward.Replaying) {
      StopPumping();
      return;
    }

    if (!_pumping)
      return;

    // Watchdog: covers a missed stop event (held interaction stopped refreshing the timestamp).
    if (Api.World.ElapsedMilliseconds - _lastStepMs > 1200) {
      StopPumping();
      return;
    }

    DoWork(dt);
  }

  /// <summary>Moves water from the input line to the output line; the standing water moves out
  /// first, capped by the output's free capacity, and the intake refills after.</summary>
  private void DoWork(float dt) {
    var ba = Api.World.BlockAccessor;
    PipeNetwork? inputNet = ConnectedNetwork(InputFace);
    PipeNetwork? outputNet = ConnectedNetwork(OutputFace);

    // The intake is the generator; with none on the input line the crank turns but moves nothing.
    BlockEntityFluidIntake? intake = FluidPumpCore.FindIntake(ba, inputNet);
    bool drawing = intake != null;
    if (drawing) {
      float amount = IiexValues.ManualPumpWaterPerSecond * dt;
      float move = Math.Min(
        amount,
        FluidPumpCore.OutputFreeCapacity(outputNet)
      );
      float drawn = inputNet?.TryConsumeLiquid(move, ba) ?? 0f;
      if (drawn > 0f)
        // Hand-cranked head is a fixed 1 atm.
        outputNet?.TryProduceLiquid(
          drawn,
          ExlibValues.AmbientTemperature,
          1f,
          ba
        );
      intake!.ProduceWater(amount, ExlibValues.AmbientTemperature, ba);
    }

    if (drawing != _drawingWater) {
      _drawingWater = drawing;
      MarkDirty();
    }
  }

  /// <summary>The pipe network across one of the pump's connector faces (only when a pipe there
  /// faces back), or <c>null</c>.</summary>
  private PipeNetwork? ConnectedNetwork(BlockFacing connectorFace) =>
    this.ConnectedNetwork<PipeNetwork>(connectorFace);

  #endregion

  #region Client animation + sound

  private void OnClientTick(float dt) {
    if (_pumping != _animPumping) {
      _animPumping = _pumping;
      ApplyAnim(_pumping);
    }
    UpdateSounds();
  }

  /// <summary>Builds the animator from the block's shape through the shared toggle helper.</summary>
  private void BuildAnimator(BEBehaviorAnimatable animatable) {
    MeshData meshData = animatable.animUtil.CreateMesh(
      Block.Code.Path,
      null,
      out Shape resolvedShape,
      null,
      new TesselationMetaData()
    );
    animatable.animUtil.InitializeAnimator(
      Block.Code.Path,
      meshData,
      resolvedShape,
      new Vec3f(0, Block.Shape.rotateY, 0)
    );
  }

  /// <summary>
  /// Holds one animation at a time: <c>cycle</c> while cranked, <c>idle</c> otherwise. Keeping one
  /// active stops the animator mesh from vanishing.
  /// </summary>
  private void ApplyAnim(bool running) {
    _toggle?.Pose(util => {
      if (running) {
        util.StopAnimation("idle");
        util.StartAnimation(
          new AnimationMetaData {
            Animation = "cycle",
            Code = "cycle",
            AnimationSpeed = 1f,
            EaseInSpeed = 1f,
            EaseOutSpeed = 5f,
          }.Init()
        );
      } else {
        util.StopAnimation("cycle");
        util.StartAnimation(
          new AnimationMetaData {
            Animation = "idle",
            Code = "idle",
            AnimationSpeed = 1f,
            EaseInSpeed = 1f,
            EaseOutSpeed = 5f,
          }.Init()
        );
      }
    });
  }

  /// <summary>
  /// Drives the two looping work sounds from the synced state: a muted iron grind whenever the
  /// pump is cranked, and a watering loop on top of it only while it is actually drawing water.
  /// </summary>
  private void UpdateSounds() {
    _grindSound.Update(Api, Pos, _pumping);
    _waterSound.Update(Api, Pos, _drawingWater);
  }

  private void DisposeSounds() {
    _grindSound.Dispose();
    _waterSound.Dispose();
  }

  #endregion

  #region Persistence + lifecycle

  public override void OnBlockRemoved() {
    if (_clientTickId != 0)
      UnregisterGameTickListener(_clientTickId);
    DisposeSounds();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    if (_clientTickId != 0)
      UnregisterGameTickListener(_clientTickId);
    DisposeSounds();
    base.OnBlockUnloaded();
  }

  #endregion
}
