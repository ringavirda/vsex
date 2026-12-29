using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.Server;

namespace ExpandedLib.DevTools;

/// <summary>The in-game errors the server sends the scenario player, recorded by a postfix on
/// <c>ServerPlayer.SendIngameError</c> and cleared before each step that is no <c>expect</c>.</summary>
[HarmonyPatch(typeof(ServerPlayer), nameof(ServerPlayer.SendIngameError))]
internal static class ScenarioRefusals {
  private static readonly object Gate = new();
  private static readonly List<(string Code, string? Message)> Sent = [];

  /// <summary>The errors sent since the last <see cref="Clear"/>, in order.</summary>
  public static IReadOnlyList<(string Code, string? Message)> Since {
    get {
      lock (Gate)
        return [.. Sent];
    }
  }

  /// <summary>The joined player whose errors are recorded beside the scenario player's own, by uid, or
  /// null.</summary>
  public static string? Joined { get; set; }

  /// <summary>Whether the errors sent to the player <paramref name="uid"/> are recorded.</summary>
  public static bool Hears(string uid) =>
    uid == ScenarioPlayer.Uid || uid == Joined;

  /// <summary>Forgets every error recorded so far.</summary>
  public static void Clear() {
    lock (Gate)
      Sent.Clear();
  }

  [HarmonyPostfix]
  private static void Record(
    ServerPlayer __instance,
    string code,
    string? message
  ) {
    if (!Hears(__instance.PlayerUID))
      return;
    lock (Gate)
      Sent.Add((code, message));
  }
}
