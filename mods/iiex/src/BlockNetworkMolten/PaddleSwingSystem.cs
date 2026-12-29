using System;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockNetworkMolten;

/// <summary>Tells the striking player's own client that a stroke pushed.</summary>
[ProtoContract]
internal sealed class PaddleSwingPacket;

/// <summary>Plays the paddle's swing on the striking player's own client: the server's animation reaches the
/// holder as the third-person clip only, so first person plays its own from this notice.</summary>
public sealed class PaddleSwingSystem : ModSystem {
  internal const string ChannelName = "iiex:paddleswing";

  private IServerNetworkChannel? _server;

  /// <inheritdoc/>
  public override void StartServerSide(ICoreServerAPI api) =>
    Serve(api.Network.RegisterChannel(ChannelName));

  /// <inheritdoc/>
  public override void StartClientSide(ICoreClientAPI api) =>
    Listen(api.Network.RegisterChannel(ChannelName), () => Swing(api));

  /// <summary>Registers the packet on the server channel.</summary>
  internal void Serve(IServerNetworkChannel channel) {
    channel.RegisterMessageType<PaddleSwingPacket>();
    _server = channel;
  }

  /// <summary>Registers the packet on the client channel and runs <paramref name="swing"/> for each one.</summary>
  internal static void Listen(IClientNetworkChannel channel, Action swing) {
    channel.RegisterMessageType<PaddleSwingPacket>();
    channel.SetMessageHandler<PaddleSwingPacket>(_ => swing());
  }

  /// <summary>Has <paramref name="player"/>'s client swing the paddle.</summary>
  internal void Send(IServerPlayer player) =>
    _server?.SendPacket(new PaddleSwingPacket(), player);

  private static void Swing(ICoreClientAPI api) {
    var animations = api.World.Player?.Entity?.AnimManager;
    animations?.StartAnimation(CanalPaddle.SwingAnimation);
    api.Event.RegisterCallback(
      _ => animations?.StopAnimation(CanalPaddle.SwingAnimation),
      CanalPaddle.SwingMs
    );
  }
}
