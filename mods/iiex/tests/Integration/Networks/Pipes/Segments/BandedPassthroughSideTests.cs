using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Pipes.Segments;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The side a banded passthrough shows its band on: the face of the block that is outside the structure.</summary>
public class BandedPassthroughSideTests {
  private static readonly BlockPos At = new(10, 10, 10);

  private static (TestWorld World, Block Pass) Stand(
    string orientation,
    params BlockFacing[] solid
  ) {
    TestWorld world = new();
    Block pass = TestBlocks.Configure(
      new BlockPipePassthrough(),
      $"iiex:pipe-cast-passthrough-red-{orientation}",
      900,
      ("orientation", orientation)
    );
    world.Register(pass);
    world.Place(At, pass);
    Block wall = TestBlocks.Configure(new Block(), "game:wall", 901);
    wall.SideSolid = new SmallBoolArray(0x3F);
    world.Register(wall);
    foreach (BlockFacing face in solid)
      world.Place(At.AddCopy(face), wall);
    return (world, pass);
  }

  // Fails when a we passthrough picks its side by order alone: with the west neighbour solid the band must go east
  // (mutant: SideOf returns the first candidate whatever is open).
  [Theory]
  [InlineData("west", "e")]
  [InlineData("east", "w")]
  public void We_BandsTheOpenPipeFace(string solid, string side) {
    var (world, pass) = Stand("we", BlockFacing.FromCode(solid));

    Assert.Equal(
      side,
      BandedPassthrough.SideOf(world.Accessor, At, pass, null)
    );
  }

  // Fails when a ns passthrough ignores the south neighbour, or reads the east and west faces: solid south bands
  // north and solid north bands south (mutant: the ns candidates become west and east).
  [Theory]
  [InlineData("north", "s")]
  [InlineData("south", "n")]
  public void Ns_BandsTheOpenPipeFace(string solid, string side) {
    var (world, pass) = Stand("ns", BlockFacing.FromCode(solid));

    Assert.Equal(
      side,
      BandedPassthrough.SideOf(world.Accessor, At, pass, null)
    );
  }

  // Fails when a ud passthrough takes a pipe face, or the first side whatever is open: with three sides solid the
  // band goes on the fourth (mutant: the ud candidates become the order n, w, s, e without the open test).
  [Theory]
  [InlineData("north", "n")]
  [InlineData("east", "e")]
  [InlineData("south", "s")]
  [InlineData("west", "w")]
  public void Ud_BandsTheOpenSide(string open, string side) {
    BlockFacing[] solid =
    [
      .. BlockFacing.HORIZONTALS.Where(f => f.Code != open),
    ];
    var (world, pass) = Stand("ud", solid);

    Assert.Equal(
      side,
      BandedPassthrough.SideOf(world.Accessor, At, pass, null)
    );
  }

  // Fails when no side is open and the pick is empty or off the orientation's faces (mutant: the fallback returns
  // "n" for every orientation).
  [Theory]
  [InlineData("ns", "n")]
  [InlineData("we", "w")]
  public void Enclosed_FallsBackToTheFirstFace(string orientation, string side) {
    var (world, pass) = Stand(orientation, BlockFacing.HORIZONTALS);

    Assert.Equal(
      side,
      BandedPassthrough.SideOf(world.Accessor, At, pass, null)
    );
  }

  // Fails when a neighbour whose chunk is not loaded reads as open air (mutant: SideOf without the chunk test). The
  // passthrough stands on its chunk's west edge.
  [Theory]
  [InlineData(false, "e")]
  [InlineData(true, "w")]
  public void An_unloaded_neighbour_is_taken_only_when_no_other_side_is_open(
    bool eastSolid,
    string side
  ) {
    var (world, pass) = Stand("we");
    BlockPos edge = new(64, 10, 10);
    world.Place(edge, pass);
    if (eastSolid) {
      Block wall = TestBlocks.Configure(new Block(), "game:wall", 901);
      wall.SideSolid = new SmallBoolArray(0x3F);
      world.Place(edge.AddCopy(BlockFacing.EAST), wall);
    }
    world.UnloadChunkAt(edge.AddCopy(BlockFacing.WEST));

    Assert.Equal(
      side,
      BandedPassthrough.SideOf(world.Accessor, edge, pass, null)
    );
  }

  // Fails when the plain code loses its side or keeps it: the crowbar would exchange for a code that is no block.
  [Fact]
  public void PlainOf_DropsTheSide() {
    Block banded = TestBlocks.Configure(
      new BlockPipePassthrough(),
      "iiex:pipe-cast-passthroughbanded-red-we-e",
      902
    );

    Assert.Equal(
      "iiex:pipe-cast-passthrough-red-we",
      BandedPassthrough.PlainOf(banded)!.ToString()
    );
  }

  // Fails when the banded definition turns a side to the wrong shape or leaves an impossible side as a block:
  // eight shapes, one per side its orientation can take, and the other four skipped.
  [Fact]
  public void Definition_TurnsEachSide() {
    JObject json = CastPipeDefinitions
      .Definitions("iiex")
      .Single(d => d.ToJson()["shapebytype"]!.ToString().Contains("banded"))
      .ToJson();
    JObject shapes = (JObject)json["shapebytype"]!;

    Assert.Equal(180, (int)shapes["*-passthroughbanded-*-ns-s"]!["rotateY"]!);
    Assert.Equal(270, (int)shapes["*-passthroughbanded-*-we-e"]!["rotateY"]!);
    Assert.Equal(90, (int)shapes["*-passthroughbanded-*-ud-e"]!["rotateZ"]!);
    Assert.Equal(
      [
        "*-passthroughbanded-*-ns-e",
        "*-passthroughbanded-*-ns-w",
        "*-passthroughbanded-*-we-n",
        "*-passthroughbanded-*-we-s",
      ],
      json["skipVariants"]!.Select(t => (string)t!)
    );
  }
}
