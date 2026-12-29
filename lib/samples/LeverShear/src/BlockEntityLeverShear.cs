using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace LeverShear;

/// <summary>The shear's state: the piece in the jaw and the cuts made on it. A wooden axle on the tail cell's port turns
/// the shaft, and each turn that passes while a player feeds the piece is one cut.</summary>
[BlockEntityRegister]
public class BlockEntityLeverShear
  : BlockEntityProductionMachine,
    IMotionSource {
  /// <summary>The machine key its jobs in <c>config/jobs/shear/</c> name.</summary>
  public const string Machine = "levershear:shear";

  // Frames of the shape's cycle clip, one turn of the shaft.
  private const int CycleFrames = 24;

  private static readonly MotionState Rest = new([]);

  [Persist("piece")]
  private ItemStack? _piece;

  [Persist("cuts")]
  private int _cuts;

  // Radians the shaft has turned since the last cut.
  private float _turned;

  // Who fed the piece since the last production tick; each step of the hold sets it again.
  private IPlayer? _feeder;

  /// <summary>The piece in the jaw, null when it is empty.</summary>
  public ItemStack? Piece => _piece;

  /// <summary>Cuts made on <see cref="Piece"/>.</summary>
  public int Cuts => _cuts;

  /// <summary>Whether every stage is paid.</summary>
  public bool IsBuilt => StructureStanding.Of(this).IsBuilt;

  protected override int ProductionTickMs => 250;

  // The construction behaviour holds production until every stage is paid.
  protected override bool CanRunProduction => true;

  // No box of the machine moves.
  MotionState? IMotionSource.Motion => Rest;

  private BEBehaviorMPFillerPort? Port() =>
    Api
      .World.BlockAccessor.GetBlockEntity(
        ExOrientation.GlobalPos(
          Pos,
          0,
          0,
          1,
          ((BlockLeverShear)Block).StructureAngle
        )
      )
      ?.GetBehavior<BEBehaviorMPFillerPort>();

  private static StrokeJob? JobOf(ItemStack? piece) =>
    StrokeJobs.For(
      JobRegistry.Shared,
      Machine,
      null,
      piece?.Collectible.Code.ToString(),
      null,
      null
    );

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    GetBehavior<BEBehaviorMotion>()!.Drive(new MotionSetup { State = Drawn });
  }

  private MotionState? Drawn() =>
    Port() is { } port
      ? new MotionState([
        new MotionClip(
          "cycle",
          MPAnim.FrameFromAngle(port.DrivenAngleRad, CycleFrames)
        ),
      ])
      : null;

  /// <summary>Lays one item of the player's hand in the empty jaw.</summary>
  /// <returns>False when the jaw is full or the shear has no job for the held item.</returns>
  public bool Lay(IPlayer player) {
    ItemSlot hand = player.InventoryManager.ActiveHotbarSlot;
    if (_piece != null || JobOf(hand.Itemstack) == null)
      return false;
    if (Api.Side == EnumAppSide.Server) {
      _piece = hand.TakeOut(1);
      _cuts = 0;
      hand.MarkDirty();
      MarkDirty();
    }
    return true;
  }

  /// <summary>Holds the piece to the blades until the next production tick.</summary>
  /// <returns>False when the jaw or the player's hand does not allow it.</returns>
  public bool Feed(IPlayer player) {
    if (_piece == null || !player.InventoryManager.ActiveHotbarSlot.Empty)
      return false;
    _feeder = player;
    return true;
  }

  protected override void OnProductionTick(float dt) {
    IPlayer? feeder = _feeder;
    _feeder = null;
    if (feeder == null || Port() is not { IsTurning: true } port)
      return;
    _turned += port.Speed * BEBehaviorMpTakeoff.RadSPerVanillaUnit * dt;
    for (; _turned >= GameMath.TWOPI; _turned -= GameMath.TWOPI)
      Cut(feeder);
  }

  private void Cut(IPlayer feeder) {
    if (JobOf(_piece) is not { } job)
      return;
    MarkDirty();
    if (++_cuts < job.Strokes)
      return;
    var product = new ItemStack(
      Api.World.GetItem(new AssetLocation(job.Output)),
      job.Count
    );
    // The nails keep the heat of the plate.
    product.Collectible.SetTemperature(
      Api.World,
      product,
      _piece!.Collectible.GetTemperature(Api.World, _piece)
    );
    _piece = null;
    _cuts = 0;
    Api.World.GiveOrDrop(feeder, product, Pos.ToVec3d().Add(0.5, 1, 0.5));
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (_piece != null)
      Api.World.SpawnItemEntity(_piece, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    _piece = null;
    base.OnBlockBroken(byPlayer);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsBuilt)
      return;
    if (_piece == null) {
      dsc.AppendLine(Lang.Get("levershear:shear-info-lay"));
      return;
    }
    dsc.AppendLine(_piece.GetName());
    dsc.AppendLine(
      Lang.Get("levershear:shear-info-cuts", _cuts, JobOf(_piece)?.Strokes ?? 0)
    );
    if (Port() is not { IsTurning: true })
      dsc.AppendLine(Lang.Get("levershear:shear-info-rest"));
  }
}
