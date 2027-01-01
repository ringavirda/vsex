using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's tests under <see cref="HarnessUse"/>: no structure forced complete by
/// reflection, no block double with half its behaviours, no test class with a helper constrained on
/// a game type, no guard naming a check it never calls, no guard asserting nothing about its corpus,
/// no substitute logger the log rule cannot read.</summary>
[GuardOf(typeof(HarnessUse), nameof(HarnessUse.CompletionWrites))]
[GuardOf(typeof(HarnessUse), nameof(HarnessUse.HalfBehaviours))]
[GuardOf(typeof(HarnessUse), nameof(HarnessUse.GameConstrainedGenerics))]
[GuardOf(typeof(HarnessUse), nameof(HarnessUse.UncalledGuards))]
[GuardOf(typeof(HarnessUse), nameof(HarnessUse.Unpremised))]
[GuardOf(typeof(HarnessUse), nameof(HarnessUse.SubstituteLoggers))]
[GuardOf(typeof(HarnessUse), nameof(HarnessUse.UncalledPlants))]
public class HarnessUseGuards {
  /// <summary>Guard file, and why it calls no <see cref="Premise"/>.</summary>
  private static readonly Dictionary<string, string> PremiseAllowed = new(
    StringComparer.Ordinal
  ) {
    ["BoilerFuelTextureGuards.cs"] =
      "reads one named shape file; a missing file throws",
    ["CastingBedFootprintGuards.cs"] =
      "reads one named machine's shape and definition per facing",
    ["CastingCellFootprintGuards.cs"] =
      "reads one named machine's shape and definition per facing",
    ["ExlibDependencyTests.cs"] =
      "reads one named props file and fails when its row is missing",
    ["MirroredShapeGuards.cs"] =
      "MirrorLaw throws on a shape or layout with nothing to compare",
    ["MoltenInvariantTests.cs"] =
      "drives generated canal runs; it reads no corpus",
    ["NetworkBootOrderTests.cs"] =
      "compares two named systems; it reads no corpus",
    ["PipeInvariantTests.cs"] =
      "drives generated pipe runs; it reads no corpus",
    ["ProjectionReasonGuards.cs"] =
      "drives four named machines over an occupied cell; it reads no corpus",
    ["TreeKeyStateTests.cs"] = "names each key it asserts; it reads no corpus",
    ["TurnedFootprintTests.cs"] =
      "loads one named block class a row; it reads no corpus",
    ["UnprovenGuardTests.cs"] =
      "PlantedDefects.Unproven throws on a folder with no guard",
  };

  /// <summary>Test file, and why it may hand code a substitute logger.</summary>
  private static readonly Dictionary<string, string> LoggerAllowed = new(
    StringComparer.Ordinal
  );

  /// <summary>Test file, and why it may write <c>StructureComplete</c> by reflection.</summary>
  private static readonly Dictionary<string, string> CompletionAllowed = new(
    StringComparer.Ordinal
  ) {
    ["CokeOvenLidGateTests.cs"] =
      "the outline gesture reads the flag alone; the oven around it stands whole",
    ["ColdBlastHearthTests.cs"] =
      "the tap-cell readouts are read on a hearth stood at a stage count, with no furnace around it to complete",
    ["FurnaceHudDistributionTests.cs"] =
      "reads the HUD split off a bare core that has no footprint to complete",
    ["MultiblockProjectionTests.cs"] =
      "the projection resolver reads the flag alone; each case sets the value it tests",
  };

  /// <summary>Test file, and the generic helper constrained on a game type it still holds.</summary>
  private static readonly Dictionary<string, string> GenericsKnown = new(
    StringComparer.Ordinal
  ) {
    ["DesignTableDialogTests.cs"] =
      "Table<T> on BlockEntityDesignTable, for the table and its spy subclass",
    ["FurnaceHudDistributionTests.cs"] =
      "Furnace<T> on BlockEntityFurnaceCore, for the cold furnace and the cupola",
  };

  // Fails when a test outside the allowlist forces completion by reflection.
  [Fact]
  public void No_test_forces_a_structure_complete_outside_the_allowlist() {
    List<string> unlisted = HarnessUse
      .CompletionWrites(Sources())
      .Where(o => !CompletionAllowed.ContainsKey(FileOf(o)))
      .ToList();

    Assert.True(unlisted.Count == 0, string.Join("\n", unlisted));
  }

  // Fails when an allowlisted file stops forcing completion and stays listed.
  [Fact]
  public void Every_completion_allowlist_entry_still_forces_it() {
    var files = HarnessUse
      .CompletionWrites(Sources())
      .Select(FileOf)
      .ToHashSet(StringComparer.Ordinal);

    List<string> stale = CompletionAllowed
      .Keys.Where(f => !files.Contains(f))
      .ToList();
    Assert.True(stale.Count == 0, string.Join("\n", stale));
  }

  // Fails when a block double such as BlowInRig's lit torch gets BlockBehaviors without
  // CollectibleBehaviors.
  [Fact]
  public void Block_doubles_fill_both_behaviour_arrays() {
    IReadOnlyList<string> files = Premise.NotEmpty(Sources(), "test sources");

    Assert.Contains(
      files,
      f => File.ReadAllText(f).Contains(".BlockBehaviors = ")
    );
    IReadOnlyList<string> offenders = HarnessUse.HalfBehaviours(files);
    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  // Fails when a test class outside the known list gains a helper like Make<T>() where
  // T : BlockEntity, new(), or a listed file loses its helper and stays listed.
  [Fact]
  public void Game_constrained_generics_are_only_the_known_ones() {
    var files = HarnessUse
      .GameConstrainedGenerics(Sources(), typeof(HarnessUseGuards).Assembly)
      .ToList();

    List<string> unlisted = files
      .Where(o => !GenericsKnown.ContainsKey(FileOf(o)))
      .ToList();
    List<string> stale = GenericsKnown
      .Keys.Where(f => !files.Any(o => FileOf(o) == f))
      .ToList();
    Assert.True(unlisted.Count == 0, string.Join("\n", unlisted));
    Assert.True(
      stale.Count == 0,
      "known findings that no longer fail:\n" + string.Join("\n", stale)
    );
  }

  // Fails when a guard in a rule folder reads a corpus with no Premise and is not allowed.
  [Fact]
  public void Guards_assert_their_corpus() {
    FindingLists.Assert(
      HarnessUse.Unpremised(RuleFiles()),
      PremiseAllowed,
      new Dictionary<string, string>(),
      f => f.Split(':')[0]
    );
  }

  // Fails when a guard in a rule folder names a check in [GuardOf] and never calls it.
  [Fact]
  public void Guards_call_the_checks_they_name() {
    IReadOnlyList<string> files = RuleFiles();

    Assert.Contains(files, f => File.ReadAllText(f).Contains("[GuardOf("));
    IReadOnlyList<string> offenders = HarnessUse.UncalledGuards(files);
    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  // Fails when a test hands code a substitute ILogger instead of a RecordingLogger.
  [Fact]
  public void Tests_log_where_the_log_rule_reads() {
    FindingLists.Assert(
      HarnessUse.SubstituteLoggers(Premise.NotEmpty(Sources(), "test sources")),
      LoggerAllowed,
      new Dictionary<string, string>(),
      f => f.Split(':')[0]
    );
  }

  // Fails when a test marked [PlantedDefect] never reaches the member it claims to prove.
  [Fact]
  public void Planted_tests_reach_their_member() {
    IReadOnlyList<string> offenders = HarnessUse.UncalledPlants(
      Premise.NotEmpty(Sources(), "test sources")
    );

    Assert.True(offenders.Count == 0, string.Join("\n", offenders));
  }

  /// <summary>The folders of <c>tests/Rules</c> whose files are guards, but for
  /// <see cref="NotGuards"/>.</summary>
  internal static IReadOnlyList<string> RuleFolders { get; } =
  [
    .. new[]
    {
      "Code",
      "Laws",
      "Motion",
      "Placement",
      "Shapes",
      "Textures",
      "Recipes",
      "Stages",
      "Texts",
    }.Select(f => Path.Combine(RepoPaths.Mod("iiex"), "tests", "Rules", f)),
  ];

  /// <summary>Files of <see cref="RuleFolders"/> that prove no check of their own and are read as
  /// plain tests.</summary>
  internal static readonly HashSet<string> NotGuards = new(
    StringComparer.Ordinal
  )
  {
    "AlphaMachinePageTests.cs",
    "BenchBillTests.cs",
    "BlowerWordingTests.cs",
    "CheapLevelBillTests.cs",
    "ConstructionToolWalkTests.cs",
    "CostedGridRecipeTests.cs",
    "CrushingPatchTests.cs",
    "DiagramBuiltSightGuards.cs",
    "DiagramLangTests.cs",
    "DiagramRecipeTests.cs",
    "FitterKitWalkTests.cs",
    "ForeignLangFolderGuards.cs",
    "ForgedPartBillGuards.cs",
    "HandDrillWalkTests.cs",
    "HandbookComposeGuards.cs",
    "HandbookParityTests.cs",
    "HandbookSearchTests.cs",
    "HandbookSectionGuards.cs",
    "IiexChecksTests.cs",
    "LangKeyResolutionTests.cs",
    "LangParityTests.cs",
    "MaterialWordTests.cs",
    "MetalNamesTests.cs",
    "OreNameLangTests.cs",
    "OtherModFettleTests.cs",
    "PileWalkTests.cs",
    "PlainBearingWalkTests.cs",
    "ProcessTextLangTests.cs",
    "RouteTimeTests.cs",
    "SetRecipeTests.cs",
    "SmithingPlanSupportTests.cs",
    "StageBillGuards.cs",
    "StageHotbarGuards.cs",
    "StatusLineWidthTests.cs",
    "SteelToolRecipeTests.cs",
    "StructureStandingTableTests.cs",
    "VanillaPatchTests.cs",
    "ViceWalkTests.cs",
    "WorldConfigLangTests.cs",
  };

  private static IReadOnlyList<string> RuleFiles() =>
    [
      .. RuleFolders
        .SelectMany(folder => Directory.GetFiles(folder, "*.cs"))
        .Where(f => !NotGuards.Contains(Path.GetFileName(f))),
    ];

  private static string FileOf(string offender) => offender.Split(':')[0];

  private static string[] Sources() =>
    Directory
      .EnumerateFiles(
        Path.Combine(RepoPaths.Mod("iiex"), "tests"),
        "*.cs",
        SearchOption.AllDirectories
      )
      .Where(f =>
        !f.Contains("/bin/", StringComparison.Ordinal)
        && !f.Contains("/obj/", StringComparison.Ordinal)
      )
      .ToArray();
}
