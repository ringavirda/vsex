using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The breast wheel heard on a client: its turning by the wheel's speed, its water by the sluice, and the
/// notch of the sluice on the server.</summary>
[Collection(IiexWorldCollection.Name)]
public class BreastWheelSoundsTests(IiexWorld shared)
  : IClassFixture<IiexWorld>,
    IDisposable {
  private readonly TestWorld _world = shared.World;
  private readonly List<ClientTwin> _stood = [];

  public void Dispose() {
    foreach (ClientTwin twin in _stood)
      twin.Twin.OnBlockUnloaded();
  }

  private const float Speed = 2f;

  private (
    ClientTwin Twin,
    BlockEntityBreastWheel Server,
    List<(SoundParams Made, ILoadedSound Sound)> Loaded
  ) Wheel(int notch, float portSpeed, bool built = true) {
    BlockPos cell = shared.Cell(10);
    var loaded = SoundRig.Wire(_world, new Vec3d(cell.X, cell.Y, cell.Z));
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:mpenergy-breastwheel-normal-cream-n")
    );
    var wheel = new BlockEntityBreastWheel();
    wheel.CreateBehaviors(block, _world.World);
    _world.Place(cell, block, wheel);
    _world.Initialize(wheel);
    wheel.Streams = 1f;
    wheel.Notch = notch;
    ClientTwin twin = ClientTwin.Stand(_world, wheel)[0];
    _stood.Add(twin);
    if (built)
      RccFake.Complete(twin.Twin);
    BlockPos port = ((BlockBreastWheel)block).PortCell(wheel.Pos);
    (
      (BEBehaviorTurningParts)ReflectionHelpers.GetField(twin.Twin, "_turning")!
    ).SetRun(0, NodeKey.Centre(port), 1f);
    MpRunAngles
      .For(_world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [port.X],
          Y = [port.Y],
          Z = [port.Z],
          Slot = [NodeKey.Centre(port).Slot],
          Angle = [0],
          Speed = [portSpeed],
        },
        _world.ClientApi.World.ElapsedMilliseconds
      );
    return (twin, wheel, loaded);
  }

  private void Run(ClientTwin twin, int ticks = 20) {
    SoundRig.Frames(_world, twin, ticks);
  }

  // Fails when the wheel's turning is not played by the wheel's speed: standing it is silent, turning it plays
  // vanilla's water wheel clip (mutant: Hear passes a fixed speed).
  [Theory]
  [InlineData(0f, false)]
  [InlineData(Speed, true)]
  public void A_turning_wheel_plays_the_wheel_clip(float portSpeed, bool heard) {
    var (twin, _, loaded) = Wheel(0, portSpeed);

    Run(twin);

    var turn = loaded
      .Where(l => l.Made.Location.Equals(LineSounds.WheelTurnClip))
      .ToList();
    Assert.Equal(heard, turn.Any(l => l.Sound.IsPlaying));
    Assert.Equal(heard ? 1 : 0, turn.Count);
  }

  // Fails when the water plays with the sluice shut or the wheel unbuilt, or when its volume does not follow the
  // notch (mutant: Hear leaves the volume at the full sluice's).
  [Theory]
  [InlineData(4, true, 1f)]
  [InlineData(2, true, 0.5f)]
  [InlineData(0, true, 0f)]
  [InlineData(4, false, 0f)]
  public void The_water_is_heard_by_the_sluice(
    int notch,
    bool built,
    float share
  ) {
    var (twin, _, loaded) = Wheel(notch, 0f, built);

    Run(twin);

    var water = loaded
      .Where(l => l.Made.Location.Equals(LineSounds.WheelWaterClip))
      .ToList();
    if (share == 0f) {
      Assert.DoesNotContain(water, l => l.Sound.IsPlaying);
      return;
    }
    (SoundParams made, ILoadedSound sound) = Assert.Single(water);
    Assert.True(sound.IsPlaying);
    Assert.Equal(LineSounds.WheelWaterVolume * share, made.Volume, 3);
  }

  // Fails when the wheel's loops outlive the block.
  [Fact]
  public void The_loops_end_with_the_wheel() {
    var (twin, _, loaded) = Wheel(4, Speed);
    Run(twin);
    Assert.Equal(2, loaded.Count);

    twin.Twin.OnBlockUnloaded();

    foreach (var (_, sound) in loaded)
      sound.Received(1).Dispose();
  }

  // Fails when a notch of the sluice plays no lever sound, plays it at a limit where nothing moved, or plays it
  // twice (mutant: TurnSluice returns before the sound, or sounds before the clamp).
  [Fact]
  public void Each_notch_of_the_sluice_clicks_once() {
    var (_, wheel, _) = Wheel(3, 0f);
    _world.World.ClearReceivedCalls();

    wheel.TurnSluice(1);
    wheel.TurnSluice(1);

    int clicks = _world
      .World.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "PlaySoundAt"
        && LineSounds.SluiceNotchClip.Equals(c.GetArguments()[0])
      );
    Assert.Equal(1, clicks);
  }
}
