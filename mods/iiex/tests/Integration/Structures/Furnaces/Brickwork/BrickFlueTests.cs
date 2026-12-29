using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The upright brick flue: its twelve codes, its sides, what it drops and what the hand grid asks.</summary>
public class BrickFlueTests {
  private static readonly string[] Kinds =
  [
    "fire",
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
    "clinker",
    "tier1",
    "tier2",
    "tier3",
  ];

  [Collection(ItemViewsCollection.Name)]
  public class InTheLoadedGame : IClassFixture<InTheLoadedGame.Loaded> {
    public sealed class Loaded : IDisposable {
      public static TestWorld Current { get; private set; } = null!;

      public Loaded() => Current = ItemViewsCollection.LoadIiex();

      public void Dispose() {
        Current.Dispose();
        ItemViewsCollection.Reseed();
      }
    }

    private static TestWorld World => Loaded.Current;

    private static Block[] Flues() =>
      [
        .. World.World.Blocks.Where(b =>
          b?.Code?.Domain == "iiex" && b.Code.Path.StartsWith("flue-")
        ),
      ];

    [Fact]
    // Fails when a brick is added or lost, or the variant groups change their order.
    public void There_is_one_upright_flue_a_brick() =>
      Assert.Equal(
        Kinds.Select(k => $"flue-straight-{k}-ud").Order(),
        Flues().Select(b => b.Code.Path).Order()
      );

    [Fact]
    // Fails when the open top or bottom turns solid (a roof or snow would take it), or a wall turns open.
    public void Its_walls_are_solid_and_its_ends_are_not() =>
      Assert.All(
        Flues(),
        flue => {
          Assert.All(
            BlockFacing.HORIZONTALS,
            face => Assert.True(flue.SideSolid[face.Index])
          );
          Assert.False(flue.SideSolid[BlockFacing.UP.Index]);
          Assert.False(flue.SideSolid[BlockFacing.DOWN.Index]);
          Assert.False(
            flue.AllowSnowCoverage(World.World, new BlockPos(0, 100, 0))
          );
        }
      );

    [Fact]
    // Fails when a flue drops another block than itself, or nothing.
    public void A_broken_flue_gives_itself_back() {
      Assert.NotEmpty(Flues());
      Assert.All(
        Flues(),
        flue =>
          Assert.Equal(
            [flue.Code.ToString()],
            flue.GetDrops(World.World, new BlockPos(0, 100, 0), null!)
              .Select(s => s.Collectible.Code.ToString())
          )
      );
    }

    [Fact]
    // Fails when an upright flue reads as none, or any other block reads as one.
    public void Only_a_flue_block_is_upright() {
      Assert.NotEmpty(Flues());
      Assert.All(Flues(), f => Assert.True(BlockBrickFlue.IsUpright(f)));
      Assert.False(
        BlockBrickFlue.IsUpright(
          World.World.GetBlock(
            new AssetLocation("iiex:bandedbrick-face-tier1-n")
          )
        )
      );
    }
  }

  private static JObject[] Recipes() =>
    [
      .. BrickFlueRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Cast<JObject>(),
    ];

  [Theory]
  [InlineData(
    "game:burnedbrick-*",
    1,
    "fire black brown cream gray orange red tan clinker"
  )]
  [InlineData("game:refractorybrick-fired-*", 2, "tier1 tier2 tier3")]
  // Fails when a craft stops taking four common or eight refractory bricks of one kind and one mortar for four
  // blocks of that kind.
  public void The_grid_makes_four_of_the_brick_it_takes(
    string brick,
    int perSlot,
    string kinds
  ) {
    JObject recipe = Recipes()
      .Single(r => (string)r["ingredients"]!["B"]!["code"]! == brick);
    JToken taken = recipe["ingredients"]!["B"]!;
    JToken mortar = recipe["ingredients"]!["M"]!;

    Assert.Equal("B_B,_M_,B_B", (string)recipe["ingredientPattern"]!);
    Assert.Equal(perSlot, (int)taken["quantity"]!);
    Assert.Equal("brick", (string)taken["name"]!);
    Assert.Equal(
      kinds.Split(' '),
      taken["allowedVariants"]!.Select(v => (string)v!)
    );
    Assert.Equal("game:mortar", (string)mortar["code"]!);
    Assert.Equal(1, (int)mortar["quantity"]!);
    Assert.Equal(
      "iiex:flue-straight-{brick}-ud",
      (string)recipe["output"]!["code"]!
    );
    Assert.Equal(4, (int)recipe["output"]!["quantity"]!);
  }
}
