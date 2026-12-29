using System;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>A notice line sent to one client.</summary>
[ProtoContract]
internal sealed class MillNoticePacket {
  [ProtoMember(1)]
  public string Text = string.Empty;
}

/// <summary>The notice line a client is showing: its text and the time it was set.</summary>
internal sealed class MillNoticeLine {
  /// <summary>Milliseconds a line stays, as the game's error line does.</summary>
  internal const long ShownMs = 5000;

  /// <summary>Milliseconds at the end of <see cref="ShownMs"/> the line fades out over.</summary>
  internal const long FadeMs = 700;

  /// <summary>Milliseconds a game error line stays, over which the notice stands above it.</summary>
  internal const long ErrorShownMs = 5000;

  private string? _text;
  private long _setAtMs;
  private long _errorAtMs = -ErrorShownMs;

  /// <summary>Replaces the showing line at once, restarting its time.</summary>
  /// <param name="nowMs">The client's in-world elapsed milliseconds.</param>
  internal void Set(string text, long nowMs) {
    _text = text;
    _setAtMs = nowMs;
  }

  /// <summary>Notes that the game showed an error line at <paramref name="nowMs"/>.</summary>
  internal void ErrorShown(long nowMs) => _errorAtMs = nowMs;

  /// <summary>The line to draw at <paramref name="nowMs"/>, null when none was set or it has run out.</summary>
  /// <returns>Alpha runs from 1 down to 0 over the last <see cref="FadeMs"/>; Raised is whether a game error line is
  /// showing, which the notice then stands above.</returns>
  internal (string Text, float Alpha, bool Raised)? At(long nowMs) {
    if (_text == null || nowMs - _setAtMs >= ShownMs)
      return null;
    float left = ShownMs - (nowMs - _setAtMs);
    return (
      _text,
      Math.Min(1f, left / FadeMs),
      nowMs - _errorAtMs < ErrorShownMs
    );
  }
}

/// <summary>Carries the rolling mill's notice lines from the server to the one player they are for and draws the
/// client's.</summary>
public sealed class MillNoticeSystem : ModSystem {
  internal const string ChannelName = "iiex:millnotice";

  private IServerNetworkChannel? _server;

  /// <summary>The line this client is showing.</summary>
  internal MillNoticeLine Line { get; } = new();

  /// <inheritdoc/>
  public override void StartServerSide(ICoreServerAPI api) =>
    Serve(api.Network.RegisterChannel(ChannelName));

  /// <inheritdoc/>
  public override void StartClientSide(ICoreClientAPI api) {
    Listen(
      api.Network.RegisterChannel(ChannelName),
      () => api.InWorldEllapsedMilliseconds
    );
    api.Event.InGameError += (_, _, text) => {
      if (text.Length > 0)
        Line.ErrorShown(api.InWorldEllapsedMilliseconds);
    };
    api.Event.LevelFinalize += () => _ = new MillNoticeHud(api, Line);
  }

  /// <summary>Registers the packet on the server channel.</summary>
  internal void Serve(IServerNetworkChannel channel) {
    channel.RegisterMessageType<MillNoticePacket>();
    _server = channel;
  }

  /// <summary>Registers the packet on the client channel and routes each line into <see cref="Line"/>.</summary>
  /// <param name="clock">The client's in-world elapsed milliseconds.</param>
  internal void Listen(IClientNetworkChannel channel, Func<long> clock) {
    channel.RegisterMessageType<MillNoticePacket>();
    channel.SetMessageHandler<MillNoticePacket>(p => Line.Set(p.Text, clock()));
  }

  /// <summary>Shows <paramref name="text"/> to <paramref name="player"/> alone, replacing the line they have.</summary>
  /// <param name="text">The line, already in the player's language.</param>
  internal void Send(IServerPlayer player, string text) =>
    _server?.SendPacket(new MillNoticePacket { Text = text }, player);
}
