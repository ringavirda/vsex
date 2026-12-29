using System.Linq;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Client;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The furnace's fire sound on the client: one loop of the vanilla fire clip that runs while the furnace
/// is lit and stops when it is not.</summary>
public class FurnaceFireLoopTests {
  private const float Dt = 0.25f;

  private static int Loads(TestWorld world) =>
    world
      .ClientApi.World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "LoadSound"
        && c.GetArguments()[0] is SoundParams p
        && p.Location.Equals(ExSounds.Fire)
        && p.ShouldLoop
      );

  private static ILoadedSound Playable(TestWorld world) {
    var sound = Substitute.For<ILoadedSound>();
    sound.When(s => s.Start()).Do(_ => sound.IsPlaying.Returns(true));
    sound.When(s => s.Stop()).Do(_ => sound.IsPlaying.Returns(false));
    world.ClientApi.World.LoadSound(Arg.Any<SoundParams>()).Returns(sound);
    return sound;
  }

  private static void Light(
    BlockEntityPuddlingFurnace furnace,
    FurnaceState state
  ) {
    ReflectionHelpers.SetField(furnace, "_state", state);
    furnace.MarkDirty();
  }

  // Fails when the fire loop starts on a furnace that is not lit, or never starts on one that is Firing or Melting
  // (mutant: IsLit tests Firing alone, then the Melting case fails).
  [Theory]
  [InlineData(FurnaceState.Idle, 0)]
  [InlineData(FurnaceState.Firing, 1)]
  [InlineData(FurnaceState.Melting, 1)]
  public void The_fire_loop_runs_while_the_furnace_is_lit(
    FurnaceState state,
    int loads
  ) {
    using var world = new TestWorld();
    ILoadedSound sound = Playable(world);
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) =
      ChargeDoorClipTests.ColdHearth(world);

    Light(furnace, state);
    twin.Sync();
    twin.Frames(Dt, 3);

    Assert.Equal(loads, Loads(world));
    Assert.Equal(loads == 1, sound.IsPlaying);
  }

  // Fails when the loop is left playing after the furnace goes out (mutant: the unlit branch of the update skips
  // Stop), or when a lit furnace loads the loop again at each tick.
  [Fact]
  public void The_fire_loop_stops_when_the_furnace_goes_out() {
    using var world = new TestWorld();
    ILoadedSound sound = Playable(world);
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) =
      ChargeDoorClipTests.ColdHearth(world);
    Light(furnace, FurnaceState.Firing);
    twin.Sync();
    twin.Frames(Dt, 3);
    Assert.True(sound.IsPlaying);

    Light(furnace, FurnaceState.Idle);
    twin.Sync();
    twin.Frames(Dt, 3);

    Assert.False(sound.IsPlaying);
    Assert.Equal(1, Loads(world));
  }

  // Fails when a removed furnace keeps its fire sound (mutant: OnBlockRemoved skips the loop's disposal).
  [Fact]
  public void A_removed_furnace_releases_its_fire_loop() {
    using var world = new TestWorld();
    ILoadedSound sound = Playable(world);
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) =
      ChargeDoorClipTests.ColdHearth(world);
    Light(furnace, FurnaceState.Firing);
    twin.Sync();
    twin.Frames(Dt, 3);

    twin.Twin.OnBlockRemoved();

    Assert.False(sound.IsPlaying);
    sound.Received().Dispose();
  }

  // Fails when the furnace fire plays louder or farther than 0.3 heard to 16 (mutant: FireLoopVolume 0.6 or
  // FireLoopRange 32).
  [Fact]
  public void The_fire_loop_is_heard_to_sixteen_blocks_at_a_third() {
    using var world = new TestWorld();
    Playable(world);
    (BlockEntityPuddlingFurnace furnace, ClientTwin twin) =
      ChargeDoorClipTests.ColdHearth(world);
    Light(furnace, FurnaceState.Firing);
    twin.Sync();
    twin.Frames(Dt, 3);

    SoundParams loop = world
      .ClientApi.World.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "LoadSound")
      .Select(c => (SoundParams)c.GetArguments()[0]!)
      .Single(p => p.Location.Equals(ExSounds.Fire));

    Assert.Equal(0.3f, loop.Volume, 3);
    Assert.Equal(16f, loop.Range, 3);
  }
}
