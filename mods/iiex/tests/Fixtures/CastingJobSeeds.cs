using System;
using System.IO;
using System.Linq;
using System.Threading;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Seeds <see cref="JobRegistry.Shared"/> with iiex's shipped casting machines and jobs, from which a
/// pattern's specs are read. Called from the test assembly's module initializer and again after anything that empties
/// the registry.</summary>
internal static class CastingJobSeeds {
  private static readonly Lock Seeding = new();

  private static readonly Lazy<JobRegistry> Catalogue = new(() => {
    var registry = new JobRegistry();
    registry.DefineSchema(new CastingWork());
    string[] machines =
    [
      .. Directory
        .GetDirectories(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "jobs")
        )
        .Select(d => Path.GetFileName(d)!)
        .Where(m => BenchJobs.WorkOf(m) == CastingWork.SchemaId)
        .Order(StringComparer.Ordinal),
    ];
    MetalDef[] held = RegisterMetals(machines);
    BenchJobs.Load(registry, machines);
    Restore(held);
    return registry;
  });

  /// <summary>Adds every shipped casting machine and job that <see cref="JobRegistry.Shared"/> does not hold yet, and
  /// reads the specs of each, so that they stay readable once the metals are cleared. Leaves
  /// <see cref="MetalRegistry"/> as it found it. Safe from several threads while no other thread changes the
  /// metals.</summary>
  internal static void SeedShared() {
    lock (Seeding) {
      JobRegistry shared = JobRegistry.Shared;
      if (shared.Schema(CastingWork.SchemaId) == null)
        shared.ReplaceSchema(new CastingWork());
      JobRegistry catalogue = Catalogue.Value;
      Item[] unread =
      [
        .. catalogue
          .Jobs.Select(j => new Item
          {
            Code = new AssetLocation(j.Needs.Tool!),
          })
          .Where(p => CastingWork.SpecsOf(p).Count == 0),
      ];
      if (unread.Length == 0)
        return;
      MetalDef[] held = RegisterMetals(
        catalogue.Machines.Select(m => m.Key.Split(':')[1])
      );
      BenchJobs.FileInto(shared, catalogue);
      foreach (Item pattern in unread)
        CastingWork.SpecsOf(pattern);
      Restore(held);
    }
  }

  /// <summary>The spec of iiex's pattern of <paramref name="type"/> at <paramref name="flask"/>; fails the caller when
  /// no job builds one.</summary>
  internal static MoldSpec For(string type, string flask) =>
    All(type).Single(s => s.Station == $"iiex:{flask}");

  /// <summary><see cref="For"/> answering false with <paramref name="error"/> when no job builds one.</summary>
  internal static bool TryFor(
    string type,
    string flask,
    out MoldSpec? spec,
    out string? error
  ) {
    spec = All(type).SingleOrDefault(s => s.Station == $"iiex:{flask}");
    error =
      spec == null ? $"{type}: no casting job builds a mould at {flask}" : null;
    return spec != null;
  }

  /// <summary>Every spec of iiex's pattern of <paramref name="type"/>, one a flask; false with
  /// <paramref name="error"/> when there is none.</summary>
  internal static bool TryAll(
    string type,
    out System.Collections.Generic.IReadOnlyList<MoldSpec> specs,
    out string? error
  ) {
    specs = All(type);
    error = specs.Count == 0 ? $"{type}: no casting job builds a mould" : null;
    return specs.Count > 0;
  }

  private static System.Collections.Generic.IReadOnlyList<MoldSpec> All(
    string type
  ) {
    SeedShared();
    lock (Seeding)
      return CastingWork.SpecsOf(
        new Item { Code = new AssetLocation($"iiex:pattern-{type}") }
      );
  }

  // Registers each metal the jobs of 'machines' pour that is not registered: iiex's as its file declares it, any other
  // as the game's ingot. Returns what was registered before.
  private static MetalDef[] RegisterMetals(
    System.Collections.Generic.IEnumerable<string> machines
  ) {
    MetalDef[] held = [.. MetalRegistry.All];
    string config = Path.Combine(RepoPaths.Assets("iiex"), "config");
    foreach (
      string code in machines
        .SelectMany(m =>
          Directory.GetFiles(Path.Combine(config, "jobs", m), "*.json")
        )
        .Select(f =>
          (string)JObject.Parse(File.ReadAllText(f))["inputs"]![0]!["code"]!
        )
        .Distinct()
    ) {
      if (held.Any(m => m.Code == code))
        continue;
      string file = Path.Combine(config, "metals", code + ".json");
      MetalRegistry.Register(
        new MetalDef {
          Code = code,
          MoltenItem = File.Exists(file)
            ? (string)JObject.Parse(File.ReadAllText(file))["moltenItem"]!
            : "game:ingot-" + code,
        }
      );
    }
    return held;
  }

  private static void Restore(MetalDef[] held) {
    MetalRegistry.Clear();
    foreach (MetalDef metal in held)
      MetalRegistry.Register(metal);
  }
}
