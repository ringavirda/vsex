using System.Collections.Generic;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>A client world that records the loaded sounds: each one's parameters and a handle that reports playing
/// between its Start and its Stop.</summary>
internal static class SoundRig {
  /// <summary>Wires the world's client to the listener and to the returned record of its loaded sounds.</summary>
  public static List<(SoundParams Made, ILoadedSound Sound)> Wire(
    TestWorld world,
    Vec3d listener
  ) {
    var loaded = new List<(SoundParams, ILoadedSound)>();
    IClientPlayer player = Substitute.For<IClientPlayer>();
    player.Entity.Returns(new EntityPlayer { CameraPos = listener });
    world.ClientApi.World.Player.Returns(player);
    world
      .ClientApi.World.LoadSound(Arg.Any<SoundParams>())
      .Returns(ci => {
        ILoadedSound sound = Substitute.For<ILoadedSound>();
        sound.Params.Returns(ci.Arg<SoundParams>());
        bool playing = false;
        sound.IsPlaying.Returns(_ => playing);
        sound.When(s => s.Start()).Do(_ => playing = true);
        sound.When(s => s.Stop()).Do(_ => playing = false);
        loaded.Add((ci.Arg<SoundParams>(), sound));
        return sound;
      });
    return loaded;
  }

  /// <summary>Runs <paramref name="ticks"/> client frames of 50 ms, moving the world's own clock with them: the clock
  /// <c>ElapsedMilliseconds</c> reads does not follow the client frames, and a followed loop rises with it.</summary>
  public static void Frames(TestWorld world, ClientTwin twin, int ticks) {
    for (int i = 0; i < ticks; i++) {
      world.AdvanceBlockEntityTime(50);
      twin.Frames(0.05f, 1);
    }
  }
}
