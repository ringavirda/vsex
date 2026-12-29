using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Where the floor, pit and long flasks feed: at the <c>Tap</c> and <c>Tap2</c> elements of the filling in hand, and for
/// a filling with none at the cut its station declares.
/// </summary>
public class FlaskTapTests {
  private const float FloorRim = 16f;
  private static readonly float[] FloorTap = [7f, 13f, 14f, 9f, 13.5f, 16f];
  private static readonly float[] PitTap2 = [0f, 13f, 7f, 2f, 13.5f, 9f];
  private static readonly float[] LongTap = [7f, -0.6f, 14f, 9f, -0.1f, 16f];
  private static readonly float[] LongTap2 = [7f, -0.6f, -64f, 9f, -0.1f, -62f];

  private static ShapeElement Element(string name, float[] box) =>
    new() {
      Name = name,
      From = [box[0], box[1], box[2]],
      To = [box[3], box[4], box[5]],
    };

  private static IAsset ShapeAsset(params ShapeElement[] taps) {
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<JsonSerializerSettings>())
      .Returns(
        new Shape {
          Elements =
          [
            Element("Sand1", [2f, 0f, 0f, 16f, 13f, 14f]),
            Element("Fill1", [2f, 13f, 0f, 30f, 14f, 14f]),
            .. taps,
          ],
        }
      );
    return asset;
  }

  private static void Serve(CastingCellScenes rig, params ShapeElement[] taps) {
    IAsset asset = ShapeAsset(taps);
    rig.World.Api.Assets.TryGet(
        Arg.Is<AssetLocation>(l => l.Path.StartsWith("shapes/casting/")),
        Arg.Any<bool>()
      )
      .Returns(asset);
  }

  /// <summary>The filling shape <paramref name="name"/> as iiex ships it.</summary>
  internal static Shape Drawn(string name) =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"{name}.json"
        )
      )
    )!;

  /// <summary>Serves the shipped filling <paramref name="name"/> for every casting shape.</summary>
  internal static void ServeDrawn(CastingCellScenes rig, string name) =>
    Serve(rig, [.. Drawn(name).Elements]);

  private static Cuboidf Lining(Shape drawn, string name) {
    ShapeElement e = drawn.Elements.Single(x => x.Name == name);
    return Box([
      .. e.From.Select(v => (float)v),
      .. e.To.Select(v => (float)v),
    ]);
  }

  private static bool IsRight(AssetLocation l) =>
    l.Path.EndsWith("-right.json");

  /// <summary>Serves the filling with <paramref name="left"/> and, when <paramref name="right"/> is not null, its <c>-right</c> twin with <paramref name="right"/>.</summary>
  private static void ServeSided(
    CastingCellScenes rig,
    ShapeElement[] left,
    ShapeElement[]? right
  ) {
    Serve(rig, left);
    if (right is null)
      return;
    IAsset twin = ShapeAsset(right);
    rig.World.Api.Assets.TryGet(
        Arg.Is<AssetLocation>(l => IsRight(l)),
        Arg.Any<bool>()
      )
      .Returns(twin);
    rig.World.Api.Assets.Exists(Arg.Is<AssetLocation>(l => IsRight(l)))
      .Returns(true);
  }

  private static IReadOnlyList<Cuboidf> Surfaces(
    BlockEntitySandCastingCell cell,
    int face
  ) =>
    (IReadOnlyList<Cuboidf>)
      ReflectionHelpers.Invoke(cell, "FeedSurfacesOf", face)!;

  private static Cuboidf Box(float[] b) =>
    new(b[0], b[1], b[2], b[3], b[4], b[5]);

  private static void Same(Cuboidf expected, Cuboidf actual) {
    Assert.Equal(expected.X1, actual.X1, 0.001f);
    Assert.Equal(expected.Y1, actual.Y1, 0.001f);
    Assert.Equal(expected.Z1, actual.Z1, 0.001f);
    Assert.Equal(expected.X2, actual.X2, 0.001f);
    Assert.Equal(expected.Y2, actual.Y2, 0.001f);
    Assert.Equal(expected.Z2, actual.Z2, 0.001f);
  }

  private static Cuboidf CupOf(float[] b, float rim) =>
    new(b[0] / 16f, b[1] / 16f, b[2] / 16f, b[3] / 16f, rim / 16f, b[5] / 16f);

  // Fails when the pit flask's feed surfaces and cups are not its filling's taps. Fails when face 0 takes the Tap2 element too, or face 1 takes the Tap element.
  [Fact]
  public void Open_filling_feeds_at_its_tap_cells() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    Serve(rig, Element("TapFloor", FloorTap), Element("Tap2Floor", PitTap2));
    var cell = (BlockEntitySandCastingFloorFlask)rig.Cell;

    Same(Box(FloorTap), Assert.Single(Surfaces(cell, 0)));
    Same(Box(PitTap2), Assert.Single(Surfaces(cell, 1)));
    Assert.Equal(2, cell.FeedSurfaces.Count);
    Same(CupOf(FloorTap, FloorRim), cell.CupBox!);
    Same(CupOf(PitTap2, FloorRim), Assert.Single(cell.ExtraCupBoxes));
  }

  // Fails when a long flask's open filling feeds anywhere but at its taps, at the south and north ends of the drag.
  [Fact]
  public void Open_long_filling_feeds_at_its_two_taps() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    Serve(rig, Element("TapFloor", LongTap), Element("Tap2Floor", LongTap2));
    var cell = (BlockEntitySandCastingLongFlask)rig.Cell;

    Same(Box(LongTap), Assert.Single(Surfaces(cell, 0)));
    Same(Box(LongTap2), Assert.Single(Surfaces(cell, 1)));
    Same(CupOf(LongTap, LongFlaskLayout.Rim), cell.CupBox!);
    Same(
      CupOf(LongTap2, LongFlaskLayout.Rim),
      Assert.Single(cell.ExtraCupBoxes)
    );
  }

  // Fails when the generated long filling of an open pour draws no Tap or Tap2 element: the long flask would draw
  // no feed, and the tap's floor is not where the lining stands.
  [Fact]
  public void The_generated_long_filling_gives_the_game_its_two_taps() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    Shape drawn = Drawn("longflask-filling-castlongflaskcopewest");
    Serve(rig, [.. drawn.Elements]);
    var cell = (BlockEntitySandCastingLongFlask)rig.Cell;

    Same(Lining(drawn, "Tap"), Assert.Single(Surfaces(cell, 0)));
    Same(Lining(drawn, "Tap2"), Assert.Single(Surfaces(cell, 1)));
  }

  // Fails when the small flask, which declares its cup, feeds at its filling's taps instead of its spout.
  [Fact]
  public void The_small_flask_feeds_along_its_spout() {
    var rig = CastingCellScenes.RammedFull();
    var cell = rig.Cell;

    Same(
      new Cuboidf(7f, 14f, 12f, 9f, 15f, 16f),
      Assert.Single(Surfaces(cell, 0))
    );
  }

  // Fails when a tapped filling's stream falls beside the tap, lands off the tap's feed floor, or starts anywhere but a
  // voxel over the sand's top.
  [Fact]
  public void A_tapped_filling_draws_its_stream_into_the_tap() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    Serve(rig, Element("TapFloor", FloorTap), Element("Tap2Floor", PitTap2));
    var cell = (BlockEntitySandCastingFloorFlask)rig.Cell;

    var spout = Assert.IsType<MoltenSpout>(cell.StreamSpout);
    Assert.Equal(8f, spout.Lip.X, 0.001f);
    Assert.Equal(15f, spout.Lip.Z, 0.001f);
    Assert.Equal(FloorTap[4], spout.Landing, 0.001f);
    Assert.Equal(15f, spout.Lip.Y, 0.001f);
    Assert.Same(spout, cell.StreamSpout);
    Assert.Equal(8f, spout.Hole!.X, 0.001f);
    Assert.Equal(14f, spout.Hole.Y, 0.001f);
    Assert.Equal(16f, spout.Hole.Z, 0.001f);
  }

  // Fails when the stream's run starts anywhere but the flask's face at the tap's own width: the right-hand twin's
  // tap stands 16 voxels over, and its run goes with it (mutant: CupSpout's hole x fixed at 8).
  [Fact]
  public void The_run_of_a_right_hand_tap_starts_at_the_face_in_front_of_it() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ServeDrawn(rig, "longflask-filling-castslab-right");

    var spout = Assert.IsType<MoltenSpout>(
      ((BlockEntitySandCastingLongFlask)rig.Cell).StreamSpout
    );
    Assert.Equal(24f, spout.Lip.X, 0.001f);
    Assert.Equal(24f, spout.Hole!.X, 0.001f);
    Assert.Equal(-2f, spout.Hole.Y, 0.001f);
    Assert.Equal(16f, spout.Hole.Z, 0.001f);
    Assert.Equal(16f, spout.SurfaceBox!.Z2, 0.001f);
    Assert.Equal(24f, (spout.SurfaceBox.X1 + spout.SurfaceBox.X2) / 2f, 0.001f);
  }

  // Fails when the long flask's stream starts at the floor flask's sand, 16 voxels too high, or falls from the lining's foot.
  [Fact]
  public void A_drawn_long_tap_takes_its_stream_from_the_drags_sand_top() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ServeDrawn(rig, "longflask-filling-castslab");

    var spout = Assert.IsType<MoltenSpout>(
      ((BlockEntitySandCastingLongFlask)rig.Cell).StreamSpout
    );
    Assert.Equal(-1f, spout.Lip.Y, 0.001f);
    Assert.Equal(-4f, spout.Landing, 0.001f);
  }

  // Fails when a filling with no tap takes a tap spout: the stream must keep the station's own.
  [Fact]
  public void A_filling_with_no_tap_keeps_the_station_spout() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    Serve(rig);

    Assert.Null(((BlockEntitySandCastingFloorFlask)rig.Cell).StreamSpout);
  }

  // Fails when a filling with no tap draws metal in a tap it does not show, or takes a pour off the station's cut.
  [Fact]
  public void A_filling_with_no_tap_is_poured_at_the_stations_cut() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    Serve(rig);
    var cell = (BlockEntitySandCastingFloorFlask)rig.Cell;

    Assert.Empty(cell.FeedSurfaces);
    Same(CupOf([7f, 12f, 12f, 9f, 14f, 14f], FloorRim), cell.CupBox!);
    Assert.Empty(cell.ExtraCupBoxes);
  }

  private static readonly float[] RightFloorTap =
  [
    23f,
    13f,
    14f,
    25f,
    13.5f,
    16f,
  ];

  private static CastingCellScenes PressedPitFlask(string type = "rollerblanks") {
    var rig = CastingCellScenes.RammedFullPitFlask();
    rig.Interact(rig.PatternStack(type, size: "pitflask", capacity: 200));
    return rig;
  }

  // Fails when the right feed side mirrors the left filling's taps on top of the right filling's own: the surfaces and
  // the cup sit at the mirror of the Tap element of the -right twin, not at it.
  [Fact]
  public void The_right_side_feeds_at_the_taps_its_right_filling_draws() {
    var rig = PressedPitFlask();
    ServeSided(
      rig,
      [Element("TapFloor", FloorTap), Element("Tap2Floor", PitTap2)],
      [Element("TapFloor", RightFloorTap), Element("Tap2Floor", PitTap2)]
    );
    ReflectionHelpers.SetField(rig.Cell, "_feedSide", FeedSide.Right);
    var cell = (BlockEntitySandCastingFloorFlask)rig.Cell;

    Same(Box(RightFloorTap), Assert.Single(Surfaces(cell, 0)));
    Same(CupOf(RightFloorTap, FloorRim), cell.CupBox!);
    Same(Box(PitTap2), Assert.Single(Surfaces(cell, 1)));
  }

  // Fails when a right feed side with no -right twin in the assets mirrors the left filling's taps: the left filling
  // is drawn in its place and feeds at its own Tap element.
  [Fact]
  public void The_right_side_without_a_right_filling_feeds_at_the_left_fillings_taps() {
    var rig = PressedPitFlask("tapfallback");
    rig.World.Log.Expect(
      EnumLogType.Warning,
      "tapfallback-typed1-right not found"
    );
    ServeSided(
      rig,
      [Element("TapFloor", FloorTap), Element("Tap2Floor", PitTap2)],
      null
    );
    ReflectionHelpers.SetField(rig.Cell, "_feedSide", FeedSide.Right);
    var cell = (BlockEntitySandCastingFloorFlask)rig.Cell;

    Same(Box(FloorTap), Assert.Single(Surfaces(cell, 0)));
    Same(CupOf(FloorTap, FloorRim), cell.CupBox!);
  }

  private static CastingCellScenes ClosedLongFlask() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ReflectionHelpers.SetField(rig.Cell, "_copeFitted", true);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);
    rig.Interact(
      rig.PatternStack(
        "castbellyhelvehelve",
        size: "longflask",
        capacity: 1200,
        outputQuantity: 2,
        mould: "closed"
      )
    );
    return rig;
  }

  // Fails when closed long work reads its tap from the drag's filling, or feeds at a Tap2 element.
  [Fact]
  public void Closed_long_work_feeds_at_the_tap_of_its_cope() {
    var rig = ClosedLongFlask();
    Serve(rig);
    IAsset cope = ShapeAsset(
      Element("TapFloor", LongTap),
      Element("Tap2Floor", LongTap2)
    );
    rig.World.Api.Assets.TryGet(
        Arg.Is<AssetLocation>(l => l.Path.Contains("longflask-cope-filling-")),
        Arg.Any<bool>()
      )
      .Returns(cope);
    var cell = (BlockEntitySandCastingLongFlask)rig.Cell;
    Assert.Equal(MouldKind.Closed, cell.Spec!.Mould);

    Same(Box(LongTap), Assert.Single(Surfaces(cell, 0)));
    Assert.Empty(Surfaces(cell, 1));
    Same(CupOf(LongTap, LongFlaskLayout.Rim), cell.CupBox!);
    Assert.Empty(cell.ExtraCupBoxes);
  }

  // Fails when closed long work whose cope draws no tap is poured anywhere but at the station's cut.
  [Fact]
  public void Closed_long_work_with_no_tap_is_poured_at_the_stations_cut() {
    var rig = ClosedLongFlask();
    Serve(rig);
    var cell = (BlockEntitySandCastingLongFlask)rig.Cell;
    Assert.Equal(MouldKind.Closed, cell.Spec!.Mould);

    Assert.Empty(cell.FeedSurfaces);
    Same(
      CupOf([7f, -4f, 13.6f, 9f, -2f, 15.6f], LongFlaskLayout.Rim),
      cell.CupBox!
    );
    Assert.Empty(cell.ExtraCupBoxes);
  }

  // Fails when the floor depth gets the pit's west launder face again, or the pit loses it, or the floor loses either
  // cell of its one face, or the floor feeds at a Tap2 element its filling carries.
  [Fact]
  public void Floor_flask_has_one_launder_face_at_either_cell() {
    var floor = CastingCellScenes.RammedFullFloorFlask();
    Serve(floor, Element("TapFloor", FloorTap), Element("Tap2Floor", PitTap2));
    var pit = CastingCellScenes.RammedFullPitFlask();

    IReadOnlyList<LaunderFace> floorFaces =
      BlockEntitySandStation.LaunderFacesOf(floor.Cell.Block);
    Assert.Equal(
      [FeedSide.Left, FeedSide.Right],
      floorFaces.Select(f => f.Side)
    );
    Assert.Single(floorFaces.Select(f => f.Facing).Distinct());
    Assert.Equal(
      3,
      BlockEntitySandStation.LaunderFacesOf(pit.Cell.Block).Count
    );
    Assert.Empty(Surfaces(floor.Cell, 1));
    Assert.Single(floor.Cell.FeedSurfaces);
    Assert.Empty(floor.Cell.ExtraCupBoxes);
  }

  // Fails when the second tap draws no run of its own, from the pit canal at the flask's west face along x to the stream's far
  // face (mutant: CupSpout's alongX fixed false; SecondCanalFace's x moved to 1).
  [Fact]
  public void The_pits_second_tap_pours_from_its_west_face_along_x() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    ServeDrawn(rig, "pitflask-filling-castgratebars");
    var cell = (BlockEntitySandCastingFloorFlask)rig.Cell;

    var spout = Assert.IsType<MoltenSpout>(cell.SecondSpout);

    Assert.Equal(3f, spout.Lip.X, 0.001f);
    Assert.Equal(8f, spout.Lip.Z, 0.001f);
    Assert.Equal(15f, spout.Lip.Y, 0.001f);
    Assert.Equal(12f, spout.Landing, 0.001f);
    Assert.Equal(1f, spout.Width, 0.001f);
    Assert.Equal(2f, spout.Depth, 0.001f);
    Assert.Equal(0f, spout.Hole!.X, 0.001f);
    Assert.Equal(14f, spout.Hole.Y, 0.001f);
    Assert.Equal(8f, spout.Hole.Z, 0.001f);
    Cuboidf run = spout.SurfaceBox!;
    Same(Box([0f, 14f, 7f, 3.5f, 15f + MoltenSpout.SurfaceLift, 9f]), run);
    Assert.Same(spout, cell.SecondSpout);
    Assert.NotSame(spout, cell.StreamSpout);
  }

  // Fails when the long flask's second run starts anywhere but the drag's far end, at the tap's own width (mutant:
  // SecondCanalFace's z at the row past the end; its x fixed at 8).
  [Theory]
  [InlineData("longflask-filling-castslab", 8f)]
  [InlineData("longflask-filling-castslab-right", 24f)]
  public void The_long_flasks_second_tap_pours_from_the_far_end_along_z(
    string filling,
    float x
  ) {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ServeDrawn(rig, filling);
    var cell = (BlockEntitySandCastingLongFlask)rig.Cell;

    var spout = Assert.IsType<MoltenSpout>(cell.SecondSpout);

    Assert.Equal(x, spout.Lip.X, 0.001f);
    Assert.Equal(-62.6f, spout.Lip.Z, 0.001f);
    Assert.Equal(x, spout.Hole!.X, 0.001f);
    Assert.Equal(-64f, spout.Hole.Z, 0.001f);
    Assert.Equal(spout.Lip.Y - 1f, spout.Hole.Y, 0.001f);
    Cuboidf run = spout.SurfaceBox!;
    Assert.Equal(-64f, run.Z1, 0.001f);
    Assert.Equal(-62.1f, run.Z2, 0.001f);
    Assert.Equal(x, (run.X1 + run.X2) / 2f, 0.001f);
    Assert.Equal(2f, run.X2 - run.X1, 0.001f);
  }

  // Fails when closed long work, which feeds at one face, draws a stream at the Tap2 element of its cope (mutant: the
  // face count guard of SecondSpout removed).
  [Fact]
  public void Closed_long_work_has_no_second_stream() {
    var rig = ClosedLongFlask();
    Serve(rig);
    IAsset cope = ShapeAsset(
      Element("TapFloor", LongTap),
      Element("Tap2Floor", LongTap2)
    );
    rig.World.Api.Assets.TryGet(
        Arg.Is<AssetLocation>(l => l.Path.Contains("longflask-cope-filling-")),
        Arg.Any<bool>()
      )
      .Returns(cope);
    var cell = (BlockEntitySandCastingLongFlask)rig.Cell;

    Assert.NotEmpty(Surfaces(cell, 0));
    Assert.Null(cell.SecondSpout);
  }

  // Fails when a pit whose filling draws no Tap2 takes a second stream anyway (mutant: SecondSpout reads the first
  // tap's elements).
  [Fact]
  public void A_filling_with_no_second_tap_has_no_second_stream() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    Serve(rig, Element("TapFloor", FloorTap));

    Assert.Null(((BlockEntitySandCastingFloorFlask)rig.Cell).SecondSpout);
  }

  // Fails when the second stream, with no spout of its own, lays the run of the spout its block declares for the first
  // (mutant: MoltenStream.SpoutOnly ignored).
  [Fact]
  public void A_second_stream_with_no_spout_lays_no_run() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    Serve(rig, Element("TapFloor", FloorTap));
    rig.Cell.Block.Attributes = new JsonObject(
      JToken.Parse(
        """{ "moltenSpout": { "lip": [8, 15, 13], "landing": 12, "hole": [8, 14, 16] } }"""
      )
    );
    var first = (MoltenStream)ReflectionHelpers.GetField(rig.Cell, "_stream")!;
    var second = (MoltenStream)ReflectionHelpers.GetField(rig.Cell, "_second")!;
    first.Update(true, CastingCellScenes.Metal, 1500f);
    second.Update(true, CastingCellScenes.Metal, 1500f);

    Assert.NotNull(first.Surface);
    Assert.Null(second.Surface);
  }

  private static bool Pours(CastingCellScenes rig, string stream) {
    object source = ReflectionHelpers.GetField(rig.Cell, stream)!;
    return (bool)source.GetType().GetProperty("Pouring")!.GetValue(source)!;
  }

  private static CastingCellScenes TappedPit() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    ServeDrawn(rig, "pitflask-filling-castgratebars");
    rig.Interact(
      rig.PatternStack("rollerblanks", size: "pitflask", capacity: 200)
    );
    return rig;
  }

  private static CastingCellScenes TappedLongFlask() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ServeDrawn(rig, "longflask-filling-castslab");
    rig.Interact(
      rig.PatternStack("castbillet", size: "longflask", capacity: 1800)
    );
    return rig;
  }

  // Fails when a stream shows with the canal across its tap empty, or hides with it fed (mutants: OnFaceFed adds whatever face
  // fed; the first stream not reduced by the second face's units; the second stream fed by the whole of the units moved).
  [Theory]
  [InlineData("pit", true, false)]
  [InlineData("pit", false, true)]
  [InlineData("pit", true, true)]
  [InlineData("long", true, false)]
  [InlineData("long", false, true)]
  [InlineData("long", true, true)]
  public void Each_tap_pours_only_while_its_own_canal_feeds(
    string flask,
    bool first,
    bool second
  ) {
    CastingCellScenes rig = flask == "pit" ? TappedPit() : TappedLongFlask();
    Assert.True(rig.Cell.HasImpression);
    if (first)
      rig.Feed(0, 40, 1500f);
    if (second)
      rig.Feed(1, 40, 1500f);

    rig.Tick();

    Assert.Equal(first, Pours(rig, "_stream"));
    Assert.Equal(second, Pours(rig, "_second"));
    Assert.Equal(first || second, rig.Cell.Pouring);
  }

  // Fails when the second stream's pour is not cleared by the tick after its canal runs dry (mutant: the second
  // face's units kept across ticks).
  [Fact]
  public void The_second_stream_stops_once_its_canal_is_dry() {
    var rig = TappedPit();
    rig.Feed(1, 40, 1500f);
    rig.Tick();
    Assert.True(Pours(rig, "_second"));

    rig.Tick();

    Assert.False(Pours(rig, "_second"));
    Assert.False(Pours(rig, "_stream"));
  }
}
