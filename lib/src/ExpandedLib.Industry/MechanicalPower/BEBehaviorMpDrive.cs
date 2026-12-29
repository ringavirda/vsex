using System;
using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>
/// A machine's place on an "mpshaft" run, added to its block entity's behaviors in the constructor; no state of its
/// own. It is a node while the drive cell is the machine's own. With the drive cell elsewhere, as on a footprint port,
/// it joins no node, answers "" from <see cref="NetworkTypeAt"/> and no connector, and only <see cref="Read"/>s there.
/// </summary>
public sealed class BEBehaviorMpDrive : BEBehaviorNetworkMember {
  private readonly Func<BlockPos>? _driveCell;

  /// <summary>A drive for <paramref name="owner"/>.</summary>
  /// <param name="owner">The machine's block entity.</param>
  /// <param name="driveCell">The cell whose node carries the drive, asked on every use and not before
  /// <paramref name="owner"/> has its position and block; null for the machine's own cell.</param>
  public BEBehaviorMpDrive(BlockEntity owner, Func<BlockPos>? driveCell = null)
    : base(owner) => _driveCell = driveCell;

  private BlockPos DriveCell => _driveCell?.Invoke() ?? Pos;

  private bool OwnsNode => DriveCell.Equals(Pos);

  /// <inheritdoc/>
  public override string NetworkType {
    get => "mpshaft";
    protected set { }
  }

  /// <summary>Reads the run at the centre node of the drive cell. On this behavior use it and not the
  /// <see cref="MpRun.ReadRun(BEBehaviorNetworkMember)"/> extension, which reads the machine's own cell.</summary>
  /// <returns><see cref="MpRunReading.None"/> while that node is on no run, as after a load before the network
  /// re-forms.</returns>
  public MpRunReading Read() =>
    MpRun.Read(NetworkSystem, NodeKey.Centre(DriveCell));

  /// <inheritdoc/>
  public override string NetworkTypeAt(IBlockAccessor world, BlockPos pos) =>
    OwnsNode ? NetworkType : "";

  /// <inheritdoc/>
  public override bool HasConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => OwnsNode && base.HasConnectorAt(world, pos, face);

  /// <inheritdoc/>
  /// <remarks>A block that is itself an <see cref="INetworkMember"/> answers for its drawn ports.</remarks>
  public override bool DrawnConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    OwnsNode
    && (
      (Blockentity.Block as INetworkMember)?.DrawnConnectorAt(world, pos, face)
      ?? base.DrawnConnectorAt(world, pos, face)
    );

  /// <inheritdoc/>
  /// <remarks>Off its own cell it only resolves <see cref="BEBehaviorNetworkMember.NetworkSystem"/>.</remarks>
  public override void Initialize(ICoreAPI api, JsonObject properties) {
    if (OwnsNode)
      base.Initialize(api, properties);
    else
      NetworkSystem = api.ModLoader.GetModSystem<BlockNetworkModSystem>();
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved() {
    if (OwnsNode)
      base.OnBlockRemoved();
  }
}
