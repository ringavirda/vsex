using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Shared;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bare shaft and the flywheel heard on a client: which clip plays, where, and that it ends with the
/// block.</summary>
public class LineSoundsTests {
  private static readonly BlockPos At = new(64, 64, 64);

  private readonly List<(SoundParams Made, ILoadedSound Sound)> _loaded = [];

  private TestWorld NewWorld(Vec3d listener, bool animated = false) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorTurningParts).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    if (animated) {
      world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
      world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    }
    IClientPlayer player = Substitute.For<IClientPlayer>();
    var entity = new EntityPlayer { CameraPos = listener };
    player.Entity.Returns(entity);
    world.ClientApi.World.Player.Returns(player);
    world
      .ClientApi.World.LoadSound(Arg.Any<SoundParams>())
      .Returns(ci => {
        ILoadedSound sound = Substitute.For<ILoadedSound>();
        _loaded.Add((ci.Arg<SoundParams>(), sound));
        return sound;
      });
    return world;
  }

  private static float LastVolume(ILoadedSound sound) =>
    sound
      .ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == nameof(ILoadedSound.SetVolume))
      .Select(c => c.GetArguments())
      .Where(a => a.Length == 1)
      .Select(a => (float)a[0]!)
      .Last();

  private static bool Wanted(
    DefinitionCodes.Registered code,
    string? tail,
    string stem = "mpenergy-shaft-main"
  ) => tail == null || code.Code.EndsWith(stem + tail);

  private static ClientTwin Stand(
    TestWorld world,
    ExBlockDef def,
    string? tail,
    BlockPos? at = null,
    string stem = "mpenergy-shaft-main"
  ) {
    at ??= At;
    Block block = world.DefineBlock(
      def,
      DefinitionCodes.Expand(def).First(c => Wanted(c, tail, stem))
    );
    world.Accessor.SetBlock(block.Id, at);
    BlockEntity server = world.GetBlockEntity(at)!;
    if (server is BlockEntityFlywheel)
      RccFake.Complete(server);
    ClientTwin twin = ClientTwin.Stand(world, server)[0];
    server
      .GetBehavior<BEBehaviorTurningParts>()!
      .SetRun(0, NodeKey.Centre(At), 1f);
    twin.Sync();
    MpRunAngles
      .For(world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [At.X],
          Y = [At.Y],
          Z = [At.Z],
          Slot = [0],
          Angle = [0],
          Speed = [LineSounds.NominalRadS],
        },
        0
      );
    return twin;
  }

  // Fails when the shaft cell never joins the voice of its line, or joins it along another axis than its own.
  [Theory]
  [InlineData("-we", 64.2, 64.5, 64.5)]
  [InlineData("-ns", 64.5, 64.5, 64.8)]
  [InlineData("-ud", 64.5, 65.0, 64.5)]
  public void A_turning_shaft_is_heard_at_its_nearest_point(
    string axis,
    double x,
    double y,
    double z
  ) {
    using TestWorld world = NewWorld(new Vec3d(64.2, 66.5, 64.8));
    ClientTwin twin = Stand(
      world,
      BlockCastIronShaft
        .Definitions("iiex")
        .First(d => DefinitionCodes.Expand(d).Any(c => Wanted(c, axis))),
      axis
    );

    for (int i = 0; i < 5; i++) {
      world.AdvanceBlockEntityTime(50);
      MpLineVoices.For(world.ClientApi).Tick();
    }

    (SoundParams made, ILoadedSound sound) = Assert.Single(_loaded);
    Assert.Equal(IiexSounds.ShaftTurn, made.Location);
    Assert.Equal(
      (x, y, z),
      (
        System.Math.Round(made.Position.X, 3),
        System.Math.Round(made.Position.Y, 3),
        System.Math.Round(made.Position.Z, 3)
      )
    );
    twin.Twin.OnBlockUnloaded();
    sound.Received(1).Dispose();
  }

  // Fails when a bevel sounds with the shaft's clip, a voice is made a gear, or the gear voice is not the slowed
  // grinding wheel (mutant: JoinLine gives a bevel LineSounds.Shaft).
  [Fact]
  public void The_gears_of_a_line_are_one_voice_apart_from_the_shaft() {
    using TestWorld world = NewWorld(new Vec3d(64.5, 64.5, 66.5));
    ExBlockDef shaft = BlockCastIronShaft
      .Definitions("iiex")
      .First(d => DefinitionCodes.Expand(d).Any(c => Wanted(c, "-ns")));
    ExBlockDef bevel = BlockCastIronBevel.Definitions("iiex").Single();
    Stand(world, shaft, "-ns");
    Stand(world, bevel, "-ns", At.AddCopy(0, 0, 1), "");
    Stand(world, shaft, "-ns", At.AddCopy(0, 0, 2));
    Stand(world, bevel, "-ns", At.AddCopy(0, 0, 3), "");

    for (int i = 0; i < 20; i++) {
      world.AdvanceBlockEntityTime(50);
      MpLineVoices.For(world.ClientApi).Tick();
    }

    Assert.Equal(2, _loaded.Count);
    (SoundParams gears, ILoadedSound gearSound) = Assert.Single(
      _loaded,
      l => LineSounds.GearMesh.Clip.Equals(l.Made.Location)
    );
    (SoundParams bare, ILoadedSound bareSound) = Assert.Single(
      _loaded,
      l => IiexSounds.ShaftTurn.Equals(l.Made.Location)
    );
    Assert.Equal(0.75f, gears.Pitch, 3);
    Assert.Equal(0.75f, LastVolume(gearSound), 3);
    Assert.Equal(1f, gears.LowPassFilter, 3);
    Assert.Equal(1f, bare.Pitch, 3);
    Assert.Equal(0.07f, LastVolume(bareSound), 3);
    Assert.Equal(ExSoundLoop.LowPassForHz(2500f), bare.LowPassFilter, 3);
    Assert.DoesNotContain(
      _loaded,
      l => ExSounds.GearboxTurn.Equals(l.Made.Location)
    );
  }

  // Fails when the wheel's frame stops driving its loop, when an unbuilt wheel sounds, or when the loop outlives the
  // block.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_built_flywheel_sounds_at_its_hub(bool built) {
    using TestWorld world = NewWorld(new Vec3d(64.5, 64.5, 64.5), true);
    ClientTwin twin = Stand(
      world,
      BlockFlywheel.Definitions("iiex").Single(),
      null
    );
    if (built)
      RccFake.Complete(twin.Twin);
    else
      RccFake.Plant(twin.Twin, 0, 4);
    var wheel = (BlockEntityFlywheel)twin.Twin;

    for (int i = 0; i < 20; i++) {
      world.AdvanceBlockEntityTime(50);
      ((IRenderer)wheel).OnRenderFrame(0.05f, EnumRenderStage.Before);
    }

    if (!built) {
      Assert.Empty(_loaded);
      return;
    }
    (SoundParams made, ILoadedSound sound) = Assert.Single(_loaded);
    Assert.Equal(IiexSounds.FlywheelSpin, made.Location);
    Assert.Equal(new Vec3f(64.5f, 65.5f, 64.5f), made.Position);
    wheel.OnBlockUnloaded();
    sound.Received(1).Dispose();
  }

  // Fails when the flywheel's volume moves off 0.09 (mutant: 0.19).
  [Fact]
  public void The_flywheel_plays_at_nine_hundredths() =>
    Assert.Equal(0.09f, LineSounds.Flywheel().Volume, 3);
}
