using System;
using ExpandedLib.DevTools;
using ExpandedLib.Events;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>What <see cref="PlayRecorderModSystem"/> sets up as it starts. Runs alone: the system patches the
/// game process-wide.</summary>
[Collection(ExHarmonyCollection.Name)]
public sealed class ExlibRecordingRegistrationTests {
  private const string Id = "exlibdev";

  private static PlayRecorderModSystem Recorder(TestWorld world) {
    var recorder = new PlayRecorderModSystem();
    Mod mod = world.Mods.Add(Id, "1.0.0").GetMod(Id)!;
    ReflectionHelpers.SetProperty(recorder, nameof(ModSystem.Mod), mod);
    world.Api.ChatCommands.Parsers.Returns(
      new CommandArgumentParsers(world.Api)
    );
    world.ClientApi.ChatCommands.Parsers.Returns(
      new CommandArgumentParsers(world.ClientApi)
    );
    return recorder;
  }

  // Fails when either side's start leaves exlib's provider off the lists of its API.
  [Fact]
  public void Each_side_start_lists_the_exlib_provider() {
    using var world = new TestWorld();
    PlayRecorderModSystem recorder = Recorder(world);

    recorder.StartServerSide(world.Api);
    recorder.StartClientSide(world.ClientApi);

    Assert.Same(
      ExlibRecordingParts.Instance,
      Assert.Single(RecordingProviders.Headers(world.Api))
    );
    Assert.Same(
      ExlibRecordingParts.Instance,
      Assert.Single(RecordingProviders.Entries(world.Api))
    );
    Assert.Same(
      ExlibRecordingParts.Instance,
      Assert.Single(RecordingProviders.Headers(world.ClientApi))
    );
    Assert.Same(
      ExlibRecordingParts.Instance,
      Assert.Single(RecordingProviders.Entries(world.ClientApi))
    );
  }

  // Fails when the server start leaves the recorder's gesture writer off the event hub.
  [Fact]
  public void The_server_start_listens_for_hand_assembly() {
    using var world = new TestWorld();
    foreach (Delegate held in ExEvents.Subscribers())
      ExEvents.HandAssembly -= (Action<HandAssemblyGesture>)held;

    Recorder(world).StartServerSide(world.Api);

    Assert.Equal(
      typeof(ExlibRecordingGestures),
      Assert.Single(ExEvents.Subscribers()).Method.DeclaringType
    );
  }

  // Fails when Start leaves the recorder's game patches off, or Dispose leaves them held.
  [Fact]
  public void The_system_holds_the_recorder_patches_from_start_to_dispose() {
    using var world = new TestWorld();
    PlayRecorderModSystem recorder = Recorder(world);
    try {
      recorder.Start(world.Api);
      Assert.Contains(Id, ExHarmony.HeldIds());

      recorder.Dispose();

      Assert.DoesNotContain(Id, ExHarmony.HeldIds());
    } finally {
      ExHarmony.UnpatchAll(Id);
    }
  }

  // Fails when the switch is read from anywhere but the dev tools config value.
  [Fact]
  public void The_recorder_switch_reads_the_config_value() {
    bool before = DevToolsValues.AllowPlayRecorder;
    try {
      DevToolsValues.Edit(c => c.AllowPlayRecorder = true);
      Assert.True(PlayRecorderModSystem.Allowed());
      DevToolsValues.Edit(c => c.AllowPlayRecorder = false);
      Assert.False(PlayRecorderModSystem.Allowed());
    } finally {
      DevToolsValues.Edit(c => c.AllowPlayRecorder = before);
    }
  }
}
