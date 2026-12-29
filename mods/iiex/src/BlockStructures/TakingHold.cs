using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures;

/// <summary>A right button held down to take piece after piece into an empty hand, or to lay piece after piece out of a
/// full one. The machine's step answers true for as long as the hold runs, and spends the press through
/// <see cref="ExpandedLib.Blocks.ControlPress"/> once the hand has <see cref="Turned"/> or nothing is left to
/// take.</summary>
/// <remarks>Kept per player entity, so the client's and the server's are apart.</remarks>
internal static class TakingHold {
  /// <summary>Seconds of the hold between two pieces, the game's own wait between two clicks of a held button.</summary>
  public const float PieceSeconds = 0.25f;

  private sealed class Hold(BlockPos principal, int slot, bool empty) {
    public readonly BlockPos Principal = principal;
    public readonly int Slot = slot;
    public readonly bool Empty = empty;
    public float Next = PieceSeconds;
    public bool Refused;
  }

  private static readonly ConditionalWeakTable<EntityPlayer, Hold> Holds =
    new();

  /// <summary>Begins the hold with the click that takes or lays the first piece, on both sides and before the hand
  /// changes; replaces the player's earlier one. Does nothing for a player without an entity.</summary>
  /// <param name="player">The clicking player.</param>
  /// <param name="principal">The principal's position.</param>
  public static void Begin(IPlayer player, BlockPos principal) {
    if (player.Entity is { } entity)
      Holds.AddOrUpdate(
        entity,
        new Hold(principal.Copy(), SlotOf(player), HandEmpty(player))
      );
  }

  /// <summary>Ends the player's hold; does nothing when there is none.</summary>
  /// <param name="player">The player who let go or began another click.</param>
  public static void End(IPlayer player) {
    if (player.Entity is { } entity)
      Holds.Remove(entity);
  }

  /// <summary>Whether the player's running hold is one begun by <see cref="Begin"/> on the principal, with the same
  /// hotbar slot active.</summary>
  /// <param name="player">The holding player.</param>
  /// <param name="principal">The principal's position.</param>
  public static bool Runs(IPlayer player, BlockPos principal) =>
    Of(player) is { } hold
    && hold.Principal.Equals(principal)
    && hold.Slot == SlotOf(player);

  /// <summary>Whether the active hand, empty when the hold began, now holds a piece, or the other way round; false
  /// without a hold.</summary>
  /// <param name="player">The holding player.</param>
  public static bool Turned(IPlayer player) =>
    Of(player) is { } hold && hold.Empty != HandEmpty(player);

  /// <summary>Marks the player's hold as refused its piece; does nothing without a hold.</summary>
  /// <param name="player">The holding player.</param>
  public static void Refuse(IPlayer player) {
    if (Of(player) is { } hold)
      hold.Refused = true;
  }

  /// <summary>Whether the hold's last piece was refused; false without a hold.</summary>
  /// <param name="player">The holding player.</param>
  public static bool Refused(IPlayer player) => Of(player)?.Refused == true;

  /// <summary>Whether the next piece is due; true once for each <see cref="PieceSeconds"/>.</summary>
  /// <param name="player">The holding player.</param>
  /// <param name="secondsUsed">Seconds since the click began.</param>
  public static bool Due(IPlayer player, float secondsUsed) {
    if (Of(player) is not { } hold || secondsUsed < hold.Next)
      return false;
    Wait(player, secondsUsed);
    return true;
  }

  /// <summary>Makes the next piece due <see cref="PieceSeconds"/> from now; does nothing without a hold.</summary>
  /// <param name="player">The holding player.</param>
  /// <param name="secondsUsed">Seconds since the click began.</param>
  public static void Wait(IPlayer player, float secondsUsed) {
    if (Of(player) is { } hold)
      hold.Next = secondsUsed + PieceSeconds;
  }

  private static int SlotOf(IPlayer player) =>
    player.InventoryManager?.ActiveHotbarSlotNumber ?? 0;

  private static bool HandEmpty(IPlayer player) =>
    player.InventoryManager?.ActiveHotbarSlot?.Empty != false;

  private static Hold? Of(IPlayer player) =>
    player.Entity is { } entity && Holds.TryGetValue(entity, out Hold? hold)
      ? hold
      : null;
}
