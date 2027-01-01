using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>No registration member of exlib or exlib.industry lets a second mod take or lose a key in
/// silence. The members held to it are those <c>Surface</c> finds by name, and one in neither table here
/// fails; <c>CellRole.Of</c>, <c>ExBlockNames.AddVariantQualifier</c> and <c>ProcessText.Gate</c> fall
/// outside it.</summary>
[Collection("WorldState")]
public class RegistryReplacementLawTests : RegistryLogFixture {
  private const string Warns = "warns through its own code";
  private const string KeepsFirst = "keeps the first and returns a message";
  private const string Adds = "adds beside what is there";
  private const string Scan = "registers through the tables listed here";
  private const string Game = "registers into the game's own tables";
  private const string Saved = "declares one object's saved state";
  private const string Hook = "subscribes to a game event once";
  private const string Query = "reads, and stores nothing";
  private const string Setting = "a player's setting";
  private const string Instance = "sets one block's or one network's own state";

  private static readonly Dictionary<string, string> Named = new() {
    ["BlockNetworkModSystem.Register"] = Warns,
    ["BlockNetworkModSystem.RegisterNetworkType"] = Warns,
    ["BlockNetworkModSystem.ReplaceNetworkType"] = "replaces on purpose",
    ["BlockPipe.RegisterBurst"] = Warns,
    ["BlockPipe.RegisterJoint"] = Warns,
    ["BlockPipe.RegisterThroughput"] = Warns,
    ["ExConfigProfiles.Register"] = Warns,
    ["ExDefinitions.RegisterBlock"] = Warns,
    ["ExDefinitions.RegisterItem"] = Warns,
    ["ExDefinitions.RegisterRecipe"] = Warns,
    ["ExKeyedRegistry.Register"] = Warns,
    ["ExLiquids.Register"] = Warns,
    ["ExPreferences.Register"] = Warns,
    ["ExRccSettings.RegisterBrokenDropsLost"] = Warns,
    ["ExRccSettings.RegisterBrokenDropsRatio"] = Warns,
    ["ExRecipeProfiles.Register"] = Warns,
    ["MetalRegistry.Register"] = Warns,
    ["BayOccupancyRegistry.Contribute"] = KeepsFirst,
    ["CuttingMaterialRegistry.Contribute"] = KeepsFirst,
    ["GradeLadders.Register"] = KeepsFirst,
    ["JobRegistry.Contribute"] = KeepsFirst,
    ["JobRegistry.DefineMachine"] = KeepsFirst,
    ["ProcessRouteRegistry.Contribute"] = KeepsFirst,
    ["StockFormRegistry.Contribute"] = KeepsFirst,
    ["BillSources.RegisterWorkedBlock"] = Adds,
    ["BillSources.RegisterFinishedBlock"] = Adds,
    ["CatalogueContributors.Register"] = Adds,
    ["ExCheckRegistry.RegisterAll"] = Adds,
    ["MaterialRoleRegistry.RegisterContributor"] = Adds,
    ["MoldFitRegistry.Contribute"] = Adds,
    ["ProcessText.RegisterReader"] = Adds,
    ["CommandRegistry.RegisterAll"] = Scan,
    ["IndustryModule.Contribute"] = Scan,
    ["IndustryModule.RegisterNetworkTypes"] = Scan,
    ["PreferenceRegistry.RegisterAll"] = Scan,
    ["EntityRegistry.RegisterAll"] = Game,
    ["ExRecipeRegistry.Register"] = Game,
    ["ExmodCommand.Register"] = Game,
    ["BankCurve.Declare"] = Saved,
    ["ChargeShaft.Declare"] = Saved,
    ["Fire.Declare"] = Saved,
    ["FuelBeds.Declare"] = Saved,
    ["GoneStage.Mark"] = Saved,
    ["HeatBody.Declare"] = Saved,
    ["MoltenStream.Declare"] = Saved,
    ["PersistScan.Declare"] = Saved,
    ["SoakBed.Declare"] = Saved,
    ["TapPort.Declare"] = Saved,
    ["CraftSequenceGate.Register"] = Hook,
    ["MoltenBreakGuard.Register"] = Hook,
    ["BlockMigrationModSystem.DeclaredBlockRemaps"] = Query,
    ["BlockMigrationModSystem.DeclaredRemovals"] = Query,
    ["BlockStructureFiller.ReplaceableBy"] = Query,
    ["ExMeasure.System"] = Setting,
    ["ExSounds.MachineVolume"] = Setting,
    ["BEBehaviorNetworkMember.DeclareConnectors"] = Instance,
    ["ExRightClickConstructable.MarkRefit"] = Instance,
    ["NoSnowCells.Mark"] = Instance,
    ["ExBlockDef.Replaceable"] = "sets a field of one definition",
    ["ExDefinitions.Logger"] = "the log sink, wired at startup",
  };

  private const string SecondMod = "SecondMod";

  /// <summary>One member as this assembly declares it and as <see cref="SecondMod"/> calls it, and
  /// what the warning calls the key.</summary>
  private sealed record Probe(
    string Key,
    Action<int> Own,
    System.Func<(object? Target, MethodInfo Method)> Member,
    System.Func<int, object?[]> Args,
    bool KeepsTheFirst = false
  );

  private static (object?, MethodInfo) Static(Type type, string name) =>
    (null, type.GetMethod(name)!);

  private static (object?, MethodInfo) Setter(Type type, string name) =>
    (null, type.GetProperty(name)!.SetMethod!);

  private static readonly JobRegistry Jobs = new();
  private static readonly CraftSequenceRegistry Crafts = new();

  private static readonly IBillSource[] Sources =
  [
    new SourceA(),
    new SourceB(),
    new SourceC(),
  ];
  private static readonly IBillMelt[] Melts =
  [
    new StubMelt(),
    new StubMelt(),
    new StubMelt(),
  ];
  private static readonly IJobWorkSchema[] Schemas =
  [
    new SchemaA(),
    new SchemaB(),
    new SchemaC(),
  ];
  private static readonly System.Func<AssetLocation?, bool>[] Gates =
  [
    _ => false,
    _ => true,
    c => c != null,
  ];
  private static readonly System.Func<int>[] Counts =
  [
    () => 1,
    () => 2,
    () => 3,
  ];
  private static readonly System.Func<int, int>[] Yields =
  [
    _ => 1,
    _ => 2,
    _ => 3,
  ];
  private static readonly System.Func<float> Burn = () => 1000f;
  private static readonly System.Func<float, string>[] Formatters =
  [
    _ => "a",
    _ => "b",
    _ => "c",
  ];
  private static readonly ProcessText Text = new();
  private static readonly IProcessTextSource[] TextSources =
  [
    new TextA(),
    new TextB(),
    new TextC(),
  ];

  private static CraftToolDefault Tool(int n) => new("t:tool-*", $"a{n}", null);

  private static CraftSequenceSet Set(int n) =>
    new(1, "t:machine", [], Places: [new CraftPlaceDefault("t:set", $"s{n}")]);

  private static AssetLocation At(int n) => new($"t:code{n}");

  private static MaterialRoleDef Role(int n) =>
    new() {
      Role = "lawrole",
      Code = "t:lawitem",
      Value = n,
    };

  private static readonly string[] Order = ["r0", "r1", "r2"];

  private static readonly Dictionary<string, Probe> Probes = new() {
    ["FlowBores.Register"] = new(
      "'law/main'",
      n => FlowBores.Register("law", "main", 0.25, 5 + n, 9, 4, 0.03, "j"),
      () => Static(typeof(FlowBores), nameof(FlowBores.Register)),
      n => ["law", "main", 0.25, 5.0 + n, 9.0, 4, 0.03, "j", 0.0, 0.0]
    ),
    ["JobRegistry.DefineSchema"] = new(
      "'lawschema'",
      n => Jobs.DefineSchema(Schemas[n]),
      () => (Jobs, typeof(JobRegistry).GetMethod("DefineSchema")!),
      n => [Schemas[n]]
    ),
    ["CraftSequenceRegistry.DefineTool"] = new(
      "'t:tool-*'",
      n => Crafts.DefineTool(Tool(n)),
      () => (Crafts, typeof(CraftSequenceRegistry).GetMethod("DefineTool")!),
      n => [Tool(n)]
    ),
    ["CraftSequenceRegistry.DefinePlace"] = new(
      "'t:place'",
      n => Crafts.DefinePlace(new CraftPlaceDefault("t:place", $"s{n}")),
      () => (Crafts, typeof(CraftSequenceRegistry).GetMethod("DefinePlace")!),
      n => [new CraftPlaceDefault("t:place", $"s{n}")]
    ),
    ["CraftSequenceRegistry.Contribute"] = new(
      "'t:set'",
      n => Crafts.Contribute(Set(n)),
      () => (Crafts, typeof(CraftSequenceRegistry).GetMethod("Contribute")!),
      n => [Set(n)]
    ),
    ["BillSources.Register"] = new(
      "'law:reader'",
      n => BillSources.Register("law:reader", Sources[n]),
      () => Static(typeof(BillSources), nameof(BillSources.Register)),
      n => ["law:reader", Sources[n]]
    ),
    ["BillSources.RegisterMelt"] = new(
      "'t:molten'",
      n => BillSources.RegisterMelt("t:molten", Melts[n]),
      () => Static(typeof(BillSources), nameof(BillSources.RegisterMelt)),
      n => ["t:molten", Melts[n]]
    ),
    ["BillSources.RegisterStation"] = new(
      "'lawstation'",
      n => BillSources.RegisterStation("lawstation", $"t:block{n}"),
      () => Static(typeof(BillSources), nameof(BillSources.RegisterStation)),
      n => ["lawstation", $"t:block{n}"]
    ),
    ["BillSources.RegisterName"] = new(
      "'t:named'",
      n => BillSources.RegisterName("t:named", $"t:name{n}"),
      () => Static(typeof(BillSources), nameof(BillSources.RegisterName)),
      n => ["t:named", $"t:name{n}"]
    ),
    ["BillSources.RegisterFittings"] = new(
      "'t:fitted'",
      n =>
        BillSources.RegisterFittings("t:fitted", [new BillInput("t:a", n + 1)]),
      () => Static(typeof(BillSources), nameof(BillSources.RegisterFittings)),
      n => ["t:fitted", new[] { new BillInput("t:a", n + 1) }]
    ),
    ["BillSources.RegisterFrame"] = new(
      "'t:framed'",
      n => BillSources.RegisterFrame("t:framed", $"t:frame{n}"),
      () => Static(typeof(BillSources), nameof(BillSources.RegisterFrame)),
      n => ["t:framed", $"t:frame{n}"]
    ),
    ["ExReleases.Declare"] = new(
      "'lawdomain'",
      n => ExReleases.Declare("lawdomain", Order[n], Order),
      () => Static(typeof(ExReleases), nameof(ExReleases.Declare)),
      n => ["lawdomain", Order[n], Order]
    ),
    ["ExReleases.MarkPages"] = new(
      "'lawdomain/r1'",
      n => ExReleases.MarkPages("lawdomain", "r1", [$"p{n}"]),
      () => Static(typeof(ExReleases), nameof(ExReleases.MarkPages)),
      n => ["lawdomain", "r1", new[] { $"p{n}" }]
    ),
    ["ExReleases.MarkAssets"] = new(
      "'lawdomain/r2'",
      n => ExReleases.MarkAssets("lawdomain", "r2", $"p{n}.json"),
      () => Static(typeof(ExReleases), nameof(ExReleases.MarkAssets)),
      n => ["lawdomain", "r2", new[] { $"p{n}.json" }]
    ),
    ["ExMoldGate.RegisterIsDisabled"] = new(
      "'IsDisabled'",
      n => ExMoldGate.RegisterIsDisabled(Gates[n]),
      () => Static(typeof(ExMoldGate), nameof(ExMoldGate.RegisterIsDisabled)),
      n => [Gates[n]]
    ),
    ["MetalRegistry.DefaultRecoveryFallback"] = new(
      "'DefaultRecoveryFallback'",
      n => MetalRegistry.DefaultRecoveryFallback = At(n),
      () =>
        Setter(
          typeof(MetalRegistry),
          nameof(MetalRegistry.DefaultRecoveryFallback)
        ),
      n => [At(n)]
    ),
    ["MetalRegistry.SetRecoveryCount"] = new(
      "'t:lawmolten'",
      n => MetalRegistry.SetRecoveryCount("t:lawmolten", Yields[n]),
      () =>
        Static(typeof(MetalRegistry), nameof(MetalRegistry.SetRecoveryCount)),
      n => ["t:lawmolten", Yields[n]]
    ),
    ["StructureFillers.FillerCode"] = new(
      "'FillerCode'",
      n => StructureFillers.FillerCode = At(n),
      () =>
        Setter(typeof(StructureFillers), nameof(StructureFillers.FillerCode)),
      n => [At(n)]
    ),
    ["BEBehaviorFuelBed.SetDefaults"] = new(
      "'SetDefaults'",
      n => BEBehaviorFuelBed.SetDefaults(Counts[n], Counts[0], Burn),
      () =>
        Static(
          typeof(BEBehaviorFuelBed),
          nameof(BEBehaviorFuelBed.SetDefaults)
        ),
      n => [Counts[n], Counts[0], Burn]
    ),
    ["MoltenMetal.TemperatureFormatter"] = new(
      "'TemperatureFormatter'",
      n => MoltenMetal.TemperatureFormatter = Formatters[n],
      () =>
        Setter(typeof(MoltenMetal), nameof(MoltenMetal.TemperatureFormatter)),
      n => [Formatters[n]]
    ),
    ["ProcessText.Register"] = new(
      "'lawtext'",
      n => Text.Register(TextSources[n]),
      () => (Text, typeof(ProcessText).GetMethod("Register")!),
      n => [TextSources[n]],
      KeepsTheFirst: true
    ),
    ["MaterialRoleRegistry.Register"] = new(
      "'lawrole/t:lawitem'",
      n => MaterialRoleRegistry.Register(Role(n)),
      () =>
        Static(
          typeof(MaterialRoleRegistry),
          nameof(MaterialRoleRegistry.Register)
        ),
      n => [Role(n)],
      KeepsTheFirst: true
    ),
  };

  public static TheoryData<string> Members => [.. Probes.Keys];

  private static void Reset() {
    FlowBores.Clear();
    BillSources.ResetForWorld();
    ExMoldGate.ResetForWorld();
    MetalRegistry.ResetForWorld();
    StructureFillers.ResetFillerCode();
    BEBehaviorFuelBed.ResetForWorld();
    MaterialRoleRegistry.ResetForWorld();
    Crafts.Clear();
    MoltenMetal.ResetForWorld();
    Text.Clear();
  }

  [Theory]
  [MemberData(nameof(Members))]
  public void A_second_mod_is_named_once_and_only_when_it_changes_the_value(
    string member
  ) {
    Probe probe = Probes[member];
    (object? target, MethodInfo method) = probe.Member();
    Action<object?, object?[]> second = SecondAssembly.Calls(SecondMod, method);
    void Elsewhere(int n) => second(target, probe.Args(n));
    Reset();
    try {
      Log.Expect(EnumLogType.Warning, "");
      probe.Own(0);
      probe.Own(1);
      Elsewhere(probe.KeepsTheFirst ? 0 : 1);
      Assert.Empty(Log.Warnings);

      Elsewhere(2);

      string warning = Assert.Single(Log.Warnings);
      Assert.Contains(probe.Key, warning);
      Assert.Contains(
        "registered by "
          + RegistryOwners.NameOf(typeof(RegistryReplacementLawTests).Assembly),
        warning
      );
      Assert.Contains(SecondMod, warning);
      Assert.Contains(
        probe.KeepsTheFirst ? "stands" : "is replaced by",
        warning
      );

      probe.Own(0);
      Elsewhere(2);

      Assert.Single(Log.Warnings);
    } finally {
      Reset();
    }
  }

  [Fact]
  public void Every_registration_member_is_probed_or_named() {
    string[] members = [.. Surface().Order(StringComparer.Ordinal)];
    string[] listed =
    [
      .. Probes.Keys.Concat(Named.Keys).Order(StringComparer.Ordinal),
    ];

    Assert.True(
      members.SequenceEqual(listed),
      "Unlisted: "
        + string.Join(", ", members.Except(listed))
        + "\nGone: "
        + string.Join(", ", listed.Except(members))
    );
  }

  private static IEnumerable<string> Surface() {
    Regex verb = new("^(Register|Define|Declare|Contribute|Replace|Mark)");
    Regex slot = new("^(Add|Set)");
    var found = new HashSet<string>();
    foreach (
      Type type in new[]
      {
        typeof(ExWorldState),
        typeof(IndustryModule),
      }.SelectMany(t => t.Assembly.GetExportedTypes())
    ) {
      if (typeof(IExSubCommand).IsAssignableFrom(type) || type.IsInterface)
        continue;
      const BindingFlags Declared =
        BindingFlags.Public
        | BindingFlags.Instance
        | BindingFlags.Static
        | BindingFlags.DeclaredOnly;
      string name = type.Name.Split('`')[0];
      foreach (MethodInfo m in type.GetMethods(Declared)) {
        bool storesDelegate = m.GetParameters()
          .Any(p => typeof(Delegate).IsAssignableFrom(p.ParameterType));
        if (
          !m.IsSpecialName
          && (
            verb.IsMatch(m.Name)
            || m.IsStatic && slot.IsMatch(m.Name) && storesDelegate
          )
        )
          found.Add($"{name}.{m.Name}");
      }
      foreach (PropertyInfo p in type.GetProperties(Declared))
        if (p.SetMethod is { IsPublic: true, IsStatic: true })
          found.Add($"{name}.{p.Name}");
    }
    return found;
  }

  private abstract class StubSource : IBillSource {
    public IEnumerable<BillEdge> Edges(IWorldAccessor world) => [];
  }

  private abstract class StubSchema : IJobWorkSchema {
    public string Id => "lawschema";
    public IReadOnlyList<string> Reads => [];

    public int Steps(Job job) => 0;

    public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }

    public bool Check(
      Job job,
      JobMachine machine,
      out string? field,
      out string? error
    ) {
      (field, error) = (null, null);
      return true;
    }
  }

  private sealed class StubMelt : IBillMelt {
    BillMeltResult IBillMelt.Melt(
      IWorldAccessor world,
      string moltenCode,
      double units,
      IReadOnlyList<double> pours
    ) => new([], []);
  }

  private abstract class StubText : IProcessTextSource {
    public string Id => "lawtext";

    public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) => [];
  }

  private sealed class TextA : StubText;

  private sealed class TextB : StubText;

  private sealed class TextC : StubText;

  private sealed class SourceA : StubSource;

  private sealed class SourceB : StubSource;

  private sealed class SourceC : StubSource;

  private sealed class SchemaA : StubSchema;

  private sealed class SchemaB : StubSchema;

  private sealed class SchemaC : StubSchema;
}
