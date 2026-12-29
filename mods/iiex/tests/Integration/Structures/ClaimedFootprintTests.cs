using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Pipes.Pumps;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Machines.Later;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The blocks that check their own filler cells ask the land claim of each.</summary>
public class ClaimedFootprintTests {
  // Fails when a filler cell in another player's claim is laid, or the owner is not named.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_claimed_filler_cell_refuses(bool hammer) {
    var world = new TestWorld();
    world.Register(world.Filler);
    Block block = hammer
      ? TestBlocks.Configure(
        new BlockSteamHammer(),
        "iiex:forming-steamhammer-n",
        100,
        ("type", "steamhammer"),
        ("orientation", "n")
      )
      : TestBlocks.Configure(
        new BlockManualFluidPump(),
        "iiex:manualfluidpump-n",
        100,
        ("side", "n")
      );
    block.Attributes = new JsonObject(
      JToken.Parse("""{ "fillerOffsets": [{ "x": 0, "y": 1, "z": 0 }] }""")
    );
    world.Register(block);
    var at = new BlockPos(10, 10, 10);
    BlockPos cell = at.UpCopy();
    var selection = new BlockSelection { Position = at, Face = BlockFacing.UP };
    IPlayer player = world.Player().Player;
    string code = "";
    Assert.True(block.CanPlaceBlock(world.World, player, selection, ref code));

    world
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

    Assert.False(block.CanPlaceBlock(world.World, player, selection, ref code));
    Assert.Equal("claimed", code);
    world
      .World.Claims.Received()
      .TryAccess(
        player,
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        EnumBlockAccessFlags.BuildOrBreak
      );
  }

  // Fails when a cell in another claim of the part's owner is foreign, or two claims that name no owner count as one's.
  [Theory]
  [InlineData("a", 0, "a", 0, false)]
  [InlineData("a", 0, "b", 0, true)]
  [InlineData(null, 7, null, 7, false)]
  [InlineData(null, 7, null, 8, true)]
  [InlineData(null, 0, null, 0, true)]
  public void A_cell_is_foreign_by_the_owner_of_its_claim(
    string? player,
    int group,
    string? otherPlayer,
    int otherGroup,
    bool foreign
  ) {
    var world = new TestWorld();
    var at = new BlockPos(10, 10, 10);
    Claim(at, player, group);
    Claim(at.UpCopy(), otherPlayer, otherGroup);

    Assert.Equal(
      foreign,
      CellClaims.AnyForeign(
        world.World,
        at,
        [new FillerCell(at.UpCopy(), false, null)]
      )
    );

    void Claim(BlockPos cell, string? uid, int gid) =>
      world
        .World.Claims.Get(Arg.Is<BlockPos>(p => p.Equals(cell)))
        .Returns([
          new LandClaim
          {
            OwnedByPlayerUid = uid,
            OwnedByPlayerGroupUid = (uint)gid,
          },
        ]);
  }
}
