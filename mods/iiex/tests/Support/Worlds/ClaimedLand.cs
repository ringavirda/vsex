using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>Cells of a test world in another player's land claim.</summary>
internal static class ClaimedLand {
  /// <summary>Puts <paramref name="cells"/> in a claim of the player <c>neighbour</c>.</summary>
  /// <param name="world">The world whose claims are stubbed.</param>
  /// <param name="cells">The cells claimed.</param>
  /// <param name="access">What the claim answers every player who is tested; the aimed cell's own
  /// <c>TryAccess</c> stays granted.</param>
  public static void Take(
    TestWorld world,
    IEnumerable<BlockPos> cells,
    EnumWorldAccessResponse access = EnumWorldAccessResponse.LandClaimed
  ) {
    HashSet<BlockPos> taken = [.. cells.Select(c => c.Copy())];
    LandClaim claim = new() { OwnedByPlayerUid = "neighbour" };
    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => taken.Contains(p)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(access);
    world
      .World.Claims.Get(Arg.Is<BlockPos>(p => taken.Contains(p)))
      .Returns([claim]);
  }

  /// <summary>Asserts that <paramref name="player"/> was told whose claim <paramref name="cell"/> is in.</summary>
  public static void AssertOwnerNamed(
    TestWorld world,
    IPlayer player,
    BlockPos cell
  ) =>
    world
      .World.Claims.Received()
      .TryAccess(
        player,
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        EnumBlockAccessFlags.BuildOrBreak
      );
}
