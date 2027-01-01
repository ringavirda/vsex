using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace SteelmakingExpanded.Patches;

/// <summary>
/// Adds burden behaviour to the vanilla coal pile without replacing its block-entity class: a
/// pile of burden that no blast furnace manages refuses ignition by any route (hand, firestarter,
/// a burning neighbour) and goes out if it is found burning, so burden gives no heat outside a
/// blast furnace. A pile a blast furnace manages lights and burns for as long as the campaign
/// runs. Per-pile state lives in a side table keyed by the vanilla block entity, so other mods
/// that touch the coal pile can coexist.
/// <para>
/// A burning burden pile never burns its own stack down: only a blast furnace melt cycle takes
/// burden out of it. An unblown charge is burden that never got the air to work, so it is left
/// exactly as it was loaded, ready to be lit again - the furnace, not the pile, decides whether it
/// becomes iron.
/// </para>
/// </summary>
public static class BurdenPiles {
  /// <summary>Burn checks, one a second, a pile stays managed without its furnace renewing it. A furnace
  /// renews its piles every tick.</summary>
  private const int UnclaimedChecks = 10;

  private sealed class PileState {
    public bool Managed;
    public int ChecksUnclaimed;
  }

  private static readonly ConditionalWeakTable<
    BlockEntityCoalPile,
    PileState
  > _states = new();

  /// <summary>
  /// Marks <paramref name="pile"/> as managed (it lies in a blast furnace's hearth), which lets it
  /// light and burn. The mark lapses when it is not renewed for ten seconds.
  /// </summary>
  public static void SetManagedByFurnace(BlockEntityCoalPile pile, bool managed) {
    var state = _states.GetOrCreateValue(pile);
    state.Managed = managed;
    state.ChecksUnclaimed = 0;
  }

  /// <summary>
  /// Hands <paramref name="pile"/> back to unmanaged and puts it out - what a furnace does to its
  /// hearth when it goes out. The burden itself is untouched.
  /// </summary>
  public static void Release(BlockEntityCoalPile pile) {
    SetManagedByFurnace(pile, false);
    BurnOut(pile);
  }

  private static void BurnOut(BlockEntityCoalPile pile) {
    if (pile.IsBurning)
      pile.Extinguish();
  }

  private static readonly AccessTools.FieldRef<
    BlockEntityCoalPile,
    double
  > _burnStartTotalHours = AccessTools.FieldRefAccess<
    BlockEntityCoalPile,
    double
  >("burnStartTotalHours");

  private static bool HoldsBurden(BlockEntityCoalPile pile) =>
    pile.inventory != null
    && pile.inventory.Count > 0
    && !pile.inventory[0].Empty
    && pile.inventory[0].Itemstack?.Collectible.Code.Path == "burden";

  internal static void OnCheckBurn(BlockEntityCoalPile pile) {
    if (!HoldsBurden(pile))
      return;
    var state = _states.GetOrCreateValue(pile);
    if (state.Managed && ++state.ChecksUnclaimed > UnclaimedChecks)
      state.Managed = false;
    if (!state.Managed)
      BurnOut(pile);
  }

  /// <summary>
  /// Whether a pile may be set alight: false for burden no blast furnace manages.
  /// </summary>
  internal static bool MayIgnite(BlockEntityCoalPile pile) =>
    !HoldsBurden(pile) || _states.GetOrCreateValue(pile).Managed;

  /// <summary>
  /// Moves a burden pile's vanilla burn clock to now, so the burning tick that follows takes no
  /// layer from it. Any other pile is left to burn down as vanilla does.
  /// </summary>
  internal static void OnBurningTick(BlockEntityCoalPile pile) {
    if (HoldsBurden(pile))
      _burnStartTotalHours(pile) = pile.Api.World.Calendar.TotalHours;
  }

  internal static void SaveTo(BlockEntityCoalPile pile, ITreeAttribute tree) =>
    tree.SetBool("burdenManaged", _states.GetOrCreateValue(pile).Managed);

  internal static void LoadFrom(
    BlockEntityCoalPile pile,
    ITreeAttribute tree
  ) => SetManagedByFurnace(pile, tree.GetBool("burdenManaged"));
}

/// <summary>
/// Harmony hooks wiring <see cref="BurdenPiles"/> into the vanilla coal pile's
/// lifecycle: a refusal of ignition for unmanaged burden (the firestarter's check and the ignition itself), a server-side burn-check tick
/// (registered through the block entity, so it is cleaned up on removal/unload automatically), a
/// hold on the vanilla burning tick's layer loss for burden, and persistence of the managed flag.
/// </summary>
[HarmonyPatch(typeof(BlockEntityCoalPile))]
public static class CoalPileBurdenPatches {
  [HarmonyPostfix]
  [HarmonyPatch(nameof(BlockEntityCoalPile.Initialize))]
  public static void InitializePostfix(
    BlockEntityCoalPile __instance,
    ICoreAPI api
  ) {
    if (api.Side == EnumAppSide.Server)
      __instance.RegisterGameTickListener(
        _ => BurdenPiles.OnCheckBurn(__instance),
        1000
      );
  }

  [HarmonyPostfix]
  [HarmonyPatch(nameof(BlockEntityCoalPile.CanIgnite), MethodType.Getter)]
  public static void CanIgnitePostfix(
    BlockEntityCoalPile __instance,
    ref bool __result
  ) => __result &= BurdenPiles.MayIgnite(__instance);

  [HarmonyPrefix]
  [HarmonyPatch(nameof(BlockEntityCoalPile.TryIgnite))]
  public static bool TryIgnitePrefix(BlockEntityCoalPile __instance) =>
    BurdenPiles.MayIgnite(__instance);

  [HarmonyPrefix]
  [HarmonyPatch("OnBurningTickServer")]
  public static void BurningTickPrefix(BlockEntityCoalPile __instance) =>
    BurdenPiles.OnBurningTick(__instance);

  [HarmonyPostfix]
  [HarmonyPatch(nameof(BlockEntityCoalPile.ToTreeAttributes))]
  public static void ToTreePostfix(
    BlockEntityCoalPile __instance,
    ITreeAttribute tree
  ) => BurdenPiles.SaveTo(__instance, tree);

  [HarmonyPostfix]
  [HarmonyPatch(nameof(BlockEntityCoalPile.FromTreeAttributes))]
  public static void FromTreePostfix(
    BlockEntityCoalPile __instance,
    ITreeAttribute tree
  ) => BurdenPiles.LoadFrom(__instance, tree);
}
