using System;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The brick flue as a block: its codes, its sides, what it drops and what the hand grid asks. Its joining is in <see cref="FlueRunTests"/>.</summary>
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

    private static Block[] Uprights() =>
      [.. Flues().Where(BlockBrickFlue.IsUpright)];

    private static Block[] Others() => [.. Flues().Except(Uprights())];

    [Fact]
    // Fails when a brick is added or lost, or the variant groups change their order.
    public void There_is_one_upright_flue_a_brick() =>
      Assert.Equal(
        Kinds.Select(k => $"flue-straight-{k}-ud").Order(),
        Uprights().Select(b => b.Code.Path).Order()
      );

    [Fact]
    // Fails when the open top or bottom turns solid (a roof or snow would take it), or a wall turns open.
    public void Its_walls_are_solid_and_its_ends_are_not() =>
      Assert.All(
        Uprights(),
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
    // Fails when a brick lacks a state of the straight or the junction (mutant: Junctions leaves the last out).
    public void A_brick_has_two_level_straights_and_sixty_three_junctions() {
      Assert.Equal(12 * (2 + 63), Others().Length);
      Assert.All(
        Others().Where(f => f.Variant["type"] == "junction"),
        f => Assert.Matches("^n?e?s?w?u?d?$", f.Variant["orientation"])
      );
    }

    [Fact]
    // Fails when a side of a flue is not solid but where it opens up or down (nothing stands on the run), a junction is
    // solid where it is open, or draws the panel of an open side (mutants: its sidesolidByType dropped, ignoreElements empty).
    public void A_straight_is_solid_level_and_a_junction_where_it_is_closed() =>
      Assert.All(
        Others(),
        flue => {
          string open = flue.Variant["orientation"];
          bool junction = flue.Variant["type"] == "junction";
          Assert.All(
            BlockFacing.ALLFACES,
            face =>
              Assert.Equal(
                !junction && face.IsHorizontal || !open.Contains(face.Code[0]),
                flue.SideSolid[face.Index]
              )
          );
          Assert.Equal(
            junction
              ? "iiex:furnace/flue-junction"
              : $"iiex:furnace/flue-straight-{open}",
            flue.Shape.Base.ToString()
          );
          Assert.Equal(
            junction ? open.Select(s => $"Closed{char.ToUpper(s)}") : [],
            flue.Shape.IgnoreElements ?? []
          );
        }
      );

    [Fact]
    // Fails when the game draws no panel in a closed side or one in an open side (mutant: the panels
    // stand under one parent and are ignored as its children, "Closed/N/*", so none is ever drawn).
    public void A_junction_draws_a_panel_in_its_closed_sides_alone() =>
      Assert.All(
        Others().Where(f => f.Variant["type"] == "junction"),
        flue => {
          World.DrawTesselator.TesselateBlock(flue, out MeshData mesh);
          Assert.All(
            BlockFacing.ALLFACES,
            side =>
              Assert.Equal(
                !flue.Variant["orientation"].Contains(side.Code[0]),
                DrawsPanel(mesh, side)
              )
          );
        }
      );

    // Whether a vertex lies in the opening of a side, clear of the frame's 2.5 voxel members.
    private static bool DrawsPanel(MeshData mesh, BlockFacing side) =>
      Enumerable
        .Range(0, mesh.VerticesCount)
        .Any(v => {
          float[] at =
          [
            .. Enumerable.Range(0, 3).Select(a => mesh.xyz[v * 3 + a] * 16 - 8),
          ];
          int axis = (int)side.Axis;
          return at[axis] * side.Normali[axis] > 5.4
            && Enumerable
              .Range(0, 3)
              .All(a => a == axis || Math.Abs(at[a]) < 5.4);
        });

    [Theory]
    [InlineData("n", "s", "straight-*-ud junction-*-nw junction-*-esw")]
    [InlineData("u", "d", "straight-*-ns junction-*-wd junction-*-eud")]
    // Fails when an opening is read at the wrong side of a form (mutant: OpensTo answers level sides alone).
    public void A_flue_opens_to_the_letters_of_its_form(
      string one,
      string other,
      string forms
    ) =>
      Assert.All(
        forms.Split(' '),
        form => {
          var flue = Assert.IsType<BlockBrickFlue>(
            World.World.GetBlock(
              new AssetLocation("iiex:flue-" + form.Replace("*", "red"))
            )
          );
          foreach (string side in new[] { one, other })
            Assert.Equal(
              flue.Variant["orientation"].Contains(side),
              flue.OpensTo(BlockFacing.FromFirstLetter(side))
            );
        }
      );

    [Fact]
    // Fails when a form drops or picks as anything but the item.
    public void A_flue_drops_and_picks_as_the_item() =>
      Assert.All(
        Flues(),
        flue => {
          string item =
            $"iiex:flue-{flue.Variant["type"]}-{flue.Variant["brick"]}-"
            + (flue.Variant["type"] == "junction" ? "neswud" : "ns");
          BlockPos at = new(0, 100, 0);
          Assert.Equal(
            [item],
            flue.GetDrops(World.World, at, null!)
              .Select(s => s.Collectible.Code.ToString())
          );
          Assert.Equal(
            item,
            flue.OnPickBlock(World.World, at).Collectible.Code.ToString()
          );
        }
      );

    [Fact]
    // Fails when an upright flue reads as none, or any other block reads as one.
    public void Only_a_flue_block_is_upright() {
      Assert.NotEmpty(Uprights());
      Assert.All(Uprights(), f => Assert.True(BlockBrickFlue.IsUpright(f)));
      Assert.False(
        BlockBrickFlue.IsUpright(
          World.World.GetBlock(
            new AssetLocation("iiex:bandedbrick-face-tier1-n")
          )
        )
      );
    }
  }

  [Fact]
  // Fails when the item stays upright once the level forms ship, or is level while they do not.
  public void The_item_is_level_once_the_release_has_the_level_forms() {
    Assert.Equal("ud", BrickFlueDefinitions.ItemOf(["flue-straight-*-ns"]));
    Assert.Equal("ns", BrickFlueDefinitions.ItemOf([]));

    Assert.All(
      Recipes(BrickFlueDefinitions.NorthSouth).Take(2),
      r =>
        Assert.Equal(
          "iiex:flue-straight-{brick}-ns",
          (string)r["output"]!["code"]!
        )
    );
    JObject straight = BrickFlueDefinitions
      .Definitions("iiex", BrickFlueDefinitions.NorthSouth)
      .First()
      .ToJson();
    Assert.Equal(
      ["*-ns"],
      straight["creativeinventory"]!["general"]!.Select(v => (string)v!)
    );
    Assert.Equal(
      "iiex:flue-straight-red-ns",
      (string)straight["dropsByType"]!["*-red-*"]![0]!["code"]!
    );
  }

  private static JObject[] Recipes(string? item = null) =>
    [
      .. BrickFlueRecipeDefinitions
        .Definitions("iiex", item ?? BrickFlueDefinitions.ItemOrientation)
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Cast<JObject>(),
    ];

  [Theory]
  [InlineData(
    "game:burnedbrick-*",
    1,
    "fire black brown cream gray orange red tan clinker",
    "B_B,_M_,B_B",
    "straight-{brick}-ns"
  )]
  [InlineData(
    "game:refractorybrick-fired-*",
    2,
    "tier1 tier2 tier3",
    "B_B,_M_,B_B",
    "straight-{brick}-ns"
  )]
  [InlineData(
    "game:burnedbrick-*",
    1,
    "fire black brown cream gray orange red tan clinker",
    "_B_,BMB,_B_",
    "junction-{brick}-neswud"
  )]
  [InlineData(
    "game:refractorybrick-fired-*",
    2,
    "tier1 tier2 tier3",
    "_B_,BMB,_B_",
    "junction-{brick}-neswud"
  )]
  // Fails when a craft stops taking four common or eight refractory bricks of one kind and one mortar for four
  // blocks of that kind.
  public void The_grid_makes_four_of_the_brick_it_takes(
    string brick,
    int perSlot,
    string kinds,
    string layout,
    string made
  ) {
    JObject recipe = Recipes()
      .Single(r =>
        (string)r["ingredients"]!["B"]!["code"]! == brick
        && (string)r["ingredientPattern"]! == layout
      );
    JToken taken = recipe["ingredients"]!["B"]!;
    JToken mortar = recipe["ingredients"]!["M"]!;

    Assert.Equal(perSlot, (int)taken["quantity"]!);
    Assert.Equal("brick", (string)taken["name"]!);
    Assert.Equal(
      kinds.Split(' '),
      taken["allowedVariants"]!.Select(v => (string)v!)
    );
    Assert.Equal("game:mortar", (string)mortar["code"]!);
    Assert.Equal(1, (int)mortar["quantity"]!);
    Assert.Equal("iiex:flue-" + made, (string)recipe["output"]!["code"]!);
    Assert.Equal(4, (int)recipe["output"]!["quantity"]!);
  }
}
