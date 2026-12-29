using System.Linq;
using System.Reflection;
using ExpandedLib.Config;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// iiex must start after Industry's hosted module: <see cref="BlockNetworkModSystem.ReplaceNetworkType"/>
/// replaces the earlier "pipe" factory, and iiex's <see cref="ChimneyVent"/> one must win.
/// </summary>
[Collection(HarmonyCollection.Name)]
public class NetworkBootOrderTests {
  /// <summary>Null when <paramref name="industryOrder"/> runs strictly before
  /// <paramref name="iiexOrder"/>; otherwise the failure message.</summary>
  public static string? BootOrderFault(
    double industryOrder,
    double iiexOrder
  ) =>
    industryOrder < iiexOrder
      ? null
      : $"ExModuleModSystem runs at {industryOrder}, iiex at {iiexOrder}: Industry's vent-less "
        + "\"pipe\" factory would replace iiex's ChimneyVent one.";

  [Fact]
  public void Iiex_starts_after_the_hosted_industry_module() {
    string? fault = BootOrderFault(
      new ExModuleModSystem().ExecuteOrder(),
      new IronIndustryExpandedModSystem().ExecuteOrder()
    );

    Assert.True(fault == null, fault);
  }

  // Fails when BootOrderFault lets iiex start at the same order as Industry, or after it.
  [Fact]
  [PlantedDefect(typeof(NetworkBootOrderTests), nameof(BootOrderFault))]
  public void Iiex_at_or_before_the_industry_order_is_named() {
    Assert.Null(BootOrderFault(0.1, 0.2));
    Assert.NotNull(BootOrderFault(0.2, 0.2));
    Assert.NotNull(BootOrderFault(0.3, 0.2));
  }

  [Fact]
  public void Iiex_pipe_factory_replaces_industrys() {
    var networks = new BlockNetworkModSystem();
    IndustryModule.RegisterNetworkTypes(networks);

    bool replaced = networks.ReplaceNetworkType(
      "pipe",
      () => new PipeNetwork(networks, new ChimneyVent(() => 1.0f))
    );

    Assert.True(replaced);
  }

  private static readonly PropertyInfo RegistryLogger =
    typeof(ExModuleModSystem)
      .Assembly.GetType("ExpandedLib.Registries.RegistryLog")!
      .GetProperty(
        "Logger",
        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public
      )!;

  private static readonly string[] TierTables =
  [
    "_burstByTier",
    "_throughputByTier",
    "_jointByTier",
    "_throughputByMedium",
  ];

  private static FieldInfo[] TierFields() =>
    TierTables
      .Select(name =>
        typeof(BlockPipe).GetField(
          name,
          BindingFlags.Static | BindingFlags.NonPublic
        )!
      )
      .ToArray();

  // Fails when Start leaves the library's fuel bed on its own values.
  [Fact]
  public void Start_gives_the_fuel_bed_the_configured_values() {
    BEBehaviorFuelBed.ResetForWorld();
    BEBehaviorFuelBed.SetDefaults(() => 6, () => 2, () => 1000f);
    var config = (
      (ExConfigRegister<IiexConfig>)
        typeof(IiexValues)
          .GetField("_store", BindingFlags.NonPublic | BindingFlags.Static)!
          .GetValue(null)!
    );

    StartIiex(_ => {
      var saved = (
        config.Config.BoilerFuelMinTemp,
        config.Config.FireboxLayersPerCell,
        config.Config.FireboxUnitsPerLayer
      );
      try {
        config.Config.BoilerFuelMinTemp = 700f;
        config.Config.FireboxLayersPerCell = 4;
        config.Config.FireboxUnitsPerLayer = 3;

        var bed = new BEBehaviorFuelBed(new BlockEntityFirebox());

        Assert.Equal(700f, bed.MinBurnC);
        Assert.Equal(4, bed.LayersPerCell);
        Assert.Equal(3, bed.UnitsPerLayer);
      } finally {
        (
          config.Config.BoilerFuelMinTemp,
          config.Config.FireboxLayersPerCell,
          config.Config.FireboxUnitsPerLayer
        ) = saved;
      }
    });
  }

  // Runs iiex's Start on a world whose pipe-tier and construction-salvage registries are empty, then `inspect`.
  private static void StartIiex(System.Action<TestWorld> inspect) {
    var world = new TestWorld();
    object? was = RegistryLogger.GetValue(null);
    RegistryLogger.SetValue(null, world.Log);
    IndustryModule.RegisterNetworkTypes(world.Networks);
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "iiex" }
    );
    var system = new IronIndustryExpandedModSystem();
    ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);
    // PipeTestWorld seeds the pipe-tier tables from this assembly; left in place, Start's own
    // registrations would log a replaced-registrant warning that is not under test.
    FieldInfo[] fields = TierFields();
    object[] savedTables = fields
      .Select(f =>
        System.Activator.CreateInstance(f.FieldType, f.GetValue(null))!
      )
      .ToArray();
    foreach (FieldInfo f in fields)
      ((System.Collections.IDictionary)f.GetValue(null)!).Clear();
    // Other tests leave their own registrations, which Start would log as replaced.
    BlockPipe.ResetForWorld();
    ExpandedLib.Blocks.ExRccSettings.ResetForWorld();
    BEBehaviorFuelBed.ResetForWorld();
    try {
      system.Start(world.Api);

      inspect(world);
    } finally {
      for (int i = 0; i < fields.Length; i++) {
        var live = (System.Collections.IDictionary)fields[i].GetValue(null)!;
        live.Clear();
        foreach (
          System.Collections.DictionaryEntry e in (System.Collections.IDictionary)
            savedTables[i]
        )
          live[e.Key] = e.Value;
      }
      RegistryLogger.SetValue(null, was);
      system.Dispose();
    }
  }

  // Fails when iiex's Start registers "pipe" with RegisterNetworkType instead of replacing it.
  [Fact]
  public void Iiex_start_replaces_the_pipe_type_without_a_warning() =>
    StartIiex(world =>
      Assert.DoesNotContain(
        world.Log.Warnings,
        w => w.Contains("BlockNetworkModSystem")
      )
    );

  // Fails when iiex's Start does not call ExRccSettings.RegisterBrokenDropsLost with IiexBreakReturns.Lost.
  [Fact]
  public void Iiex_start_registers_its_lost_expendables() =>
    StartIiex(_ =>
      Assert.Equal(
        IronIndustryExpanded.BlockStructures.IiexBreakReturns.Lost,
        ExpandedLib.Blocks.ExRccSettings.BrokenDropsLost("iiex")
      )
    );
}
