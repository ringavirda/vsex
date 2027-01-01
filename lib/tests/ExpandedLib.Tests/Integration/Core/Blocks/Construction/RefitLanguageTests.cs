using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A refusal that names a refit reaches the player with the name in the player's language, whatever language the server runs in.</summary>
[Collection(LangCollection.Name)]
public class RefitLanguageTests : IDisposable {
  private const string Locale = "uk";

  public RefitLanguageTests() {
    TestLang.Init();
    var svc = Substitute.For<ITranslationService>();
    svc.LanguageCode.Returns(Locale);
    svc.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Locale + ":" + ci.Arg<string>());
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>()).Returns(true);
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(true);
    Lang.AvailableLanguages[Locale] = svc;
  }

  public void Dispose() => Lang.AvailableLanguages.Remove(Locale);

  // Fails when the refit is sent as it is, so the server's language words it.
  [Fact]
  public void Refused_mark_names_the_refit_in_the_players_language() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    TestPlayer player = world.Player();
    player.ServerPlayer!.LanguageCode.Returns(Locale);

    ClickAnswer
      .Refused("exlib-refit-open", new ExRefit { Name = "test:hood" })
      .Tell(world.World, player.Player);

    player
      .ServerPlayer.Received(1)
      .SendIngameError(
        "exlib-refit-open",
        null,
        Arg.Is<object[]>(a => a.Single().Equals("uk:test:refit-hood"))
      );
  }
}
