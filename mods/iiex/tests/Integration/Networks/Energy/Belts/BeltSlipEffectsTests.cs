using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.Networks.Energy.Belts;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A slipping belt's smoke and squeal on the client: the loop and the smoke run only while the belt slips, stop when it
/// holds or the line stands, grow with the slip speed and spawn only within 24 blocks of the eye.
/// </summary>
public class BeltSlipEffectsTests {
  private const long Listener = 7;

  private static readonly Vec3d Centre = new(10.5, 10.5, 10.5);

  private readonly ICoreClientAPI _capi = Substitute.For<ICoreClientAPI>();
  private readonly IClientWorldAccessor _world =
    Substitute.For<IClientWorldAccessor>();
  private readonly ILoadedSound _sound = Substitute.For<ILoadedSound>();
  private readonly List<Vec3d> _puffs = [];
  private readonly string _player = Guid.NewGuid().ToString();

  public BeltSlipEffectsTests() {
    _capi.World.Returns(_world);
    _capi.ObjectCache.Returns(new Dictionary<string, object>());
    _world.Player.PlayerUID.Returns(_player);
    _world.Player.Entity.Returns(
      new EntityPlayer { CameraPos = Centre.AddCopy(20, 0, 0) }
    );
    _world.Rand.Returns(new Random(3));
    _world.LoadSound(Arg.Any<SoundParams>()).Returns(_sound);
    _capi
      .Event.RegisterGameTickListener(Arg.Any<Action<float>>(), Arg.Any<int>())
      .Returns(Listener);
    _world
      .When(w =>
        w.SpawnParticles(
          Arg.Any<IParticlePropertiesProvider>(),
          Arg.Any<IPlayer?>()
        )
      )
      .Do(c => _puffs.Add(((SimpleParticleProperties)c[0]).MinPos.Clone()));
  }

  private static BeltSlipRim[] Rim() =>
    [new BeltSlipRim(Centre, EnumAxis.Z, 0.5f, MathF.PI, MathF.PI)];

  private int PuffsOver(BeltSlipEffects fx, int ticks, Vec3d eye) {
    _puffs.Clear();
    for (int i = 0; i < ticks; i++)
      fx.Tick(eye);
    return _puffs.Count;
  }

  // Fails when a slip loads no squeal, loads another sound or does not start it (mutant: Show without Start).
  [Fact]
  public void A_slip_loops_the_squeal_at_the_rim() {
    var fx = new BeltSlipEffects(_capi);

    fx.Show(Rim(), 1.5f);

    _world
      .Received(1)
      .LoadSound(
        Arg.Is<SoundParams>(p =>
          p.Location.Equals(BeltSlipEffects.Squeal)
          && p.ShouldLoop
          && p.Range == BeltSlipEffects.Range
          && p.Position.X == 10.5f
        )
      );
    _sound.Received(1).Start();
    Assert.True(fx.Shown);
  }

  // Fails when a belt that holds again leaves the squeal or the tick running (mutant: Show's stop branch returns
  // without Stop).
  [Fact]
  public void The_squeal_and_smoke_stop_when_the_belt_holds() {
    var fx = new BeltSlipEffects(_capi);
    fx.Show(Rim(), 1.5f);

    fx.Show([], 0f);

    _sound.Received(1).Stop();
    _capi.Event.Received(1).UnregisterGameTickListener(Listener);
    Assert.False(fx.Shown);
    Assert.Equal(0, PuffsOver(fx, 10, Centre));
  }

  // Fails when a standing line with rims still shows a slip (mutant: Show's guard without the speed test).
  [Fact]
  public void A_standing_line_shows_nothing() {
    var fx = new BeltSlipEffects(_capi);

    fx.Show(Rim(), 0f);

    _world.DidNotReceive().LoadSound(Arg.Any<SoundParams>());
    Assert.False(fx.Shown);
    Assert.Equal(0, PuffsOver(fx, 10, Centre));
  }

  // Fails when a rim past motionpause still smokes (mutant: Tick without its Standing test).
  [Theory]
  [InlineData(null, true)]
  [InlineData("16", false)]
  public void A_rim_past_motionpause_throws_no_smoke(
    string? blocks,
    bool smokes
  ) {
    if (blocks != null)
      ExPreferences.SetForPlayer(_player, "motionpause", blocks);
    var fx = new BeltSlipEffects(_capi);
    fx.Show(Rim(), 1.5f);

    Assert.Equal(smokes, PuffsOver(fx, 10, Centre.AddCopy(20, 0, 0)) > 0);
  }

  // Fails when smoke spawns for an eye past 24 blocks (mutant: Tick without its range test).
  [Fact]
  public void Smoke_spawns_only_within_24_blocks() {
    var fx = new BeltSlipEffects(_capi);
    fx.Show(Rim(), 1.5f);

    Assert.Equal(0, PuffsOver(fx, 10, Centre.AddCopy(25, 0, 0)));
    Assert.NotEqual(0, PuffsOver(fx, 10, Centre.AddCopy(23, 0, 0)));
  }

  // Fails when the smoke or the squeal's volume does not grow with the slip speed (mutants: a fixed puff rate; a fixed
  // volume).
  [Fact]
  public void Smoke_and_squeal_grow_with_the_slip_speed() {
    var fx = new BeltSlipEffects(_capi);

    fx.Show(Rim(), 0.3f);
    int slow = PuffsOver(fx, 10, Centre);
    _world
      .Received(1)
      .LoadSound(Arg.Is<SoundParams>(p => MathF.Abs(p.Volume - 0.37f) < 1e-4f));
    fx.Show(Rim(), BeltSlipEffects.FullSlipMs);
    int fast = PuffsOver(fx, 10, Centre);

    _sound.Received().SetVolume(Arg.Is<float>(v => MathF.Abs(v - 1f) < 1e-4f));
    Assert.Equal((7, 30), (slow, fast));
  }

  // Fails when the squeal holds a raw loaded sound that follows MachineVolume only at Show (mutant: the loop replaced
  // by an ILoadedSound set at Show).
  [Fact]
  public void The_squeal_follows_the_machine_volume_between_shows() {
    var fx = new BeltSlipEffects(_capi);
    fx.Show(Rim(), 0.3f);
    try {
      ExSounds.MachineVolume = 2f;

      _sound
        .Received()
        .SetVolume(Arg.Is<float>(v => MathF.Abs(v - 0.74f) < 1e-4f));
    } finally {
      ExSounds.MachineVolume = 1f;
    }
  }

  // Fails when smoke leaves the rim off its wrap: a strap wrapping the west half puffs west of the axis, on the rim
  // (mutant: the in-plane coordinates swapped in Puff).
  [Fact]
  public void Smoke_leaves_the_wrapped_half_of_the_rim() {
    var fx = new BeltSlipEffects(_capi);
    fx.Show(Rim(), 1.5f);

    PuffsOver(fx, 20, Centre);

    Assert.NotEmpty(_puffs);
    Assert.All(
      _puffs,
      p => {
        Assert.True(p.X <= Centre.X, $"puff at {p} east of the axis");
        double r = Math.Sqrt(
          (p.X - Centre.X) * (p.X - Centre.X)
            + (p.Y - Centre.Y) * (p.Y - Centre.Y)
        );
        Assert.InRange(r, 0.49, 0.51);
        Assert.InRange(p.Z, Centre.Z - 0.08, Centre.Z + 0.08);
      }
    );
  }
}
