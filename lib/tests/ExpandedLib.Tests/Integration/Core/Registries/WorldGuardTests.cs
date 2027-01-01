using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.Client;
using Xunit;

namespace ExpandedLib.Tests.Registries;

/// <summary>When <see cref="WorldGuardModSystem"/> ends the server, what it says, and that it ends it
/// once.</summary>
public sealed class WorldGuardTests : IDisposable {
  private const string OtherSeries = "9.9.0-rc.1";
  private const string NotOpened = "Your world was not opened";
  private const string OldPpex = "Pipes and Power Expanded 0.7.0";

  private static readonly string Lang = Path.Combine(
    LibTree.Root,
    "src/ExpandedLib/assets/exlib/lang"
  );

  private readonly TestWorld _world = new();
  private readonly RecordingLogger _log = new();
  private readonly List<int> _exits = [];

  public WorldGuardTests() {
    TestLang.Init();
    _world.Mods.Without("smex");
  }

  public void Dispose() => _world.Dispose();

  private WorldGuardModSystem Guard(string? running = null) {
    var guard = new WorldGuardModSystem {
      Running = running ?? GameSeries.Running,
      Exit = _exits.Add,
    };
    Mod mod = _world.Mods.GetMod("exlib")!;
    ReflectionHelpers.SetProperty(guard, nameof(ModSystem.Mod), mod);
    ReflectionHelpers.SetProperty(mod, nameof(Mod.Logger), _log);
    return guard;
  }

  private void Dedicated(bool dedicated) =>
    _world.Api.Server.IsDedicated.Returns(dedicated);

  private string Fatal() =>
    Assert.Single(_log.Entries, e => e.Type == EnumLogType.Fatal).Message;

  // Fails when the shutdown's own ShouldLoad refuses again: a second line, stop and exit.
  [Fact]
  public void A_dedicated_server_of_another_series_logs_one_line_and_stops_once() {
    _log.Expect(EnumLogType.Fatal, NotOpened);
    Dedicated(true);
    WorldGuardModSystem guard = Guard(OtherSeries);
    _world
      .Api.Server.When(s => s.ShutDown())
      .Do(_ => {
        Assert.Empty(_exits);
        Assert.False(guard.ShouldLoad(_world.Api));
      });

    Assert.False(guard.ShouldLoad(_world.Api));

    Assert.Contains("9.9", Fatal());
    Assert.Contains(NotOpened, Fatal());
    _world.Api.Server.Received(1).ShutDown();
    Assert.Equal([1], _exits);
  }

  // Fails when the shutdown of a single player server throws again, or the process is ended with it.
  [Fact]
  public void A_single_player_server_gives_the_client_the_line_once() {
    _log.Expect(EnumLogType.Fatal, NotOpened);
    Dedicated(false);
    WorldGuardModSystem guard = Guard(OtherSeries);

    var shown = Assert.Throws<RestartGameException>(() =>
      guard.ShouldLoad(_world.Api)
    );

    Assert.Contains(NotOpened, shown.Message);
    Assert.False(guard.ShouldLoad(_world.Api));
    _world.Api.Server.DidNotReceive().ShutDown();
    Assert.Empty(_exits);
  }

  // Fails when the mod is judged after Start, or named before the languages are loaded.
  [Fact]
  public void An_outdated_mod_stops_the_server_ahead_of_Start() {
    _log.Expect(EnumLogType.Fatal, OldPpex);
    Dedicated(true);
    _world.Mods.Add("ppex", "0.7.0");
    WorldGuardModSystem guard = Guard();

    Assert.True(guard.ShouldLoad(_world.Api));
    guard.StartPre(_world.Api);
    Assert.Empty(_log.Entries);
    using (RealLang.Use("en"))
      Assert.False(guard.ShouldLoad(_world.Api));

    Assert.Contains(OldPpex, Fatal());
    Assert.Contains("0.7.1", Fatal());
    Assert.Contains(NotOpened, Fatal());
    _world.Api.Server.Received(1).ShutDown();
    Assert.Equal([1], _exits);
  }

  // Fails when a fitting game and up to date mods are refused at any phase.
  [Fact]
  public void A_server_that_fits_runs_on() {
    Dedicated(true);
    _world.Mods.Add("ppex", "0.7.1");
    WorldGuardModSystem guard = Guard();

    Assert.True(guard.ShouldLoad(_world.Api));
    guard.StartPre(_world.Api);

    Assert.True(guard.ShouldLoad(_world.Api));
    Assert.Empty(_log.Entries);
    Assert.Empty(_exits);
  }

  // Fails when a client is judged: it opens no save.
  [Fact]
  public void A_client_is_left_alone() {
    Assert.False(Guard(OtherSeries).ShouldLoad(_world.ClientApi));
    Assert.Empty(_log.Entries);
  }

  // Fails when another system of the library starts ahead of the guard.
  [Fact]
  public void It_is_first_in_order() {
    double guard = new WorldGuardModSystem().ExecuteOrder();
    Assert.All(
      typeof(WorldGuardModSystem)
        .Assembly.GetTypes()
        .Where(t =>
          typeof(ModSystem).IsAssignableFrom(t)
          && !t.IsAbstract
          && t != typeof(WorldGuardModSystem)
        ),
      t =>
        Assert.True(
          guard
            < ((ModSystem)Activator.CreateInstance(t, true)!).ExecuteOrder(),
          t.Name
        )
    );
  }

  // Fails when the player's language is not read, or a missing one gives no text.
  [Theory]
  [InlineData("en", "Your world was not opened")]
  [InlineData("ru", "Ваш мир не был открыт")]
  [InlineData("uk", "Ваш світ не було відкрито")]
  [InlineData("fr", "Your world was not opened")]
  public void The_refusal_reads_in_the_players_language(
    string locale,
    string says
  ) {
    WorldGuardModSystem guard = Guard(OtherSeries);
    string text = guard.WrongSeries(Lang, locale);
    Assert.StartsWith($"{guard.Mod.Info.Name} {guard.Mod.Info.Version} ", text);
    Assert.Contains(says, text);
    Assert.Contains($"Vintage Story {GameSeries.Built}", text);
    Assert.Contains("9.9", text);
  }
}
