using System.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a world of either side heard of a hand's click.</summary>
internal static class HandSounds {
  /// <summary>Asserts <paramref name="times"/> plays of a sound: on the client each audible, on the server each with
  /// <paramref name="player"/> left out.</summary>
  /// <param name="world">The substitute world of the click.</param>
  /// <param name="sound">The clip; null counts any.</param>
  /// <param name="player">The clicking player.</param>
  /// <param name="times">Plays expected, 0 or more.</param>
  public static void AssertSounded(
    IWorldAccessor world,
    AssetLocation? sound,
    IPlayer player,
    int times
  ) {
    bool client = world.Side == EnumAppSide.Client;
    int heard = world
      .ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt))
      .Select(c => c.GetArguments())
      .Count(a =>
        client
          ? a[0] is SoundAttributes made
            && (sound == null || sound.Equals(made.Location))
            && a[^1] is > 0f
          : a[0] is AssetLocation code
            && (sound == null || sound.Equals(code))
            && ReferenceEquals(a[4], player)
      );
    Assert.Equal(times, heard);
  }
}
