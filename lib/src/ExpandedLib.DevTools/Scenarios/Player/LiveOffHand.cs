using System;
using ExpandedLib.Scenarios;
using Vintagestory.API.Common;

namespace ExpandedLib.DevTools;

/// <summary>The one way a scenario fills an off-hand slot.</summary>
internal static class LiveOffHand {
  /// <summary>Puts <paramref name="stack"/> in <paramref name="slot"/> unless the game's off-hand slot
  /// would refuse it.</summary>
  /// <exception cref="StepFailure">The stack is refused; the slot is untouched.</exception>
  internal static void Put(ItemSlot slot, ItemStack? stack) {
    if (SetupOffHand.Refusal(stack) is { } refusal)
      throw new StepFailure(refusal, Suspect.Scenario);
    slot.Itemstack = stack;
  }
}

/// <summary>An off-hand stack a step leaves with a joined player, as a player keeps tongs while what the active
/// slot holds is too hot to hold.</summary>
internal sealed class KeptOffHand {
  private ItemStack? _stack;
  private Action? _giveBack;

  /// <summary>Whether a stack is kept.</summary>
  public bool Any => _stack != null;

  /// <summary>Keeps <paramref name="stack"/>, which stands in the off-hand slot.</summary>
  /// <param name="giveBack">Returns the stack to where the step drew it from; run once.</param>
  public void Keep(ItemStack stack, Action giveBack) {
    _stack = stack;
    _giveBack = giveBack;
  }

  /// <summary>Keeps the stack <paramref name="offHand"/> lends when the ending step keeps a hand too hot to
  /// hold without it; otherwise does nothing.</summary>
  /// <param name="world">The world whose calendar the held stack's temperature is read against.</param>
  /// <param name="held">The active slot's stack, or null.</param>
  /// <param name="keep">Whether the step leaves the hand's stack in the active slot.</param>
  /// <param name="giveBack">Returns the lent stack to where the step drew it from; run once.</param>
  public void KeepUnder(
    IWorldAccessor world,
    ItemSlot offHand,
    ItemStack? held,
    bool keep,
    Action<ItemStack> giveBack
  ) {
    if (
      keep
      && held != null
      && Lent(offHand) is { } lent
      && SetupPickUp.HeatRefusal(world, held, null) != null
      && SetupPickUp.HeatRefusal(world, held, lent) == null
    )
      Keep(lent, () => giveBack(lent));
  }

  /// <summary>Puts <paramref name="tongs"/> in an empty <paramref name="offHand"/> and keeps them, from no
  /// pack, when <paramref name="held"/> is too hot to hold without them; otherwise does nothing.</summary>
  /// <param name="world">The world whose calendar the held stack's temperature is read against.</param>
  /// <param name="held">The stack the active slot is about to hold, or null.</param>
  public void LendUnder(
    IWorldAccessor world,
    ItemSlot offHand,
    ItemStack? held,
    ItemStack tongs
  ) {
    if (
      offHand.Itemstack != null
      || held == null
      || SetupPickUp.HeatRefusal(world, held, null) == null
    )
      return;
    LiveOffHand.Put(offHand, tongs);
    Keep(tongs, () => { });
  }

  /// <summary>The stack of <paramref name="offHand"/> a step gives back as it ends: null when the slot is empty
  /// or holds the kept one.</summary>
  public ItemStack? Lent(ItemSlot offHand) =>
    ReferenceEquals(offHand.Itemstack, _stack) ? null : offHand.Itemstack;

  /// <summary>Puts <paramref name="stack"/> in <paramref name="offHand"/> as <see cref="LiveOffHand.Put"/>
  /// does, the kept stack given back first. Emptying the slot leaves the kept stack in it while
  /// <paramref name="held"/> is too hot to hold without it.</summary>
  /// <param name="world">The world whose calendar the held stack's temperature is read against.</param>
  /// <param name="stack">The stack to put, or null to empty the slot.</param>
  /// <param name="held">The active slot's stack, or null.</param>
  /// <exception cref="StepFailure">The stack is refused.</exception>
  public void Put(
    IWorldAccessor world,
    ItemSlot offHand,
    ItemStack? stack,
    ItemStack? held
  ) {
    if (
      stack == null
      && _stack != null
      && held != null
      && SetupPickUp.HeatRefusal(world, held, null) != null
    )
      return;
    Return(offHand);
    LiveOffHand.Put(offHand, stack);
  }

  /// <summary>Takes the kept stack out of <paramref name="offHand"/> and gives it back, whatever the active
  /// slot holds; does nothing when none is kept.</summary>
  public void Return(ItemSlot offHand) {
    if (_stack == null)
      return;
    if (ReferenceEquals(offHand.Itemstack, _stack))
      offHand.Itemstack = null;
    _giveBack!();
    _stack = null;
    _giveBack = null;
  }
}
