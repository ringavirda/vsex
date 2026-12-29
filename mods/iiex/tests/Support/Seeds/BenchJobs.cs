using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shipped job files of the stroke benches.</summary>
internal static class BenchJobs {
  private static readonly string[] Machines =
  [
    "shear",
    BenchDieItemDefinitions.NailMachine,
    BenchDieItemDefinitions.RivetMachine,
    BenchDieItemDefinitions.BoltCutterMachine,
  ];

  /// <summary>A registry of its own holding the shear and the three benches, in load order; fails on any
  /// refusal.</summary>
  internal static JobRegistry Shipped() => Load(new JobRegistry(), Machines);

  /// <summary>Files into <paramref name="registry"/> the shipped job files of <paramref name="machines"/>, named as
  /// their files are; fails on any refusal.</summary>
  internal static JobRegistry Load(
    JobRegistry registry,
    IEnumerable<string> machines
  ) {
    string[] named = [.. machines];
    string config = Path.Combine(RepoPaths.Assets("iiex"), "config");
    (string, string)[] Read(IEnumerable<string> files) =>
      [
        .. files
          .Select(f =>
            (
              "iiex:config/"
                + Path.GetRelativePath(config, f).Replace('\\', '/'),
              File.ReadAllText(f)
            )
          )
          .OrderBy(
            f => f.Item1[..^".json".Length],
            System.StringComparer.Ordinal
          ),
      ];
    registry.DefineSchema(new StrokesWork());
    Assert.Empty(
      JobLoader.Load(
        Read(
          named.Select(m => Path.Combine(config, "jobmachines", m + ".json"))
        ),
        Read(
          named.SelectMany(m =>
            Directory.GetFiles(Path.Combine(config, "jobs", m), "*.json")
          )
        ),
        out int accepted,
        registry
      )
    );
    Assert.True(accepted > 0);
    return registry;
  }

  private static readonly Lock Seeding = new();

  // Every machine whose jobs are strokes, craft steps or padwork, its craft sequences filed apart from the shared ones.
  private static readonly Lazy<JobRegistry> Catalogue = new(() => {
    var registry = new JobRegistry();
    registry.ReplaceSchema(new CraftStepsWork(new CraftSequenceRegistry()));
    registry.DefineSchema(new PadworkSchema());
    return Load(
      registry,
      Directory
        .GetDirectories(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "jobs")
        )
        .Select(d => Path.GetFileName(d)!)
        .Where(m => Worked.Contains(WorkOf(m)))
        .Order(StringComparer.Ordinal)
    );
  });

  private static readonly string?[] Worked =
  [
    StrokesWork.SchemaId,
    CraftStepsWork.SchemaId,
    PadworkSchema.SchemaId,
  ];

  /// <summary>The <c>work</c> schema the shipped file of <paramref name="machine"/> names.</summary>
  internal static string? WorkOf(string machine) =>
    (string?)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "config",
            "jobmachines",
            machine + ".json"
          )
        )
      )["work"];

  /// <summary>Adds every shipped machine whose jobs are strokes, craft steps or padwork, and each of its jobs, that
  /// <see cref="JobRegistry.Shared"/> does not hold yet. Safe from several threads; changes nothing once all are held.</summary>
  internal static void SeedShared() {
    lock (Seeding) {
      JobRegistry shared = JobRegistry.Shared;
      if (shared.Schema(StrokesWork.SchemaId) == null)
        shared.ReplaceSchema(new StrokesWork());
      if (shared.Schema(PadworkSchema.SchemaId) == null)
        shared.ReplaceSchema(new PadworkSchema());
      FileInto(shared, Catalogue.Value);
    }
  }

  /// <summary>Adds each machine and job of <paramref name="catalogue"/> that <paramref name="registry"/> does not hold
  /// yet; fails on any refusal. Not safe from several threads.</summary>
  internal static void FileInto(JobRegistry registry, JobRegistry catalogue) {
    foreach (JobMachine machine in catalogue.Machines)
      if (registry.Machine(machine.Key) == null)
        Assert.Null(registry.DefineMachine(machine));
    Job[] missing = [.. catalogue.Jobs.Where(j => registry.Find(j.Id) == null)];
    if (missing.Length > 0)
      Assert.Empty(registry.Contribute(missing));
  }

  private static readonly ConditionalWeakTable<TestWorld, JobRegistry> Worlds =
    new();

  /// <summary>The registry of <paramref name="world"/>: <see cref="Shipped"/>, plus the jobs
  /// <see cref="Add"/> gave it.</summary>
  internal static JobRegistry Of(TestWorld world) =>
    Worlds.GetValue(world, _ => Shipped());

  /// <summary>A fastener bench, not yet placed, that reads its jobs from <see cref="Of"/>.</summary>
  internal static T Bind<T>(TestWorld world, T bench)
    where T : BlockEntityFastenerBench {
    ReflectionHelpers.SetProperty(bench, "Jobs", Of(world));
    return bench;
  }

  /// <summary>Adds a fixture job of a bench to <paramref name="registry"/>, its tool the item code
  /// <paramref name="die"/>; its help line is the one the machine's first job has.</summary>
  internal static void Add(
    JobRegistry registry,
    string die,
    string machine,
    string input,
    string output,
    int count = 1,
    float minTorque = 0f,
    int strokes = 1,
    int inputCount = 1,
    int stocksPerPile = 1,
    object? cut = null
  ) {
    var work = new JObject {
      ["strokes"] = strokes,
      ["stocksPerPile"] = stocksPerPile,
    };
    if (cut != null)
      work["cut"] = JObject.FromObject(cut);
    string key = BenchDieItemDefinitions.JobMachineKey(machine);
    string? help = registry.JobsOf(key).FirstOrDefault()?.Show.Help;
    Assert.Empty(
      registry.Contribute([
        new Job(
          "test:" + $"{machine}/{die}/{input}".Replace(':', '-'),
          key,
          [new JobStack("item", input, inputCount)],
          [new JobStack("item", output, count)],
          [],
          new JobNeeds(die, Torque: minTorque),
          JobShow.None with
          {
            Help = help,
          },
          new JsonObject(work),
          []
        ),
      ])
    );
  }

  /// <summary>The item codes of the tools a bench's jobs name, in job order, a thread die per metal.</summary>
  internal static string[] DieCodes(string machine) =>
    [
      .. Shipped()
        .JobsOf(BenchDieItemDefinitions.JobMachineKey(machine))
        .Select(job => job.Needs.Tool!)
        .Distinct()
        .SelectMany(tool =>
          tool.EndsWith('*')
            ? BenchDieItemDefinitions.ThreadDieDurability.Keys.Select(metal =>
              tool[..^1] + metal
            )
            : [tool]
        ),
    ];
}
