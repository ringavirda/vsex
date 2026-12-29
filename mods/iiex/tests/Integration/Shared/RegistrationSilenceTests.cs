using ExpandedLib;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>exlib and iiex alone log no replaced registration as a singleplayer process starts its
/// server's mods and then its client's.</summary>
[Collection(ItemViewsCollection.Name)]
public class RegistrationSilenceTests {
  private static ModSystem Loaded(ModSystem system, string modId) {
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = modId, Version = "1.0.0" }
    );
    ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);
    return system;
  }

  [Fact]
  public void Exlib_and_iiex_log_no_collision_over_both_passes() {
    var world = new TestWorld();
    world.ClientApi.IsSinglePlayer.Returns(true);
    var clientNetworks = new BlockNetworkModSystem();
    TestModLoader clientMods = new TestModLoader()
      .Add("exlib", "1.0.0")
      .Register(clientNetworks);
    // The test loader reports every mod as present; without versions StartPre names these two.
    foreach (TestModLoader loader in new[] { world.Mods, clientMods })
      loader.Add("smex", "9.0.0").Add("ppex", "9.0.0");
    world.ClientApi.ModLoader.Returns(clientMods);
    ((ICoreAPI)world.ClientApi).ModLoader.Returns(clientMods);
    var log = new RecordingLogger();
    ILogger? was = RegistryLog.Logger;
    var exlib = new[]
    {
      Loaded(new ExpandedLibModSystem(), "exlib"),
      Loaded(new ExpandedLibModSystem(), "exlib"),
    };
    var iiex = new[]
    {
      Loaded(new IronIndustryExpandedModSystem(), "iiex"),
      Loaded(new IronIndustryExpandedModSystem(), "iiex"),
    };
    ICoreAPI[] sides = [world.Api, world.ClientApi];
    RegistryLog.Logger = log;
    try {
      for (int i = 0; i < sides.Length; i++) {
        var industry = new IndustryModule();
        ExWorldState.ResetOnLoad(sides[i]);
        industry.StartPre(sides[i]);
        exlib[i].StartPre(sides[i]);
        industry.Start(sides[i]);
        exlib[i].Start(sides[i]);
        iiex[i].Start(sides[i]);
      }

      Assert.Empty(log.Warnings);
      Assert.True(
        clientNetworks.ReplaceNetworkType("pipe", () => null!),
        "the client pass registered no pipe network"
      );
    } finally {
      RegistryLog.Logger = was;
      for (int i = 0; i < sides.Length; i++) {
        iiex[i].Dispose();
        exlib[i].Dispose();
      }
      ExMoldGate.ResetForWorld();
      ItemViewsCollection.Reseed();
      CastIronPartSeeds.SeedIiexParts();
    }
  }
}
