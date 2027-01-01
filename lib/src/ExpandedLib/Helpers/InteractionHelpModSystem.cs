using System;
using System.Reflection;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.Client.NoObf;

namespace ExpandedLib.Helpers;

/// <summary>Composes the game's interaction help again when the active hotbar slot or its stack changes. The
/// game composes it when the aimed block changes, so a line depending on the held item would stay old.</summary>
internal sealed class InteractionHelpModSystem : ModSystem {
  private ICoreClientAPI? _api;
  private IInventory? _hotbar;
  private int _slot;
  private ItemStack? _held;
  private Action? _compose;
  private Action? _clear;

  public override bool ShouldLoad(EnumAppSide forSide) =>
    forSide == EnumAppSide.Client;

  public override void StartClientSide(ICoreClientAPI api) {
    _api = api;
    api.Event.LevelFinalize += Hook;
  }

  public override void Dispose() {
    if (_api != null) {
      _api.Event.LevelFinalize -= Hook;
      _api.Event.AfterActiveSlotChanged -= OnSlotChanged;
    }
    if (_hotbar != null)
      _hotbar.SlotModified -= OnSlotModified;
    base.Dispose();
  }

  // The player and its hotbar exist from the level's finalizing on.
  private void Hook() {
    _hotbar = _api!.World.Player.InventoryManager.GetHotbarInventory();
    Changed();
    _api.Event.AfterActiveSlotChanged += OnSlotChanged;
    _hotbar.SlotModified += OnSlotModified;
  }

  private void OnSlotChanged(ActiveSlotChangeEventArgs args) => Refresh();

  private void OnSlotModified(int slot) => Refresh();

  private void Refresh() {
    if (!Changed())
      return;
    if (_compose == null) {
      object? hud = _api!.Gui.LoadedGuis.Find(g =>
        g.GetType().Name == "HudElementInteractionHelp"
      );
      _compose = Composer(hud);
      _clear = Clearer(hud);
    }
    if (_compose == null)
      return;
    IClientPlayer player = _api!.World.Player;
    if (
      !ForeignAsk.Of(
        player.CurrentEntitySelection?.Entity?.Code
          ?? player.CurrentBlockSelection?.Block?.Code,
        "interaction help",
        _compose,
        static compose => {
          compose();
          return true;
        },
        false
      )
    )
      _clear?.Invoke();
  }

  // Whether the active slot or its stack differs from the last call's; remembers both.
  private bool Changed() {
    IPlayerInventoryManager inventory = _api!.World.Player.InventoryManager;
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
              _api.World,
              _held,
              GlobalConstants.IgnoredStackAttributes
            )
      )
    )
      return false;
    _slot = slot;
    _held = stack?.Clone();
    return true;
  }

  /// <summary>The private method of the game's help HUD that composes it.</summary>
  /// <param name="hud">The help HUD, or null.</param>
  /// <returns>Null for a null HUD or one without the method.</returns>
  internal static Action? Composer(object? hud) =>
    hud
      ?.GetType()
      .GetMethod(
        "ComposeBlockWorldInteractionHelp",
        BindingFlags.NonPublic | BindingFlags.Instance
      )
      ?.CreateDelegate<Action>(hud);

  /// <summary>Takes the lines off the game's help HUD.</summary>
  /// <param name="hud">The help HUD, or null.</param>
  /// <returns>Null for a null HUD or one without the field that draws them.</returns>
  internal static Action? Clearer(object? hud) =>
    hud
      ?.GetType()
      .GetField("wiUtil", BindingFlags.NonPublic | BindingFlags.Instance)
      ?.GetValue(hud)
      is DrawWorldInteractionUtil lines
      ? () => lines.ComposeBlockWorldInteractionHelp([])
      : null;
}
