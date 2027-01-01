using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>The released histories <c>mods/&lt;mod&gt;/history/*.json</c> and the names of
/// <c>tests/Rules/shipped-codes.txt</c> of one mod against the tree.</summary>
internal sealed class ModHistory {
  private readonly string _mod;
  private readonly Assembly[] _assemblies;

  /// <summary>What the tree would release now.</summary>
  public ReleasedCodes.Snapshot Derived { get; }

  /// <summary>Every released name, of all histories together.</summary>
  public ReleasedCodes.Snapshot Released { get; }

  /// <summary>The released names the tree neither holds nor moves by a migration.</summary>
  public IReadOnlyList<string> Missing { get; }

  /// <summary>As <see cref="Missing"/>, for the names of <c>shipped-codes.txt</c>.</summary>
  public IReadOnlyList<string> MissingListed { get; }

  /// <summary>The block entity classes of the mod, by name.</summary>
  public IReadOnlyList<Type> BlockEntities { get; }

  private string Folder => Path.Combine(RepoPaths.Mod(_mod), "history");

  /// <summary>Loads the mod, and a second world with only the mods it depends on.</summary>
  /// <param name="mod">The mod id.</param>
  /// <param name="assembly">The mod's assembly.</param>
  /// <param name="dependsOn">The mods here it is loaded after.</param>
  /// <param name="write">A name to first write <c>history/&lt;name&gt;.json</c> under, from the tree; null or
  /// empty writes nothing.</param>
  public ModHistory(
    string mod,
    Assembly assembly,
    string[] dependsOn,
    string? write
  ) {
    _mod = mod;
    _assemblies = [assembly];
    TestWorld without = LoadedLine.Load(dependsOn);
    TestWorld world = LoadedLine.Load([.. dependsOn, mod]);
    BlockEntities =
    [
      .. ReflectionScan
        .GetCandidateTypes(_assemblies)
        .Where(t =>
          typeof(BlockEntity).IsAssignableFrom(t)
          && t.GetConstructor(Type.EmptyTypes) != null
        )
        .OrderBy(t => t.Name, StringComparer.Ordinal),
    ];
    ReleasedCodes.Snapshot derived = ReleasedCodes.Derive(
      world,
      without,
      _assemblies,
      Folder
    );
    Derived = derived with {
      TreeKeys = derived.BlockEntities.Keys.ToDictionary(
        key => key,
        key =>
          TreeKeys.OfDeclared(
            world.Api.ClassRegistry.GetBlockEntity(key),
            world
          )
      ),
    };
    if (!string.IsNullOrEmpty(write))
      ReleasedCodes.Write(Derived, Path.Combine(Folder, write + ".json"));

    Released = History();
    ReleasedCodes.Snapshot listed = Empty with {
      Blocks = Listed("block"),
      Items = Listed("item"),
    };
    ReleasedCodes.Snapshot current = ReleasedCodes.Current(
      Released,
      world,
      _assemblies,
      type => TreeKeys.OfDeclared(type, world)
    );
    // The placeholders CoveredBy leaves in the world are not blocks the tree holds.
    Missing = Gone(Released);
    MissingListed =
    [
      .. Gone(listed),
      .. Listed("blockentity")
        .Where(c => world.Api.ClassRegistry.GetBlockEntity(c) == null)
        .Select(c => $"blockentity {c}"),
    ];

    IReadOnlyList<string> Gone(ReleasedCodes.Snapshot names) =>
      ReleasedCodes.Missing(
        names,
        current,
        ReleasedCodes.CoveredBy(names, world, _assemblies),
        [],
        Released.TreeKeys
      );
  }

  /// <summary>The names of <c>shipped-codes.txt</c> of one kind.</summary>
  /// <param name="kind"><c>block</c>, <c>item</c> or <c>blockentity</c>.</param>
  public string[] Listed(string kind) =>
    [
      .. File.ReadAllLines(
          Path.Combine(
            RepoPaths.Mod(_mod),
            "tests",
            "Rules",
            "shipped-codes.txt"
          )
        )
        .Where(l => l.StartsWith(kind + " ", StringComparison.Ordinal))
        .Select(l => l[(kind.Length + 1)..]),
    ];

  private static ReleasedCodes.Snapshot Empty =>
    new(
      [],
      [],
      [],
      new Dictionary<string, IReadOnlyList<string>>(),
      [],
      new Dictionary<string, IReadOnlyList<string>>()
    );

  private ReleasedCodes.Snapshot History() {
    ReleasedCodes.Snapshot[] all =
    [
      .. Premise
        .NotEmpty(Directory.GetFiles(Folder, "*.json"), "released histories")
        .Order(StringComparer.Ordinal)
        .Select(ReleasedCodes.Read),
    ];

    static IReadOnlyList<string> Union(IEnumerable<IReadOnlyList<string>> of) =>
      [.. of.SelectMany(l => l).Distinct().Order(StringComparer.Ordinal)];

    static Dictionary<string, IReadOnlyList<string>> Merge(
      IEnumerable<IReadOnlyDictionary<string, IReadOnlyList<string>>> of
    ) =>
      of.SelectMany(d => d)
        .GroupBy(p => p.Key)
        .ToDictionary(g => g.Key, g => Union(g.Select(p => p.Value)));

    return new(
      Union(all.Select(s => s.Blocks)),
      Union(all.Select(s => s.Items)),
      Union(all.Select(s => s.Entities)),
      Merge(all.Select(s => s.BlockEntities)),
      Union(all.Select(s => s.Behaviours)),
      Merge(all.Select(s => s.TreeKeys))
    );
  }
}
