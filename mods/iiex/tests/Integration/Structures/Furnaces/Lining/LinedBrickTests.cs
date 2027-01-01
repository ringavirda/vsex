using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lined and thin brick kinds: they stay as placed, and what each is, drops and draws.</summary>
[Collection(ItemViewsCollection.Name)]
public class LinedBrickTests : IClassFixture<LinedBrickTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() => Current = Load();

    private static TestWorld Load() {
      TestWorld world = ItemViewsCollection.LoadIiex();
      foreach (
        Block block in world.World.Blocks.Where(b =>
          b?.Code?.Path is { } path
          && (path.StartsWith("bandedbrick") || path.StartsWith("hoopedbrick"))
        )
      )
        block.OnLoadedNative(world.Api);
      return world;
    }

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private static TestWorld World => Loaded.Current;

  private const string Refractory = "game:refractorybrick-fired-tier1";

  private static int _row;

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private static BlockPos Set(string code) {
    BlockPos pos = new(
      600 + System.Threading.Interlocked.Increment(ref _row) * 12,
      100,
      900
    );
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  [Theory]
  [InlineData("iiex:bandedbrick-lined-red-e")]
  [InlineData("iiex:bandedbrick-linedcorner-fire-s")]
  [InlineData("iiex:bandedbrick-linedface-tan-w")]
  [InlineData("iiex:bandedbrick-linedtop-tan-w")]
  [InlineData("iiex:bandedbrick-thin-tier2-e")]
  [InlineData("iiex:bandedbrick-thincorner-black-s")]
  [InlineData("iiex:hoopedbrick-linedface-gray-w")]
  [InlineData("iiex:bandedbrick-step-red-e")]
  [InlineData("iiex:bandedbrick-stepcorner-red-e")]
  [InlineData("iiex:bandedbrick-head-red-e")]
  [InlineData("iiex:bandedbrick-headcorner-red-e")]
  [InlineData("iiex:hoopedbrick-step-red-e")]
  [InlineData("iiex:hoopedbrick-stepcorner-red-e")]
  [InlineData("iiex:hoopedbrick-taper1-red-e")]
  [InlineData("iiex:hoopedbrick-taper1corner-red-e")]
  [InlineData("iiex:hoopedbrick-taper2-red-e")]
  [InlineData("iiex:hoopedbrick-taper2corner-red-e")]
  // Fails when a lined or thin brick is re-picked by its neighbours.
  public void A_brick_stays_as_placed(string code) {
    BlockPos at = Set(code);
    Block block = World.GetBlock(at);

    block.OnBlockPlaced(World.World, at);
    World.Accessor.SetBlock(
      Get("game:refractorybricks-good-tier2").BlockId,
      at.AddCopy(BlockFacing.NORTH)
    );
    block.OnNeighbourBlockChange(World.World, at, at.NorthCopy());

    Assert.Equal(code, World.GetBlock(at).Code.ToString());
  }

  [Theory]
  [InlineData("iiex:bandedbrick-lined-red-e", "red", 1)]
  [InlineData("iiex:bandedbrick-linedcorner-fire-s", "fire", 3)]
  [InlineData("iiex:bandedbrick-linedface-tan-w", "tan", 1)]
  [InlineData("iiex:bandedbrick-linedtop-tan-w", "tan", 1)]
  [InlineData("iiex:bandedbrick-thin-tier2-e", "tier2", 0)]
  [InlineData("iiex:bandedbrick-thincorner-black-s", "black", 0)]
  [InlineData("iiex:hoopedbrick-linedface-gray-w", "gray", 1)]
  [InlineData("iiex:bandedbrick-step-red-e", "red", 0)]
  [InlineData("iiex:bandedbrick-stepcorner-red-e", "red", 0)]
  [InlineData("iiex:bandedbrick-head-red-e", "red", 0)]
  [InlineData("iiex:bandedbrick-headcorner-red-e", "red", 0)]
  [InlineData("iiex:hoopedbrick-step-red-e", "red", 0)]
  [InlineData("iiex:hoopedbrick-stepcorner-red-e", "red", 0)]
  [InlineData("iiex:hoopedbrick-taper1-red-e", "red", 0)]
  [InlineData("iiex:hoopedbrick-taper1corner-red-e", "red", 0)]
  [InlineData("iiex:hoopedbrick-taper2-red-e", "red", 0)]
  [InlineData("iiex:hoopedbrick-taper2corner-red-e", "red", 0)]
  // Fails when a kind drops or picks anything but its plain brick, or its lining gives back another count.
  public void A_brick_drops_its_plain_brick_and_its_lining(
    string code,
    string brick,
    int refractory
  ) {
    BlockPos at = Set(code);
    Block block = World.GetBlock(at);
    string plain = BandedBrick.PlacedCode(brick);

    ItemStack[] drops = block.GetDrops(World.World, at, World.Player().Player);

    (string, int)[] expected =
      refractory == 0 ? [(plain, 1)] : [(plain, 1), (Refractory, refractory)];
    Assert.Equal(
      expected,
      drops.Select(d => (d.Collectible.Code.ToString(), d.StackSize))
    );
    Assert.Equal(
      plain,
      block.OnPickBlock(World.World, at).Collectible.Code.ToString()
    );
  }

  [Theory]
  [InlineData("iiex:bandedbrick-cornerleft-tier2-w")]
  [InlineData("iiex:bandedbrick-cornerright-fire-e")]
  // Fails when a door corner drops as its plain brick.
  public void A_door_corner_drops_itself_facing_north(string code) {
    BlockPos at = Set(code);

    ItemStack[] drops = World
      .GetBlock(at)
      .GetDrops(World.World, at, World.Player().Player);

    Assert.Equal(
      code[..^1] + "n",
      Assert.Single(drops).Collectible.Code.ToString()
    );
  }

  [Theory]
  [InlineData("bandedbrick-lined-", 40)]
  [InlineData("bandedbrick-linedcorner-", 40)]
  [InlineData("bandedbrick-linedface-", 40)]
  [InlineData("bandedbrick-linedtop-", 36)]
  [InlineData("bandedbrick-thin-", 52)]
  [InlineData("bandedbrick-thincorner-", 52)]
  [InlineData("hoopedbrick-linedface-", 36)]
  [InlineData("bandedbrick-step-", 52)]
  [InlineData("bandedbrick-stepcorner-", 52)]
  [InlineData("bandedbrick-head-", 52)]
  [InlineData("bandedbrick-headcorner-", 52)]
  [InlineData("hoopedbrick-step-", 48)]
  [InlineData("hoopedbrick-stepcorner-", 48)]
  [InlineData("hoopedbrick-taper1-", 48)]
  [InlineData("hoopedbrick-taper1corner-", 48)]
  [InlineData("hoopedbrick-taper2-", 48)]
  [InlineData("hoopedbrick-taper2corner-", 48)]
  // Fails when a kind is made over another list of bricks: a lined kind of a refractory tier, a thin one short of one.
  public void A_kind_is_made_of_its_bricks_turned_four_ways(
    string prefix,
    int count
  ) {
    List<string> paths =
    [
      .. World
        .World.Blocks.Where(b => b?.Code?.Path.StartsWith(prefix) == true)
        .Select(b => b.Code.Path),
    ];

    Assert.Equal(count, paths.Count);
    Assert.Equal(
      prefix.Contains("lined"),
      !paths.Any(p => p.Contains("-tier"))
    );
    Assert.Equal(
      prefix.StartsWith("hooped") || prefix.Contains("linedtop"),
      !paths.Any(p => p.Contains("-clinkerrough-"))
    );
  }

  [Theory]
  [InlineData("iiex:bandedbrick-lined-red-n", "bandedbricklined", 0)]
  [InlineData(
    "iiex:bandedbrick-linedcorner-red-w",
    "bandedbricklinedcorner",
    90
  )]
  [InlineData("iiex:bandedbrick-linedface-red-s", "bandedbricklinedface", 180)]
  [InlineData("iiex:bandedbrick-linedtop-red-w", "bandedbricklinedtop", 90)]
  [InlineData("iiex:bandedbrick-thin-red-e", "bandedbrickthin", 270)]
  [InlineData("iiex:bandedbrick-thincorner-red-n", "bandedbrickcornerthin", 0)]
  [InlineData("iiex:hoopedbrick-linedface-red-w", "hoopedbricklinedface", 90)]
  [InlineData("iiex:bandedbrick-step-red-e", "bandedbrickstep", 270)]
  [InlineData(
    "iiex:bandedbrick-stepcorner-red-e",
    "bandedbrickcornerstep",
    270
  )]
  [InlineData("iiex:bandedbrick-head-red-e", "bandedbrickhead", 270)]
  [InlineData(
    "iiex:bandedbrick-headcorner-red-e",
    "bandedbrickcornerhead",
    270
  )]
  [InlineData("iiex:hoopedbrick-step-red-e", "hoopedbrickstep", 270)]
  [InlineData(
    "iiex:hoopedbrick-stepcorner-red-e",
    "hoopedbrickcornerstep",
    270
  )]
  [InlineData("iiex:hoopedbrick-taper1-red-e", "hoopedbricktaper1", 270)]
  [InlineData(
    "iiex:hoopedbrick-taper1corner-red-e",
    "hoopedbrickcornertaper1",
    270
  )]
  [InlineData("iiex:hoopedbrick-taper2-red-e", "hoopedbricktaper2", 270)]
  [InlineData(
    "iiex:hoopedbrick-taper2corner-red-e",
    "hoopedbrickcornertaper2",
    270
  )]
  // Fails when a kind wears another drawing or is not turned to its side.
  public void A_kind_wears_its_drawing_turned_to_its_side(
    string code,
    string shape,
    float angle
  ) {
    CompositeShape drawn = Get(code).Shape;

    Assert.Equal($"iiex:furnace/{shape}", drawn.Base.ToString());
    Assert.Equal(angle, drawn.rotateY);
  }

  [Theory]
  [InlineData("iiex:bandedbrick-thin-red-n", 0, 0.625f, 1, 1)]
  [InlineData("iiex:bandedbrick-thincorner-red-n", 0, 0.625f, 0.375f, 1)]
  [InlineData("iiex:bandedbrick-lined-red-n", 0, 0, 1, 1)]
  [InlineData("iiex:bandedbrick-linedcorner-red-n", 0, 0, 1, 1)]
  [InlineData("iiex:bandedbrick-linedface-red-n", 0, 0, 1, 1)]
  [InlineData("iiex:bandedbrick-linedtop-red-n", 0, 0, 1, 1)]
  [InlineData("iiex:hoopedbrick-linedface-red-n", 0, 0, 1, 1)]
  // Fails when a thin brick is as solid as the whole cell, or a lined one is not.
  public void A_kind_has_the_boxes_of_its_brick(
    string code,
    float x1,
    float z1,
    float x2,
    float z2
  ) {
    Block block = Get(code);

    foreach (
      Cuboidf[] boxes in new[] { block.CollisionBoxes, block.SelectionBoxes }
    ) {
      Cuboidf box = Assert.Single(boxes);
      Assert.Equal(
        (x1, 0f, z1, x2, 1f, z2),
        (box.X1, box.Y1, box.Z1, box.X2, box.Y2, box.Z2)
      );
    }
  }

  [Theory]
  [InlineData("iiex:bandedbrick-face-red-n", false)]
  [InlineData("iiex:bandedbrick-thin-red-n", false)]
  [InlineData("iiex:bandedbrick-lined-red-n", false)]
  [InlineData("iiex:bandedbrick-plain-red", true)]
  // Fails when a sided banded brick culls its neighbours' faces again, or the plain one stops.
  public void A_sided_banded_brick_is_solid_and_not_opaque(
    string code,
    bool opaque
  ) {
    Block block = Get(code);

    Assert.True(block.SideSolid.All);
    Assert.Equal(opaque, block.SideOpaque.All);
  }

  [Theory]
  [InlineData(BandedBrick.Lined, 0)]
  [InlineData(BandedBrick.LinedCorner, 0)]
  [InlineData(BandedBrick.LinedFace, 1)]
  [InlineData(BandedBrick.LinedTop, 0)]
  [InlineData(BandedBrick.Thin, 1)]
  [InlineData(BandedBrick.ThinCorner, 1)]
  // Fails when a lined kind with no band pays one, or a banded kind pays none.
  public void A_kind_is_paid_in_its_bands(string kind, int bands) =>
    Assert.Equal(bands, BandedBrick.Bands(kind));

  // Fails when the lining takes a common brick that has no lining (mutant: the tiers dropped from the plain banded
  // kind) or loses a lined kind.
  [Theory]
  [InlineData("game:refractorybricks-good-tier1", true)]
  [InlineData("iiex:bandedbrick-face-tier2-n", true)]
  [InlineData("iiex:bandedbrick-lined-red-n", true)]
  [InlineData("iiex:bandedbrick-linedcorner-fire-w", true)]
  [InlineData("iiex:bandedbrick-linedface-clinkerrough-s", true)]
  [InlineData("iiex:bandedbrick-linedtop-red-n", false)]
  [InlineData("iiex:bandedbrick-plain-red", false)]
  [InlineData("iiex:bandedbrick-face-fire-n", false)]
  [InlineData("game:claybricks-good-fire", false)]
  [InlineData("game:brickcourse-four-running-black", false)]
  public void The_lining_takes_lined_and_refractory_brick_only(
    string code,
    bool taken
  ) =>
    Assert.Equal(
      taken,
      WildcardUtil.Match(
        new AssetLocation(IiexCodes.Lining),
        new AssetLocation(code)
      )
    );

  // Fails when a stack cell takes a lined kind (mutant: the stack's kinds widened to any word).
  [Theory]
  [InlineData(IiexCodes.Stack)]
  [InlineData(IiexCodes.StackFill)]
  public void The_stack_refuses_a_lined_brick(string cell) {
    foreach (string kind in BandedBrick.LinedKinds)
      Assert.False(
        WildcardUtil.Match(
          new AssetLocation(cell),
          new AssetLocation($"iiex:bandedbrick-{kind}-red-n")
        ),
        kind
      );
  }

  // Fails when the hooped lined brick is dropped from IiexCodes.Lining.
  [Fact]
  public void The_lining_takes_the_hooped_lined_brick() =>
    Assert.True(
      WildcardUtil.Match(
        new AssetLocation(IiexCodes.Lining),
        Get("iiex:hoopedbrick-linedface-red-n").Code
      )
    );
}
