using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A broken engine's repair materials reach the player worded in the player's own
/// language, with a second locale registered beside the test <c>en</c>.</summary>
[Collection(LangCollection.Name)]
public class EngineRepairLanguageTests : IDisposable {
  private const string Locale = "uk";

  public EngineRepairLanguageTests() {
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

  // Fails when the materials line is worded on the server and sent as text, and when the item names
  // are looked up in the server's language instead of the player's.
  [Fact]
  public void A_repair_without_a_wrench_lists_the_materials_in_the_players_language() {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var eng = new EngineFixture(scene, new BlockPos(0, 8, 0));
    scene.Build();
    ReflectionHelpers.SetField(eng.Engine, "<IsBroken>k__BackingField", true);
    TestWorld world = scene.World;
    world.World.Side.Returns(EnumAppSide.Server);
    TestPlayer player = world.Player();
    player.ServerPlayer!.LanguageCode.Returns(Locale);
    var sent = new List<(string Key, object[] Args)>();
    player
      .ServerPlayer.When(p =>
        p.SendLocalisedMessage(
          Arg.Any<int>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => sent.Add((ci.ArgAt<string>(1), ci.ArgAt<object[]>(2))));

    eng.Block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = eng.Engine.Pos.Copy() }
    );

    var (key, args) = Assert.Single(sent);
    Assert.Equal("iiex:engine-repair-materials", key);
    Assert.Equal(
      ["4x uk:game:item-metalplate-iron, 2x uk:game:item-rod-iron"],
      args
    );
    player
      .ServerPlayer.DidNotReceiveWithAnyArgs()
      .SendMessage(default, default!, default);
  }
}
