using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's blow as the client draws it: where the fall lands, the sound at the anvil and the sparks
/// off hot work.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelveBlowTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private const float Spacing = MathF.Tau / BlockEntityBellyHelve.Cams;
  private const float Speed = MathF.Tau / 60f * 20f;

  private static IWorldAccessor ClientWorld() {
    var world = Substitute.For<IWorldAccessor>();
    world.Side.Returns(EnumAppSide.Client);
    return world;
  }

  private static string[] Calls(IWorldAccessor world, string name) =>
    [
      .. world
        .ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == name)
        .Select(c => string.Join(",", c.GetArguments().Select(Describe))),
    ];

  private static string Describe(object? arg) =>
    arg switch {
      SoundAttributes s => s.Location.ToString(),
      _ => arg?.ToString() ?? "",
    };

  private ItemStack Hot(float temperature) {
    Item item = _world.World.GetItem(
      new AssetLocation($"iiex:{ItemPig.Code}")
    )!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    var stack = new ItemStack(item);
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private BellyHelvePad PadAt(float temperature) {
    var pad = new BellyHelvePad(_world.World);
    Assert.True(pad.TryLay(Hot(temperature)));
    return pad;
  }

  private sealed class SeededHelve : BlockEntityBellyHelve {
    protected override MpRunReading Run => new(0f, 0f);
  }

  private static void Complete(BlockEntityBellyHelve helve) =>
    RccFake.Plant(helve, 6, 7);

  private BlockEntityBellyHelve Stood(bool propped) {
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-bellyhelve-n")
    );
    var helve = new SeededHelve();
    _world.Place(shared.Cell(), block, helve);
    _world.Initialize(helve);
    Complete(helve);
    if (!propped)
      helve.TogglePropped();
    ReflectionHelpers.SetField(helve, "_speed", Speed);
    return helve;
  }

  private static int Landings(float speed, float from, float to) {
    int landings = 0;
    float prev = from;
    for (float phase = from; phase < to; phase += Spacing / 200f) {
      if (BlockEntityBellyHelve.Landed(prev, phase, speed))
        landings++;
      prev = phase;
    }
    return landings;
  }

  // Fails when a landing is read at the lift's start or anywhere else than where the fall ends: one landing a spacing, in the step that brackets LiftArc + the fall's arc.
  [Fact]
  public void The_hammer_lands_where_the_fall_ends() {
    float fallArc = Speed * BlockEntityBellyHelve.FallS;
    float landing = BlockEntityBellyHelve.LiftArc + fallArc;
    Assert.Equal(1, Landings(Speed, 0f, Spacing));
    Assert.False(BlockEntityBellyHelve.Landed(0f, landing - 0.01f, Speed));
    Assert.True(
      BlockEntityBellyHelve.Landed(landing - 0.01f, landing + 0.01f, Speed)
    );
    Assert.False(BlockEntityBellyHelve.Landed(landing + 0.01f, Spacing, Speed));
  }

  // Fails when a step behind the last drawn phase is read as a wrap past 2 pi, so a ring drawn turning backward lands
  // a blow every cam.
  [Fact]
  public void A_backward_step_lands_no_blow() {
    float landing =
      BlockEntityBellyHelve.LiftArc + Speed * BlockEntityBellyHelve.FallS;

    Assert.False(
      BlockEntityBellyHelve.Landed(landing + 0.01f, landing - 0.01f, Speed)
    );
    Assert.True(
      BlockEntityBellyHelve.Landed(landing - 0.01f, landing + 0.01f, Speed)
    );
  }

  // Fails when a propped helve lands blows: not working, one full turn in small steps, no landing; the working one lands three.
  [Fact]
  public void A_propped_helve_lands_no_blow() {
    var propped = Stood(propped: true);
    var working = Stood(propped: false);
    Assert.True(working.IsWorking);
    Assert.False(propped.IsWorking);
    int Turn(BlockEntityBellyHelve helve) {
      int landed = 0;
      for (int i = 0; i < 600; i++)
        if (helve.LandsBlow(i * MathF.Tau / 600f, (i + 1) * MathF.Tau / 600f))
          landed++;
      return landed;
    }
    Assert.Equal(0, Turn(propped));
    Assert.Equal(BlockEntityBellyHelve.Cams, Turn(working));
  }

  // Fails when the drawn blow ignores the sign of the synced speed, so a helve whose main turns backward sounds its
  // blows as the ring is drawn round.
  [Fact]
  public void A_helve_turned_backward_sounds_no_blow() {
    var helve = Stood(propped: false);
    ReflectionHelpers.SetField(helve, "_speed", -Speed);
    int landed = 0;

    for (int i = 0; i < 600; i++)
      if (helve.LandsBlow(i * MathF.Tau / 600f, (i + 1) * MathF.Tau / 600f))
        landed++;

    Assert.Equal(0, landed);
  }

  // Fails when the blow drops its sound: one PlaySoundAt of the short anvil hit, at the anvil's cell.
  [Fact]
  public void A_blow_sounds_once_at_the_anvil() {
    IWorldAccessor world = ClientWorld();
    var anvil = new BlockPos(10, 20, 30);
    BlockEntityBellyHelve.PlayBlow(world, anvil, null);
    string[] sounds = Calls(world, "PlaySoundAt");
    Assert.Single(sounds);
    Assert.Contains(ExSounds.AnvilHitShort.ToString(), sounds[0]);
    Assert.Contains("10.5,20.5,30.5", sounds[0]);
  }

  private (BlockEntityBellyHelve Server, ClientTwin Twin) Twin(float speed) {
    BlockEntityBellyHelve helve = Stood(propped: false);
    ReflectionHelpers.SetField(helve, "_speed", speed);
    (
      (BEBehaviorTurningParts)ReflectionHelpers.GetField(helve, "_turning")!
    ).SetRun(0, NodeKey.Centre(helve.Pos), 1f);
    ClientTwin twin = ClientTwin.Stand(_world, helve)[0];
    Complete((BlockEntityBellyHelve)twin.Twin);
    (
      (BEBehaviorTurningParts)ReflectionHelpers.GetField(twin.Twin, "_turning")!
    ).SetRun(0, NodeKey.Centre(helve.Pos), 1f);
    return (helve, twin);
  }

  private void Feed(BlockEntityBellyHelve helve, float angle, float speed) {
    BlockPos pos = helve.Pos;
    MpRunAngles
      .For(_world.ClientApi)
      .Receive(
        new MpRunAnglePacket {
          X = [pos.X],
          Y = [pos.Y],
          Z = [pos.Z],
          Slot = [NodeKey.Centre(pos).Slot],
          Angle = [angle],
          Speed = [speed],
        },
        0
      );
  }

  private void Frame(ClientTwin twin, float dt) {
    ((IRenderer)twin.Twin).OnRenderFrame(dt, EnumRenderStage.Before);
    twin.Frames(dt, 1);
  }

  private static float DrawnPhase(ClientTwin twin) =>
    (float)ReflectionHelpers.GetField(twin.Twin, "_drawPhase")!;

  private int Blows() => Calls(_world.ClientApi.World, "PlaySoundAt").Length;

  // Fails when a helve whose synced speed stopped sounds the blow its shown angle still closes across: a main that
  // stands lands nothing, forward or back.
  [Theory]
  [InlineData(0.3f, -0.1f)]
  [InlineData(-0.3f, 0.2f)]
  public void A_helve_that_stands_is_silent(float closes, float from) {
    float landing = BlockEntityBellyHelve.LiftArc;
    var (server, twin) = Twin(0.03f);
    Feed(server, landing + from, 0.03f);
    Frame(twin, 1f / 60f);
    ReflectionHelpers.SetField(server, "_speed", 0f);
    server.MarkDirty();
    Assert.True(twin.Sync());
    Frame(twin, 1f / 60f);
    Feed(server, landing + from + closes, 0f);
    int before = Blows();

    for (int frame = 0; frame < 120; frame++)
      Frame(twin, 1f / 60f);

    Assert.Equal(0, Blows() - before);
  }

  // Fails when a main turning at a steady -1.5 rad/s, a falling angle each frame, sounds a blow on a frame or the drawn
  // phase holds instead of falling by the frame's step.
  [Fact]
  public void A_helve_on_a_main_turning_backward_sounds_no_blow_and_draws_the_ring_backward() {
    var (server, twin) = Twin(-1.5f);
    Feed(server, 0f, -1.5f);
    Frame(twin, 1f / 60f);
    int before = Blows();
    float last = DrawnPhase(twin);

    for (int frame = 1; frame <= 120; frame++) {
      Feed(server, -1.5f / 60f * frame, -1.5f);
      Frame(twin, 1f / 60f);
      float phase = DrawnPhase(twin);
      float expected = (last - 1.5f / 60f + MathF.Tau) % MathF.Tau;
      Assert.Equal(expected, phase, 3);
      last = phase;
    }

    Assert.Equal(0, Blows() - before);
  }

  // Fails when a helve drawn standing past motionpause throws sparks, or one turning beside the player throws none
  // (mutant: OnRenderFrame hands PlayBlow the work's heat without the Standing test).
  [Theory]
  [InlineData("0", true)]
  [InlineData("16", false)]
  public void A_helve_past_motionpause_throws_no_sparks(
    string blocks,
    bool sparks
  ) {
    var (server, twin) = Twin(1.5f);
    BellyHelvePoses.StubWorkMesh(_world);
    ILoadedSound sound = Substitute.For<ILoadedSound>();
    sound.Params.Returns(new SoundParams());
    _world.ClientApi.World.LoadSound(Arg.Any<SoundParams>()).Returns(sound);
    Assert.True(((BlockEntityBellyHelve)twin.Twin).Pad.TryLay(Hot(900f)));
    BlockPos at = server.Pos;
    IClientPlayer before = _world.ClientApi.World.Player;
    IClientPlayer player = Substitute.For<IClientPlayer>();
    player.PlayerUID.Returns(Guid.NewGuid().ToString());
    player.Entity.Returns(
      new EntityPlayer { CameraPos = new Vec3d(at.X + 40, at.Y, at.Z) }
    );
    _world.ClientApi.World.Player.Returns(player);
    ExPreferences.SetForPlayer(player.PlayerUID, "motionpause", blocks);
    try {
      int thrown = Calls(_world.ClientApi.World, "SpawnParticles").Length;
      int blows = Blows();

      for (int frame = 0; frame < 200; frame++) {
        Feed(server, 1.5f / 60f * frame, 1.5f);
        Frame(twin, 1f / 60f);
      }

      Assert.True(Blows() > blows);
      Assert.Equal(
        sparks,
        Calls(_world.ClientApi.World, "SpawnParticles").Length > thrown
      );
    } finally {
      _world.ClientApi.World.Player.Returns(before);
    }
  }

  // Fails when a bare anvil throws sparks: an empty pad has no temperature to read.
  [Fact]
  public void A_bare_anvil_throws_no_sparks() {
    IWorldAccessor world = ClientWorld();
    var pad = new BellyHelvePad(_world.World);
    Assert.Null(BlockEntityBellyHelve.WorkTempC(_world.World, pad));
    BlockEntityBellyHelve.PlayBlow(
      world,
      new BlockPos(1, 2, 3),
      BlockEntityBellyHelve.WorkTempC(_world.World, pad)
    );
    Assert.Empty(Calls(world, "SpawnParticles"));
  }

  // Fails when work at 700 C throws sparks: vanilla's anvil sparks only over 800 C.
  [Fact]
  public void Cold_work_throws_no_sparks() {
    IWorldAccessor world = ClientWorld();
    BlockEntityBellyHelve.PlayBlow(
      world,
      new BlockPos(1, 2, 3),
      BlockEntityBellyHelve.WorkTempC(_world.World, PadAt(700f))
    );
    Assert.Empty(Calls(world, "SpawnParticles"));
  }

  // Fails when work at 850 C throws none: the threshold is 800 C.
  [Fact]
  public void Hot_work_throws_sparks() {
    IWorldAccessor world = ClientWorld();
    BlockEntityBellyHelve.PlayBlow(
      world,
      new BlockPos(1, 2, 3),
      BlockEntityBellyHelve.WorkTempC(_world.World, PadAt(850f))
    );
    Assert.Single(Calls(world, "SpawnParticles"));
  }
}
