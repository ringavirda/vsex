using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill heard: bare rolls while they turn, loaded ones in their place during a pass, and one
/// bite when the piece enters.</summary>
public class MillSoundsTests {
  private static readonly float Nominal = BlockEntityRollingMill.NominalRunRadS;

  private static int Bites(TestWorld world) =>
    world
      .World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "PlaySoundAt"
        && IiexSounds.MillBite.Equals(c.GetArguments()[0])
      );

  private static bool Playing(
    List<(SoundParams Made, ILoadedSound Sound)> loaded,
    AssetLocation clip
  ) => loaded.Any(l => clip.Equals(l.Made.Location) && l.Sound.IsPlaying);

  // Fails when the empty and the loaded rolls play together during a pass (mutant: EmptyOn drops its rolling test),
  // when a jammed pass or a standing drive is heard, or when a turning bare mill is silent.
  [Fact]
  public void The_empty_and_the_loaded_rolls_never_play_together() {
    using var world = new TestWorld();
    var loaded = SoundRig.Wire(world, new Vec3d(0.5, 0.5, 0.5));
    BlockEntityRollingMill mill = RollingMillPoseTests.Mill(world);
    ICoreClientAPI capi = world.ClientApi;
    var seen = new List<(bool Empty, bool Loaded)>();
    void Step(float speed) {
      mill.UpdateSounds(capi, speed);
      seen.Add(
        (
          Playing(loaded, IiexSounds.MillEmpty),
          Playing(loaded, IiexSounds.MillLoaded)
        )
      );
    }

    Step(0f);
    Step(Nominal);
    Assert.True(mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f));
    mill.AdvancePass(0.25f, speed: 2f);
    Step(Nominal);
    mill.AdvancePass(1f, speed: 0f);
    Assert.True(mill.IsStalled);
    Step(Nominal);

    Assert.Equal(
      [(false, false), (true, false), (false, true), (false, false)],
      seen
    );
    Assert.DoesNotContain(seen, s => s.Empty && s.Loaded);
  }

  // Fails when the loops take another level, base pitch or low-pass than the page they were set on (mutant: the
  // loaded loop at base pitch 1, or the empty loop unfiltered).
  [Fact]
  public void The_loops_play_at_their_levels_and_pitches() {
    using var world = new TestWorld();
    var loaded = SoundRig.Wire(world, new Vec3d(0.5, 0.5, 0.5));
    BlockEntityRollingMill mill = RollingMillPoseTests.Mill(world);
    mill.UpdateSounds(world.ClientApi, Nominal);
    Assert.True(mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f));
    mill.AdvancePass(0.25f, speed: 2f);
    mill.UpdateSounds(world.ClientApi, Nominal * 1.2f);

    SoundParams empty = Assert
      .Single(loaded, l => IiexSounds.MillEmpty.Equals(l.Made.Location))
      .Made;
    SoundParams grind = Assert
      .Single(loaded, l => IiexSounds.MillLoaded.Equals(l.Made.Location))
      .Made;
    Assert.Equal(0.1f, empty.Volume, 3);
    Assert.Equal(1f, empty.Pitch, 3);
    Assert.Equal(ExSoundLoop.LowPassForHz(1500f), empty.LowPassFilter, 3);
    Assert.Equal(0.48f, grind.Volume, 3);
    Assert.Equal(0.6f, grind.Pitch, 3);
    Assert.Equal(ExSoundLoop.LowPassForHz(1500f), grind.LowPassFilter, 3);
  }

  // Fails when a pass that begins plays no bite or a second one on the way (mutant: BeginPass plays nothing; the
  // bite in AdvancePass), or when a refused or doubled start bites (mutant: the bite before the refusals).
  [Fact]
  public void A_pass_bites_once() {
    using var world = new TestWorld();
    BlockEntityRollingMill mill = RollingMillPoseTests.Mill(world);
    world.World.ClearReceivedCalls();

    Assert.False(mill.BeginPass(0f, 3f, 100f, 1100f, 3.7f));
    Assert.Equal(0, Bites(world));

    Assert.True(mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f));
    Assert.False(mill.BeginPass(0.25f, 3f, 100f, 1100f, 3.7f));
    for (int i = 0; i < 100 && mill.IsRolling; i++)
      mill.AdvancePass(0.25f, speed: 2f);

    Assert.False(mill.IsRolling);
    Assert.Equal(1, Bites(world));
  }
}
