using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the safety valve's player verbs: fit, notch out and in, the wrench, and the drop.</summary>
public class BoilerSafetyValveVerbTests {
  private const string ValveCode = "iiex:safetyvalve";

  private static BoilerRig Rig(float atm, bool fitted, int notch = 0) =>
    new BoilerRig()
      .SetWater(600f)
      .SetSteam(atm * 1000f)
      .SetSafetyValve(fitted, notch);

  private static TestPlayer Holding(BoilerRig rig, string? code) {
    TestPlayer player = TestPlayer.Create(rig.World);
    if (code != null)
      player.Hold(new ItemStack(rig.World.RegisterItem(code)));
    return player;
  }

  private static bool Click(
    BoilerRig rig,
    TestPlayer player,
    bool sneak = false
  ) {
    player.Entity.Controls.ShiftKey = sneak;
    return ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
      rig.World.World,
      player.Player,
      new BlockSelection { Position = rig.Be.Pos },
      rig.Block.SafetyValveWorldPos(rig.Be.Pos)
    );
  }

  private static void AssertError(TestPlayer player, string code) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  // Fails when a boiler whose block declares no valve seat takes a valve on its principal cell.
  [Fact]
  public void A_boiler_without_a_seat_takes_no_valve() {
    var rig = Rig(0.2f, fitted: false);
    rig.Block.Attributes = new JsonObject(new JObject());
    var player = Holding(rig, ValveCode);

    Click(rig, player);

    Assert.False(rig.Be.SafetyValveFitted);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the fit does not take the item or does not set the fitted state.
  [Fact]
  public void Fitting_takes_the_valve_and_sets_the_state() {
    var rig = Rig(0.2f, fitted: false);
    var player = Holding(rig, ValveCode);

    Assert.True(Click(rig, player));

    Assert.True(rig.Be.SafetyValveFitted);
    Assert.True(player.ActiveSlot.Empty);
  }

  // Fails when BlockEntityBoiler.TryFitSafetyValve accepts a valve onto a fitted seat.
  [Fact]
  public void A_second_valve_is_refused() {
    var rig = Rig(0.2f, fitted: true, notch: 1);
    var player = Holding(rig, ValveCode);

    Assert.False(rig.Be.TryFitSafetyValve(player.Player, player.ActiveSlot));

    Assert.Equal(1, player.ActiveSlot.StackSize);
    Assert.Equal(1, rig.Be.SafetyValveNotch);
  }

  // Fails when a click on the seat takes another domain's item of the valve's path.
  [Fact]
  public void Another_domains_valve_item_is_not_a_click_on_the_seat() {
    var rig = Rig(0.2f, fitted: false);
    var player = Holding(rig, "othermod:safetyvalve");

    Assert.False(Click(rig, player));

    Assert.False(rig.Be.SafetyValveFitted);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when BlockEntityBoiler.TryFitSafetyValve takes another domain's item of the valve's path.
  [Fact]
  public void Another_domains_valve_item_is_refused_by_the_seat() {
    var rig = Rig(0.2f, fitted: false);
    var player = Holding(rig, "othermod:safetyvalve");

    Assert.False(rig.Be.TryFitSafetyValve(player.Player, player.ActiveSlot));

    Assert.False(rig.Be.SafetyValveFitted);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the fit ignores the 0.5 atm limit.
  [Fact]
  public void Fitting_above_half_an_atmosphere_is_refused() {
    var rig = Rig(0.6f, fitted: false);
    var player = Holding(rig, ValveCode);

    Click(rig, player);

    Assert.False(rig.Be.SafetyValveFitted);
    Assert.Equal(1, player.ActiveSlot.StackSize);
    AssertError(player, "iiex-safetyvalve-blowdown");
  }

  // Fails when an empty hand does not step the ball out, or sneaking does not step it in.
  [Fact]
  public void Empty_hand_steps_the_ball_out_and_sneak_steps_it_in() {
    var rig = Rig(1f, fitted: true, notch: 1);
    var player = Holding(rig, null);

    Click(rig, player);
    Assert.Equal(2, rig.Be.SafetyValveNotch);

    Click(rig, player, sneak: true);
    Click(rig, player, sneak: true);
    Assert.Equal(0, rig.Be.SafetyValveNotch);
  }

  // Fails when the notch walks below 0.
  [Fact]
  public void The_ball_stops_at_notch_zero() {
    var rig = Rig(1f, fitted: true, notch: 0);
    var player = Holding(rig, null);

    Click(rig, player, sneak: true);

    Assert.Equal(0, rig.Be.SafetyValveNotch);
  }

  // Fails when the notch passes the rating's limit, or the refusal is silent.
  [Fact]
  public void The_ball_stops_at_the_rating() {
    var rig = Rig(1f, fitted: true);
    int max = rig.Be.SafetyValveMaxNotch;
    rig.SetSafetyValve(true, max);
    var player = Holding(rig, null);

    Click(rig, player);

    Assert.Equal(max, rig.Be.SafetyValveNotch);
    AssertError(player, "iiex-safetyvalve-limit");
  }

  // Fails when the wrench leaves the valve on under 0.5 atm, or the valve does not reach the inventory.
  [Fact]
  public void The_wrench_takes_the_valve_off_under_half_an_atmosphere() {
    var rig = Rig(0.49f, fitted: true);
    rig.World.RegisterItem(ValveCode);
    var player = Holding(rig, "game:wrench-steel");
    player
      .Player.InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });

    Assert.True(Click(rig, player));

    Assert.False(rig.Be.SafetyValveFitted);
    player
      .Player.InventoryManager.Received()
      .TryGiveItemstack(
        Arg.Is<ItemStack>(s => s.Collectible.Code.ToString() == ValveCode)
      );
    Assert.Empty(rig.World.Drops);
  }

  // Fails when the wrench works above 0.5 atm.
  [Fact]
  public void The_wrench_is_refused_above_half_an_atmosphere() {
    var rig = Rig(0.51f, fitted: true);
    rig.World.RegisterItem(ValveCode);
    var player = Holding(rig, "game:wrench-steel");

    Click(rig, player);

    Assert.True(rig.Be.SafetyValveFitted);
    AssertError(player, "iiex-safetyvalve-blowdown");
  }

  // Fails when a valve the inventory refuses is lost instead of spawned.
  [Fact]
  public void A_valve_that_does_not_fit_the_inventory_lands_at_the_feet() {
    var rig = Rig(0.1f, fitted: true);
    rig.World.RegisterItem(ValveCode);
    var player = Holding(rig, "game:wrench-steel");
    player
      .Player.InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(false);

    Click(rig, player);

    Assert.Contains(
      rig.World.Drops,
      d => d.Collectible.Code.ToString() == ValveCode
    );
  }

  // Fails when breaking the boiler loses a fitted valve.
  [Fact]
  public void Breaking_the_boiler_drops_a_fitted_valve() {
    var rig = Rig(1f, fitted: true);
    rig.World.RegisterItem(ValveCode);
    var player = Holding(rig, null);

    ReflectionHelpers.SetField(rig.Block, "api", rig.World.Api);
    rig.World.Accessor.BreakBlock(rig.Be.Pos, player.Player);

    Assert.Contains(
      rig.World.Drops,
      d => d.Collectible.Code.ToString() == ValveCode
    );
  }

  // Fails when a refused break takes the fitted valve off (mutant: BlockBoiler drops it ahead of the base call).
  [Fact]
  public void A_refused_break_leaves_the_fitted_valve() {
    var rig = Rig(1f, fitted: true);
    rig.World.RegisterItem(ValveCode);
    var player = Holding(rig, null);
    ReflectionHelpers.SetField(rig.Block, "api", rig.World.Api);
    var refusal = new BreakRefusal(rig.Block);
    rig.Block.BlockBehaviors = [refusal];
    rig.Block.CollectibleBehaviors = [.. rig.Block.BlockBehaviors];

    rig.World.Accessor.BreakBlock(rig.Be.Pos, player.Player);

    Assert.Equal(1, refusal.Asked);
    Assert.Empty(rig.World.Drops);
    Assert.True(rig.Be.SafetyValveFitted);
    Assert.Same(rig.Block, rig.World.GetBlock(rig.Be.Pos));
  }

  // Fails when a seat with no valve drops one.
  [Fact]
  public void Breaking_a_boiler_with_a_blank_seat_drops_no_valve() {
    var rig = Rig(1f, fitted: false);
    rig.World.RegisterItem(ValveCode);
    var player = Holding(rig, null);

    ReflectionHelpers.SetField(rig.Block, "api", rig.World.Api);
    rig.World.Accessor.BreakBlock(rig.Be.Pos, player.Player);

    Assert.DoesNotContain(
      rig.World.Drops,
      d => d.Collectible.Code.ToString() == ValveCode
    );
  }

  // Fails when a burst loses a fitted valve.
  [Fact]
  public void A_burst_drops_a_fitted_valve() {
    var rig = Rig(1f, fitted: true);
    rig.World.RegisterItem(ValveCode);

    ReflectionHelpers.Invoke(rig.Be, "Explode");

    Assert.Contains(
      rig.World.Drops,
      d => d.Collectible.Code.ToString() == ValveCode
    );
  }
}
