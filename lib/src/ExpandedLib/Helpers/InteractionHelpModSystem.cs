using System;
using System.Reflection;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ExpandedLib.Helpers;

/// <summary>Composes the game's interaction help again when the active hotbar slot or its stack changes. The
/// game composes it when the aimed block changes, so a line depending on the held item would stay old.</summary>
internal sealed class InteractionHelpModSystem : ModSystem {
  private const int PollMs = 50;

  private int _slot = -1;
  private ItemStack? _held;
  private Action? _compose;

  public override bool ShouldLoad(EnumAppSide forSide) =>
    forSide == EnumAppSide.Client;

  public override void StartClientSide(ICoreClientAPI api) =>
    api.Event.RegisterGameTickListener(_ => Poll(api), PollMs);

  private void Poll(ICoreClientAPI api) {
    if (api.World.Player?.InventoryManager is not { } inventory)
      return;
    int slot = inventory.ActiveHotbarSlotNumber;
    ItemStack? stack = inventory.ActiveHotbarSlot?.Itemstack;
    // Temperature and the other attributes the game ignores change without a change of item.
    if (
      slot == _slot
      && (
        stack == null
          ? _held == null
          : _held != null
            && stack.StackSize == _held.StackSize
            && stack.Equals(
              api.World,
              _held,
              GlobalConstants.IgnoredStackAttributes
            )
      )
    )
      return;
    _slot = slot;
    _held = stack?.Clone();
    _compose ??= Composer(
      api.Gui.LoadedGuis.Find(g =>
        g.GetType().Name == "HudElementInteractionHelp"
      )
    );
    _compose?.Invoke();
  }

  /// <summary>The private method of the game's help HUD that composes it.</summary>
  /// <param name="hud">The help HUD, or null.</param>
  /// <returns>Null for a null HUD or one without the method.</returns>
  internal static Action? Composer(object? hud) =>
    hud?.GetType()
      .GetMethod(
        "ComposeBlockWorldInteractionHelp",
        BindingFlags.NonPublic | BindingFlags.Instance
      )
      ?.CreateDelegate<Action>(hud);
}
