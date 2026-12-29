using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.BlockStructures.Forming;

/// <summary>
/// Whether the local player is feeding a fastener bench by holding the button on it, and the hand render that
/// follows: the held stack is drawn in the bench, so it is blanked in the hand. Client state, one flag for
/// the one local player.
/// </summary>
public static class HeldFeed {
  /// <summary>Milliseconds after the last step that the feed still counts; a hold that ends without a stop
  /// or cancel reaching the bench lapses by itself.</summary>
  public const long LapseMs = 500;

  private static long _lastStepMs;

  /// <summary>Marks the feed as running at <paramref name="nowMs"/>; the client's own start and each step call it.</summary>
  public static void Hold(long nowMs) => _lastStepMs = nowMs;

  /// <summary>Clears the feed; release and cancel call it.</summary>
  public static void Release() => _lastStepMs = 0;

  /// <summary>Whether a feed ran within <see cref="LapseMs"/> of <paramref name="nowMs"/>.</summary>
  public static bool IsFeeding(long nowMs) =>
    _lastStepMs != 0 && nowMs - _lastStepMs < LapseMs;

  /// <summary>Scales a hand render to nothing while the local player feeds; the inventory and the ground
  /// render are left as they are.</summary>
  /// <param name="target">What the item is being rendered for.</param>
  /// <param name="nowMs">The clock the feed is read against.</param>
  /// <param name="renderinfo">The render the game is about to draw; its transform is replaced when blanked.</param>
  public static void Blank(
    EnumItemRenderTarget target,
    long nowMs,
    ItemRenderInfo renderinfo
  ) {
    if (IsFeeding(nowMs))
      Hide(target, renderinfo);
  }

  /// <summary>Scales a hand render to nothing; the inventory and the ground render are left as they are.</summary>
  /// <param name="target">What the item is being rendered for.</param>
  /// <param name="renderinfo">The render the game is about to draw; its transform is replaced when hidden.</param>
  public static void Hide(
    EnumItemRenderTarget target,
    ItemRenderInfo renderinfo
  ) {
    if (target is EnumItemRenderTarget.Gui or EnumItemRenderTarget.Ground)
      return;
    ModelTransform hidden = new ModelTransform().EnsureDefaultValues();
    hidden.Scale = 0f;
    renderinfo.Transform = hidden;
  }
}
