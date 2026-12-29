using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The shape every block entity of a kind draws from.</summary>
public class SharedShapeTests {
  // Fails under: a shape parsed for each caller, or one path's shape answered for another.
  [Fact]
  public void A_path_is_parsed_once() {
    var world = new TestWorld();
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(_ => new Shape { Elements = [] });
    world
      .Api.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    var path = new AssetLocation("test:shapes/a.json");

    Shape? first = ExMeshCache.SharedShape(world.Api, path);

    Assert.NotNull(first);
    Assert.Same(first, ExMeshCache.SharedShape(world.Api, path.Clone()));
    Assert.NotSame(
      first,
      ExMeshCache.SharedShape(
        world.Api,
        new AssetLocation("test:shapes/b.json")
      )
    );
  }
}
