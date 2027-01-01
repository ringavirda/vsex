using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib;
using ExpandedLib.Industry;
using ExpandedLib.Testing;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's sources under <see cref="SourceLaws"/>: exchange, rotor, facing, search,
/// tunables, container dialogs and particles; each hit is printed against the allowed and known
/// lists.</summary>
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.StaleOnExchange))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UndrivenRotor))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.LetterFacing))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UnguardedSearch))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.CachedTunables))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.DisplayOnlyTunables))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UnreadTunables))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.ContainerDialogPackets))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.InlineParticles))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.AbsolutePositions))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.SharedPathEdits))]
[GuardOf(typeof(SourceLaws), nameof(SourceLaws.UnaskedBreaks))]
public class SourceLawGuards(ITestOutputHelper output) {
  private static readonly Assembly[] OwnConfig = [typeof(IiexConfig).Assembly];

  private static readonly Assembly[] Configs =
  [
    typeof(ExlibConfig).Assembly,
    typeof(IndustryConfig).Assembly,
    typeof(IiexConfig).Assembly,
  ];

  private const string Megastructure =
    "its block is a filled megastructure; no wrench turn, network re-walk or engine reorient "
    + "exchanges it";

  private const string PlainBlock =
    "its block is neither a network node nor an engine sub-machine; nothing exchanges it";

  /// <summary>File and type, and why the type never sees an exchange.</summary>
  private static readonly Dictionary<string, string> AllowedExchanges = new() {
    ["BlockEntityBeddingFloor.cs: BlockEntityBeddingFloor"] = Megastructure,
    ["BlockEntityBoiler.Client.cs: BlockEntityBoiler"] = Megastructure,
    ["BlockEntityEngine.cs: BlockEntityEngine"] = Megastructure,
    ["BlockEntitySandCastingBed.cs: BlockEntitySandCastingBed"] = Megastructure,
    ["BlockEntitySandCastingLongFlask.cs: BlockEntitySandCastingLongFlask"] =
      Megastructure,
    ["BlockEntityFlywheel.cs: BlockEntityFlywheel"] = Megastructure,
    ["BlockEntityBreastWheel.cs: BlockEntityBreastWheel"] = Megastructure,
    ["BlockEntityCastMold.cs: BlockEntityCastMold"] = PlainBlock,
    ["BlockEntityManualFluidPump.cs: BlockEntityManualFluidPump"] = PlainBlock,
    ["BlockEntityShankLadle.cs: BlockEntityShankLadle"] = PlainBlock,
    ["BlockEntityMoltenPuddle.cs: BlockEntityMoltenPuddle"] = PlainBlock,
    ["BlockEntitySandCastingCell.cs: BlockEntitySandCastingCell"] = PlainBlock,
    ["BlockEntityMoltenCanal.cs: BlockEntityMoltenCanal._baseMesh"] =
      "OnTesselation reassigns it on every call from ExMeshCache, keyed by the block it draws",
  };

  /// <summary>File and type, and what a wrench turn leaves behind.</summary>
  private static readonly Dictionary<string, string> KnownExchanges = new();

  /// <summary>File and type, and why its clip runs at its own speed beside a network.</summary>
  private static readonly Dictionary<string, string> AllowedRotors = new() {
    ["BlockEntityEngine.cs: BlockEntityEngine"] =
      "the engine is the source: its run clip takes its speed from the steam power it burns",
    ["MillPose.cs: MillPose"] =
      "the gap clips pose the roll gap by rung; the clip that turns the rolls is framed by CycleFrame from the run angle",
    ["BlockEntityTwinTubMPBlower.cs: BlockEntityTwinTubMPBlower"] =
      "the permanent idle clip keeps the animator drawing the shape, which the block draws no mesh of its own for",
  };

  /// <summary>File and type, and the part that drifts.</summary>
  private static readonly Dictionary<string, string> KnownRotors = new();

  private const string ParkedCapacity =
    "the capacity of the parked content, set from it when it is parked and saved with it; read "
    + "only while something is parked";

  /// <summary>File and member, and why the copy never goes stale.</summary>
  private static readonly Dictionary<string, string> AllowedTunables = new() {
    ["BlockEntityShankLadle.cs: BlockEntityShankLadle.MaxUnitAmount"] =
      "Initialize replaces it with the BlockShankLadle's maxUnits attribute; the copy stands "
      + "only on a block of another class",
    ["BlockEntityMoltenCanalTap.cs: BlockEntityMoltenCanalTap.LadleMaxUnits"] =
      ParkedCapacity,
    ["BlockEntityMoltenCanalTap.cs: BlockEntityMoltenCanalTap.MoldMaxUnits"] =
      ParkedCapacity,
    ["BlockEntityMoltenCanalTap.cs: BlockEntityMoltenCanalTap.SpillYield"] =
      "the yield of the floor the tap stands on, set from it when the spill lands and saved with it",
    ["BlockEntityMoltenPuddle.cs: BlockEntityMoltenPuddle.Yield"] =
      "the yield of the floor the puddle landed on, set from it when the spill lands and saved "
      + "with it",
    [
      "BlockEntityFurnaceCore.cs: BlockEntityFurnaceCore._starvationSupplyFrac"
    ] =
      "OnProductionTick re-runs CacheAttributes at its top, so the copy is at most one tick old",
    ["BlockEntityPipeSegment.cs: BlockEntityPipeSegment._flow"] =
      "the network a segment joined, pinned at placement and saved with it; a later edit of "
      + "FlowPipes changes only segments placed after it",
  };

  /// <summary>File and member, and which edit never reaches it.</summary>
  private static readonly Dictionary<string, string> KnownTunables = new() {
    [
      "IronIndustryExpandedModSystem.cs: "
        + "IronIndustryExpandedModSystem.MetalRegistry.DefaultRecoveryFallback"
    ] =
      "Start copies MetalRecoveryFallback into MetalRegistry.DefaultRecoveryFallback once, so an "
      + "edit reaches the registry only after a restart",
  };

  /// <summary>File and value, and the setting that changes nothing because no source reads
  /// it.</summary>
  private static readonly Dictionary<string, string> KnownUnread = new() {
    ["IiexConfig.cs: IiexValues.SteamEngineEfficiency"] =
      "the output pressure fraction of the retired sub-machines; the beam Watt's refits take it back",
    ["IiexConfig.cs: IiexValues.MpRatedSpeed"] =
      "the rated speed of the retired MP generator; the beam Watt's generator refit takes it back",
    ["IiexConfig.cs: IiexValues.MpLoadPerEnginePower"] =
      "the load per engine power of the retired MP generator; the beam Watt's generator refit takes it back",
    ["IiexConfig.cs: IiexValues.PumpWaterPerSecond"] =
      "the water per mechanical power of the retired fluid pump; the beam Watt's pump refit takes it back",
  };

  /// <summary>File and type, and why its effect is not one of ExParticles'.</summary>
  private static readonly Dictionary<string, string> AllowedParticles = new();

  [Fact]
  public void A_block_entity_that_builds_for_its_facing_rebuilds_on_exchange() =>
    Assert(SourceLaws.StaleOnExchange, AllowedExchanges, KnownExchanges);

  [Fact]
  public void A_part_beside_a_mechanical_network_takes_its_frame_from_the_angle() =>
    Assert(SourceLaws.UndrivenRotor, AllowedRotors, KnownRotors);

  [Fact]
  public void A_facing_parsed_from_a_side_state_falls_back_to_its_first_letter() =>
    Assert(SourceLaws.LetterFacing, new(), new());

  [Fact]
  public void A_block_search_is_checked_before_it_is_read() =>
    Assert(SourceLaws.UnguardedSearch, new(), new());

  [Fact]
  public void A_live_tunable_is_read_where_it_is_used() =>
    Assert(
      f => SourceLaws.CachedTunables(f, Configs),
      AllowedTunables,
      KnownTunables
    );

  [Fact]
  public void A_tunable_is_read_by_more_than_its_text() =>
    Assert(f => SourceLaws.DisplayOnlyTunables(f, OwnConfig), new(), new());

  [Fact]
  public void Every_tunable_is_read() =>
    Assert(f => SourceLaws.UnreadTunables(f, OwnConfig), new(), KnownUnread);

  [Fact]
  public void A_container_that_opens_a_dialog_handles_its_packets() =>
    Assert(SourceLaws.ContainerDialogPackets, new(), new());

  [Fact]
  public void Particles_come_from_ExParticles() =>
    Assert(SourceLaws.InlineParticles, AllowedParticles, new());

  [Fact]
  public void A_path_edit_is_made_on_a_fresh_location() =>
    Assert(SourceLaws.SharedPathEdits, new(), new());

  [Fact]
  public void A_block_gives_nothing_up_before_its_break_is_asked_about() =>
    Assert(SourceLaws.UnaskedBreaks, new(), new());

  [Fact]
  public void A_saved_position_goes_through_SavedOffset() =>
    Assert(
      SourceLaws.AbsolutePositions,
      new() {
        ["BlockEntityCalciningKiln.cs: BlockEntityCalciningKiln.DeclareState"] =
          "the kiln is withheld from the release",
      },
      new()
    );

  private void Assert(
    Func<IEnumerable<string>, IReadOnlyList<string>> law,
    Dictionary<string, string> allowed,
    Dictionary<string, string> known
  ) {
    IReadOnlyList<string> files = Premise.NotEmpty(Sources(), "iiex sources");
    IReadOnlyList<string> findings = law(files);
    output.WriteLine($"{files.Count} files, {findings.Count} hits");
    foreach (string finding in findings) {
      string key = SourceLaws.Key(finding);
      output.WriteLine(
        allowed.TryGetValue(key, out string? reason)
          ? $"allowed: {finding} ({reason})"
        : known.TryGetValue(key, out string? defect)
          ? $"known: {finding} ({defect})"
        : $"unlisted: {finding}"
      );
    }
    FindingLists.Assert(findings, allowed, known, SourceLaws.Key);
  }

  private static string[] Sources() =>
    Directory
      .EnumerateFiles(
        RepoPaths.Src("iiex"),
        "*.cs",
        SearchOption.AllDirectories
      )
      .Where(f =>
        !f.Contains("/bin/", StringComparison.Ordinal)
        && !f.Contains("/obj/", StringComparison.Ordinal)
      )
      .ToArray();
}
