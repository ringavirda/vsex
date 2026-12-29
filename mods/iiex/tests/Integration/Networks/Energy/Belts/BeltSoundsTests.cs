using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Shared;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A belt heard: running on a client, quiet under the slip's squeal, and fitted and taken off on the
/// server.</summary>
public class BeltSoundsTests {
  private static readonly BlockPos A = new(10, 10, 10);
  private static readonly BlockPos B = new(13, 10, 10);

  private static int Fitted(TestWorld world) =>
    world
      .World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "PlaySoundAt"
        && IiexSounds.BeltFit.Equals(c.GetArguments()[0])
      );

  // Fails when stringing a belt plays no fit sound (mutant: TryString without the PlayAt), or plays it for a belt
  // that was refused.
  [Fact]
  public void Stringing_a_belt_plays_the_fit_once() {
    var rig = new ItemBeltTests.Rig();
    rig.Place(A, 1);
    rig.Place(B, 1);
    rig.World.World.ClearReceivedCalls();

    Assert.NotNull(ItemBelt.TryString(rig.World.World, A, A, 0f, false));
    Assert.Equal(0, Fitted(rig.World));
    Assert.Null(ItemBelt.TryString(rig.World.World, A, B, 0f, false));

    Assert.Equal(1, Fitted(rig.World));
  }

  // Fails when taking the belt off plays no sound, or a sneak click on a pulley with no belt plays one (mutant:
  // OnClick plays whether or not DropBelt took a belt).
  [Theory]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  public void Taking_a_belt_off_plays_the_fit(bool belted, int heard) {
    var rig = new PulleyTests.Rig();
    rig.Click(rig.Stack(1));
    if (belted)
      rig.Strung();
    rig.World.World.ClearReceivedCalls();

    rig.Click(null, sneak: true);

    Assert.Equal(heard, Fitted(rig.World));
  }

  private static BlockEntityCastIronShaft Turning() {
    var be = new BlockEntityCastIronShaft();
    be.Behaviors.Add(new BEBehaviorTurningParts(be));
    return be;
  }

  private static (
    ClientTwin[] Twins,
    List<(SoundParams Made, ILoadedSound Sound)> Loaded
  ) Run(ItemBeltTests.Rig rig, float near, float far) {
    var near_ = rig.Place(A, 1, be: Turning());
    var far_ = rig.Place(B, 1, be: Turning());
    Assert.Null(ItemBelt.TryString(rig.World.World, A, B, 0f, false));
    rig.World.RegisterBlockEntityFactory(
      "iiex.CastIronShaft",
      () => {
        BlockEntityCastIronShaft be = Turning();
        be.Behaviors.Add(new BEBehaviorPulley(be));
        be.Behaviors.Add(new BEBehaviorMpBelt(be));
        return be;
      }
    );
    var loaded = SoundRig.Wire(rig.World, new Vec3d(11, 11, 11));
    ClientTwin[] twins = ClientTwin.Stand(rig.World, near_.Be, far_.Be);
    foreach (ClientTwin twin in twins)
      twin.Twin.GetBehavior<BEBehaviorTurningParts>()!
        .SetRun(0, NodeKey.Centre(twin.Server.Pos), 1f);
    MpRunAngles
      .For(rig.World.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [A.X, B.X],
          Y = [A.Y, B.Y],
          Z = [A.Z, B.Z],
          Slot = [NodeKey.Centre(A).Slot, NodeKey.Centre(B).Slot],
          Angle = [0, 0],
          Speed = [near, far],
        },
        rig.World.ClientApi.World.ElapsedMilliseconds
      );
    return (twins, loaded);
  }

  private static void Tick(
    TestWorld world,
    ClientTwin[] twins,
    int ticks = 20
  ) => SoundRig.Frames(world, twins[0], ticks);

  private static List<(SoundParams Made, ILoadedSound Sound)> Runs(
    List<(SoundParams Made, ILoadedSound Sound)> loaded
  ) => [.. loaded.Where(l => l.Made.Location.Equals(IiexSounds.BeltRun))];

  // Fails when a running belt plays no loop, or one while the line stands (mutant: HearBelt follows a fixed speed).
  [Theory]
  [InlineData(LineSounds.NominalRadS, true)]
  [InlineData(0f, false)]
  public void A_running_belt_plays_its_loop(float speed, bool heard) {
    var rig = new ItemBeltTests.Rig();
    var (twins, loaded) = Run(rig, speed, speed);

    Tick(rig.World, twins);

    var runs = Runs(loaded);
    Assert.Equal(heard, runs.Any(l => l.Sound.IsPlaying));
    Assert.Equal(heard ? 1 : 0, runs.Count);
  }

  // Fails when the loop follows the faster end instead of the driven one, so a belt whose far end stands plays.
  [Fact]
  public void The_loop_follows_the_slower_end() {
    var rig = new ItemBeltTests.Rig();
    var (twins, loaded) = Run(rig, LineSounds.NominalRadS, 0f);

    Tick(rig.World, twins);

    Assert.DoesNotContain(Runs(loaded), l => l.Sound.IsPlaying);
  }

  // Fails when the loop keeps running under a slipping belt, so it squeals twice (mutant: HearBelt ignores the
  // slip).
  [Fact]
  public void A_slipping_belt_runs_silent() {
    var rig = new ItemBeltTests.Rig();
    var (twins, loaded) = Run(
      rig,
      LineSounds.NominalRadS,
      LineSounds.NominalRadS
    );
    Tick(rig.World, twins);
    Assert.Contains(Runs(loaded), l => l.Sound.IsPlaying);

    ReflectionHelpers.SetField(
      twins[0].Twin.GetBehavior<BEBehaviorPulley>()!,
      "_slipMs",
      1.5f
    );
    Tick(rig.World, twins);

    Assert.DoesNotContain(Runs(loaded), l => l.Sound.IsPlaying);
  }

  // Fails when the loop outlives the pulley.
  [Fact]
  public void The_loop_ends_with_the_pulley() {
    var rig = new ItemBeltTests.Rig();
    var (twins, loaded) = Run(
      rig,
      LineSounds.NominalRadS,
      LineSounds.NominalRadS
    );
    Tick(rig.World, twins);

    foreach (ClientTwin twin in twins)
      twin.Twin.OnBlockUnloaded();

    Assert.All(Runs(loaded), l => l.Sound.Received(1).Dispose());
  }

  // Fails when a slip squeals with another clip than the belt's own.
  [Fact]
  public void The_squeal_is_the_belt_slip_clip() {
    Assert.Equal(IiexSounds.BeltSlip, BeltSlipEffects.Squeal);
  }
}
