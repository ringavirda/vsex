using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;
using IronIndustryExpanded.BlockStructures.Products.BlockEntities;
using IronIndustryExpanded.BlockStructures.Products.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A block entity whose own cell can light never asks for a redraw packet: a server
/// <c>MarkDirty(true)</c> goes out as a same-id exchange, which the client answers by taking the cell's light
/// out and placing it again from the entity it holds then. Such an entity syncs with <c>MarkDirty()</c> and
/// redraws itself on the client when what it draws changes.</summary>
public class LitCellRedrawGuards {
  /// <summary>Every iiex block whose light follows its block entity, with the entity it reads.</summary>
  private static readonly Dictionary<Type, Type> LitBlocks = new() {
    [typeof(BlockMoltenCanal)] = typeof(BlockEntityMoltenCanal),
    [typeof(BlockMoltenPuddle)] = typeof(BlockEntityMoltenPuddle),
    [typeof(BlockShankLadle)] = typeof(BlockEntityShankLadle),
    [typeof(BlockLadle)] = typeof(BlockEntityLadle),
    [typeof(BlockLadleSupport)] = typeof(BlockEntityLadleSupport),
    [typeof(BlockCastMold)] = typeof(BlockEntityCastMold),
    [typeof(BlockSandCastingSmallFlask)] = typeof(BlockEntitySandCastingCell),
    [typeof(BlockSandCastingFloorFlask)] =
      typeof(BlockEntitySandCastingFloorFlask),
    [typeof(BlockSandCastingLongFlask)] =
      typeof(BlockEntitySandCastingLongFlask),
    [typeof(BlockCandleCounter)] = typeof(BlockEntityCandleCounter),
    [typeof(BlockHearthMetal)] = typeof(BlockEntityHearthMetal),
    [typeof(BlockChargePile)] = typeof(BlockEntityChargePile),
  };

  /// <summary>Megablocks whose principal lights through a filler cell: scanned for redraw packets, not listed above.</summary>
  private static readonly Type[] LitFillers =
  [
    typeof(BlockMoltenCanalSlopeRunner),
    typeof(BlockEntityMoltenCanalSlopeRunner),
  ];

  // The entity's own call, or a block's call on the entity it holds as `be`; a call on another entity (a pile's
  // core, a hearth's furnace) redraws a cell that does not light.
  private static readonly Regex OwnRedraw = new(
    @"(?<![\w?.])MarkDirty\(true\)|\bbe\.MarkDirty\(true\)",
    RegexOptions.Compiled
  );

  /// <summary>The lines of <paramref name="source"/> where a lit cell asks for a redraw packet.</summary>
  /// <param name="source">The text of a source file.</param>
  /// <returns>The 1-based numbers of the lines, empty when there are none.</returns>
  public static IReadOnlyList<int> Redraws(string source) =>
    [
      .. source
        .Split('\n')
        .Select((line, i) => (line, n: i + 1))
        .Where(x => OwnRedraw.IsMatch(x.line))
        .Select(x => x.n),
    ];

  private static readonly Assembly Iiex =
    typeof(BlockEntityMoltenCanal).Assembly;

  private static bool DeclaresLight(Type block) =>
    block
      .GetMethods(
        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
      )
      .Any(m =>
        m.Name == nameof(Block.GetLightHsv)
        && m.GetParameters().FirstOrDefault()?.ParameterType
          == typeof(IBlockAccessor)
      );

  // Fails when a block that lights from its entity is missing from the list (mutant: one entry removed).
  [Fact]
  public void Every_block_lit_by_its_entity_is_listed() {
    Type[] lit =
    [
      .. Iiex.GetTypes()
        .Where(t =>
          typeof(Block).IsAssignableFrom(t)
          && (DeclaresLight(t) || typeof(BlockSandStation).IsAssignableFrom(t))
        )
        .OrderBy(t => t.Name),
    ];
    Premise.NotEmpty(lit, "iiex blocks lit by their entity");

    Assert.Equal(
      lit.Select(t => t.Name),
      LitBlocks.Keys.OrderBy(t => t.Name).Select(t => t.Name)
    );
  }

  public static TheoryData<Type> GlowEntities =>
    [.. LitBlocks.Values.Where(t => t != typeof(BlockEntityCandleCounter))];

  // Fails when an entity takes its glow from the tree and leaves the client's light as it was (mutant: the
  // GlowRelight.Follow call of any one of them removed). The candle counter's light is a flag, not a glow.
  [Theory]
  [MemberData(nameof(GlowEntities))]
  public void Every_lit_entity_relights_its_cell_when_the_tree_brings_the_client_another_glow(
    Type entity
  ) {
    var world = new TestWorld();
    var pos = new BlockPos(3, 4, 5);
    var twin = (BlockEntity)Activator.CreateInstance(entity)!;
    twin.Pos = pos;
    twin.Block = new Block { BlockId = 77, Code = new("iiex", "lit") };
    IBlockAccessor client = world.ClientApi.World.BlockAccessor;
    client.GetBlock(pos).Returns(twin.Block);
    var tree = new TreeAttribute();
    twin.ToTreeAttributes(tree);
    tree.SetInt("glow", 12);
    twin.Api = world.ClientApi;

    twin.FromTreeAttributes(tree, world.ClientApi.World);

    client.Received(1).ExchangeBlock(77, pos);
  }

  // Fails when a lit cell's block or entity asks for a redraw packet (mutant: MarkDirty(true) back at a canal's
  // plate change).
  [Fact]
  public void No_lit_cell_asks_for_a_redraw_packet() {
    Type[] roots = [.. LitBlocks.Keys, .. LitBlocks.Values, .. LitFillers];
    string[] names =
    [
      .. Iiex.GetTypes()
        .Where(t => roots.Any(r => r.IsAssignableFrom(t)))
        .Select(t => t.Name)
        .Distinct(),
    ];
    string src = Path.Combine(RepoPaths.Mod("iiex"), "src");
    string[] files =
    [
      .. Directory
        .EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
        .Where(f =>
          !f.Contains(
            $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"
          )
        )
        .Where(f =>
        {
          string text = File.ReadAllText(f);
          return names.Any(n => Regex.IsMatch(text, $@"\bclass {n}\b"));
        }),
    ];
    Premise.NotEmpty(files, "sources of the lit cells");

    string[] found =
    [
      .. files.SelectMany(f =>
        Redraws(File.ReadAllText(f))
          .Select(n => $"{Path.GetRelativePath(src, f)}:{n}")
      ),
    ];

    Assert.Empty(found);
  }

  // Fails when Redraws misses an entity's own call or a block's call on its `be`, or flags a call on another
  // entity or a plain MarkDirty().
  [Fact]
  [PlantedDefect(typeof(LitCellRedrawGuards), nameof(Redraws))]
  public void A_redraw_packet_asked_by_the_cell_or_its_block_is_reported() {
    string source = string.Join(
      "\n",
      "MarkDirty(true);",
      "be.MarkDirty(true);",
      "Core?.MarkDirty(true);",
      "furnace.MarkDirty(true);",
      "MarkDirty();"
    );

    Assert.Equal([1, 2], Redraws(source));
  }
}
