using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Pipes.Pumps;
using IronIndustryExpanded.Structures.Machines.Later;
using IronIndustryExpanded.Structures.Machines.Shear;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex filler host is a <see cref="BlockFilledMegastructure"/> or carries
/// <see cref="BlockBehaviorMegablock"/>, and every megablock previews its placed shape.</summary>
public class FootprintPreviewGuards {
  /// <summary>Withheld blocks that drive their own placement.</summary>
  private static readonly Type[] HandRolled =
  [
    typeof(BlockSteamHammer),
    typeof(BlockManualFluidPump),
  ];

  /// <summary>The names of the classes of the filler hosts in <paramref name="blocks"/> that neither derive from
  /// <see cref="BlockFilledMegastructure"/> nor carry <see cref="BlockBehaviorMegablock"/>, one each; empty when
  /// every one leaves its placement to the two.</summary>
  public static IReadOnlyList<string> WithoutMegablock(
    IEnumerable<Block> blocks
  ) =>
    [
      .. blocks
        .Where(b =>
          b is IFillerHost
          && b is not BlockFilledMegastructure
          && b.GetBehavior<BlockBehaviorMegablock>() == null
        )
        .Select(b => b.GetType().Name)
        .Distinct(),
    ];

  /// <summary>The names in <paramref name="blocks"/> whose footprint draws a tint instead of the placed shape;
  /// empty when every one previews its placed shape.</summary>
  public static IReadOnlyList<string> Tinted(
    IEnumerable<(string Name, IMegablockFootprint Block)> blocks
  ) => [.. blocks.Where(b => !b.Block.PreviewsPlacedShape).Select(b => b.Name)];

  private static List<Block> Loaded(TestWorld world) =>
    [
      .. Premise.NotEmpty(
        BlockLaws.Blocktypes(world, "iiex").SelectMany(t => t),
        "iiex blocks"
      ),
    ];

  private static TestWorld Stand() =>
    BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );

  // Fails when an iiex filler host outside BlockFilledMegastructure loads without ExMegablock: nothing fills its
  // cells and the held item shows a one-cell outline.
  [Fact]
  public void Every_filler_host_is_a_megastructure_or_carries_the_behaviour() {
    using TestWorld world = Stand();
    List<Block> blocks = Loaded(world);

    Assert.Contains(blocks, b => b is BlockShear);
    Assert.Equal(
      HandRolled.Select(t => t.Name).Order(),
      WithoutMegablock(blocks).Order()
    );
  }

  private class Host : Block, IFillerHost {
    public JsonObject? FillerOffsets => null;
  }

  private sealed class Bare : Host;

  // Fails when WithoutMegablock passes a filler host that has neither, or names one that carries the behaviour.
  [Fact]
  [PlantedDefect(typeof(FootprintPreviewGuards), nameof(WithoutMegablock))]
  public void A_host_without_the_behaviour_is_named() {
    var carrying = new Host();
    carrying.BlockBehaviors = [new BlockBehaviorMegablock(carrying)];
    carrying.CollectibleBehaviors = [.. carrying.BlockBehaviors];
    var bare = new Bare { BlockBehaviors = [], CollectibleBehaviors = [] };

    Assert.Equal(
      [nameof(Bare)],
      WithoutMegablock([carrying, bare, new Block()])
    );
  }

  // Fails when an iiex megablock tints its footprint instead of drawing its placed shape: the held item shows a
  // flat colour box over the machine's cells.
  [Fact]
  public void Every_placeable_megablock_previews_its_placed_shape() {
    using TestWorld world = Stand();
    var megablocks = Loaded(world)
      .Select(b =>
        (Name: b.Code.ToString(), Footprint: MegablockFootprint.Of(b))
      )
      .Where(b => b.Footprint != null)
      .Select(b => (b.Name, b.Footprint!))
      .ToList();

    Assert.Contains(megablocks, b => b.Name.Contains("forming-rollingmill"));
    Assert.Empty(Tinted(megablocks));
  }

  // Fails when Tinted passes a footprint that tints or names one that draws the placed shape.
  [Fact]
  [PlantedDefect(typeof(FootprintPreviewGuards), nameof(Tinted))]
  public void A_tinted_footprint_is_named() {
    var tinted = Substitute.For<IMegablockFootprint>();
    tinted.PreviewsPlacedShape.Returns(false);
    var shaped = Substitute.For<IMegablockFootprint>();
    shaped.PreviewsPlacedShape.Returns(true);

    Assert.Equal(["tinted"], Tinted([("tinted", tinted), ("shaped", shaped)]));
  }
}
