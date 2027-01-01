using System;
using System.Reflection;
using ExpandedLib.Config;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What iiex asks of the config register for a section an earlier preview wrote.</summary>
public class ConfigResetTests {
  // Fails when the accessor's store keeps a section that records no defaults.
  [Theory]
  [InlineData(typeof(IiexValues))]
  [InlineData(typeof(IiexRecipeValues))]
  public void A_section_without_recorded_defaults_is_reset(Type accessor) {
    object store = accessor
      .GetField("_store", BindingFlags.NonPublic | BindingFlags.Static)!
      .GetValue(null)!;

    Assert.Equal(
      true,
      store.GetType().GetProperty("ResetUnrecorded")!.GetValue(store)
    );
  }

  // Preview 6 wrote the section with no recorded defaults. Fails when iiex's store keeps such a section, when the coded
  // stream flow stays at 0.25, or when a migration resets a tuned stream flow.
  [Theory]
  [InlineData(null, 0.25f, 0.49f)]
  [InlineData(null, 0.4f, 0.49f)]
  [InlineData(0.25f, 0.25f, 0.49f)]
  [InlineData(0.49f, 0.4f, 0.4f)]
  public void The_stream_flow_an_earlier_build_wrote_loads_as(
    float? recordedDefault,
    float stored,
    float loaded
  ) =>
    Assert.Equal(
      loaded,
      Loaded(
        nameof(IiexConfig.BreastWheelStreamFlow),
        recordedDefault,
        stored
      ).BreastWheelStreamFlow
    );

  // Fails when a server that never set the shear's strength keeps the 40,000 of 0.7.0, or one that did loses its value
  // (mutant: ExConfigDefaults.Follow not called, or called for every value).
  [Theory]
  [InlineData(null, 40_000f, 10_500f)]
  [InlineData(40_000f, 40_000f, 10_500f)]
  [InlineData(40_000f, 60_000f, 60_000f)]
  [InlineData(10_500f, 40_000f, 40_000f)]
  public void The_shear_strength_an_earlier_build_wrote_loads_as(
    float? recordedDefault,
    float stored,
    float loaded
  ) =>
    Assert.Equal(
      loaded,
      Loaded(
        nameof(IiexConfig.ShearHotStrength),
        recordedDefault,
        stored
      ).ShearHotStrength
    );

  // The config the live store's settings load from a section that holds `stored` under `key`.
  private static IiexConfig Loaded(
    string key,
    float? recordedDefault,
    float stored
  ) {
    var section = new JObject {
      ["ConfigVersion"] = "0.7.0-preview.6",
      [key] = stored,
    };
    if (recordedDefault is { } kept)
      section["$defaults"] = new JObject { [key] = kept };
    var live =
      (ExConfigRegister<IiexConfig>)
        typeof(IiexValues)
          .GetField("_store", BindingFlags.NonPublic | BindingFlags.Static)!
          .GetValue(null)!;
    var store = new ExConfigRegister<IiexConfig>(
      live.FileName,
      live.ModId,
      IiexConfig.Migrations
    ) {
      LegacyFileNames = live.LegacyFileNames,
      LegacySectionIds = live.LegacySectionIds,
      MovedKeysFrom = live.MovedKeysFrom,
      ResetUnrecorded = live.ResetUnrecorded,
    };

    store.Load(Server(new JObject { [live.ModId] = section }));

    return store.Config;
  }

  // Fails when a section holding a removed setting does not load, or loses a value beside it.
  [Fact]
  public void A_section_holding_removed_settings_keeps_its_other_values() {
    var section = new JObject {
      ["ConfigVersion"] = "0.7.1",
      ["BfUnitsPerSolidNugget"] = 7f,
      ["BfIronPerMeltCycle"] = 60f,
      ["BfBlastMixPerMeltCycle"] = 9,
      [nameof(IiexConfig.TapPlugClayCost)] = 6,
      ["$defaults"] = new JObject {
        ["BfUnitsPerSolidNugget"] = 5f,
        ["BfIronPerMeltCycle"] = 60f,
        ["BfBlastMixPerMeltCycle"] = 16,
        [nameof(IiexConfig.TapPlugClayCost)] = 4,
      },
    };
    var store = new ExConfigRegister<IiexConfig>(
      "ex_values.json",
      "iiex",
      IiexConfig.Migrations
    ) {
      ResetUnrecorded = true,
    };

    store.Load(Server(new JObject { ["iiex"] = section }));

    Assert.Equal(6, store.Config.TapPlugClayCost);
  }

  private static ICoreAPI Server(JObject file) {
    var api = Substitute.For<ICoreAPI>();
    api.Side.Returns(EnumAppSide.Server);
    var mod = Substitute.For<Mod>();
    typeof(Mod)
      .GetProperty("Info")!
      .SetValue(mod, new ModInfo { Version = "0.7.1" });
    api.ModLoader.GetMod("iiex").Returns(mod);
    api.LoadModConfig<JObject>(Arg.Any<string>()).Returns(_ => file);
    return api;
  }
}
