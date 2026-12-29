using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A machine's server work runs on the shared production tick: no forming or machining class registers a
/// game tick listener of its own, and every block a job machine file names has an entity holding a
/// <see cref="BEBehaviorProductionMachine"/>, unless it is worked by hand or pour.</summary>
[Collection(SharedIiex.Name)]
public class SharedTickGuards(SharedIiex shared) {
  private static readonly string[] ByHand = ["craftsteps", "casting"];

  /// <summary>Block entity type, or block code without its side, and why it is not yet on the shared tick.</summary>
  private static readonly Dictionary<string, string> Waiting = new() {
    ["iiex:forming-planer"] = "no block entity, cuts nothing yet",
    ["iiex:forming-horizontalboring"] = "no block entity, cuts nothing yet",
  };

  private static readonly Dictionary<string, string> None = new();

  private static readonly Regex ServerListener = new(
    @"(?<!\bcapi\s*\.\s*Event\s*\.\s*)\bRegisterGameTickListener\s*\("
  );

  private static readonly Assembly[] Assemblies =
  [
    typeof(IronIndustryExpandedModSystem).Assembly,
    typeof(BlockEntityMachineTool).Assembly,
  ];

  /// <summary>One line per block entity that runs a server listener of <paramref name="sources"/>: each concrete one
  /// of <paramref name="types"/> that is or derives from a file's class, else the class itself.</summary>
  /// <param name="sources">Each source file's class name and text.</param>
  public static IEnumerable<string> OwnListeners(
    IEnumerable<(string Class, string Source)> sources,
    IReadOnlyList<Type> types
  ) {
    foreach (
      (string name, _) in sources.Where(s => ServerListener.IsMatch(s.Source))
    ) {
      string[] entities =
      [
        .. types
          .Where(t => !t.IsAbstract && typeof(BlockEntity).IsAssignableFrom(t))
          .Where(t => Chain(t).Any(b => b.Name == name))
          .Select(t => t.Name),
      ];
      foreach (string entity in entities.Length > 0 ? entities : [name])
        yield return $"{entity}: registers a tick listener in {name}";
    }
  }

  /// <summary>One line per block a machine file names whose entity holds no production behaviour.</summary>
  /// <param name="machines">The machine files.</param>
  /// <param name="blocks">Each block's code and entity type, null for a block with no entity.</param>
  public static IEnumerable<string> OffTheTick(
    IEnumerable<JObject> machines,
    IReadOnlyList<(string Code, Type? Entity)> blocks
  ) =>
    machines
      .Where(m => !ByHand.Contains((string)m["work"]!))
      .SelectMany(m => m["blocks"]!.Select(p => (string)p!))
      .SelectMany(pattern =>
        Premise.NotEmpty(
          blocks.Where(b => WildcardUtil.Match(pattern, b.Code)),
          pattern + " blocks"
        )
      )
      .Where(b => !Holds(b.Entity))
      .Select(b => $"{b.Entity?.Name ?? b.Code}: no production behaviour")
      .Distinct();

  private static bool Holds(Type? entity) =>
    entity != null
    && ((BlockEntity)Activator.CreateInstance(entity, nonPublic: true)!)
      .Behaviors.OfType<BEBehaviorProductionMachine>()
      .Any();

  private static IEnumerable<Type> Chain(Type type) {
    for (Type? t = type; t != null; t = t.BaseType)
      yield return t;
  }

  private static IEnumerable<(string, string)> Sources(string folder) =>
    Premise
      .NotEmpty(
        Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories),
        folder + " sources"
      )
      .Select(f => (Path.GetFileName(f).Split('.')[0], File.ReadAllText(f)));

  // Fails when a forming or machining class ticks on a listener of its own, or a job machine's entity holds no
  // production behaviour (mutant: the helve's listener back), or a waiting entry has moved over.
  [Fact]
  public void Every_machine_works_on_the_shared_tick() {
    TestWorld world = shared.World;
    var sources = Sources(
        Path.Combine(RepoPaths.Mod("iiex"), "src", "BlockStructures", "Forming")
      )
      .Concat(
        Sources(
          Path.Combine(
            RepoPaths.Root,
            "lib",
            "src",
            "ExpandedLib.Industry",
            "Machining"
          )
        )
      );
    var machines = Premise.NotEmpty(
      Directory
        .EnumerateFiles(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "jobmachines"),
          "*.json"
        )
        .Select(f => JObject.Parse(File.ReadAllText(f))),
      "machine files"
    );
    (string, Type?)[] blocks =
    [
      .. world
        .World.Blocks.Where(b => b is { Id: not 0 } && b.Code?.Domain == "iiex")
        .Select(b =>
          (
            b.Code.ToString(),
            b.EntityClass == null
              ? null
              : world.Api.ClassRegistry.GetBlockEntity(b.EntityClass)
          )
        ),
    ];

    FindingLists.Assert(
      OwnListeners(sources, [.. Assemblies.SelectMany(a => a.GetTypes())])
        .Concat(OffTheTick(machines, blocks)),
      None,
      Waiting,
      f => Regex.Replace(f.Split(": ")[0], "-[nesw]$", "")
    );
  }

  private class Ticking : BlockEntity;

  private sealed class Heir : Ticking;

  // Fails when a server listener passes, a subclass of its class is not named, or a client listener is reported.
  [Fact]
  [PlantedDefect(typeof(SharedTickGuards), nameof(OwnListeners))]
  public void A_planted_listener_is_found() =>
    Assert.Equal(
      [
        "Heir: registers a tick listener in Ticking",
        "Loose: registers a tick listener in Loose",
      ],
      OwnListeners(
        [
          ("Ticking", "RegisterGameTickListener(OnTick, 250);"),
          ("Loose", "api.Event.RegisterGameTickListener(OnTick, 250);"),
          ("Drawn", "capi.Event\n  .RegisterGameTickListener(OnTick, 250);"),
        ],
        [typeof(Heir)]
      )
    );

  // Fails when a strokes machine off the tick or with no entity passes, or one worked by hand is reported.
  [Fact]
  [PlantedDefect(typeof(SharedTickGuards), nameof(OffTheTick))]
  public void A_machine_off_the_tick_is_found() {
    JObject Machine(string work, string block) =>
      new() { ["work"] = work, ["blocks"] = new JArray(block) };

    Assert.Equal(
      ["Ticking: no production behaviour", "a:bare: no production behaviour"],
      OffTheTick(
        [
          Machine("strokes", "a:own"),
          Machine("strokes", "a:bare"),
          Machine("craftsteps", "a:hand"),
          Machine("casting", "a:hand"),
        ],
        [("a:own", typeof(Ticking)), ("a:bare", null), ("a:hand", null)]
      )
    );
  }
}
