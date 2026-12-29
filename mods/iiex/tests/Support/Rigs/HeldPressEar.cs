using System;
using System.Linq;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>Puts a player's entity in the client's world, reading the server's blocks with every claim granted, and counts the
/// error lines that client is told. Disposing gives the client world back its own.</summary>
internal sealed class HeldPressEar : IDisposable {
  private readonly TestWorld _world;
  private readonly IBlockAccessor _blocks;
  private readonly ILandClaimAPI _claims;
  private readonly int _before;

  public HeldPressEar(TestWorld world, TestPlayer player) {
    _world = world;
    IClientWorldAccessor client = world.ClientApi.World;
    _blocks = client.BlockAccessor;
    _claims = client.Claims;
    client.BlockAccessor.Returns(world.Accessor);
    ILandClaimAPI open = Substitute.For<ILandClaimAPI>();
    open.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);
    client.Claims.Returns(open);
    client.PlayerByUid(player.Entity.PlayerUID).Returns(player.Player);
    player.Entity.World = client;
    _before = Total;
  }

  /// <summary>The lines told since this one began to listen.</summary>
  public int Lines => Total - _before;

  private int Total =>
    _world
      .ClientApi.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "TriggerIngameError");

  public void Dispose() {
    _world.ClientApi.World.BlockAccessor.Returns(_blocks);
    _world.ClientApi.World.Claims.Returns(_claims);
  }
}
