using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

public class ShaftFitGhostTests {
  private static readonly string Shapes = Path.Combine(
    RepoPaths.Root,
    "mods",
    "iiex",
    "assets",
    "iiex",
    "shapes",
    "mpenergy"
  );

  // Fails when the ghost of a pulley or a line gear takes in the shaft it is fitted on, or is left to the fitted
  // block's whole mesh.
  [Theory]
  [InlineData("shaft-pulley1", false, "Pulley")]
  [InlineData("shaft-pulley2", false, "Pulley")]
  [InlineData("shaft-linegear16", true, "Wheel")]
  public void The_ghost_of_a_fitted_part_leaves_out_the_shaft(
    string shape,
    bool linegear,
    string part
  ) {
    string text = File.ReadAllText(Path.Combine(Shapes, shape + ".json"));
    BlockCastIronShaft result = linegear
      ? new BlockCastIronLineGearShaft()
      : new BlockCastIronPulleyShaft();
    result.Code = new AssetLocation("iiex", shape);
    result.Shape = new CompositeShape {
      Base = new AssetLocation("iiex", "mpenergy/" + shape),
    };
    var capi = Substitute.For<ICoreClientAPI>();
    capi.ObjectCache.Returns(new Dictionary<string, object>());
    ITesselatorAPI tesselator = DrawTesselator.OfShapeJson(text);
    capi.Tesselator.Returns(tesselator);
    var alone = JObject.Parse(text);
    alone["elements"] = new JArray(
      alone["elements"]!.Where(e => (string?)e["name"] == part)
    );
    DrawTesselator
      .OfShapeJson(alone.ToString())
      .TesselateBlock(result, out MeshData expected);

    IReadOnlyList<HandFitMesh>? ghost = (
      (IHandFitTarget)new BlockCastIronShaft()
    ).FitGhost(capi, new BlockPos(0, 0, 0), result);

    Assert.True(expected.VerticesCount > 0);
    Assert.Equal(
      expected.VerticesCount,
      Assert.Single(ghost!).Mesh.VerticesCount
    );
  }
}
