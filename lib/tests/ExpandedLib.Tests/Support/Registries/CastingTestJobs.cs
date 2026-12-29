using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>Casting job files of test patterns, written here and loaded into <see cref="JobRegistry.Shared"/>. The
/// owning test class stands in the <c>WorldState</c> collection and clears the registry.</summary>
internal static class CastingTestJobs {
  private static int _filed;

  // The metals File registered for the length of one call, by key.
  private static readonly Dictionary<string, MetalDef> _stood = [];

  /// <summary><see cref="Press"/>, unless <see cref="JobRegistry.Shared"/> already holds a job of
  /// <paramref name="pattern"/>. Safe from several threads; a code stands for one <paramref name="mold"/>.</summary>
  public static void PressOnce(string pattern, JToken mold) {
    lock (CastingWork.IndexLock) {
      if (!JobRegistry.Shared.Jobs.Any(j => j.Needs.Tool == pattern))
        Press(pattern, mold);
    }
  }

  /// <summary>Files a job of <paramref name="pattern"/> at each station of <paramref name="mold"/>, in place of any
  /// job the pattern already has, and reads its specs. A station's machine is written from the kind
  /// <paramref name="stations"/> holds under the entry's <c>size</c>, such as <c>test:boxflask</c>; the
  /// filling of each entry's <c>shape</c> must already stand. Fails on any refusal.</summary>
  /// <param name="pattern">The pattern's full item code.</param>
  /// <param name="mold"><c>units</c> (of one piece), <c>output</c>, <c>minPourTemp</c>, <c>metals</c> and
  /// <c>stations</c>: each <c>size</c>, <c>shape</c>, <c>pieces</c> and the keys of a casting job's <c>work</c>.</param>
  /// <param name="stations">The kinds; <see cref="JobRegistry.Shared"/> when null.</param>
  public static void Press(
    string pattern,
    JToken mold,
    JobRegistry? stations = null
  ) {
    lock (CastingWork.IndexLock)
      File(pattern, mold, stations);
  }

  /// <summary>Files a job of <paramref name="pattern"/> at <paramref name="station"/> whose metal stays unregistered,
  /// so that a job names the pattern and it has no spec. Safe from several threads.</summary>
  public static void PressUnbuilt(string pattern, string station) {
    JToken mold = TestFillings.Declare(
      JToken.Parse(
        $$"""
        { "units": 1, "output": { "type": "item", "code": "game:ingot-iron" },
          "stations": [{ "size": "{{station}}", "shape": "test:casting/unbuilt", "pieces": 1,
                         "cavity": [{ "x1": 3, "y1": 1, "z1": 3, "x2": 13, "y2": 4, "z2": 13 }] }] }
        """
      )
    );
    lock (CastingWork.IndexLock)
      File(pattern, mold, stations: null, built: false);
  }

  /// <summary>Declares the station of <see cref="JobRegistry.Shared"/> under <paramref name="kind"/>'s code as
  /// <paramref name="kind"/> in place of the machine held, the jobs kept.</summary>
  public static void Redefine(CastingStationKind kind) {
    lock (CastingWork.IndexLock) {
      JobRegistry shared = JobRegistry.Shared;
      JobMachine[] machines =
      [
        .. shared.Machines.Where(m =>
          !string.Equals(m.Key, kind.Code, StringComparison.OrdinalIgnoreCase)
        ),
      ];
      Job[] jobs = [.. shared.Jobs];
      shared.Clear();
      foreach (JobMachine machine in machines)
        Assert.Null(shared.DefineMachine(machine));
      Assert.Null(CastingTestData.Define(shared, kind));
      MetalDef[] held = [.. MetalRegistry.All];
      foreach (MetalDef metal in _stood.Values)
        if (held.All(m => m.Code != metal.Code))
          MetalRegistry.Register(metal);
      Assert.Empty(shared.Contribute(jobs));
      Restore(held);
    }
  }

  private static void Restore(MetalDef[] held) {
    MetalRegistry.Clear();
    foreach (MetalDef def in held)
      MetalRegistry.Register(def);
  }

  private static void File(
    string pattern,
    JToken mold,
    JobRegistry? stations,
    bool built = true
  ) {
    stations ??= JobRegistry.Shared;
    JArray? metals = mold["metals"] as JArray;
    string molten = (string?)metals?[0] ?? "test:ingot-cast";
    MetalDef? registered = MetalRegistry.All.FirstOrDefault(m =>
      m.MoltenItem == molten
    );
    MetalDef metal =
      registered
      ?? new MetalDef {
        Code = "testcast-" + molten.Replace(':', '-'),
        MoltenItem = molten,
      };

    var machines = new List<(string, string)>();
    var jobs = new List<(string, string)>();
    foreach (JObject entry in mold["stations"]!.Cast<JObject>()) {
      Assert.True(
        CastingWork.TryStation(stations, (string)entry["size"]!, out var kind)
      );
      string[] key = kind!.Code.Split(':');
      machines.Add(
        ($"{key[0]}:config/jobmachines/{key[1]}.json", Machine(kind))
      );
      jobs.Add(
        (
          $"{key[0]}:config/jobs/{key[1]}/{_filed}.json",
          Job(
            $"{key[0]}:{key[1]}/{_filed++}",
            kind.Code,
            pattern,
            mold,
            entry,
            metal.Code
          )
        )
      );
    }

    MetalDef[] held = [.. MetalRegistry.All];
    if (registered == null) {
      MetalRegistry.Register(metal);
      _stood[metal.Code] = metal;
    }
    var written = new JobRegistry();
    written.DefineSchema(new CastingWork());
    Assert.Empty(JobLoader.Load(machines, jobs, out _, written));
    Contribute(pattern, written);
    if (built)
      Assert.NotEmpty(
        CastingWork.SpecsOf(new Item { Code = new AssetLocation(pattern) })
      );
    Restore(held);
  }

  private static void Contribute(string pattern, JobRegistry written) {
    JobRegistry shared = JobRegistry.Shared;
    if (shared.Schema(CastingWork.SchemaId) == null)
      shared.ReplaceSchema(new CastingWork());
    if (shared.Jobs.Any(j => j.Needs.Tool == pattern)) {
      JobMachine[] machines = [.. shared.Machines];
      Job[] others = [.. shared.Jobs.Where(j => j.Needs.Tool != pattern)];
      shared.Clear();
      foreach (JobMachine machine in machines)
        Assert.Null(shared.DefineMachine(machine));
      if (others.Length > 0)
        Assert.Empty(shared.Contribute(others));
    }
    foreach (JobMachine machine in written.Machines)
      if (shared.Machine(machine.Key) == null)
        Assert.Null(shared.DefineMachine(machine));
    Assert.Empty(shared.Contribute([.. written.Jobs]));
  }

  private static string Machine(CastingStationKind kind) =>
    new JObject {
      ["schema"] = 1,
      ["machine"] = kind.Code,
      ["name"] = kind.Name,
      ["action"] = "test:action",
      ["blocks"] = new JArray(kind.Block),
      ["department"] = "foundry",
      ["work"] = CastingWork.SchemaId,
      ["data"] = CastingTestData.Data(kind),
    }.ToString();

  private static string Job(
    string id,
    string machine,
    string pattern,
    JToken mold,
    JObject entry,
    string metal
  ) {
    var work = (JObject)entry.DeepClone();
    work.Remove("size");
    work.Remove("shape");
    work.Remove("pieces");
    if (mold["metals"] is { } metals)
      work["metals"] = metals.DeepClone();
    int pieces = (int?)entry["pieces"] ?? 1;
    var output = (JObject)mold["output"]!.DeepClone();
    output["quantity"] = pieces;
    var needs = new JObject { ["tool"] = pattern };
    if (mold["minPourTemp"] is { } temperature)
      needs["temperature"] = temperature.DeepClone();
    return new JObject {
      ["schema"] = 1,
      ["id"] = id,
      ["machine"] = machine,
      ["inputs"] = new JArray(
        new JObject {
          ["type"] = "metal",
          ["code"] = metal,
          ["quantity"] = (int)mold["units"]! * pieces,
        }
      ),
      ["outputs"] = new JArray(output),
      ["needs"] = needs,
      ["show"] = new JObject { ["filling"] = entry["shape"]!.DeepClone() },
      ["work"] = work,
    }.ToString();
  }
}
