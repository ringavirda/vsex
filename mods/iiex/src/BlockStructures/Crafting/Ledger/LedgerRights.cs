namespace IronIndustryExpanded.BlockStructures.Crafting.Ledger;

/// <summary>Who may do what with an order, for the server's decision and the window's greyed buttons.</summary>
public static class LedgerRights {
  /// <summary>Whether a player with use access to the ledger may do <paramref name="verb"/>. It says nothing
  /// of the order's state: a completed order cannot be taken by anyone.</summary>
  /// <param name="verb">The act.</param>
  /// <param name="order">The order it is done to; null for an act on the player's own draft.</param>
  /// <param name="uid">The player's uid.</param>
  /// <param name="hasBuild">Whether the player may build at the ledger, which is true on unclaimed land.</param>
  public static bool May(
    LedgerVerb verb,
    LedgerOrder? order,
    string uid,
    bool hasBuild
  ) =>
    verb switch {
      LedgerVerb.Release => Wrote(order, uid) || Took(order, uid) || hasBuild,
      LedgerVerb.Complete => Wrote(order, uid) || Took(order, uid),
      LedgerVerb.Remove => Wrote(order, uid) || hasBuild,
      _ => true,
    };

  /// <summary>The refusal's code, without its <c>ingameerror-</c>, for a verb <see cref="May"/> denies.</summary>
  public static string Refusal(LedgerVerb verb) =>
    verb == LedgerVerb.Complete
      ? "iiex-ledger-notworker"
      : "iiex-ledger-notyours";

  private static bool Wrote(LedgerOrder? order, string uid) =>
    order?.AuthorUid == uid;

  private static bool Took(LedgerOrder? order, string uid) =>
    order?.TakerUid == uid;
}
