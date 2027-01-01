using ExpandedLib.Helpers;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ExpandedLib.Structures;

/// <summary>Client to server, ahead of the placement it speaks of: the stand the player's next placement puts
/// down.</summary>
[ProtoContract]
internal sealed class MegablockStandAsk {
  /// <summary>The placing cell, not lifted, with <see cref="Y"/> inside <see cref="Dimension"/>.</summary>
  [ProtoMember(1)]
  public int X;

  [ProtoMember(2)]
  public int Y;

  [ProtoMember(3)]
  public int Z;

  [ProtoMember(4)]
  public int Dimension;

  /// <summary>The code of the block in the active hotbar slot.</summary>
  [ProtoMember(5)]
  public string Held = "";

  /// <summary>The code of the variant asked for.</summary>
  [ProtoMember(6)]
  public string Stand = "";
}

/// <summary>The <c>exlib:stands</c> channel: the server holds each <see cref="MegablockStandAsk"/> it receives
/// for the sender's next placement; the client runs <see cref="MegablockStandControl"/> on the right
/// button.</summary>
internal sealed class MegablockStandModSystem : ModSystem {
  internal const string ChannelName = "exlib:stands";

  // How often the button and the held block are read, in milliseconds.
  private const int FrameMs = 20;

  /// <summary>The client's control; null on a server.</summary>
  internal MegablockStandControl? Control { get; set; }

  public override void StartClientSide(ICoreClientAPI api) {
    MegablockStandControl control = Control = new MegablockStandControl(
      api.Network.RegisterChannel(ChannelName)
        .RegisterMessageType<MegablockStandAsk>()
    );
    api.Input.InWorldAction += (
      EnumEntityAction action,
      bool on,
      ref EnumHandling handled
    ) => control.OnAction(api.World, api.World.Player, action, on, ref handled);
    api.Event.RegisterGameTickListener(
      _ =>
        control.Frame(
          api.World,
          api.World.Player,
          api.Input.InWorldMouseButton.Right
        ),
      FrameMs
    );
  }

  public override void StartServerSide(ICoreServerAPI api) =>
    api
      .Network.RegisterChannel(ChannelName)
      .RegisterMessageType<MegablockStandAsk>()
      .SetMessageHandler<MegablockStandAsk>(
        (player, ask) => MegablockStands.Ask(api.World, player, ask)
      );
}
