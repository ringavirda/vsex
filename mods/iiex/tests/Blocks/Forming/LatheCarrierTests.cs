using System.IO;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The carriers the lathe's between-centres mounts name: the one drawn with a mounted piece, and the shape
/// asset each location resolves to.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheCarrierTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _stations;

  public LatheCarrierTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
  }

  // Fails when the screw blank's mount names no carrier (mutant: the carrier key removed from rollingmill-screwblank in lathe.json).
  [Fact]
  public void A_screw_blank_is_drawn_with_its_carrier() {
    LatheStationTests.Stand s = _stations.Stood(
      true,
      ToolJobBridge.ShippedCuts("iiex:rollingmill-screwblank")
    );

    _stations.Mount(s, "iiex:rollingmill-screwblank");

    Assert.Equal(
      "iiex:rollingmill-screwblank",
      s.Lathe.MountedDraw()?.Piece.Collectible.Code.ToString()
    );
    Assert.Equal("iiex:lathe/carrier-s", s.Lathe.MountedDraw()?.Carrier);
  }

  // Fails when a faceplate mount is given a carrier (mutant: a carrier key added to bush-brass in lathe.json).
  [Fact]
  public void A_bush_is_drawn_without_a_carrier() {
    LatheStationTests.Stand s = _stations.Stood(
      true,
      ToolJobBridge.ShippedCuts("iiex:bush-brass")
    );

    _stations.Mount(s, "iiex:bush-brass");

    Assert.Equal(
      "iiex:bush-brass",
      s.Lathe.MountedDraw()?.Piece.Collectible.Code.ToString()
    );
    Assert.Null(s.Lathe.MountedDraw()?.Carrier);
  }

  // Fails when a carrier location names no shape asset (mutant: carrier-l misspelt in lathe.json).
  [Fact]
  public void Every_carrier_location_resolves_to_a_shape_asset() {
    Assert.True(TestKinds.TryGet("iiex:lathe", out MachineKind? kind));
    string[] carriers = kind!
      .Mounts.Select(m => m.Carrier)
      .OfType<string>()
      .Distinct()
      .ToArray();

    Assert.Equal(3, carriers.Length);
    foreach (string carrier in carriers) {
      var location = new AssetLocation(carrier);
      Assert.True(
        File.Exists(
          Path.Combine(
            RepoPaths.Assets(location.Domain),
            "shapes",
            location.Path + ".json"
          )
        ),
        carrier
      );
    }
  }
}
