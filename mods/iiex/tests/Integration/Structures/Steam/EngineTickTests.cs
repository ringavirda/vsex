using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The Watt engine's power tick: engages within its pressure band once its beam carries a load, draws
/// steam, makes power, wears toward a burst, and recovers on repair; with no load it draws nothing.
/// </summary>
public class EngineTickTests {
  private static (Scene scene, EngineFixture eng) NewEngine() {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var eng = new EngineFixture(scene, new BlockPos(0, 8, 0), loaded: true);
    scene.Build();
    return (scene, eng);
  }

  // Fails when the engine draws steam with nothing on its beam to load it.
  [Fact]
  public void A_watt_with_no_load_draws_no_steam_in_band() {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var eng = new EngineFixture(scene, new BlockPos(0, 8, 0));
    scene.Build();
    eng.SetInletPressure(3f); // inside the 2-4 atm band
    float before = eng.InletVolume;
    scene.Step();

    Assert.Equal(3f, eng.Engine.InletPressure, 1);
    Assert.Equal(before, eng.InletVolume, 3);
    Assert.Equal(0f, eng.Engine.AvailablePower, 4);
    Assert.False(eng.Engine.IsRunning);
  }

  [Fact]
  public void Idle_below_the_engage_pressure() {
    var (scene, eng) = NewEngine();
    eng.SetInletPressure(1f); // Watt engages at 2 atm
    scene.Step();

    Assert.Equal(0f, eng.Engine.AvailablePower, 4);
    Assert.False(eng.Engine.IsRunning);
  }

  [Fact]
  public void Engages_and_makes_power_in_band() {
    var (scene, eng) = NewEngine();
    eng.SetInletPressure(3f); // inside the 2-4 atm band
    float before = eng.InletVolume;
    scene.Step();

    Assert.True(
      eng.Engine.AvailablePower > 0f,
      "engine should make power in band"
    );
    Assert.True(eng.Engine.IsRunning);
    Assert.Equal(3f, eng.Engine.InletPressure, 1);
    Assert.True(
      eng.InletVolume < before,
      "running should draw steam from the inlet"
    );
  }

  [Fact]
  public void Bursts_after_sustained_over_pressure_then_stops() {
    var (scene, eng) = NewEngine();

    // Primes the over-pressure timer near threshold to avoid stepping the full grace period.
    var primed = new GraceTimer();
    primed.Update(
      true,
      IiexValues.EngineOverPressureSeconds - 0.5f,
      float.MaxValue
    );
    ReflectionHelpers.SetField(eng.Engine, "_overPressure", primed);

    eng.SetInletPressure(4.5f); // above the 4 atm break pressure
    scene.Step();

    Assert.True(
      eng.Engine.IsBroken,
      "sustained over-pressure should burst the engine"
    );
    Assert.Equal(0f, eng.Engine.AvailablePower, 4);
    Assert.False(eng.Engine.IsRunning);
  }

  [Fact]
  public void A_broken_engine_stays_inert_until_repaired() {
    var (scene, eng) = NewEngine();
    ReflectionHelpers.SetField(eng.Engine, "<IsBroken>k__BackingField", true);

    eng.SetInletPressure(3f);
    scene.Step();
    Assert.Equal(0f, eng.Engine.AvailablePower, 4); // inert despite good steam

    eng.Engine.Repair();
    Assert.False(eng.Engine.IsBroken);
    scene.Step();
    Assert.True(eng.Engine.AvailablePower > 0f, "a repaired engine runs again");
  }

  // Fails when the repair's knock is played with the repairing player, whom the server's broadcast
  // then leaves out.
  [Fact]
  public void A_wrench_repair_knocks_for_every_player_including_the_repairer() {
    var (scene, eng) = NewEngine();
    ReflectionHelpers.SetField(eng.Engine, "<IsBroken>k__BackingField", true);
    TestWorld world = scene.World;
    world.World.Side.Returns(EnumAppSide.Server);
    TestPlayer player = world.Player();
    player.Player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);
    player.Hold(new ItemStack(world.RegisterItem("game:wrench-iron")));

    eng.Block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = eng.Engine.Pos.Copy() }
    );

    Assert.False(eng.Engine.IsBroken);
    world
      .World.Received(1)
      .PlaySoundAt(
        ExSounds.HeavyMetalHit,
        Arg.Any<double>(),
        Arg.Any<double>(),
        Arg.Any<double>(),
        null,
        Arg.Any<bool>(),
        Arg.Any<float>(),
        Arg.Any<float>()
      );
  }

  // Fails when the refusal carries text the server words instead of the bare code.
  [Fact]
  public void A_repair_without_a_wrench_is_refused_by_code() {
    var (scene, eng) = NewEngine();
    ReflectionHelpers.SetField(eng.Engine, "<IsBroken>k__BackingField", true);
    TestWorld world = scene.World;
    world.World.Side.Returns(EnumAppSide.Server);
    TestPlayer player = world.Player();
    var errors = new List<(string Code, string? Message)>();
    player
      .ServerPlayer!.When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => errors.Add((ci.ArgAt<string>(0), ci.ArgAt<string?>(1))));

    eng.Block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = eng.Engine.Pos.Copy() }
    );

    Assert.True(eng.Engine.IsBroken);
    Assert.Equal([("iiex-engine-repair-wrench", (string?)null)], errors);
  }

  /// <summary>Records every localised chat message the player is sent, by lang key and
  /// arguments.</summary>
  private static List<(string Key, object[] Args)> LocalisedMessages(
    TestPlayer player
  ) {
    var sent = new List<(string, object[])>();
    player
      .ServerPlayer!.When(p =>
        p.SendLocalisedMessage(
          Arg.Any<int>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => sent.Add((ci.ArgAt<string>(1), ci.ArgAt<object[]>(2))));
    return sent;
  }

  // Fails when the repair notice is worded on the server and sent as text.
  [Fact]
  public void A_wrench_repair_is_announced_by_lang_key() {
    var (scene, eng) = NewEngine();
    ReflectionHelpers.SetField(eng.Engine, "<IsBroken>k__BackingField", true);
    TestWorld world = scene.World;
    world.World.Side.Returns(EnumAppSide.Server);
    TestPlayer player = world.Player();
    player.Player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);
    player.Hold(new ItemStack(world.RegisterItem("game:wrench-iron")));
    var sent = LocalisedMessages(player);

    eng.Block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = eng.Engine.Pos.Copy() }
    );

    Assert.False(eng.Engine.IsBroken);
    var (key, args) = Assert.Single(sent);
    Assert.Equal("iiex:engine-repaired", key);
    Assert.Empty(args);
    player
      .ServerPlayer!.DidNotReceiveWithAnyArgs()
      .SendMessage(default, default!, default);
  }

  // Repair() must clear both the IsBroken latch and the over-pressure accumulator.
  [Fact]
  public void Repairing_resets_the_over_pressure_timer_so_a_single_tick_does_not_re_break() {
    var (scene, eng) = NewEngine();

    // Primes the timer just under the threshold; one tick trips it.
    var primed = new GraceTimer();
    primed.Update(
      true,
      IiexValues.EngineOverPressureSeconds - 0.5f,
      float.MaxValue
    );
    ReflectionHelpers.SetField(eng.Engine, "_overPressure", primed);
    eng.SetInletPressure(4.5f); // above the 4 atm break pressure
    scene.Step();
    Assert.True(
      eng.Engine.IsBroken,
      "precondition: sustained over-pressure broke it"
    );

    // The accumulator reset means one over-pressure tick must not re-break the engine.
    eng.Engine.Repair();
    eng.SetInletPressure(4.5f);
    scene.Step();

    Assert.False(
      eng.Engine.IsBroken,
      "a single over-pressure tick must not re-break a just-repaired engine"
    );
    Assert.True(
      eng.Engine.OverPressureRemaining > 1f,
      $"the over-pressure grace should have reset on repair, was {eng.Engine.OverPressureRemaining}"
    );
  }

  [Fact]
  public void Power_state_round_trips_through_the_tree() {
    var (scene, eng) = NewEngine();
    ReflectionHelpers.SetField(eng.Engine, "_running", true);
    ReflectionHelpers.SetField(
      eng.Engine,
      "<AvailablePower>k__BackingField",
      0.25f
    );
    ReflectionHelpers.SetField(eng.Engine, "<IsBroken>k__BackingField", true);

    var tree = new TreeAttribute();
    eng.Engine.ToTreeAttributes(tree);

    var restored = new BlockEntityEngineWatt {
      Pos = eng.Engine.Pos.Copy(),
      Block = eng.Block,
    };
    restored.Api = eng.Engine.Api;
    restored.FromTreeAttributes(tree, eng.Engine.Api.World);

    Assert.True(restored.IsBroken);
    Assert.Equal(0.25f, restored.AvailablePower, 3);
    Assert.True(restored.IsRunning);
  }
}
