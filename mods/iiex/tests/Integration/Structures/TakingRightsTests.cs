using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Structures.CastIron.Railings;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Who may take a block, what stands on it or a fitted part of it away by hand: the owner of the claim, the
/// padlock or the reinforcement, the members of his group and those he grants it to, and nobody else.</summary>
[Collection(IiexWorldCollection.Name)]
public class TakingRightsTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const int Group = 7;
  private const string Wrench = "game:wrench-iron";

  private TestWorld World => shared.World;

  public static TheoryData<string, string, string> Cases() {
    var data = new TheoryData<string, string, string>();
    foreach (
      string what in new[]
      {
        "ladle",
        "box",
        "load",
        "tap",
        "stairs",
        "raking",
        "railing",
        "candle",
      }
    )
      foreach (string bar in new[] { "claim", "padlock", "reinforcement" })
        foreach (string who in new[] { "stranger", "owner", "member", "granted" })
          data.Add(what, bar, who);
    return data;
  }

  // Red for the stranger with CellClaims.MayTake or Barred out of the block's take; red for the owner, the member and
  // the granted player when a refusal reads the record and not whose it is.
  [Theory]
  [MemberData(nameof(Cases))]
  public void Only_a_stranger_is_kept_from_taking(
    string what,
    string bar,
    string who
  ) {
    BlockPos at = Stand(what);
    Block block = World.Accessor.GetBlock(at);
    TestPlayer player = Player(who);
    if (what is "stairs" or "raking" or "railing")
      player.Hold(new ItemStack(Item(Wrench)));
    BlockBehavior[] was = block.BlockBehaviors;
    CollectibleBehavior[] all = block.CollectibleBehaviors;
    try {
      Bar(block, at, bar);

      Click(player, at, what);
    } finally {
      block.BlockBehaviors = was;
      block.CollectibleBehaviors = all;
    }

    // The claim lets everyone use what stands in it, and a load is taken out by use, as from a pile.
    bool takes = who != "stranger" || (bar == "claim" && what == "load");
    Assert.Equal(takes ? 1 : 0, Taken(player));
    Assert.Equal(!takes, Whole(what, at));
    if (bar == "reinforcement")
      player
        .ServerPlayer!.Received(takes ? 0 : 1)
        .SendIngameError(
          "exlib-handassembly-reinforced",
          Arg.Is<string>(line => line != null),
          Arg.Any<object[]>()
        );
  }

  private void Click(TestPlayer player, BlockPos at, string what) =>
    player.Click(
      new BlockSelection {
        Position = at.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
        SelectionBoxIndex = what == "stairs" ? 2 : 0,
      },
      what != "box",
      false,
      false,
      0f,
      null
    );

  private static int Taken(TestPlayer player) =>
    player.Hotbar.Count(slot =>
      !slot.Empty && slot.Itemstack.Collectible.Code.ToString() != Wrench
    );

  private BlockPos Stand(string what) {
    BlockPos ground = shared.Cell(2);
    World.Accessor.SetBlock(Get("game:rock-granite").Id, ground);
    BlockPos at = ground.UpCopy();
    World.Accessor.SetBlock(
      Get(
        what switch {
          "ladle" => "iiex:molten-shankladle-riveted-dried-n",
          "box" => "iiex:chargingbox-placed-empty-n",
          "load" => "iiex:chargingbox-placed-loaded-n",
          "tap" => "iiex:molten-canal-tap-red-n",
          "stairs" => "iiex:castiron-stairs-fire-up-north-free",
          "raking" => RakingCode,
          "candle" => "iiex:crafting-ledger-n",
          _ => "iiex:castiron-railing",
        }
      ).Id,
      at
    );
    switch (World.Accessor.GetBlockEntity(at)) {
      case BlockEntityChargingBoxPlaced box:
        var stack = new ItemStack(Item("iiex:chargingbox"));
        if (what == "load")
          ItemChargingBox.Fill(
            World.World,
            stack,
            new DummySlot(new ItemStack(Item("game:coke"), 7)),
            out _
          );
        box.Set(stack);
        break;
      case BlockEntityMoltenCanalTap tap:
        tap.AddMold(
          new ItemStack(World.World.Blocks.OfType<BlockToolMold>().First())
        );
        break;
      case BlockEntityCastIronStair stair:
        stair.Set(new StairRails(1, 0, 0));
        break;
      case BlockEntityCastIronRailing railing:
        railing.Set(new RailingCell(0b0001, 0));
        break;
      case BlockEntityLedger ledger:
        LadleBuild.Finish(ledger);
        break;
    }
    return at;
  }

  private string RakingCode =>
    World
      .World.Blocks.OfType<BlockCastIronRakingRailing>()
      .First(b => b.Variant["hand"] == "left")
      .Code.ToString();

  // Whether nothing is gone from what Stand put there.
  private bool Whole(string what, BlockPos at) =>
    World.Accessor.GetBlockEntity(at) switch {
      BlockEntityChargingBoxPlaced box => what == "box"
        || ItemChargingBox.LoadOf(World.World, box.Box) != null,
      BlockEntityMoltenCanalTap tap => tap.HasContent,
      BlockEntityCastIronStair stair => !stair.Held.IsEmpty,
      BlockEntityCandleCounter counter => counter is BlockEntityLedger,
      _ => World.Accessor.GetBlock(at).Id != 0,
    };

  private TestPlayer Player(string who) {
    TestPlayer player = World.Player(who);
    player.GameMode = EnumGameMode.Survival;
    PlayerGroupMembership? membership =
      who == "member" ? new() { GroupUid = Group } : null;
    player.Player.Groups.Returns(membership == null ? [] : [membership]);
    // The substitute would otherwise answer a membership for every player.
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    if (membership != null)
      player.Player.GetGroup(Group).Returns(membership);
    player.ServerPlayer!.ClearReceivedCalls();
    foreach (ItemSlot slot in player.Hotbar)
      slot.Itemstack = null;
    return player;
  }

  private void Bar(Block block, BlockPos at, string bar) {
    if (bar == "claim") {
      var claim = new LandClaim {
        OwnedByPlayerUid = "owner",
        OwnedByPlayerGroupUid = Group,
        AllowUseEveryone = true,
      };
      claim.PermittedPlayerUids["granted"] =
        EnumBlockAccessFlags.Use | EnumBlockAccessFlags.BuildOrBreak;
      World
        .World.Claims.TryAccess(
          Arg.Any<IPlayer>(),
          Arg.Is<BlockPos>(p => p.Equals(at)),
          Arg.Any<EnumBlockAccessFlags>()
        )
        .Returns(call =>
          (
            claim.AllowUseEveryone
            && call.Arg<EnumBlockAccessFlags>() == EnumBlockAccessFlags.Use
          )
          || claim.TestPlayerAccess(
            call.Arg<IPlayer>(),
            call.Arg<EnumBlockAccessFlags>()
          ) != EnumPlayerAccessResult.Denied
        );
      World
        .World.Claims.TestAccess(
          Arg.Any<IPlayer>(),
          Arg.Is<BlockPos>(p => p.Equals(at)),
          Arg.Any<EnumBlockAccessFlags>()
        )
        .Returns(call =>
          (
            (
              claim.AllowUseEveryone
              && call.Arg<EnumBlockAccessFlags>() == EnumBlockAccessFlags.Use
            )
            || claim.TestPlayerAccess(
              call.Arg<IPlayer>(),
              call.Arg<EnumBlockAccessFlags>()
            ) != EnumPlayerAccessResult.Denied
          )
            ? EnumWorldAccessResponse.Granted
            : EnumWorldAccessResponse.LandClaimed
        );
      return;
    }
    var system =
      World.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>()
      ?? World.StartModSystem<ModSystemBlockReinforcement>();
    var grants =
      (Dictionary<string, ReinforcedPrivilegeGrants>)
        ReflectionHelpers.GetField(system, "privGrantsByOwningPlayerUid")!;
    grants["owner"] = new() { OwnedByPlayerUid = "owner" };
    grants["owner"].PlayerGrants["granted"] =
      EnumBlockAccessFlags.Use | EnumBlockAccessFlags.BuildOrBreak;
    BlockBehavior asked =
      bar == "padlock"
        ? new BlockBehaviorLockable(block)
        : new BlockBehaviorReinforcable(block);
    block.BlockBehaviors =
    [
      .. block.BlockBehaviors.Where(b =>
        b is not (BlockBehaviorLockable or BlockBehaviorReinforcable)
      ),
      asked,
    ];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(at.Y % 32 << 16) | (at.Z % 32 << 8) | (at.X % 32)] = new() {
          PlayerUID = "owner",
          GroupUid = Group,
          Strength = 1,
          Locked = bar == "padlock",
        },
      }
    );
    World
      .Accessor.GetChunkAtBlockPos(at)
      .GetModdata("reinforcements")
      .Returns(data);
  }

  private Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private Item Item(string code) =>
    World.World.GetItem(new AssetLocation(code));
}
