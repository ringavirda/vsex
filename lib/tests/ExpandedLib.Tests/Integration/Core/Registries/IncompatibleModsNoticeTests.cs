using System;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Registries;

/// <summary>What is said of outdated mods: the line <see cref="ExpandedLibModSystem"/> logs on a client,
/// and the one a stopped server gives. Runs alone: the system patches the game process-wide.</summary>
[Collection(ExHarmonyCollection.Name)]
public sealed class IncompatibleModsNoticeTests : IDisposable {
  private const string OldPpex = "Pipes and Power Expanded 0.7.0";

  private readonly TestWorld _world = new();
  private readonly RecordingLogger _log = new();
  private readonly ExpandedLibModSystem _exlib = new();

  public IncompatibleModsNoticeTests() {
    TestLang.Init();
    _world.Mods.Without("smex");
    _world.Mods.Add("ppex", "0.7.0");
    Mod mod = _world.Mods.GetMod("exlib")!;
    ReflectionHelpers.SetProperty(_exlib, nameof(ModSystem.Mod), mod);
    ReflectionHelpers.SetProperty(mod, nameof(Mod.Logger), _log);
    ((ICoreAPI)_world.ClientApi).ModLoader.Returns(_world.Mods);
  }

  public void Dispose() {
    _exlib.Dispose();
    _world.Dispose();
  }

  // Fails when a client logs at Start: the game loads its languages only after it.
  [Fact]
  public void A_client_logs_the_text_in_AssetsLoaded_and_nothing_before() {
    _log.Expect(EnumLogType.Error, OldPpex);
    _world.ClientApi.IsSinglePlayer.Returns(true);
    _exlib.StartPre(_world.ClientApi);
    _exlib.Start(_world.ClientApi);
    Assert.Empty(_log.Errors);

    using (RealLang.Use("en"))
      _exlib.AssetsLoaded(_world.ClientApi);

    AssertNamed(Assert.Single(_log.Errors));
  }

  // Fails when the stop's sentence changes, or keeps the advice to quit and update before playing on.
  [Theory]
  [InlineData(
    "en",
    "Mod A 0.7.0 doesn't work with Expanded Library 0.10.0, because it was made for an older "
      + "version of the library. Your world was not opened, so nothing in it has changed. You need "
      + "version 0.7.1 or later of the mod. If you'd rather keep the versions you have, install "
      + "Expanded Library 0.8.3 in place of the new one."
  )]
  [InlineData(
    "ru",
    "Mod A 0.7.0 не работает с Expanded Library 0.10.0, потому что рассчитан на более старую "
      + "версию библиотеки. Ваш мир не был открыт, поэтому в нём ничего не изменилось. Нужна "
      + "версия мода 0.7.1 или новее. Если хочется остаться на прежних версиях, то вместо новой "
      + "библиотеки нужно установить Expanded Library 0.8.3."
  )]
  [InlineData(
    "uk",
    "Mod A 0.7.0 не працює з Expanded Library 0.10.0, бо розрахований на старішу версію "
      + "бібліотеки. Ваш світ не було відкрито, тому в ньому нічого не змінилося. Потрібна версія "
      + "мода 0.7.1 або новіша. Якщо хочеться залишитися на попередніх версіях, то замість нової "
      + "бібліотеки потрібно встановити Expanded Library 0.8.3."
  )]
  public void A_stopped_server_says_the_world_was_not_opened(
    string language,
    string sentence
  ) {
    var found = new IncompatibleMods.Finding(
      "0.10.0",
      "0.8.3",
      [new("Mod A", "0.7.0", "0.7.1")]
    );
    using (RealLang.Use(language))
      Assert.Equal(sentence, found.Refusal(language));
  }

  // Fails when the version needed is parted from its mod by the line about the world.
  [Fact]
  public void A_stop_for_two_mods_gives_each_its_version_before_the_world() {
    var found = new IncompatibleMods.Finding(
      "0.10.0",
      null,
      [new("Mod A", "0.6.8", "0.7.1"), new("Mod B", "0.9.8", "0.10.1")]
    );
    using (RealLang.Use("en"))
      Assert.Equal(
        "Mod A 0.6.8 doesn't work with Expanded Library 0.10.0, because it was made for an older "
          + "version of the library. You need version 0.7.1 or later of the mod. Mod B 0.9.8 "
          + "doesn't work with Expanded Library 0.10.0, because it was made for an older version "
          + "of the library. You need version 0.10.1 or later of the mod. Your world was not "
          + "opened, so nothing in it has changed.",
        found.Refusal("en")
      );
  }

  // Fails when the notice of several mods drops one, or repeats the advice for each.
  [Fact]
  public void Two_mods_are_named_with_one_advice() {
    var found = new IncompatibleMods.Finding(
      "0.10.0",
      "0.7.2",
      [new("Mod A", "0.6.8", "0.7.1"), new("Mod B", null, "0.10.1")]
    );
    using (RealLang.Use("en")) {
      string text = found.Text("en");

      Assert.StartsWith("Mod A 0.6.8 doesn't work", text);
      Assert.Contains("Mod B doesn't work", text);
      Assert.Contains("0.10.1", text);
      Assert.Equal(2, text.Split("Expanded Library 0.7.2").Length);
    }
  }

  // Fails when the advice to keep an older exlib stays without one to keep: a mod needs a newer one.
  [Theory]
  [InlineData("en", "update before you play on.")]
  [InlineData("ru", "обновить моды.")]
  [InlineData("uk", "оновити моди.")]
  public void Without_an_exlib_to_keep_the_advice_ends_at_the_update(
    string language,
    string end
  ) {
    var found = new IncompatibleMods.Finding(
      "0.10.0",
      null,
      [new("Mod A", "0.7.0", "0.7.1")]
    );
    using (RealLang.Use(language))
      Assert.EndsWith(end, found.Text(language));
  }

  // The installed and the needed version, the exlib that runs and the one to keep, and no bare key.
  private void AssertNamed(string line) {
    Assert.DoesNotContain("incompatible-mod", line);
    Assert.DoesNotContain("{", line);
    Assert.StartsWith(OldPpex, line);
    Assert.Contains("0.7.1", line);
    Assert.Contains(
      "Expanded Library " + _world.Mods.GetMod("exlib")!.Info.Version,
      line
    );
    Assert.Contains("Expanded Library 0.8.3", line);
  }
}
