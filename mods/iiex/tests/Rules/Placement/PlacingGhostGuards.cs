using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The see-through preview of every megablock with construction stages draws the part as its stages leave
/// it, in the textures the part placed from the held stack wears.</summary>
[Collection(IiexWorldCollection.Name)]
public class PlacingGhostGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private List<Block> Megablocks() =>
    [
      .. Premise.NotEmpty(
        _world.World.Blocks.Where(b =>
          b?.Code?.Domain == "iiex" && MegablockFootprint.Of(b) != null
        ),
        "iiex megablocks"
      ),
    ];

  private static IEnumerable<string> Bare(string[] roots) =>
    roots.Where(r => r.StartsWith("Bare") && roots.Contains("Lined" + r[4..]));

  private static IEnumerable<string> Plugs(string[] roots) =>
    roots.Where(r => r.EndsWith("ClayPlug"));

  /// <summary>What a ghost drawing <paramref name="drawn"/> of a shape's top groups <paramref name="roots"/> leaves
  /// out of the part as placed, or shows though it is paid later.</summary>
  public static IEnumerable<string> Wrong(
    string[] roots,
    IEnumerable<string> drawn
  ) =>
    Bare(roots)
      .Concat(Plugs(roots))
      .Except(drawn.Select(e => e.Split('/')[0]))
      .Select(g => $"no {g}")
      .Concat(
        drawn
          .Where(e =>
            e.StartsWith("Lined")
            || e.StartsWith("Band")
            || e.Split('/').Any(g => g.StartsWith("Hoops"))
          )
          .Select(e => $"draws {e}")
      );

  // Fails when Wrong misses a bare group or a plug left out, or a lining, a band or a hoop drawn.
  [Theory]
  [PlantedDefect(typeof(PlacingGhostGuards), nameof(Wrong))]
  [InlineData("BareWall/* TapClayPlug/*", 0)]
  [InlineData("TapClayPlug/*", 1)]
  [InlineData("BareWall/*", 1)]
  [InlineData("BareWall/* TapClayPlug/* LinedWall/*", 1)]
  [InlineData("BareWall/* TapClayPlug/* Bands/*", 1)]
  [InlineData("BareWall/* TapClayPlug/* Top/HoopsUpper/*", 1)]
  public void A_group_paid_later_or_left_out_is_told(string drawn, int wrong) =>
    Assert.Equal(
      wrong,
      Wrong(["BareWall", "LinedWall", "TapClayPlug", "Top"], drawn.Split(' '))
        .Count()
    );

  // Fails with BlockColdBlastHearth lined in its finished look, BlockPuddlingFirebox's look without its Bare groups,
  // or BlockCupolaHearth's ironPlugged false.
  [Fact]
  public void No_ghost_draws_what_is_paid_after_the_last_stage() {
    bool tesselates = _world.ClientTesselates;
    _world.ClientTesselates = true;
    var found = new List<string>();
    int lined = 0;
    int plugged = 0;
    try {
      foreach (Block block in Megablocks()) {
        if (HandAssemblyClient.FinishedElements(block) is not { } drawn)
          continue;
        string[] roots =
        [
          .. (
            ExMeshCache
              .LoadShape(_world.ClientApi, ExMeshCache.ShapePathOf(block))
              ?.Elements
            ?? []
          ).Select(e => e.Name),
        ];
        string[] bare = [.. Bare(roots)];
        string[] plugs = [.. Plugs(roots)];
        lined += bare.Length;
        plugged += plugs.Length;
        found.AddRange(Wrong(roots, drawn).Select(w => $"{block.Code}: {w}"));
      }
    } finally {
      _world.ClientTesselates = tesselates;
    }

    Premise.NotEmpty(Enumerable.Repeat(0, lined), "lining groups");
    Premise.NotEmpty(Enumerable.Repeat(0, plugged), "tap plugs");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // The texture files a code draws, from the block or, for a code it has none of, from its shape.
  private string Face(Block block, string code) =>
    block.Textures.TryGetValue(code, out CompositeTexture? t)
      ? string.Join(
        '|',
        (t.BlendedOverlays ?? []).Select(o => o.Base).Prepend(t.Base).Distinct()
      )
      : ExMeshCache
        .LoadShape(_world.ClientApi, ExMeshCache.ShapePathOf(block))!
        .Textures[code]
        .ToString();

  // Fails when a ghost is not in the placed part's textures (mutants: OfStack reads no attribute; the firebox's bare
  // brick left red), or two kinds share one look (mutant: GhostMesh drops the worn textures).
  [Fact]
  public void A_ghost_wears_what_the_part_placed_from_the_stack_wears() {
    bool tesselates = _world.ClientTesselates;
    _world.ClientTesselates = true;
    ITesselatorAPI tesselator = _world.ClientApi.Tesselator;
    var found = new List<string>();
    int kinds = 0;
    BlockPos at = shared.Cell(8);
    try {
      foreach (Block block in Megablocks()) {
        ItemStack[] named =
        [
          .. (block.CreativeInventoryStacks ?? [])
            .SelectMany(tab => tab.Stacks)
            .Where(s => s.Attributes?.Exists == true)
            .Select(s => new ItemStack(block)
            {
              Attributes = (ITreeAttribute)s.Attributes.ToAttribute(),
            }),
        ];
        if (
          named.Length == 0
          || HandAssemblyClient.FinishedElements(block) == null
        )
          continue;
        var looks = new List<string>();
        foreach (ItemStack stack in named.Append(new ItemStack(block))) {
          PaidTextures worn = PaidTextures.OfStack(block, stack);
          _world.World.BlockAccessor.SetBlock(block.Id, at, stack);
          ExRightClickConstructable placed = _world
            .World.BlockAccessor.GetBlockEntity(at)!
            .GetBehavior<ExRightClickConstructable>()!;
          _world.World.BlockAccessor.SetBlock(0, at);

          placed.PaidTextureSource(tesselator, out string key);
          foreach (
            string bound in key.Split(
              ',',
              StringSplitOptions.RemoveEmptyEntries
            )
          ) {
            string code = bound.Split('=')[0];
            kinds++;
            string ghost = Face(
              block,
              worn.Drawn.GetValueOrDefault(code, code)
            );
            string stands = Face(block, bound.Split('=')[^1]);
            if (ghost != stands)
              found.Add(
                $"{block.Code} {stack.Attributes.ToJsonToken()}: {code} ghost {ghost}, placed {stands}"
              );
          }
          if (stack.Attributes.Count > 0)
            looks.Add(
              string.Join(
                ',',
                HandAssemblyClient.GhostMesh(tesselator, block, worn).Uv
              )
            );
        }
        if (looks.Distinct().Count() != named.Length)
          found.Add(
            $"{block.Code}: {looks.Distinct().Count()} looks of {named.Length} kinds"
          );
      }
    } finally {
      _world.ClientTesselates = tesselates;
    }

    Premise.NotEmpty(Enumerable.Repeat(0, kinds), "kinds of a megablock");
    Assert.True(found.Count == 0, string.Join("\n", found));
  }
}
