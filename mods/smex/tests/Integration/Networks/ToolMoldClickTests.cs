using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using SteelmakingExpanded.Molds;
using SteelmakingExpanded.Patches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Clicks on a tool mold standing on the ground, and its break, through the mod's patches on
/// vanilla's block: what the patch claims, what it leaves to the game, and what a switched-off type
/// and a padlock change.
/// </summary>
public sealed class ToolMoldClickTests : IDisposable {
  private static readonly BlockPos At = new(3, 4, 5);

  private readonly HarmonyFixture _patches = new(
    "legacytest.toolmoldclick",
    typeof(ToolMoldPatches).Assembly
  );
  private readonly TestWorld _world = new();
  private readonly TestPlayer _player;

  public ToolMoldClickTests() {
    TestLang.Init();
    MoltenClock.RegisterMetals(_world);
    _player = _world.Player("smith");
    _player.GameMode = EnumGameMode.Survival;
  }

  public void Dispose() => _patches.Dispose();

  #region Molds that break for their casting

  // Red without the BreaksWhenFilled branch: the patch hands the anvil over and the mold stays.
  [Fact]
  public void A_finished_anvil_stays_in_its_mold_until_the_mold_is_broken() {
    BlockEntityToolMold be = Stand(AnvilMold(), MoltenClock.Iron, 900, 100f);

    Assert.False(_player.Interact(At));

    Assert.Equal(900, be.FillLevel);
    Assert.Same(be, _world.GetBlockEntity(At));
    Assert.Empty(Carried());
    Assert.Equal(["game:anvil-iron"], BreakCodes(be.Block));
  }

  // Red with the branch after the client's early return: the client takes the click and shows
  // nothing.
  [Fact]
  public void The_client_leaves_a_filled_anvil_mold_to_the_game() {
    Stand(AnvilMold(), MoltenClock.Iron, 900, 100f);

    Assert.False(ClientClick());
  }

  [Fact]
  public void An_empty_anvil_mold_is_picked_up() {
    Stand(AnvilMold(), null, 0, 0f);

    Assert.True(_player.Interact(At));

    Assert.Equal(["game:toolmold-blue-fired-anvil"], Carried());
    Assert.Null(_world.GetBlockEntity(At));
  }

  #endregion

  #region An item in hand

  // Red without the held-item branch: the mold is picked up from under the item.
  [Theory]
  [InlineData(0, 0f)]
  [InlineData(80, 1700f)]
  [InlineData(80, 100f)]
  [InlineData(200, 1700f)]
  public void An_item_in_hand_goes_past_a_mold_with_no_finished_casting(
    int units,
    float temp
  ) {
    BlockEntityToolMold be = Stand(
      MoltenClock.DoubleIngotMold(),
      MoltenClock.Iron,
      units,
      temp
    );

    Assert.False(_player.Interact(At, Tool()));
    Assert.False(ClientClick());

    Assert.Same(be, _world.GetBlockEntity(At));
    Assert.Equal(units, be.FillLevel);
    Assert.Equal(["game:tool"], Carried());
  }

  // Red with the click on a full, hardened charge the mold cannot cast left to vanilla, which
  // empties the mold for nothing.
  [Fact]
  public void A_hardened_charge_the_mold_cannot_cast_survives_a_click_with_an_item() {
    _world.RegisterItem("game:slag", 1500f);
    BlockEntityToolMold be = Stand(
      MoltenClock.DoubleIngotMold(),
      "game:slag",
      200,
      100f
    );

    Assert.False(_player.Interact(At, Tool()));

    Assert.Equal(200, be.FillLevel);
    Assert.NotNull(be.MetalContent);
  }

  // Red with the held-item branch taking every click with an item in hand.
  [Fact]
  public void A_finished_casting_comes_with_an_item_in_hand() {
    BlockEntityToolMold be = Stand(
      MoltenClock.DoubleIngotMold(),
      MoltenClock.Iron,
      200,
      100f
    );

    Assert.True(_player.Interact(At, Tool()));

    Assert.Equal(["game:ingot-iron", "game:tool"], Carried().Order());
    Assert.Equal(0, be.FillLevel);
  }

  // Red with the held-item branch taking a held mold for an item: vanilla leaves a part-filled mold.
  [Fact]
  public void A_mold_in_hand_still_picks_up_a_part_filled_mold() {
    Block mold = MoltenClock.DoubleIngotMold();
    Stand(mold, MoltenClock.Iron, 80, 100f);

    Assert.True(_player.Interact(At, new ItemStack(mold)));

    Assert.Null(_world.GetBlockEntity(At));
    Assert.Equal(2, Carried().Length);
  }

  #endregion

  #region A switched-off type

  // Red with the click refused for a switched-off type.
  [Fact]
  public void A_finished_casting_is_lifted_out_of_a_switched_off_mold() =>
    SwitchedOff(() => {
      BlockEntityToolMold be = Stand(
        MoltenClock.DoubleIngotMold(),
        MoltenClock.Iron,
        200,
        100f
      );

      Assert.True(_player.Interact(At));

      Assert.Equal(["game:ingot-iron"], Carried());
      Assert.Equal(2, _player.ActiveSlot.StackSize);
      Assert.Equal(0, be.FillLevel);
      Assert.Same(be, _world.GetBlockEntity(At));
    });

  // Red with the casting withheld from a switched-off mold's drops.
  [Fact]
  public void A_switched_off_mold_breaks_into_what_an_enabled_one_does() {
    Block mold = MoltenClock.DoubleIngotMold();
    Stand(mold, MoltenClock.Iron, 200, 100f);
    string[] enabled = BreakCodes(mold);

    SwitchedOff(() => Assert.Equal(enabled, BreakCodes(mold)));
    Assert.Contains("game:ingot-iron", enabled);
  }

  // Red without the CanReceive postfix; the enabled half with it refusing every mold.
  [Fact]
  public void A_switched_off_mold_takes_no_more_metal() {
    BlockEntityToolMold be = Stand(
      MoltenClock.DoubleIngotMold(),
      MoltenClock.Iron,
      80,
      1700f
    );
    ItemStack iron = MoltenMetal.CreateStack(
      _world.World,
      MoltenClock.Iron,
      1700f
    )!;

    Assert.True(be.CanReceive(iron));
    SwitchedOff(() => Assert.False(be.CanReceive(iron)));
  }

  // Red without the GetBlockInfo postfix.
  [Fact]
  public void A_switched_off_mold_says_so_when_looked_at() {
    BlockEntityToolMold be = Stand(MoltenClock.DoubleIngotMold(), null, 0, 0f);

    Assert.DoesNotContain("smex:mold-typeoff", Info(be));
    SwitchedOff(() => Assert.Contains("smex:mold-typeoff", Info(be)));
  }

  #endregion

  #region Help

  // Red when the postfix appends to the help list the server never loads.
  [Fact]
  public void A_mold_with_no_help_list_still_offers_its_pick_up() {
    Stand(MoltenClock.DoubleIngotMold(), MoltenClock.Iron, 80, 100f);

    WorldInteraction[] help = _world
      .GetBlock(At)
      .GetPlacedBlockInteractionHelp(
        _world.World,
        new BlockSelection { Position = At },
        _player.Player
      );

    Assert.Contains(help, h => h.ActionLangCode == "blockhelp-toolmold-pickup");
  }

  #endregion

  #region Padlock

  // Red without the padlock asked in the click patch.
  [Theory]
  [InlineData(0, 0f)]
  [InlineData(200, 100f)]
  public void A_strangers_click_leaves_a_locked_mold_alone(
    int units,
    float temp
  ) {
    BlockEntityToolMold be = Locked(units, temp, owner: "founder");

    _player.Interact(At);

    Assert.Same(be, _world.GetBlockEntity(At));
    Assert.Equal(units, be.FillLevel);
    Assert.Empty(Carried());
  }

  // Red with the padlock refusing its owner.
  [Fact]
  public void The_owner_takes_a_casting_from_a_locked_mold() {
    Locked(200, 100f, owner: "smith");

    Assert.True(_player.Interact(At));

    Assert.Equal(["game:ingot-iron"], Carried());
  }

  private BlockEntityToolMold Locked(int units, float temp, string owner) {
    _world.StartModSystem<ModSystemBlockReinforcement>();
    Block mold = MoltenClock.DoubleIngotMold();
    mold.BlockBehaviors = [new BlockBehaviorLockable(mold)];
    BlockEntityToolMold be = Stand(mold, MoltenClock.Iron, units, temp);
    byte[] data = SerializerUtil.Serialize(
      new Dictionary<int, BlockReinforcement> {
        [(At.Y % 32 << 16) | (At.Z % 32 << 8) | (At.X % 32)] = new() {
          PlayerUID = _world.Player(owner).Player.PlayerUID,
          Strength = 1,
          Locked = true,
        },
      }
    );
    _world
      .Accessor.GetChunkAtBlockPos(At)
      .GetModdata("reinforcements")
      .Returns(data);
    _player
      .Player.GetGroup(Arg.Any<int>())
      .Returns((PlayerGroupMembership)null!);
    return be;
  }

  #endregion

  #region Helpers

  private BlockEntityToolMold Stand(
    Block mold,
    string? metal,
    int units,
    float temp
  ) {
    BlockEntityToolMold be = MoltenClock.MoldOnTheGround(_world, At, mold);
    if (metal == null || units == 0)
      return be;
    be.MetalContent = MoltenMetal.CreateStack(_world.World, metal, temp);
    be.FillLevel = units;
    return be;
  }

  /// <summary>Vanilla's fired anvil mold with the attributes the game ships for it.</summary>
  private Block AnvilMold() {
    _world.Register(TestBlocks.Configure(new Block(), "game:anvil-iron", 901));
    var type = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          VsAssemblyResolver.InstallPath!,
          "assets/survival/blocktypes/clay/fired/toolmold.json"
        )
      )
    );
    var block = TestBlocks.Configure(
      new BlockToolMold(),
      "game:toolmold-blue-fired-anvil",
      902,
      ("color", "blue"),
      ("materialtype", "fired"),
      ("tooltype", "anvil")
    );
    block.Attributes = new JsonObject(
      type["attributesByType"]!["toolmold-*-fired-anvil"]!
    );
    return block;
  }

  private ItemStack Tool() => new(_world.RegisterItem("game:tool"));

  /// <summary>The client's answer to a plain click on the mold, over its own copy of the entity.</summary>
  private bool ClientClick() {
    Assert.Single(ClientTwin.Stand(_world, _world.GetBlockEntity(At)!));
    return _world
      .GetBlock(At)
      .OnBlockInteractStart(
        _world.ClientApi.World,
        _player.Player,
        new BlockSelection {
          Position = At,
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        }
      );
  }

  private string[] Carried() =>
    [
      .. _player
        .Hotbar.Where(s => !s.Empty)
        .Select(s => s.Itemstack.Collectible.Code.ToString()),
    ];

  private string[] BreakCodes(Block mold) =>
    [
      .. mold.GetDrops(_world.World, At, _player.Player)
        .Select(s => s.Collectible.Code.ToString())
        .Order(),
    ];

  private string Info(BlockEntityToolMold be) {
    var text = new System.Text.StringBuilder();
    be.GetBlockInfo(_player.Player, text);
    return text.ToString();
  }

  private static void SwitchedOff(Action act) {
    MoldGating.SetEnabled("ingot", false);
    try {
      act();
    } finally {
      MoldGating.SetEnabled("ingot", true);
    }
  }

  #endregion
}
