using System.Linq;
using System.Numerics;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;

/// <summary>The puddling damper's pull. It saves only its construction: the ring stands as the damper of the
/// chimney top its chain runs to.</summary>
[BlockEntityRegister]
public class BlockEntityPuddlingPull : BlockEntityFurnacePart {
  // Cells over the pull the lever's eye can hang at.
  private const int LowestEye = 9;
  private const int HighestEye = 16;

  // Voxels of the pull's shape facing north: the ring's pivot.
  internal static readonly Vector3 RingRest = new(6f, 12.46f, 3f);

  private BEBehaviorMotion? Motion => GetBehavior<BEBehaviorMotion>();

  /// <summary>Whether every construction stage is built.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the part is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    GetBehavior<ExRightClickConstructable>()?.GetConstructionInteractionHelp();

  /// <summary>The first chimney top straight above, facing this way, whose lever's eye hangs over this cell; null
  /// where none stands.</summary>
  internal BlockEntityPuddlingTop? TopAbove {
    get {
      for (int up = LowestEye; up <= HighestEye; up++) {
        BlockPos at = Pos.UpCopy(up);
        if (
          BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityPuddlingTop>(
            Api.World,
            at
          )
            is { } top
          && top.Block.Variant["side"] == Block.Variant["side"]
          && top.EyeCell.Equals(at)
        )
          return top;
      }
      return null;
    }
  }

  /// <summary><see cref="TopAbove"/> when its chain is hung to this cell, else null.</summary>
  internal BlockEntityPuddlingTop? ChainedTop =>
    TopAbove is { Chain: > 0 } top && top.Pos.Y - Pos.Y == top.ChainDrop
      ? top
      : null;

  /// <summary>Whether two full blocks stand one on another between this cell and the eye of
  /// <paramref name="top"/>.</summary>
  internal bool ChainBlocked(BlockEntityPuddlingTop top) {
    IBlockAccessor blocks = Api.World.BlockAccessor;
    bool under = false;
    for (BlockPos at = Pos.UpCopy(); at.Y < top.Pos.Y; at.Up()) {
      bool full =
        blocks.GetBlock(at).Id != 0
        && BlockFacing.ALLFACES.All(face =>
          FillerFaces.Solid(blocks, at, face)
        );
      if (full && under)
        return true;
      under = full;
    }
    return false;
  }

  /// <summary>Whether a pulley, a line or bevel gear, or a cell of one's ring stands between this cell and the eye
  /// of <paramref name="top"/>.</summary>
  internal bool PartInColumn(BlockEntityPuddlingTop top) {
    IBlockAccessor blocks = Api.World.BlockAccessor;
    for (BlockPos at = Pos.UpCopy(); at.Y < top.Pos.Y; at.Up()) {
      BlockEntity? part = blocks.GetBlockEntity(at);
      if (part is BlockEntityStructureFiller { Principal: { } principal })
        part = blocks.GetBlockEntity(principal);
      if (
        part is not null
        && (
          part.Block is BlockCastIronLineGearShaft or BlockCastIronBevel
          || part.GetBehavior<BEBehaviorPulley>() is { Fitted: true }
        )
      )
        return true;
    }
    return false;
  }

  /// <summary>Hangs the chain, unpaid, to a built top above that has none and that a player's click would
  /// reach.</summary>
  internal void HangRemaining() {
    if (
      !IsConstructed
      || TopAbove is not { Chain: 0, IsConstructed: true } top
      || ChainBlocked(top)
      || PartInColumn(top)
    )
      return;
    int drop = top.Pos.Y - Pos.Y;
    top.Hang(BlockEntityPuddlingTop.LengthsFor(drop), drop);
  }

  private string Clip => ChainedTop?.IsOpen == true ? "open" : "closed";

  protected override bool BuildsToggleAnimator => false;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (this.IsOverAir() || Motion is not { } motion)
      return;
    motion.Drive(new MotionSetup());
    motion.WarmStages();
    Rest();
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Api?.Side == EnumAppSide.Server && ChainedTop?.TakeChain() is { } chain)
      Api.World.SpawnItemEntity(chain, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    base.OnBlockBroken(byPlayer);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;
    BlockEntityPuddlingTop? top = ChainedTop;
    if (top != null)
      dsc.AppendLine(BlockEntityStackDamper.StateLine(top.IsOpen));
    dsc.AppendLine(BlockEntityPuddlingTop.ChainLine(top?.Chain ?? 0));
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Motion?.Refresh();
  }

  /// <summary>Stands the ring where the damper stands, without a throw.</summary>
  internal void Rest() => Motion?.Play(Clip, 0f);

  /// <summary>Throws the ring to where the damper stands.</summary>
  internal void ShowThrow() {
    string clip = Clip;
    Motion?.Throw(
      clip,
      clip == "open" ? "closed" : "open",
      BlockEntityStackDamper.ThrowSeconds
    );
  }
}
