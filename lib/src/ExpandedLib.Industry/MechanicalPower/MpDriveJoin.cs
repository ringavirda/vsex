using System;
using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>Keeps an <see cref="IMpDriveHost"/>'s port joined to its run: the host calls <see cref="Sync"/> from
/// its <c>Initialize</c> and its <c>MarkDirty</c>, after the base call.</summary>
public sealed class MpDriveJoin {
  private readonly BlockEntity _host;
  private readonly Func<BlockPos?> _portCell;
  private bool _open;

  /// <summary>A join for <paramref name="host"/>'s port.</summary>
  /// <param name="host">The principal's block entity.</param>
  /// <param name="portCell">The port's cell, asked at each rebuild and not before <paramref name="host"/> has its
  /// position and block; null rebuilds nothing.</param>
  /// <exception cref="ArgumentException"><paramref name="host"/> is no <see cref="IMpDriveHost"/>.</exception>
  public MpDriveJoin(BlockEntity host, Func<BlockPos?> portCell) {
    if (host is not IMpDriveHost)
      throw new ArgumentException(
        $"{host.GetType().Name} is no IMpDriveHost.",
        nameof(host)
      );
    _host = host;
    _portCell = portCell;
  }

  /// <summary>Rebuilds the "mpshaft" run from the port's cell when <see cref="IMpDriveHost.DriveOpen"/> differs from
  /// the last call's answer, taken as false before the first. Does nothing on the client or before the host has its
  /// api.</summary>
  public void Sync() {
    if (_host.Api is not { Side: EnumAppSide.Server } api)
      return;
    bool open = ((IMpDriveHost)_host).DriveOpen;
    if (open == _open)
      return;
    _open = open;
    if (_portCell() is { } cell)
      api.ModLoader.GetModSystem<BlockNetworkModSystem>()
        ?.RebuildFromRoot(api.World.BlockAccessor, cell, "mpshaft");
  }
}
