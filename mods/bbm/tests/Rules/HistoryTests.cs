using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The released histories <c>history/*.json</c> and the names of <c>shipped-codes.txt</c> against the
/// tree: a code or save key any of them put into worlds is still held or is moved by a registered migration.
/// Run with <c>BBM_WRITE_RELEASE=&lt;name&gt;</c> to first write <c>history/&lt;name&gt;.json</c> from the
/// tree.</summary>
public class HistoryTests : LoadedTest {
  private static readonly Assembly[] Mods =
  [
    typeof(BaggeBlowerModSystem).Assembly,
  ];

  private static string Releases =>
    Path.Combine(RepoPaths.Mod("bbm"), "history");

  private static string Goldens =>
    Path.Combine(
      RepoPaths.Mod("bbm"),
      "tests",
      "Data",
      "goldens",
      "bbm",
      "treekeys"
    );

  // Every history's names together.
  private static ReleasedCodes.Snapshot History() {
    ReleasedCodes.Snapshot[] all =
    [
      .. Directory
        .GetFiles(Releases, "*.json")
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

  // The names of shipped-codes.txt of one kind: block, item or blockentity.
  private static string[] Listed(
    string kind,
    [CallerFilePath] string here = ""
  ) =>
    [
      .. File.ReadAllLines(
          Path.Combine(Path.GetDirectoryName(here)!, "shipped-codes.txt")
        )
        .Where(l => l.StartsWith(kind + " ", StringComparison.Ordinal))
        .Select(l => l[(kind.Length + 1)..]),
    ];

  private static Type[] BlockEntities() =>
    [
      .. ReflectionScan
        .GetCandidateTypes(Mods)
        .Where(t => typeof(BlockEntity).IsAssignableFrom(t)),
    ];

  private sealed record Read(
    ReleasedCodes.Snapshot Derived,
    IReadOnlyList<string> Missing,
    IReadOnlyList<string> MissingListed
  );

  private static readonly Lazy<Read> Tree = new(Load);

  private static Read Load() {
    string? write = Environment.GetEnvironmentVariable("BBM_WRITE_RELEASE");
    // The memory of the test host holds two loaded games, not three.
    GameWorlds.Release();
    using var without = new TestWorld();
    using var world = new TestWorld();
    without.LoadAsShipped([RepoPaths.Mod("iiex")]);
    world.LoadAsShipped([RepoPaths.Mod("bbm")]);
    ReleasedCodes.Snapshot derived = ReleasedCodes.Derive(
      world,
      without,
      Mods,
      Goldens
    );
    if (!string.IsNullOrEmpty(write))
      ReleasedCodes.Write(derived, Path.Combine(Releases, write + ".json"));
    ReleasedCodes.Snapshot released = History();
    var listed = new ReleasedCodes.Snapshot(
      Listed("block"),
      Listed("item"),
      [],
      new Dictionary<string, IReadOnlyList<string>>(),
      [],
      new Dictionary<string, IReadOnlyList<string>>()
    );
    ReleasedCodes.Snapshot current = ReleasedCodes.Current(
      released,
      world,
      Mods,
      type => TreeKeys.OfDeclared(type, world)
    );
    IReadOnlyList<string> Missing(ReleasedCodes.Snapshot names) =>
      ReleasedCodes.Missing(
        names,
        current,
        ReleasedCodes.CoveredBy(names, world, Mods),
        [],
        released.TreeKeys
      );
    return new Read(
      derived,
      Missing(released),
      [
        .. Missing(listed),
        .. Listed("blockentity")
          .Where(c => world.Api.ClassRegistry.GetBlockEntity(c) == null)
          .Select(c => $"blockentity {c}"),
      ]
    );
  }

  // Fails when a released block, item, class key or tree key leaves the tree unmigrated: renaming the
  // blower's code, or its block entity writing one key fewer.
  [Fact]
  public void The_tree_holds_everything_released() {
    Assert.NotEmpty(History().Blocks);
    Assert.Empty(Tree.Value.Missing);
  }

  // Fails when a name a packed version had is neither registered nor converted: a code or class renamed.
  [Fact]
  public void Every_name_a_shipped_version_had_is_registered_or_converted() {
    Assert.All(
      (string[])["block", "item", "blockentity"],
      kind => Assert.NotEmpty(Listed(kind))
    );
    Assert.Empty(Tree.Value.MissingListed);
  }

  // Fails when the derivation passes over a block entity: its class key, or its golden's tree keys.
  [Fact]
  public void The_derivation_reads_every_block_entity() {
    ReleasedCodes.Snapshot derived = Tree.Value.Derived;

    Assert.All(
      Premise.NotEmpty(BlockEntities(), "block entity types"),
      type => {
        string key = EntityRegistry.KeyFor(string.Empty, type);
        Assert.NotEmpty(derived.BlockEntities[key]);
        Assert.Equal(
          File.ReadAllLines(Path.Combine(Goldens, type.Name + ".txt")),
          derived.TreeKeys[key]
        );
      }
    );
  }

  // Fails when the derivation counts a block or an item of a mod the blower depends on as the blower's.
  [Fact]
  public void The_derivation_leaves_out_the_mods_it_depends_on() {
    ReleasedCodes.Snapshot derived = Tree.Value.Derived;

    Assert.DoesNotContain(
      derived.Blocks.Concat(derived.Items),
      code => code.StartsWith("iiex:") || code.StartsWith("exlib:")
    );
  }

  // Fails when a block entity or a behaviour of its blocks writes a key more, fewer or of another type.
  [Fact]
  public void Every_block_entity_writes_the_keys_of_its_golden() {
    Assert.All(
      Premise.NotEmpty(BlockEntities(), "block entity types"),
      type => TreeKeys.AssertGolden(type, World, "bbm")
    );
  }
}
