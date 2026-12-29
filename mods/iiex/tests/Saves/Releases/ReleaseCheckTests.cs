using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The released histories <c>released/*.json</c> against the tree: a code or save key any of them put
/// into worlds is still held, is moved by a registered migration, or is withheld. Run with
/// <c>EXLIB_WRITE_RELEASE=&lt;name&gt;</c> to first write <c>released/&lt;name&gt;.json</c> from the
/// tree.</summary>
[Collection(ItemViewsCollection.Name)]
public class ReleaseCheckTests {
  private static readonly Assembly[] Mods =
  [
    typeof(IronIndustryExpandedModSystem).Assembly,
    typeof(EntityRegistry).Assembly,
    typeof(IndustryModule).Assembly,
  ];

  private static string Releases =>
    Path.Combine(RepoPaths.Mod("iiex"), "released");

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

  private static string Goldens =>
    Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Data",
      "goldens",
      "iiex",
      "treekeys"
    );

  private static string[] Withheld =>
    [.. IiexReleases.LaterCodes.Select(c => "iiex:" + c)];

  private sealed record Read(
    ReleasedCodes.Snapshot Derived,
    ReleasedCodes.Snapshot? Current,
    ReleasedCodes.Covered? Covered,
    Dictionary<string, (string Code, string Key, string Class)> Declared
  );

  private static readonly Lazy<Read> Tree = new(Load);

  private static Read Load() {
    string? write = Environment.GetEnvironmentVariable("EXLIB_WRITE_RELEASE");
    using var vanilla = new TestWorld();
    using var world = new TestWorld();
    try {
      vanilla.LoadAsShipped([]);
      world.LoadAsShipped([RepoPaths.Mod("iiex")]);
      ReleasedCodes.Snapshot derived = ReleasedCodes.Derive(
        world,
        vanilla,
        Mods,
        Goldens
      );
      if (!string.IsNullOrEmpty(write))
        ReleasedCodes.Write(derived, Path.Combine(Releases, write + ".json"));
      ReleasedCodes.Snapshot released = History();
      // Every block with a class of ours, read off the world apart from the derivation.
      Dictionary<string, (string, string, string)> declared = world
        .World.Blocks.Where(b => b is { Id: not 0, EntityClass: not null })
        .Select(b =>
          (
            Block: b,
            Type: world.Api.ClassRegistry.GetBlockEntity(b.EntityClass)
          )
        )
        .Where(p =>
          p.Type != null
          && Mods.Any(m => m.GetName().Name == p.Type.Assembly.GetName().Name)
        )
        .ToDictionary(
          p => p.Block.Code.ToString(),
          p =>
            (
              p.Block.Code.ToString(),
              EntityRegistry.KeyFor(string.Empty, p.Type!),
              p.Type!.Name
            )
        );
      ReleasedCodes.Snapshot current = ReleasedCodes.Current(
        released,
        world,
        Mods,
        type => TreeKeys.OfDeclared(type, world)
      );
      return new Read(
        derived,
        current,
        ReleasedCodes.CoveredBy(released, world, Mods),
        declared
      );
    } finally {
      ItemViewsCollection.Reseed();
    }
  }

  // Fails when a released block, item, class key, behaviour key or tree key leaves the tree unmigrated:
  // renaming the ledger's code, or a block entity writing one key fewer.
  [Fact]
  public void The_tree_holds_everything_the_alpha_released() {
    Read tree = Tree.Value;

    IReadOnlyList<string> missing = ReleasedCodes.Missing(
      History(),
      tree.Current!,
      tree.Covered!,
      Withheld,
      AlphaTrees.Keys()
    );

    Assert.Empty(missing);
  }

  // Fails when the derivation passes over a block entity: its class key, a code declaring it or its
  // golden's tree keys.
  [Fact]
  public void The_derivation_reads_every_declared_block_entity() {
    Read tree = Tree.Value;
    Assert.NotEmpty(tree.Declared);

    Assert.All(
      tree.Declared.Values,
      d => {
        Assert.True(
          tree.Derived.BlockEntities.TryGetValue(d.Key, out var codes),
          $"{d.Key} of {d.Code} is not derived"
        );
        Assert.Contains(d.Code, codes);
        string golden = Path.Combine(Goldens, d.Class + ".txt");
        Assert.True(File.Exists(golden), $"{d.Key} has no tree-key golden");
        Assert.Equal(File.ReadAllLines(golden), tree.Derived.TreeKeys[d.Key]);
      }
    );
  }

  // Fails when the history takes in a code the alpha withholds, or a release mark is put on a code the
  // history holds.
  [Fact]
  public void The_history_holds_no_withheld_code() {
    ReleasedCodes.Snapshot released = History();

    Assert.NotEmpty(released.Blocks);
    Assert.DoesNotContain(
      released.Blocks.Concat(released.Items),
      code => Withheld.Any(w => WildcardUtil.Match(w, code))
    );
  }
}
