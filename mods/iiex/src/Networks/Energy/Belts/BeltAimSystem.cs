using ExpandedLib;
using ExpandedLib.Industry;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Networks.Energy.Belts;

/// <summary>The pulley pair a belt in hand is aimed at: the cell of the pulley holding the first end, the principal cell of the pulley aimed at, and whether sneak strings it crossed.</summary>
internal readonly record struct BeltKey(
  BlockPos Held,
  BlockPos Aimed,
  bool Crossed
);

/// <summary>The client's cache of the server's verdict for the one aim it last asked about.</summary>
/// <param name="channel">The client end of <see cref="BeltAimSystem.ChannelName"/>.</param>
internal sealed class BeltAnswers(IClientNetworkChannel channel) {
  private BeltKey? _asked;
  private bool _answered;
  private string? _code;

  /// <summary>The server's verdict for <paramref name="key"/>; asks the server when the key differs from the last one asked.</summary>
  /// <param name="key">The aim.</param>
  /// <returns>Answered is false until the answer for this key arrives; Code is then null when the belt fits, else the refusal code.</returns>
  public (bool Answered, string? Code) Ask(BeltKey key) {
    if (_asked != key) {
      _asked = key;
      _answered = false;
      _code = null;
      channel.SendPacket(
        new BeltAimRequest {
          HeldX = key.Held.X,
          HeldY = key.Held.Y,
          HeldZ = key.Held.Z,
          AimedX = key.Aimed.X,
          AimedY = key.Aimed.Y,
          AimedZ = key.Aimed.Z,
          Crossed = key.Crossed,
        }
      );
    }
    return (_answered, _code);
  }

  /// <summary>Stores an answer when it is for the last key asked; a late answer for an older key is ignored.</summary>
  public void Receive(BeltAimAnswer answer) {
    var key = new BeltKey(
      new BlockPos(answer.HeldX, answer.HeldY, answer.HeldZ),
      new BlockPos(answer.AimedX, answer.AimedY, answer.AimedZ),
      answer.Crossed
    );
    if (_asked != key)
      return;
    _answered = true;
    _code = answer.Code.Length == 0 ? null : answer.Code;
  }

  /// <summary>Forgets the key and its answer, so the next aim asks again.</summary>
  public void Drop() {
    _asked = null;
    _answered = false;
    _code = null;
  }
}

/// <summary>Answers a client's question whether the belt in its hand would be strung between the pulleys it aims at, with the click's own checks. The client draws the answer's colour and line.</summary>
public sealed class BeltAimSystem : ModSystem {
  internal const string ChannelName = "iiex:beltaim";

  /// <summary>The client's answer cache; null on a server.</summary>
  internal BeltAnswers? Answers { get; private set; }

  /// <inheritdoc/>
  public override void StartClientSide(ICoreClientAPI api) =>
    Answers = Listen(api.Network.RegisterChannel(ChannelName));

  /// <inheritdoc/>
  public override void StartServerSide(ICoreServerAPI api) =>
    Serve(api.Network.RegisterChannel(ChannelName), api.World);

  /// <summary>Registers the packets on the server channel and answers each request.</summary>
  internal static void Serve(
    IServerNetworkChannel channel,
    IWorldAccessor world
  ) {
    channel
      .RegisterMessageType<BeltAimRequest>()
      .RegisterMessageType<BeltAimAnswer>()
      .SetMessageHandler<BeltAimRequest>(
        (player, request) => {
          if (InReach(player, request))
            channel.SendPacket(Answer(world, request), player);
        }
      );
  }

  /// <summary>Whether both cells of <paramref name="request"/> are within the sender's picking range plus the belt's reach of the sender.</summary>
  private static bool InReach(IServerPlayer player, BeltAimRequest request) {
    double reach =
      player.WorldData.PickingRange + IndustryValues.MpBeltReachBlocks;
    Vec3d at = player.Entity.Pos.XYZ;
    return at.SquareDistanceTo(
        request.HeldX + 0.5,
        request.HeldY + 0.5,
        request.HeldZ + 0.5
      )
        <= reach * reach
      && at.SquareDistanceTo(
        request.AimedX + 0.5,
        request.AimedY + 0.5,
        request.AimedZ + 0.5
      )
        <= reach * reach;
  }

  /// <summary>Registers the packets on the client channel and routes answers into the returned cache.</summary>
  internal static BeltAnswers Listen(IClientNetworkChannel channel) {
    var answers = new BeltAnswers(channel);
    channel
      .RegisterMessageType<BeltAimRequest>()
      .RegisterMessageType<BeltAimAnswer>()
      .SetMessageHandler<BeltAimAnswer>(answers.Receive);
    return answers;
  }

  /// <summary>The verdict of the click on <paramref name="request"/>, every check run and nothing changed.</summary>
  internal static BeltAimAnswer Answer(
    IWorldAccessor world,
    BeltAimRequest request
  ) =>
    new() {
      HeldX = request.HeldX,
      HeldY = request.HeldY,
      HeldZ = request.HeldZ,
      AimedX = request.AimedX,
      AimedY = request.AimedY,
      AimedZ = request.AimedZ,
      Crossed = request.Crossed,
      Code =
        ItemBelt
          .Judge(
            world,
            new BlockPos(request.HeldX, request.HeldY, request.HeldZ),
            new BlockPos(request.AimedX, request.AimedY, request.AimedZ)
          )
          .Code
        ?? "",
    };
}
