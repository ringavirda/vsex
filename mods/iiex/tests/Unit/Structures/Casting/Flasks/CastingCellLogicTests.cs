using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the sand meshes iiex's stations draw and the long flask's cope filling twin.</summary>
public class CastingCellLogicTests {
  private const string ClosedFilling =
    "iiex:casting/longflask-filling-castbellyhelvehelve";

  private static CastingStationKind Kind(string code) {
    Assert.True(CastingWork.TryStation(LoadShipped(), code, out var kind));
    return kind!;
  }

  [Theory]
  [InlineData("smallflask")]
  [InlineData("floorflask")]
  [InlineData("pitflask")]
  [InlineData("longflask")]
  // Fails when a station's catalogue row names another station's sand mesh.
  public void Each_station_draws_its_own_base_and_half_sand(string code) {
    CastingStationKind kind = Kind(code);

    Assert.Equal(
      $"iiex:casting/{code}-filling-base",
      SandStationLogic.FillingShape(kind, SandStationLevel.Full, false, null)
    );
    Assert.Equal(
      $"iiex:casting/{code}-filling-half",
      SandStationLogic.FillingShape(kind, SandStationLevel.Half, false, null)
    );
  }

  // Fails when a station repeats another's sand mesh or its base and half meshes are the same.
  [Fact]
  public void Every_station_has_its_own_base_and_half_sand() {
    var seen = new HashSet<string>();
    foreach (CastingStationKind kind in CastingWork.StationsOf(LoadShipped())) {
      Assert.NotEqual(kind.SandBase, kind.SandHalf);
      Assert.True(
        seen.Add(kind.SandBase),
        $"{kind.Code} repeats {kind.SandBase}"
      );
      Assert.True(
        seen.Add(kind.SandHalf),
        $"{kind.Code} repeats {kind.SandHalf}"
      );
    }
  }

  private static void AssertShipped(string shape) {
    string file = Path.Combine(
      System.AppContext.BaseDirectory,
      "assets",
      "iiex",
      "shapes",
      shape["iiex:".Length..].Replace('/', Path.DirectorySeparatorChar)
        + ".json"
    );
    Assert.True(File.Exists(file), $"no shipped shape for {shape}");
  }

  [Fact]
  // Fails when a station's sand mesh, a closed pattern's drag filling or the cope filling that goes with it is not shipped.
  public void Every_filling_shape_is_a_shipped_shape() {
    foreach (CastingStationKind kind in CastingWork.StationsOf(LoadShipped())) {
      AssertShipped(kind.SandBase);
      AssertShipped(kind.SandHalf);
    }

    string[] closed = [.. CastingJobSpecs.ClosedShapes()];
    Assert.NotEmpty(closed);
    foreach (string shape in closed) {
      AssertShipped(shape);
      AssertShipped(CastingCellLogic.CopeFillingShape(shape));
    }
  }

  [Fact]
  // Fails when the cope filling is looked up under another name than the closed drag filling's twin.
  public void A_closed_drag_filling_has_its_cope_filling_twin() {
    Assert.Equal(
      "iiex:casting/longflask-cope-filling-castbellyhelvehelve",
      CastingCellLogic.CopeFillingShape(ClosedFilling)
    );
  }

  private static JobRegistry LoadShipped() => CastingStationSeeds.Load();

  /// <summary>The station each flask def names, keyed by the variant wildcard that picks it ("*" when it names one for all).</summary>
  private static Dictionary<string, string> StationsOf(ExBlockDef def) {
    var found = new Dictionary<string, string>();
    JToken attributes = def.ToJson()["attributes"]!;
    if (attributes["sandStation"] is { } one)
      found["*"] = (string)one["station"]!;
    if (attributes["sandStationByType"] is JObject byType)
      foreach (var pair in byType)
        found[pair.Key] = (string)pair.Value!["station"]!;
    return found;
  }

  // Fails when a station's catalogue row names any sand but iiex's green sand, e.g. a vanilla sand family in the floor flask's row.
  [Fact]
  public void Every_shipped_station_rams_only_iiex_green_sand() {
    JobRegistry registry = LoadShipped();
    IReadOnlyList<CastingStationKind> stations = CastingWork.StationsOf(
      registry
    );

    Assert.Equal(
      ["iiex:floorflask", "iiex:longflask", "iiex:pitflask", "iiex:smallflask"],
      stations.Select(k => k.Code).Order()
    );
    Assert.All(stations, kind => Assert.Equal("iiex:greensand", kind.SandItem));
  }

  // Fails when a flask block names another flask's station, e.g. the floor and pit variants of the floor flask swapped.
  [Fact]
  public void Each_flask_block_names_its_registered_station() {
    JobRegistry registry = LoadShipped();

    Assert.Equal(
      new Dictionary<string, string> { ["*"] = "smallflask" },
      StationsOf(BlockSandCastingSmallFlask.Definitions("iiex").Single())
    );
    Assert.Equal(
      new Dictionary<string, string> {
        ["*-floor-*"] = "floorflask",
        ["*-pit-*"] = "pitflask",
      },
      StationsOf(BlockSandCastingFloorFlask.Definitions("iiex").Single())
    );
    Assert.Equal(
      new Dictionary<string, string> { ["*"] = "longflask" },
      StationsOf(BlockSandCastingLongFlask.Definitions("iiex").Single())
    );
    foreach (
      ExBlockDef def in new[]
      {
        BlockSandCastingSmallFlask.Definitions("iiex").Single(),
        BlockSandCastingFloorFlask.Definitions("iiex").Single(),
        BlockSandCastingLongFlask.Definitions("iiex").Single(),
      }
    )
      Assert.All(
        StationsOf(def).Values,
        code => Assert.True(CastingWork.TryStation(registry, code, out _), code)
      );
  }
}
