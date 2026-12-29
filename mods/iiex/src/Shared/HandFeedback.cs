using ExpandedLib.Industry.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Shared;

/// <summary>The hand swing and sound vanilla's piles give a right-click, for the verbs that stay on a
/// right-click.</summary>
internal static class HandFeedback {
  /// <summary>Swings the player's hand once and plays <paramref name="sound"/> at the middle of
  /// <paramref name="pos"/>, to everyone in range but the player on the server (the player's own client
  /// plays it). Called on both sides for the same click; the swing happens on the client only.</summary>
  /// <param name="world">The world of the click.</param>
  /// <param name="player">The clicking player; null plays the sound to everyone and swings nothing.</param>
  /// <param name="sound">The clip to play.</param>
  /// <param name="pos">The block the sound comes from.</param>
  public static void Play(
    IWorldAccessor world,
    IPlayer? player,
    AssetLocation sound,
    BlockPos pos
  ) {
    (player as IClientPlayer)?.TriggerFpAnimation(
      EnumHandInteract.HeldItemInteract
    );
    ExSounds.PlayAt(world, pos, sound, player, range: 16f);
  }
}
