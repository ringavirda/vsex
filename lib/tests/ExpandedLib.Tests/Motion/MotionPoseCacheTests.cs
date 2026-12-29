using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Motion;

/// <summary>A shape's motion is read once per path and world.</summary>
[Collection("WorldState")]
public sealed class MotionPoseCacheTests {
  // Fails when the shape is read at every question, or a load start keeps the previous world's reading.
  [Fact]
  public void A_shape_is_read_once_per_path_until_the_next_world() {
    var path = new AssetLocation("exlib", "shapes/motionposecache.json");
    int reads = 0;
    Shape? Read(AssetLocation at) {
      reads++;
      return MotionPoseTests.PlainShape();
    }

    ShapeMotion? first = ShapeMotion.Of(path, Read);
    Assert.Same(first, ShapeMotion.Of(path.Clone(), Read));
    Assert.Equal(1, reads);

    ExWorldState.ResetOnLoad(new TestWorld().Api);
    Assert.NotSame(first, ShapeMotion.Of(path, Read));
    Assert.Equal(2, reads);
  }

  [Fact]
  public void A_missing_shape_has_no_motion() =>
    Assert.Null(
      ShapeMotion.Of(
        new AssetLocation("exlib", "shapes/nomotionposecache.json"),
        _ => null
      )
    );

  // Fails when a read that gave no shape answers for a later reader of the same path.
  [Fact]
  public void A_path_read_without_a_shape_is_read_again() {
    var path = new AssetLocation("exlib", "shapes/latemotionposecache.json");

    Assert.Null(ShapeMotion.Of(path, _ => null));
    Assert.NotNull(ShapeMotion.Of(path, _ => MotionPoseTests.PlainShape()));
  }
}
