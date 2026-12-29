using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The frame of a puddling furnace part, on both hands.</summary>
public class PuddlingFrameTests {
  private static readonly BlockPos Principal = new(10, 5, 20);

  [Theory]
  [InlineData(0, false)]
  [InlineData(90, false)]
  [InlineData(180, false)]
  [InlineData(270, false)]
  [InlineData(0, true)]
  [InlineData(90, true)]
  [InlineData(180, true)]
  [InlineData(270, true)]
  // Fails when Local does not take back the turn or the hand (mutant: Local without Reflect).
  public void Local_undoes_At(int angle, bool mirrored) {
    var frame = new PuddlingFrame(angle, mirrored);
    var drawn = new Vec3i(2, 1, -1);

    Assert.Equal(drawn, frame.Local(Principal, frame.At(Principal, drawn)));
  }

  [Fact]
  // Fails when a cell or a side is turned before it is reflected, or a cell is reflected as a point.
  public void A_mirrored_cell_and_side_reflect_then_turn() {
    var frame = new PuddlingFrame(90, true);

    Assert.Equal(new Vec3i(-1, 1, 2), frame.Offset(new Vec3i(2, 1, -1)));
    Assert.Equal(
      new BlockPos(9, 6, 22),
      frame.At(Principal, new Vec3i(2, 1, -1))
    );
    Assert.Equal("s", frame.Side("e"));
    Assert.Equal("w", frame.Side("n"));
    Assert.Equal("n", new PuddlingFrame(90, false).Side("e"));
  }

  [Fact]
  // Fails when a point is reflected as a cell, a box's ends are not swapped or a speed keeps its sign.
  public void A_mirrored_point_reflects_about_the_cell_middle() {
    var frame = new PuddlingFrame(90, true);
    var drawn = new FlameLick(
      new Vec3d(-1.0, 2.0, -0.7),
      new Vec3d(-0.75, 2.5, -0.3),
      new Vec3f(0.5f, -1f, 0.1f),
      new Vec3f(1.5f, -0.5f, 0.2f),
      0.6f,
      1f,
      2f
    );

    FlameLick lick = frame.Lick(drawn);

    Assert.Equal((1.75, 2.0, -0.7), (lick.Min.X, lick.Min.Y, lick.Min.Z));
    Assert.Equal((2.0, 2.5, -0.3), (lick.Max.X, lick.Max.Y, lick.Max.Z));
    Assert.Equal(
      (-1.5f, -1f, 0.1f),
      (lick.MinVelocity.X, lick.MinVelocity.Y, lick.MinVelocity.Z)
    );
    Assert.Equal(
      (-0.5f, -0.5f, 0.2f),
      (lick.MaxVelocity.X, lick.MaxVelocity.Y, lick.MaxVelocity.Z)
    );
    Assert.Equal((1.75, -1.0, 3.0, 0.0), frame.Plan((-2.0, -1.0, -0.75, 0.0)));
    Assert.Same(drawn.Min, new PuddlingFrame(90, false).Lick(drawn).Min);
  }

  [Theory]
  [InlineData("casingcornere", "casingcornerw")]
  [InlineData("casingcornertopw", "casingcornertope")]
  [InlineData("stackfootcolumntopcornere", "stackfootcolumntopcornerw")]
  [InlineData("casingoff", "casingoffmirror")]
  [InlineData("casingrodonly", "casingrodonlymirror")]
  [InlineData("stackfootframe", "stackfootframe")]
  [InlineData("casing", "casing")]
  // Fails when a pair keeps its letter, or a kind that is its own reflection is renamed.
  public void A_kind_takes_its_reflection(string drawn, string mirrored) {
    Assert.Equal(mirrored, new PuddlingFrame(0, true).KindDrawn(drawn));
    Assert.Equal(drawn, new PuddlingFrame(0, false).KindDrawn(drawn));
  }

  [Theory]
  [InlineData("puddlinghearth", false)]
  [InlineData("puddlinghearthmirror", true)]
  // Fails when the hand or the turn is not read off the block's variants.
  public void The_frame_is_read_off_the_block(string type, bool mirrored) {
    Block block = TestBlocks.Configure(
      new Block(),
      $"iiex:furnace-{type}-w",
      1,
      ("type", type),
      ("side", "west")
    );

    Assert.Equal(new PuddlingFrame(90, mirrored), PuddlingFrame.Of(block));
  }
}
