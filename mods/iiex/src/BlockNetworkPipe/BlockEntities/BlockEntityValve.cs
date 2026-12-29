using System;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockNetworkPipe.BlockEntities;

/// <summary>A manually-toggled in-line valve; closed, it severs the run at its own cell, splitting it in two.</summary>
[BlockEntityRegister]
public class BlockEntityValve : BlockEntityPipe {
  [Persist("valveOpen")]
  private bool _open;

  /// <summary>Whether the valve is currently open (letting the run flow through it).</summary>
  public bool IsOpen() => _open;

  /// <summary>A closed valve severs the run at its cell; open, it is a normal in-line node.</summary>
  public override bool IsConnectionBroken() => !_open;

  #region Lifecycle

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (!_open)
      Pressure = 0f;
  }

  /// <summary>Server-side toggle of the valve's open state; re-walks the network for the connectivity change.</summary>
  public void ToggleOpen() {
    _open = !_open;
    MarkDirty(true);

    // RemoveNode runs fracture detection; AddNode re-merges or re-isolates the cell.
    if (
      Api?.Side == EnumAppSide.Server
      && NetworkSystem != null
      && Api.World?.BlockAccessor is { } ba
    ) {
      NetworkSystem.RemoveNode(ba, Pos);
      NetworkSystem.AddNode(ba, Pos, NetworkType);
    }
    if (!_open) {
      Pressure = 0f;
      DiscardNetworkPool();
    }
  }

  /// <summary>Drops any cached or persisted network pool, guarding a closed cell against a bursting reload.</summary>
  private void DiscardNetworkPool() {
    _savedNetworkState = null;
    _networkState = null;
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    dsc.AppendLine(
      Lang.Get(
        "iiex:valve-state",
        Lang.Get(_open ? "iiex:valve-open" : "iiex:valve-closed")
      )
    );
    // Open, the base pipe info reports what flows through; closed, it reads empty.
    base.GetBlockInfo(forPlayer, dsc);
  }

  #endregion

  #region Serialization

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    // Drops any persisted pool ahead of Initialize capturing it for restore.
    if (!_open)
      DiscardNetworkPool();
  }

  #endregion
}
