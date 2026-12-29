using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Checks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ExpandedLib.Industry;

/// <summary>Entry point for the family layer. Implements <see cref="IExModule"/> rather than a
/// mod system, since only one dll per mod folder may contain mod systems.</summary>
public sealed class IndustryModule : IExModule, IExDefinitionContributor {
  // The channel is process-wide; in singleplayer the client's instance shares it with the server's.
  private bool _openedServerChannel;

  /// <summary>Loads <c>IndustryValues</c> and answers the tunables <c>ExlibValues</c> still names from it. When <see cref="ExWorldState.ResetsOnLoad"/> holds, returns the family layer's
  /// registries (metals, mould fits, stock forms, cutting materials, the grade ladders, the mounted-piece boxes, fuel bed data and defaults, pipe tier ratings and bore classes, the sound channel, the mold gate, the chisel list, the
  /// molten temperature formatter) to their fresh-process state; then registers the refractory
  /// tier variant group before any block's <c>GetHeldItemName</c> can decorate.</summary>
  public void StartPre(ICoreAPI api) {
    IndustryValues.Load(api);
    ExlibValues.LitresPerPipeSource = () => IndustryValues.LitresPerPipe;
    ExlibValues.GasLeakRateSource = () => IndustryValues.GasLeakRate;
    ExlibValues.LiquidLeakRateSource = () => IndustryValues.LiquidLeakRate;
    ExlibValues.EvaporationLitresPerDaySource = () =>
      IndustryValues.EvaporationLitresPerDay;

    if (ExWorldState.ResetsOnLoad(api)) {
      MetalRegistry.ResetForWorld();
      FillingShapes.ResetForWorld();
      FillingSurfaces.ResetForWorld();
      BlockEntitySandStation.ResetForWorld();
      MoldFitRegistry.ResetForWorld();
      StockFormRegistry.ResetForWorld();
      CuttingMaterialRegistry.ResetForWorld();
      GradeLadders.ResetForWorld();
      MachinePieceBox.Reset();
      BlockPipe.ResetForWorld();
      FlowBores.Clear();
      ExSounds.StopServer();
      MpRunAngles.StopServer();
      ExMoldGate.ResetForWorld();
      MoltenChisel.ResetForWorld();
      CrowbarHold.ResetForWorld();
      MoltenMetal.ResetForWorld();
      FuelBedRegistry.ResetForWorld();
      BEBehaviorFuelBed.ResetForWorld();
    }
    ExBlockNames.AddVariantQualifier("refractory", "exlib:refractory-");
  }

  /// <summary>Registers the three network types this module ships, each with its defaults, the <see cref="StrokesWork"/>, <see cref="CastingWork"/>, <see cref="MachiningWork"/> and
  /// <see cref="RollingWork"/> schemas of <see cref="JobRegistry.Shared"/>, and has
  /// <see cref="ObtainabilityCheck"/> count the stock forms' feedstock admissions as made.</summary>
  /// <remarks>A side that loads its own catalogues also has the casting stations and fillings judged and the surfaces
  /// of fillings read once every job contributor has run.</remarks>
  public void Start(ICoreAPI api) {
    InstallMachineSound();
    RegisterNetworkTypes(api.ModLoader.GetModSystem<BlockNetworkModSystem>());
    JobRegistry.Shared.DefineSchema(new StrokesWork());
    JobRegistry.Shared.DefineSchema(new CastingWork());
    JobRegistry.Shared.DefineSchema(new MachiningWork());
    JobRegistry.Shared.DefineSchema(new RollingWork());
    // A singleplayer client shares its server's registry, which holds the server's registrations.
    if (ExWorldState.ResetsOnLoad(api)) {
      JobRegistry.Contributors.Register(RollingJobs.Contribute);
      // The casting machines and jobs, a contributor's among them, load after this module's catalogues.
      JobRegistry.Checks.Register(CheckCasting);
    }
    ExlibChecks.Admits(static () => StockFormRegistry.Shared.Feedstock);
  }

  /// <summary>Routes the core library's one-shots (a held step's strike, a hand-assembly action, a
  /// paid construction stage) through <see cref="ExSounds"/>.</summary>
  internal static void InstallMachineSound() =>
    MachineSound.Player = ExSounds.EmitAt;

  /// <summary>Opens the server end of <see cref="ExSounds"/>' channel and of the mechanical-power run-angle channel, and
  /// guards molten holders against an ordinary break (<see cref="MoltenBreakGuard"/>) and starts the record of strung
  /// belts' paths (<see cref="BeltPaths"/>).</summary>
  public void StartServerSide(ICoreServerAPI api) {
    ExSounds.StartServer(api);
    MpRunAngles.StartServer(api);
    MoltenBreakGuard.Register(api);
    BeltPaths.Start(api);
    _openedServerChannel = true;
  }

  /// <summary>Opens the client end of <see cref="ExSounds"/>' channel and of the mechanical-power run-angle channel.</summary>
  public void StartClientSide(ICoreClientAPI api) {
    ExSounds.StartClient(api);
    MpRunAngles.StartClient(api);
  }

  /// <summary>Closes the server end of both channels when this instance opened them;
  /// a singleplayer client's instance leaves its server's channel open.</summary>
  public void Dispose() {
    if (_openedServerChannel) {
      ExSounds.StopServer();
      MpRunAngles.StopServer();
    }
  }

  /// <summary>The registrations <see cref="Start"/> makes, callable without a mod loader.</summary>
  public static void RegisterNetworkTypes(BlockNetworkModSystem networks) {
    networks.Register(
      new NetworkFamily(
        "pipe",
        system => new PipeNetwork(system),
        NetworkState.Pool,
        WaitsForChunks: false
      )
    );
    networks.Register(
      new NetworkFamily(
        "pipeflow",
        system => new PipeFlowNetwork(system),
        NetworkState.Keyed,
        WaitsForChunks: false,
        StepMs: 200
      )
    );
    networks.Register(
      new NetworkFamily(
        "molten",
        system => new MoltenNetwork(system),
        NetworkState.Cell,
        WaitsForChunks: false
      )
    );
    networks.Register(
      new NetworkFamily(
        "mpenergy",
        system => new MpEnergyNetwork(system),
        NetworkState.Pool,
        WaitsForChunks: false,
        Legacy: true
      )
    );
    networks.Register(
      new NetworkFamily(
        "mpshaft",
        system => new MpShaftNetwork(system),
        NetworkState.Keyed,
        WaitsForChunks: true,
        StepMs: MpShaftNetwork.IntervalMs
      )
    );
  }

  /// <summary>Emits the generated metal resource item family and registers each with
  /// <see cref="ExDefinitions.RegisterItem(ExItemDef)"/>.</summary>
  public void Contribute(ICoreAPI api) {
    foreach (
      ExItemDef def in MetalFamilyEmitter.Emit(
        AssetCatalogueLoader.GetMany<MetalDef>(api, "config/metals/")
      )
    )
      ExDefinitions.RegisterItem(def);
  }

  private static void CheckCasting(ICoreAPI loaded) {
    foreach (
      string error in SandStationCheck.Run(
        loaded.World.Blocks,
        loaded.ClassRegistry,
        JobRegistry.Shared
      )
    )
      loaded.Logger.Error("[exlib] invalid sand station block {0}", error);
    if (
      FillingSurfaces.Load(CastingWork.Stations.Select(k => k.Surface)) is { } fault
    )
      loaded.Logger.Error("[exlib] invalid surfaces of fillings {0}", fault);
    foreach (
      string error in SandStationCheck.Fillings(
        loaded.World.Blocks,
        loaded.ClassRegistry,
        loaded.World.Collectibles
      )
    )
      loaded.Logger.Error("[exlib] invalid filling {0}", error);
  }

  /// <summary>Fills every family registry that is read from catalogue files or collectible attributes: the metals,
  /// mould fits, stock forms, cutting materials, grade ladders and fuel bed
  /// data. Then resolves the grade ladders against <c>api.World.Collectibles</c>. Adds to what the
  /// registries hold; a world's load empties them first (<see cref="StartPre"/>).</summary>
  /// <returns>Each catalogue's report, not yet logged, and the faults of the resolve. A world that holds only part
  /// of the game's collectibles faults the jobs whose items it lacks.</returns>
  internal static CatalogueLoad LoadCatalogues(ICoreAPI api) {
    CatalogueLoadReport[] reports =
    [
      MetalCatalogueLoader.Load(api),
      MoldFitLoader.Load(api),
      StockFormLoader.Load(api),
      CuttingMaterialLoader.Load(api),
      GradeLadderLoader.Load(api),
      FuelBedRegistry.Load(api.World.Collectibles),
    ];
    return new CatalogueLoad(
      reports,
      GradeLadders.Shared.Resolve(api.World.Collectibles)
    );
  }

  /// <summary>What <see cref="LoadCatalogues"/> found.</summary>
  /// <param name="Reports">One report per catalogue, in load order.</param>
  /// <param name="LadderErrors">One message per grade ladder fault.</param>
  internal sealed record CatalogueLoad(
    IReadOnlyList<CatalogueLoadReport> Reports,
    IReadOnlyList<string> LadderErrors
  );

  /// <summary>Loads the family catalogues (<see cref="LoadCatalogues"/>) and logs their faults, then reads the patterns' fillings (<see cref="FillingShapes"/>) and logs every mold pattern that fails
  /// <see cref="CastingPatterns.Validate"/>. A singleplayer client loads nothing: it reads what its
  /// own server has just loaded in the same process (<see cref="ExWorldState.ResetsOnLoad"/>). A client then checks the fuel bed textures. Either side then gives every grade ladder member its <see cref="CollectibleBehaviorGrade"/> and every molten holder block its burn (<see cref="MoltenHolders.Attach"/>) and vanilla's ingot pile a texture for every family ingot (<see cref="IngotPileTextures.Apply"/>).</summary>
  public void AssetsFinalize(ICoreAPI api) {
    if (ExWorldState.ResetsOnLoad(api)) {
      CatalogueLoad load = LoadCatalogues(api);
      foreach (CatalogueLoadReport report in load.Reports)
        report.Log(api.Logger);
      foreach (string error in load.LadderErrors)
        api.Logger.Error("[exlib] invalid grade ladder - {0}", error);
      FillingShapes.Open(api);
      JobRegistry casting = CastingWork.ReadJobs(api);
      FillingShapes.Load(api, casting);
      foreach (string error in CastingPatterns.Validate(api.World.Collectibles))
        api.Logger.Error("[exlib] invalid mold pattern - {0}", error);
    }
    // A singleplayer client checks what its server has just loaded.
    if (api.Side == EnumAppSide.Client)
      FuelBedRegistry.CheckTextures(api.Assets).Log(api.Logger);
    CollectibleBehaviorGrade.Attach(api);
    MoltenHolders.Attach(api);
    IngotPileTextures.Apply(
      api.World.GetBlock(new AssetLocation("game:ingotpile")),
      AssetCatalogueLoader.GetMany<MetalDef>(api, "config/metals/")
    );
  }
}
