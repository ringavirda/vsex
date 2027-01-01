using System;
using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="Protection"/> over a principal with the game's <c>Lockable</c> and <c>Reinforcable</c> and two
/// filler cells east of it.</summary>
public sealed class ProtectionTests : IDisposable {
  private const int Group = 7;
  private const EnumBlockAccessFlags Use = EnumBlockAccessFlags.Use;
  private const EnumBlockAccessFlags Build = EnumBlockAccessFlags.BuildOrBreak;

  private static readonly BlockPos Principal = new(3, 4, 5);

  private readonly TestWorld _world = new();
  private readonly Host _block;
  private readonly IWorldChunk _chunk = Substitute.For<IWorldChunk>();
  private readonly HashSet<(BlockPos, EnumBlockAccessFlags)> _claimed = [];

  public ProtectionTests() {
    TestLang.Init();
    _world.StartModSystem<ModSystemBlockReinforcement>();
    IModLoader mods = _world.Api.ModLoader;
    _world.ClientApi.ModLoader.Returns(mods);
    _block = TestBlocks.Configure(new Host(), "exlibtest:host", 40);
    _block.BlockBehaviors =
    [
      new BlockBehaviorLockable(_block),
      new BlockBehaviorReinforcable(_block),
    ];
    _block.CollectibleBehaviors = [.. _block.BlockBehaviors];
    _world.Place(Principal, _block);
    Block filler = TestBlocks.Configure(
      new BlockStructureFiller(),
      "exlib:structurefiller",
      41
    );
    for (int x = 1; x <= 2; x++) {
      var cell = new BlockEntityStructureFiller {
        Principal = Principal.Copy(),
      };
      _world.Place(Cell(x), filler, cell);
      _world.Attach(cell);
    }
    foreach (IWorldAccessor world in new[] { _world.World, Client }) {
      world
        .BlockAccessor.GetChunkAtBlockPos(Arg.Any<BlockPos>())
        .Returns(_chunk);
      world
        .Claims.TestAccess(
          Arg.Any<IPlayer>(),
          Arg.Any<BlockPos>(),
          Arg.Any<EnumBlockAccessFlags>()
        )
        .Returns(c =>
          c.ArgAt<IPlayer>(0).PlayerUID != "owner"
          && _claimed.Contains(
            (c.ArgAt<BlockPos>(1), c.ArgAt<EnumBlockAccessFlags>(2))
          )
            ? EnumWorldAccessResponse.LandClaimed
            : EnumWorldAccessResponse.Granted
        );
    }
  }

  public void Dispose() => _world.Dispose();

  private IWorldAccessor Client => _world.ClientApi.World;

  [Theory]
  [InlineData("claim use", ProtectionReason.Claim, null)]
  [InlineData("claim build", null, ProtectionReason.Claim)]
  [InlineData("padlock", ProtectionReason.Padlock, ProtectionReason.Padlock)]
  [InlineData("reinforcement", null, ProtectionReason.Reinforcement)]
  public void Each_protection_alone_refuses_its_acts(
    string protection,
    ProtectionReason? use,
    ProtectionReason? build
  ) {
    Protect(protection);
    IPlayer stranger = Player("stranger");

    foreach (var (act, reason) in new[] { (Use, use), (Build, build) }) {
      ProtectionRefusal? refusal = Protection.Refusal(
        _world.World,
        stranger,
        act,
        Principal
      );
      Assert.Equal(reason, refusal?.Reason);
      if (refusal != null) {
        Assert.Equal(act, refusal.Act);
        Assert.Equal(Principal, refusal.Cell);
        Assert.Equal(
          "exlib-handassembly-"
            + reason switch {
              ProtectionReason.Claim => "claimed",
              ProtectionReason.Padlock => "locked",
              _ => "reinforced",
            },
          refusal.Code
        );
      }
    }
  }

  [Theory]
  [InlineData("padlock", ProtectionReason.Padlock)]
  [InlineData("reinforcement", ProtectionReason.Reinforcement)]
  [InlineData("claim build", ProtectionReason.Claim)]
  public void A_filler_answers_for_its_principal(
    string protection,
    ProtectionReason reason
  ) {
    Protect(protection);

    ProtectionRefusal refusal = Protection.Refusal(
      _world.World,
      Player("stranger"),
      Build,
      Cell(2)
    )!;

    Assert.Equal(reason, refusal.Reason);
    Assert.Equal(Principal, refusal.Cell);
  }

  [Fact]
  public void A_claim_over_a_filler_alone_refuses_at_that_cell() {
    _claimed.Add((Cell(2), Build));
    IPlayer stranger = Player("stranger");

    Assert.Equal(
      Cell(2),
      Protection.Refusal(_world.World, stranger, Build, Cell(2))!.Cell
    );
    Assert.Null(Protection.Refusal(_world.World, stranger, Build, Cell(1)));
    Assert.Null(Protection.Refusal(_world.World, stranger, Build, Principal));
  }

  [Fact]
  public void Several_cells_are_refused_by_the_first_in_their_order() {
    _claimed.Add((Cell(5), Build));
    _claimed.Add((Cell(6), Build));
    IPlayer stranger = Player("stranger");

    Assert.Equal(
      Cell(6),
      Protection
        .Refusal(
          _world.World,
          stranger,
          Build,
          new[] { Cell(4), Cell(6), Cell(5) }
        )!
        .Cell
    );
    Assert.True(
      Protection.Refuses(
        _world.World,
        stranger,
        Build,
        new[] { Cell(4), Cell(5) }
      )
    );
    Assert.False(
      Protection.Refuses(_world.World, stranger, Build, new[] { Cell(4) })
    );
    Assert.False(
      Protection.Refuses(_world.World, stranger, Build, Array.Empty<BlockPos>())
    );
    _world
      .World.Claims.Received(1)
      .TryAccess(stranger, Arg.Any<BlockPos>(), Build);
    _world.World.Claims.Received(1).TryAccess(stranger, Cell(5), Build);
  }

  [Fact]
  public void Nothing_binds_the_server_itself() {
    Protect("claim build");
    Protect("padlock");

    Assert.Null(Protection.Refusal(_world.World, null, Build, Principal));
    Assert.False(Protection.Refuses(_world.World, null, Build, Principal));
  }

  // The claim lies over the principal alone, the click and the blow land on a filler.
  [Theory]
  [InlineData("owner", 1, 0)]
  [InlineData("stranger", 0, 1)]
  public void A_filler_outside_the_claim_neither_clicks_nor_breaks_its_claimed_principal(
    string who,
    int reaches,
    int told
  ) {
    _claimed.Add((Principal, Use));
    _claimed.Add((Principal, Build));
    IPlayer player = Player(who);
    Block filler = _world.GetBlock(Cell(1));

    Assert.True(
      filler.OnBlockInteractStart(
        _world.World,
        player,
        new BlockSelection {
          Position = Cell(1),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        }
      )
    );
    filler.OnBlockBroken(_world.World, Cell(1), player);

    Assert.Equal(reaches, _block.Clicks);
    Assert.Equal(reaches, _block.Breaks);
    // The server tells no refused use.
    _world.World.Claims.DidNotReceive().TryAccess(player, Principal, Use);
    _world.World.Claims.Received(told).TryAccess(player, Principal, Build);
  }

  [Theory]
  [InlineData("padlock", "owner")]
  [InlineData("padlock", "member")]
  [InlineData("reinforcement", "owner")]
  [InlineData("reinforcement", "member")]
  public void The_owner_and_his_group_pass(string protection, string who) {
    Protect(protection);
    IPlayer player = Player(who);

    Assert.Null(Protection.Refusal(_world.World, player, Use, Cell(1)));
    Assert.Null(Protection.Refusal(_world.World, player, Build, Cell(1)));
  }

  // The game's reinforcement binds creative players too; only its padlock lets the privileged one by.
  [Fact]
  public void A_privileged_player_in_creative_passes_the_padlock_alone() {
    Protect("padlock");
    IPlayer admin = Player("admin");

    Assert.Null(Protection.Refusal(_world.World, admin, Use, Principal));
    Assert.Equal(
      ProtectionReason.Reinforcement,
      Protection.Refusal(_world.World, admin, Build, Principal)!.Reason
    );
  }

  [Fact]
  public void Creative_without_the_privilege_passes_no_padlock() {
    Protect("padlock");
    TestPlayer stranger = _world.Player("stranger");
    stranger.GameMode = EnumGameMode.Creative;
    stranger
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);

    Assert.NotNull(
      Protection.Refusal(_world.World, stranger.Player, Use, Principal)
    );
  }

  [Theory]
  [InlineData("padlock", "locked")]
  [InlineData("claim use", null)]
  public void A_refused_use_is_told_once_by_the_client_alone(
    string protection,
    string? line
  ) {
    Protect(protection);
    IPlayer stranger = Player("stranger");

    Assert.True(Protection.Refuses(_world.World, stranger, Use, Principal));
    AssertTold(_world.World, stranger, null, 0);

    Assert.True(Protection.Refuses(Client, stranger, Use, Principal));
    AssertTold(Client, stranger, line, 1, "ingameerror-locked");
  }

  [Theory]
  [InlineData("reinforcement", "exlib-handassembly-reinforced")]
  [InlineData("padlock", "exlib-handassembly-locked")]
  [InlineData("claim build", null)]
  public void A_refused_building_is_told_once_by_the_side_that_asks(
    string protection,
    string? line
  ) {
    Protect(protection);
    IPlayer stranger = Player("stranger");

    Assert.NotNull(
      Protection.Refusal(_world.World, stranger, Build, Principal)
    );
    AssertTold(_world.World, stranger, null, 0);

    Assert.True(Protection.Refuses(_world.World, stranger, Build, Principal));
    if (line != null)
      ((IServerPlayer)stranger)
        .Received(1)
        .SendIngameError(
          line,
          Lang.GetL("en", "game:placefailure-" + line),
          Arg.Any<object[]>()
        );
    AssertClaimTold(_world.World, stranger, line == null ? 1 : 0);
    _world
      .ClientApi.DidNotReceive()
      .TriggerIngameError(
        Arg.Any<object>(),
        Arg.Any<string>(),
        Arg.Any<string>()
      );

    Assert.True(Protection.Refuses(Client, stranger, Build, Principal));
    AssertTold(Client, stranger, line, 1, "game:placefailure-" + line);
  }

  // The claim's line is the game's own, shown by TryAccess; every other one is the line asked for here.
  private void AssertTold(
    IWorldAccessor world,
    IPlayer player,
    string? line,
    int times,
    string key = ""
  ) {
    if (line != null)
      _world
        .ClientApi.Received(times)
        .TriggerIngameError(_block, line, Lang.Get(key));
    else
      _world
        .ClientApi.DidNotReceive()
        .TriggerIngameError(
          Arg.Any<object>(),
          Arg.Any<string>(),
          Arg.Any<string>()
        );
    AssertClaimTold(world, player, line == null ? times : 0);
  }

  private static void AssertClaimTold(
    IWorldAccessor world,
    IPlayer player,
    int times
  ) =>
    world
      .Claims.Received(times)
      .TryAccess(player, Principal, Arg.Any<EnumBlockAccessFlags>());

  private static BlockPos Cell(int east) => Principal.AddCopy(east, 0, 0);

  private IPlayer Player(string who) {
    TestPlayer player = _world.Player(who);
    player.GameMode =
      who == "admin" ? EnumGameMode.Creative : EnumGameMode.Survival;
    player.Player.HasPrivilege(Privilege.commandplayer).Returns(who == "admin");
    player
      .Player.GetGroup(Arg.Any<int>())
      .Returns(c =>
        who == "member" && c.Arg<int>() == Group
          ? new PlayerGroupMembership()
          : null!
      );
    player.ServerPlayer!.LanguageCode.Returns("en");
    return player.Player;
  }

  private void Protect(string protection) {
    if (protection.StartsWith("claim", StringComparison.Ordinal)) {
      _claimed.Add((Principal, protection == "claim use" ? Use : Build));
      return;
    }
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(Principal.Y << 16) | (Principal.Z << 8) | Principal.X] = new() {
          PlayerUID = _world.Player("owner").Player.PlayerUID,
          GroupUid = Group,
          Strength = 1,
          Locked = protection == "padlock",
        },
      }
    );
    _chunk.GetModdata("reinforcements").Returns(data);
  }

  private sealed class Host : Block {
    public int Clicks { get; private set; }
    public int Breaks { get; private set; }

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      Clicks++;
      return true;
    }

    public override void OnBlockBroken(
      IWorldAccessor world,
      BlockPos pos,
      IPlayer byPlayer,
      float dropQuantityMultiplier = 1f
    ) => Breaks++;
  }
}
