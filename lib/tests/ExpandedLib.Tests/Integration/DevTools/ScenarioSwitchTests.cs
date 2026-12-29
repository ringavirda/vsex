using System;
using ExpandedLib.DevTools;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>What <see cref="ScenarioModSystem"/> does with and without the dev launcher's switch. Runs alone:
/// the switch and the patches are process-wide.</summary>
[Collection(ExHarmonyCollection.Name)]
public sealed class ScenarioSwitchTests : IDisposable {
  private const string Id = "exlibdev";

  private readonly string? _before = Environment.GetEnvironmentVariable(
    ScenarioModSystem.Switch
  );
  private readonly TestWorld _world = new();
  private readonly IChatCommand _root = Substitute.For<IChatCommand>();

  public ScenarioSwitchTests() {
    _root.RequiresPrivilege(Arg.Any<string>()).Returns(_root);
    _world.Api.ChatCommands.GetOrCreate(Arg.Any<string>()).Returns(_root);
    _world.Api.ChatCommands.Parsers.Returns(
      new CommandArgumentParsers(_world.Api)
    );
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable(ScenarioModSystem.Switch, _before);
    _world.Dispose();
  }

  private ScenarioModSystem Loaded(string? value) {
    Environment.SetEnvironmentVariable(ScenarioModSystem.Switch, value);
    var system = new ScenarioModSystem();
    Mod mod = _world.Mods.Add(Id, "1.0.0").GetMod(Id)!;
    ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);
    system.StartServerSide(_world.Api);
    return system;
  }

  // Fails when the switch check is skipped, or any value but 1 counts as set.
  [Theory]
  [InlineData(null)]
  [InlineData("0")]
  public void A_server_load_without_the_switch_has_no_harness_command(
    string? value
  ) {
    ScenarioModSystem system = Loaded(value);
    try {
      _world.Api.ChatCommands.DidNotReceive().GetOrCreate(Arg.Any<string>());
      _root.DidNotReceive().BeginSubCommand(Arg.Any<string>());
      Assert.DoesNotContain(Id, ExHarmony.HeldIds());
    } finally {
      system.Dispose();
    }
  }

  // Fails when the switch does not register the commands, or Dispose leaves the patches held.
  [Fact]
  public void The_switch_registers_scenario_and_probe() {
    ScenarioModSystem system = Loaded("1");
    try {
      _root.Received().BeginSubCommand("scenario");
      _root.Received().BeginSubCommand("probe");
      Assert.Contains(Id, ExHarmony.HeldIds());

      system.Dispose();

      Assert.DoesNotContain(Id, ExHarmony.HeldIds());
    } finally {
      ExHarmony.UnpatchAll(Id);
    }
  }

  // Fails when Dispose releases a hold the system never took.
  [Fact]
  public void Dispose_without_the_switch_keeps_the_recorders_patches() {
    ScenarioModSystem system = Loaded(null);
    ExHarmony.PatchOnce(system.Mod, typeof(ScenarioModSystem).Assembly);
    try {
      system.Dispose();

      Assert.Contains(Id, ExHarmony.HeldIds());
    } finally {
      ExHarmony.UnpatchAll(Id);
    }
  }
}
