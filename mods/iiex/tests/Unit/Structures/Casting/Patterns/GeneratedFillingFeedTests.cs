using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cuts of generated fillings, read off the pour slots the shape tool wrote: the floor, pit, open long and
/// closed long flask, each on the left and the right, copied to <c>tests/Data/pourfeeds</c>.</summary>
public class GeneratedFillingFeedTests {
  private const double Tolerance = 1e-4;

  // Sand of each station and mould in voxels: x1, y1, z1, x2, y2, z2 of the sand's footprint, its floor, and the height
  // the cuts and the cope's riser and sprue reach.
  private static readonly Dictionary<string, double[]> Sand = new() {
    ["floor/open"] = [2, 2, -14, 30, 14, 14],
    ["pit/open"] = [2, -30, -14, 30, 14, 14],
    ["long/open"] = LongSand(),
    ["long/closed"] = LongSand(),
  };

  // The sand of a shipped open filling, whose cuts are fed at both ends of the bed: the drawn extent of its blocks.
  private static double[] LongSand() {
    ShapeElement[] sand =
    [
      .. FlaskTapTests
        .Drawn("longflask-filling-castslab")
        .Elements.Where(e => e.Name.StartsWith("Sand")),
    ];
    return
    [
      .. Enumerable.Range(0, 3).Select(i => sand.Min(e => e.From[i])),
      .. Enumerable.Range(0, 3).Select(i => sand.Max(e => e.To[i])),
    ];
  }

  public static IEnumerable<object[]> Fixtures() =>
    Directory
      .EnumerateFiles(FixtureDir, "*.json")
      .Order()
      .Select(f => new object[] { Path.GetFileName(f) });

  // One edge a cut of the floor flask is moved past, by the index of its box: x1, y1, z1 below the sand, x2, z2 beyond it.
  private static readonly Dictionary<int, double> Past = new() {
    [0] = 1,
    [1] = 1,
    [2] = -15,
    [3] = 31,
    [5] = 15,
  };

  public static IEnumerable<object[]> Tapped() =>
    Fixtures().Where(f => Cuts(Pour((string)f[0])).Any(c => c.Kind == "tap"));

  private static string FixtureDir =>
    Path.Combine(RepoPaths.Mod("iiex"), "tests", "Data", "pourfeeds");

  private static JObject Pour(string file) =>
    (JObject)
      JObject.Parse(File.ReadAllText(Path.Combine(FixtureDir, file)))["pour"]!;

  private static string Key(JObject pour) =>
    $"{(string)pour["station"]!}/{(string)pour["mould"]!}";

  private static IEnumerable<(string Kind, double[] Box)> Cuts(JObject pour) =>
    ((JArray)pour["feeds"]!)
      .Where(f => f["boxes"] is not null)
      .SelectMany(f =>
        ((JArray)f["boxes"]!).Select(b =>
          ((string)f["kind"]!, b.Select(v => (double)v).ToArray())
        )
      );

  internal static IEnumerable<string> OutsideSand(JObject pour) {
    double[] s = Sand[Key(pour)];
    return Cuts(pour)
      .Where(c =>
        c.Box[0] < s[0] - Tolerance
        || c.Box[3] > s[3] + Tolerance
        || c.Box[2] < s[2] - Tolerance
        || c.Box[5] > s[5] + Tolerance
        || c.Box[1] < s[1] - Tolerance
      )
      .Select(c => $"{c.Kind} {string.Join(", ", c.Box)} leaves the sand");
  }

  internal static IEnumerable<string> OverTop(JObject pour) {
    double top = Sand[Key(pour)][4];
    return Cuts(pour)
      .Where(c => c.Box[4] > top + Tolerance)
      .Select(c =>
        $"{c.Kind} {string.Join(", ", c.Box)} tops the sand at {top}"
      );
  }

  // Fails when the check lets a cut through that starts or ends outside the sand's footprint or below its floor.
  [Theory]
  [MemberData(nameof(Fixtures))]
  public void Every_cut_lies_in_the_sand(string file) =>
    Assert.Empty(OutsideSand(Pour(file)));

  // Fails when the check lets a cut through that stands over the sand's top, 14 in the floor and pit flasks and the rim less 2 in the long.
  [Theory]
  [MemberData(nameof(Fixtures))]
  public void No_cut_stands_over_the_sands_top(string file) =>
    Assert.Empty(OverTop(Pour(file)));

  // Fails when the two checks read a cut in the wrong axis or let one past an edge by more than the tolerance.
  [Fact]
  public void A_cut_past_the_sand_or_over_its_top_is_refused() {
    JObject pour = Pour("floor-castgratebars-left.json");

    foreach (int i in new[] { 0, 1, 2, 3, 5 }) {
      JObject moved = (JObject)pour.DeepClone();
      JArray at = (JArray)
        ((JArray)moved["feeds"]!).First(f => (string)f["kind"]! == "runner")[
          "boxes"
        ]![0]!;
      at[i] = Past[i];
      Assert.Single(OutsideSand(moved));
    }

    JObject tall = (JObject)pour.DeepClone();
    (
      (JArray)
        ((JArray)tall["feeds"]!).First(f => (string)f["kind"]! == "runner")[
          "boxes"
        ]![0]!
    )[4] = 14.001;
    Assert.Single(OverTop(tall));
    Assert.Empty(OutsideSand(tall));
  }

  // Fails when the stream falls anywhere but into the first tap's cup, or the canal's metal does not run from the flask's face
  // to the stream's top as wide as the cup (mutant: CanalFaceZ 15; the hole dropped from CupSpout).
  [Theory]
  [MemberData(nameof(Tapped))]
  public void The_stream_falls_into_the_first_taps_cup(string file) {
    JObject pour = Pour(file);
    double[] cup = Cuts(pour).First(c => c.Kind == "tap").Box;

    MoltenSpout spout = BlockEntitySandCastingCell.CupSpout(
      new Cuboidf(
        (float)cup[0],
        (float)cup[1],
        (float)cup[2],
        (float)cup[3],
        (float)cup[4],
        (float)cup[5]
      )
    );

    Assert.Equal((cup[0] + cup[3]) / 2, spout.Lip.X, 1e-3);
    Assert.Equal((cup[2] + cup[5]) / 2, spout.Lip.Z, 1e-3);
    Assert.Equal(Sand[Key(pour)][4] + 1, spout.Lip.Y, 1e-3);
    Assert.Equal(cup[1], spout.Landing, 1e-3);
    Assert.Equal(cup[3] - cup[0], spout.Width, 1e-3);

    Assert.NotNull(spout.SurfaceBox);
    Cuboidf run = spout.SurfaceBox!;
    Assert.Equal(cup[0], run.X1, 1e-3);
    Assert.Equal(cup[3], run.X2, 1e-3);
    Assert.Equal(16f, run.Z2, 1e-3);
    Assert.Equal(spout.Lip.Z - spout.Depth / 2f, run.Z1, 1e-3);
    Assert.Equal(cup[4], run.Y1, 1e-3);
    Assert.Equal(spout.Lip.Y + MoltenSpout.SurfaceLift, run.Y2, 1e-3);
  }

  private static IEnumerable<string> Closed() =>
    Directory
      .EnumerateFiles(FixtureDir, "long-*.json")
      .Select(Path.GetFileName)
      .Where(f => (string)Pour(f!)["mould"]! == "closed")!;

  // Fails when the long flask is parted anywhere but at the top of its drag, where the gates end, the sprue crosses to
  // the cope and the risers start.
  [Fact]
  public void The_parting_is_the_top_of_the_drag_the_gates_end_at() {
    string[] closed = [.. Closed()];
    Assert.NotEmpty(closed);
    foreach (string file in closed) {
      JObject pour = Pour(file);
      double[][] gates =
      [
        .. Cuts(pour).Where(c => c.Kind == "gate").Select(c => c.Box),
      ];
      Assert.Equal(
        BlockEntitySandCastingLongFlask.Parting,
        gates.Max(g => g[4]),
        Tolerance
      );
      double[] sprue = Cuts(pour).Single(c => c.Kind == "sprue").Box;
      Assert.True(sprue[1] < BlockEntitySandCastingLongFlask.Parting, file);
      Assert.True(sprue[4] > BlockEntitySandCastingLongFlask.Parting, file);
      Assert.All(
        Cuts(pour).Where(c => c.Kind == "riser"),
        r =>
          Assert.True(
            r.Box[1] >= BlockEntitySandCastingLongFlask.Parting - Tolerance,
            file
          )
      );
    }
  }

  // Fails when a long flask with its cope open is not parted at the drag's top, or with it fitted or none is.
  [Fact]
  public void A_long_flask_is_parted_only_while_its_cope_is_open() {
    var cell = (BlockEntitySandCastingLongFlask)
      CastingCellScenes.RammedFullLongFlask().Cell;
    var parted = new Func<float?>(() =>
      (float?)ReflectionHelpers.GetProperty(cell, "PartedAt")
    );

    Assert.Null(parted());
    ReflectionHelpers.SetField(cell, "_copeOpen", true);
    Assert.Equal(BlockEntitySandCastingLongFlask.Parting, parted());
  }
}
