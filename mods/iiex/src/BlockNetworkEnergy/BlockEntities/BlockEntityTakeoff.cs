using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// Block entity for <see cref="BlockTakeoff"/>: the load the vanilla face puts on the iron run through the iron cell's
/// node, with the turning pinion and pit wheel drawn at the angle of that run.
/// </summary>
[BlockEntityRegister]
public class BlockEntityTakeoff : BlockEntity, IMpEnergyConsumer, IMotionSource {
  // Iron turns of the main in one cycle clip: the pit wheel turns once to the pinion's three.
  private const int ClipTurns = 3;

  private const int ClipFrames = 108;

  private readonly BEBehaviorTurningParts _turning;
  private readonly BEBehaviorMotion _motion;
  private bool _mainJoined;

  // What DrawnMotion answers, filled in place so a frame allocates nothing: main thread, read before the next call.
  private readonly MotionClip[] _clip = new MotionClip[1];
  private MotionState? _drawn;

  /// <summary>True once the player has finished the construction stages.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>True once the main length is fitted, which is when the iron cell joins the shafts at the block's two
  /// faces into one run.</summary>
  public bool MainFitted => IsConstructed;

  /// <summary>The take-off link on the vanilla cell, or null before that cell has its behaviour.</summary>
  public BEBehaviorTakeoffPort? Link =>
    Api
      ?.World.BlockAccessor.GetBlockEntity(Pos.UpCopy())
      ?.GetBehavior<BEBehaviorTakeoffPort>();

  public BlockEntityTakeoff() {
    _turning = new BEBehaviorTurningParts(this);
    _turning.UseParts([]);
    Behaviors.Add(_turning);
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _motion.Drive(new MotionSetup { State = DrawnMotion });
    _motion.WarmStages();
    if (api.Side == EnumAppSide.Server && MainFitted) {
      _mainJoined = true;
      RebuildRun();
    }
  }

  /// <summary>Torque (N*m) the vanilla network loads the iron run with at the main: the take-off link's, nothing
  /// until the block is built.</summary>
  /// <param name="speed">The iron node's speed, rad/s.</param>
  public float LoadTorque(float speed) =>
    IsConstructed ? Link?.LoadTorque(speed) ?? 0f : 0f;

  MotionState? IMotionSource.Motion => MotionState.At("cycle", CycleFrame());

  private float CycleFrame() =>
    FrameAt(_turning.NodeAngleRad(0), Block.Shape.rotateY);

  private MotionState DrawnMotion() {
    _clip[0] = new MotionClip("cycle", CycleFrame());
    return _drawn ??= new MotionState(_clip);
  }

  /// <summary>The cycle clip's frame at the run's angle, drawn in the sense a vanilla axle on the face the block's
  /// side puts the main's +Z end on turns.</summary>
  /// <param name="nodeAngleRad">The run's signed, unwrapped angle at the main in rad.</param>
  /// <param name="rotateY">The block's shape rotation about Y in degrees.</param>
  /// <returns>The frame, 0 to <see cref="ClipFrames"/>.</returns>
  internal static float FrameAt(double nodeAngleRad, float rotateY) =>
    GameMath.Mod(
      (float)(
        nodeAngleRad
        * RunTurn.Sign(rotateY)
        / (ClipTurns * GameMath.TWOPI)
        * ClipFrames
      ),
      ClipFrames
    );

  /// <summary>Redraws the built parts when the exchange brings another block.</summary>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _motion.Refresh();
  }

  public override void MarkDirty(
    bool redrawOnClient = false,
    IPlayer? skipPlayer = null
  ) {
    base.MarkDirty(redrawOnClient, skipPlayer);
    if (Api?.Side != EnumAppSide.Server || MainFitted == _mainJoined)
      return;
    _mainJoined = MainFitted;
    RebuildRun();
  }

  private void RebuildRun() =>
    Api!
      .ModLoader.GetModSystem<BlockNetworkModSystem>()
      .RebuildFromRoot(
        Api.World.BlockAccessor,
        ExOrientation.GlobalPos(
          Pos,
          -1,
          1,
          0,
          (Block as BlockTakeoff)?.StructureAngle ?? 0
        ),
        "mpshaft"
      );

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;
    Link?.GetBlockInfo(forPlayer, dsc);
  }
}
