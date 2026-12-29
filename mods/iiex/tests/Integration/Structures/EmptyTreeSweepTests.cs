using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.StrokeCounter;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every block entity type the mod registers loads, on each loaded block whose EntityClass resolves to it, from a tree with none of
/// its keys and initialises on both sides, and a persisted member then holds its initializer.</summary>
[Collection(IiexWorldCollection.Name)]
public class EmptyTreeSweepTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private static readonly Type[] Behaviors =
  [
    typeof(BEBehaviorFuelBed),
    typeof(BEBehaviorStrokeCounter),
    typeof(BEBehaviorMPAxleWall),
  ];

  // Everything the mod's nodes join on Initialize, and what vanilla's anvil reads on the client.
  private static void Prepare(TestWorld world, BlockEntity _) {
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.Mods.Register(new RecipeRegistrySystem());
  }

  public static IEnumerable<object[]> Types() =>
    EmptyTreeSweep
      .BlockEntityTypes(typeof(IronIndustryExpandedModSystem).Assembly)
      .OrderBy(t => t.FullName, StringComparer.Ordinal)
      .Select(t => new object[] { t });

  [Theory]
  [MemberData(nameof(Types))]
  public void A_registered_type_loads_and_initialises_from_an_empty_tree(
    Type type
  ) {
    var problems = new List<string>();
    IReadOnlyList<Block> blocks = EmptyTreeSweep.BlocksOf(shared.World, type);
    if (blocks.Count == 0)
      problems.AddRange(EmptyTreeSweep.Run(type, Prepare));
    foreach (Block block in blocks)
      problems.AddRange(
        EmptyTreeSweep
          .Run(type, Prepare, block)
          .Select(p =>
            $"{block.Code} [{string.Join(',', block.BlockEntityBehaviors.Select(b => b.Name))}]: {p}"
          )
      );

    Assert.True(problems.Count == 0, string.Join("\n", problems));
  }

  [Fact]
  public void Every_registered_behavior_is_declared_by_a_block_the_sweep_runs() {
    string domain =
      typeof(IronIndustryExpandedModSystem).Assembly.GetName().Name ?? "";
    HashSet<Block> swept =
    [
      .. EmptyTreeSweep
        .BlockEntityTypes(typeof(IronIndustryExpandedModSystem).Assembly)
        .SelectMany(t => EmptyTreeSweep.BlocksOf(shared.World, t)),
    ];

    foreach (Type behavior in Behaviors) {
      string key = EntityRegistry.KeyFor(domain, behavior);
      Assert.True(
        swept.Any(b => b.BlockEntityBehaviors?.Any(d => d.Name == key) == true),
        $"No swept block declares {key}."
      );
    }
  }
}
