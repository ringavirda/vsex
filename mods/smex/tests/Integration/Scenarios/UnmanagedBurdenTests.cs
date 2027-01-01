using System;
using ExpandedLib.Testing;
using HarmonyLib;
using PipesAndPowerExpanded.Tests;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using SteelmakingExpanded.Patches;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// A burden pile no blast furnace manages refuses ignition by hand, by firestarter and from a
/// burning neighbour, and goes out if a loaded save has it burning; a managed pile and an
/// ordinary coal pile light as before. The coal pile patches are applied under a test-only
/// Harmony id and removed on dispose.
/// </summary>
public sealed class UnmanagedBurdenTests : IDisposable {
  private const string HarmonyId = "legacytest.unmanagedburden";

  private readonly Harmony _harmony = new(HarmonyId);
  private readonly TestWorld _world = new();
  private int _nextItemId = 5000;

  public UnmanagedBurdenTests() =>
    _harmony.CreateClassProcessor(typeof(CoalPileBurdenPatches)).Patch();

  public void Dispose() => _harmony.UnpatchAll(HarmonyId);

  private BlockEntityCoalPile Pile(BlockPos pos, string domain, string code) {
    var pile = new BlockEntityCoalPile { Pos = pos.Copy() };
    var inv = new InventoryGeneric(1, "coalpile", "test", _world.Api, null);
    var item = new Item {
      Code = new AssetLocation(domain, code),
      ItemId = _nextItemId++,
    };
    ReflectionHelpers.SetField(pile, "inventory", inv);
    _world.Place(
      pos,
      TestBlocks.Configure(new Block(), "game:coalpile", 50, ("dummy", "x")),
      pile
    );
    _world.Initialize(pile);
    inv[0].Itemstack = new ItemStack(item, 16);
    return pile;
  }

  private BlockEntityCoalPile Burden(BlockPos pos) =>
    Pile(pos, "smex", "burden");

  private static void Light(BlockEntityCoalPile pile) =>
    ReflectionHelpers.SetField(pile, "burning", true);

  private void LightWithBurningTick(BlockEntityCoalPile pile) {
    Light(pile);
    pile.RegisterServerTickListener();
  }

  private void Run(int seconds) {
    for (int i = 0; i < seconds; i++)
      _world.AdvanceBlockEntityTime(1000);
  }

  [Fact]
  public void A_hand_lit_unmanaged_burden_pile_stays_unlit() {
    var pile = Burden(new BlockPos(0, 16, 0));

    pile.TryIgnite();

    Assert.False(pile.IsBurning);
  }

  [Fact]
  public void An_unmanaged_burden_pile_is_not_ignitable_by_a_firestarter() {
    var pile = Burden(new BlockPos(0, 16, 0));

    Assert.False(pile.CanIgnite);
  }

  [Fact]
  public void A_burning_neighbour_does_not_relight_an_unmanaged_burden_pile() {
    var coal = Pile(new BlockPos(0, 16, 0), "game", "charcoal");
    var burden = Burden(new BlockPos(1, 16, 0));
    var otherCoal = Pile(new BlockPos(-1, 16, 0), "game", "charcoal");
    LightWithBurningTick(coal);

    for (int i = 0; i < 60; i++) {
      _world.AdvanceHours(1.0 / BlastFurnaceRig.SecondsPerGameHour);
      Run(1);
    }

    Assert.True(otherCoal.IsBurning);
    Assert.Equal(
      0d,
      (double)ReflectionHelpers.GetField(burden, "burnStartTotalHours")!
    );
  }

  [Fact]
  public void An_unmanaged_burden_pile_burning_in_a_loaded_save_goes_out() {
    var pile = Burden(new BlockPos(0, 16, 0));
    Light(pile);

    Run(2);

    Assert.False(pile.IsBurning);
  }

  [Fact]
  public void A_managed_burden_pile_lights_and_stays_lit() {
    var pile = Burden(new BlockPos(0, 16, 0));
    BurdenPiles.SetManagedByFurnace(pile, true);

    pile.TryIgnite();
    Run(5);

    Assert.True(pile.IsBurning);
  }

  // Fails when BurningTickPrefix is taken out (burden is lost), and when OnCheckBurn leaves a
  // managed pile managed (it burns on). The coal pile stands for what the night takes.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_burning_burden_pile_no_furnace_claims_goes_out_after_a_night_and_loses_nothing(
    bool away
  ) {
    BlockEntityCoalPile burden = Lit("smex", "burden", new(0, 16, 0));
    BlockEntityCoalPile coal = Lit("game", "charcoal", new(4, 16, 0));

    foreach (BlockEntityCoalPile pile in new[] { burden, coal })
      if (away)
        _world.Reload(pile.Pos, _ => { });
    _world.AdvanceHours(MissedTime.Night);
    burden = (BlockEntityCoalPile)_world.GetBlockEntity(burden.Pos)!;
    Assert.True(burden.IsBurning);
    Run(12);

    Assert.False(burden.IsBurning);
    Assert.Equal(16, burden.inventory[0].StackSize);
    Assert.True(
      _world.GetBlockEntity(coal.Pos) is not BlockEntityCoalPile left
        || left.inventory[0].StackSize < 16
    );
  }

  private BlockEntityCoalPile Lit(string domain, string code, BlockPos at) {
    BlockEntityCoalPile pile = Pile(at, domain, code);
    pile.inventory[0].Itemstack = new ItemStack(
      _world.RegisterItem($"{domain}:{code}"),
      16
    );
    BurdenPiles.SetManagedByFurnace(pile, true);
    ReflectionHelpers.SetField(
      pile,
      "burnStartTotalHours",
      _world.World.Calendar.TotalHours
    );
    LightWithBurningTick(pile);
    return pile;
  }

  public static TheoryData<BlastFurnaceState, bool> Breaks() {
    var rows = new TheoryData<BlastFurnaceState, bool>();
    foreach (BlastFurnaceState state in Enum.GetValues<BlastFurnaceState>())
      foreach (bool door in new[] { false, true })
        rows.Add(state, door);
    return rows;
  }

  // Fails when the piles are released only while the furnace is not idle.
  [Theory]
  [MemberData(nameof(Breaks))]
  public void A_hearth_whose_furnace_is_broken_goes_out_and_stays_out(
    BlastFurnaceState state,
    bool door
  ) {
    var rig = new BlastFurnaceRig(burden: 32, pileSize: 16);
    rig.Tick().SetState(state);

    if (door)
      rig.Furnace.OnBlockRemoved();
    else
      rig.LoseStructure();

    Assert.False(rig.HearthAlight);
    Assert.All(rig.HearthPiles, pile => Assert.False(pile.CanIgnite));
    Assert.Equal(32, rig.HearthBurden);
  }

  // Fails when the mark of a pile lasts without a furnace that renews it.
  [Fact]
  public void A_pile_saved_as_managed_goes_out_when_no_furnace_claims_it() {
    var saved = new TreeAttribute();
    var hearth = Burden(new BlockPos(0, 16, 0));
    BurdenPiles.SetManagedByFurnace(hearth, true);
    Light(hearth);
    hearth.ToTreeAttributes(saved);
    var pile = Burden(new BlockPos(4, 16, 0));
    var stack = pile.inventory[0].Itemstack;
    pile.FromTreeAttributes(saved, _world.World);
    pile.inventory[0].Itemstack = stack;

    Run(5);
    Assert.True(pile.IsBurning);
    Run(10);

    Assert.False(pile.IsBurning);
    Assert.False(pile.CanIgnite);
  }

  [Fact]
  public void A_coal_pile_still_lights_by_hand() {
    var pile = Pile(new BlockPos(0, 16, 0), "game", "charcoal");

    Assert.True(pile.CanIgnite);
    pile.TryIgnite();

    Assert.True(pile.IsBurning);
  }
}
