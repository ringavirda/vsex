using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>The metal drawn in the cuts a spec's <c>feeds</c> name, read off the renderers a client station registers.
/// Shares the process-wide <see cref="JobRegistry.Shared"/>.</summary>
[Collection("WorldState")]
public class SandStationFeedTests : IDisposable {
  public void Dispose() {
    JobRegistry.Shared.Clear();
    ShapeSurfaces.ResetForWorld();
    FillingSurfaces.ResetForWorld();
  }

  // A floor filling of two pieces: tap, main runner, a gate a piece, and a branch that leads to neither.
  private const string LeftFeeds = """
    [
      { "name": "Tap", "kind": "tap", "boxes": [[7, 12, 12, 9, 14, 14]] },
      { "name": "Branch1", "kind": "runner", "boxes": [[0, 13, -4, 7, 14, -2]] },
      { "name": "Gate1", "kind": "gate", "boxes": [[9, 13.5, 6, 10, 14, 7]], "into": 1 },
      { "name": "Gate2", "kind": "gate", "boxes": [[9, 13.5, -3, 10, 14, -2]], "into": 2 },
      { "name": "Runner1", "kind": "runner", "boxes": [[7, 13, -4, 9, 14, 12]] },
      { "name": "Head1", "kind": "head", "pattern": ["Head"], "into": 1 }
    ]
    """;

  private const int Tap = 0;
  private const int Branch = 1;
  private const int Gate1 = 2;
  private const int Gate2 = 3;
  private const int Runner = 4;

  private const string LeftCavity =
    "{ \"x1\": 10, \"y1\": 10, \"z1\": 4, \"x2\": 20, \"y2\": 14, \"z2\": 9 }, "
    + "{ \"x1\": 10, \"y1\": 10, \"z1\": -5, \"x2\": 20, \"y2\": 14, \"z2\": 0 }";

  private const string ClosedFeeds = """
    [
      { "kind": "sprue", "boxes": [[15, 2, 8, 17, 9, 10]] },
      { "kind": "gate", "boxes": [[15, 2, 6, 17, 3, 8]], "into": 1 },
      { "kind": "riser", "boxes": [[14, 6, 0, 18, 9, 3]] }
    ]
    """;

  private const string ClosedTapFeeds = """
    [
      { "kind": "sprue", "boxes": [[7, 2, 8, 9, 9, 10]] },
      { "kind": "gate", "boxes": [[7, 2, 6, 9, 3, 8]], "into": 1 },
      { "kind": "tap", "boxes": [[7, 8, 12, 9, 9, 15], [7, 8, 10, 9, 9, 12]] }
    ]
    """;

  private sealed class ClosedStation : BlockEntitySandStation {
    public float? Parted;

    protected internal override float? PartedAt => Parted;
  }

  private static ItemStack Pattern(
    SandStationScene scene,
    string feeds,
    string cavity,
    int pieces = 2,
    int share = 0,
    string mould = "open",
    JObject? right = null
  ) =>
    scene.PatternStack(
      "run",
      pieces: pieces,
      share: share,
      mould: mould,
      cavityJson: cavity,
      feeds: JArray.Parse(feeds),
      right: right
    );

  private sealed class View {
    public SandStationScene Scene { get; }
    public ICoreClientAPI Api { get; } = Substitute.For<ICoreClientAPI>();
    private readonly List<MoltenSurfaceRenderer> _live = [];

    public View(SandStationScene scene) {
      Scene = scene;
      Api.Side.Returns(EnumAppSide.Client);
      ((ICoreAPI)Api).World.Returns(scene.World.World);
      ((ICoreAPI)Api).ObjectCache.Returns(new Dictionary<string, object>());
      Api.Event.When(e =>
          e.RegisterRenderer(
            Arg.Any<IRenderer>(),
            Arg.Any<EnumRenderStage>(),
            Arg.Any<string>()
          )
        )
        .Do(ci => _live.Add((MoltenSurfaceRenderer)ci.Arg<IRenderer>()));
      Api.Event.When(e =>
          e.UnregisterRenderer(Arg.Any<IRenderer>(), Arg.Any<EnumRenderStage>())
        )
        .Do(ci => _live.Remove((MoltenSurfaceRenderer)ci.Arg<IRenderer>()));
    }

    // The station as a client holds it after a sync: its saved tree read back, every surface brought up to date.
    public View Sync() {
      var tree = new TreeAttribute();
      Scene.Entity.ToTreeAttributes(tree);
      ICoreAPI server = Scene.Entity.Api;
      Scene.Entity.Api = Api;
      Scene.Entity.FromTreeAttributes(tree, Scene.World.World);
      Feeds =
      [
        .. (List<(int Feed, Cuboidf Box, MoltenSurfaceRenderer Surface)>)
          ReflectionHelpers.GetField(Scene.Entity, "_cutRenderers")!,
      ];
      Pieces = [.. _live.Except(Feeds.Select(f => f.Surface))];
      Scene.Entity.Api = server;
      return this;
    }

    public (int Feed, Cuboidf Box, MoltenSurfaceRenderer Surface)[] Feeds {
      get;
      private set;
    } = [];
    public MoltenSurfaceRenderer[] Pieces { get; private set; } = [];

    public MoltenSurfaceRenderer Of(int feed) =>
      Assert.Single(Feeds, f => f.Feed == feed).Surface;

    public bool Wet(int feed) => Drawn(Of(feed));

    public float Height(int feed) => HeightOf(Of(feed));

    public static bool Drawn(MoltenSurfaceRenderer s) =>
      s.FillRatio > 0f && s.MetalStack != null;

    public static float HeightOf(MoltenSurfaceRenderer s) =>
      (float)
        typeof(MoltenSurfaceRenderer)
          .GetProperty(
            "SurfaceY",
            System.Reflection.BindingFlags.Instance
              | System.Reflection.BindingFlags.NonPublic
          )!
          .GetValue(s)! * 16f;
  }

  // A placed block is written to its tree before any click, which fixes the values an absent key reads back as.
  private static SandStationScene Placed(
    bool feedSides = false,
    System.Func<BlockEntitySandStation>? make = null
  ) {
    var scene = SandStationScene.Build(feedSides: feedSides, make: make);
    scene.Entity.ToTreeAttributes(new TreeAttribute());
    return scene;
  }

  private static View Open(int share = 0) {
    var scene = Placed();
    ItemStack pattern = Pattern(scene, LeftFeeds, LeftCavity, share: share);
    Assert.True(scene.Interact(pattern));
    Assert.True(scene.Interact(pattern));
    return new View(scene);
  }

  // Fails when a cut is drawn with no metal in the cavity.
  [Fact]
  public void An_empty_impression_draws_no_metal_in_its_feeds() {
    View view = Open().Sync();

    Assert.Equal(5, view.Feeds.Length);
    Assert.All(view.Feeds, f => Assert.False(View.Drawn(f.Surface)));
  }

  // Fails when the cuts between the tap and the filling piece wait their turn, when the gate of a piece still empty is
  // drawn, or when the branch that leads to neither is drawn before the first piece is full.
  [Fact]
  public void The_metal_stands_first_on_the_way_to_the_piece_that_fills() {
    View view = Open();
    view.Scene.Feed(40, 1300f);
    view.Sync();

    Assert.True(view.Wet(Tap));
    Assert.True(view.Wet(Runner));
    Assert.True(view.Wet(Gate1));
    Assert.False(view.Wet(Gate2));
    Assert.False(view.Wet(Branch));

    view.Scene.Feed(60, 1300f);
    view.Sync();
    Assert.True(view.Wet(Branch));
    Assert.False(view.Wet(Gate2));

    view.Scene.Feed(1, 1300f);
    Assert.True(view.Sync().Wet(Gate2));
  }

  // Fails when the cuts or the pieces are drawn by exlib's file whatever surfaces file the station's kind names.
  [Fact]
  public void The_metal_is_drawn_by_the_surfaces_file_the_stations_kind_names() {
    View view = Open();
    view.Scene.Feed(40, 1300f);
    view.Sync();
    float shipped = view.Pieces.Max(p => p.FillRatio);
    JObject file = JObject.Parse(
      ShapeSurfaces.Fallback!(FillingSurfaces.File)!
    );
    foreach (JToken region in file["regions"]!)
      region["fill"]!["from"] = -1;
    var asset = Substitute.For<IAsset>();
    asset.Location.Returns(new AssetLocation("test:surfaces/casting/low.json"));
    asset.ToText().Returns(file.ToString());
    view.Scene.World.Api.Assets.GetMany("surfaces/").Returns([asset]);
    ShapeSurfaces.Load(view.Scene.World.Api);
    FillingSurfaces.ResetForWorld();
    Assert.True(
      CastingWork.TryStation(
        SandStationScene.Station,
        out CastingStationKind? kind
      )
    );
    CastingTestJobs.Redefine(kind! with { Surface = "test:casting/low" });

    view.Sync();

    Assert.Equal(12.75f, view.Height(Tap), 0.02f);
    // One voxel of the four the cavity stands high.
    Assert.Equal(shipped - 0.25f, view.Pieces.Max(p => p.FillRatio), 0.001f);
  }

  // Fails when a cut's surface does not follow the metal in the pieces: it runs at the stream over the gate's lip while
  // the piece is low, at the piece's height above that, and never above the brim under the sand's top at 14.
  [Fact]
  public void The_metal_in_the_feeds_rises_with_the_piece() {
    View view = Open();
    view.Scene.Feed(40, 1300f);
    view.Sync();
    Assert.Equal(13.75f, view.Height(Tap), 0.02f);
    Assert.Equal(13.75f, view.Height(Runner), 0.02f);

    view.Scene.Feed(57, 1300f);
    view.Sync();
    Assert.Equal(14f - MoldFeedRun.Freeboard, view.Height(Runner), 0.02f);
    Assert.Equal(14f - MoldFeedRun.Freeboard, view.Height(Gate1), 0.02f);

    view.Scene.Feed(103, 1300f);
    view.Sync();
    Assert.All(
      view.Feeds,
      f => {
        Assert.Equal(
          14f - MoldFeedRun.Freeboard,
          View.HeightOf(f.Surface),
          0.02f
        );
      }
    );
  }

  // Fails when the feeds hide once the pieces are full, glow at another heat than the casting, outlast the shake-out, or
  // give units of their own.
  [Fact]
  public void The_feeds_cool_with_the_casting_and_go_with_the_shake_out() {
    View view = Open();
    view.Scene.Feed(200, 1300f);
    view.Scene.CoolToHardened();
    view.Sync();

    Assert.All(
      view.Feeds,
      f => {
        Assert.True(View.Drawn(f.Surface));
        Assert.Equal(view.Scene.Molten.CellTemperature, f.Surface.Temperature);
      }
    );
    Assert.True(view.Scene.Molten.CellTemperature < 900f);

    Assert.True(view.Scene.Interact(null));
    Assert.Null(view.Scene.LastError);
    Assert.Empty(view.Sync().Feeds);
    Assert.DoesNotContain(
      view.Scene.Harvested,
      s => s.Collectible.Code.ToString() != SandStationScene.PartCode
    );
  }

  // Fails when a canal's slag, or any metal standing across the launder face, is drawn in the feeds in place of the
  // station's own.
  [Fact]
  public void The_feeds_draw_the_stations_metal_whatever_the_canal_holds() {
    View view = Open();
    view.Scene.World.RegisterItem("test:slag");
    view.Scene.Launder(60, 1350f).CellMetalType = "test:slag";
    Assert.All(view.Sync().Feeds, f => Assert.False(View.Drawn(f.Surface)));

    view.Scene.Feed(200, 1200f);
    Assert.All(
      view.Sync().Feeds,
      f => {
        Assert.Equal(
          SandStationScene.Metal,
          f.Surface.MetalStack!.Collectible.Code.ToString()
        );
        Assert.Equal(view.Scene.Molten.CellTemperature, f.Surface.Temperature);
      }
    );
  }

  // Fails when a pour's head is not drawn over its pieces: the pieces stop at the cavity's top under a full runner.
  [Fact]
  public void The_head_fills_over_the_pieces_up_to_the_sands_top() {
    var scene = SandStationScene.Build();
    ItemStack pattern = Pattern(
      scene,
      LeftFeeds,
      LeftCavity.Replace("\"y2\": 14", "\"y2\": 12"),
      share: 100
    );
    Assert.True(scene.Interact(pattern));
    Assert.True(scene.Interact(pattern));
    var view = new View(scene);

    scene.Feed(200, 1300f);
    view.Sync();
    Assert.Equal(2, view.Pieces.Length);
    float brim = MoldFeedRun.Freeboard;
    Assert.All(
      view.Pieces,
      p => Assert.Equal(12f - brim, View.HeightOf(p), 0.02f)
    );

    scene.Feed(50, 1300f);
    view.Sync();
    Assert.All(
      view.Pieces,
      p => Assert.Equal(13f - brim, View.HeightOf(p), 0.02f)
    );

    scene.Feed(50, 1300f);
    view.Sync();
    Assert.All(
      view.Pieces,
      p => Assert.Equal(14f - brim, View.HeightOf(p), 0.02f)
    );
  }

  // Fails when a pour fed at the right cell keeps the left filling's count, pieces or cuts, or a loaded station forgets
  // the side.
  [Fact]
  public void A_pour_fed_on_the_right_takes_the_right_fillings_pieces_and_feeds() {
    var scene = Placed(feedSides: true);
    LaunderFace rightFace = BlockEntitySandStation
      .LaunderFacesOf(scene.Entity.Block)
      .Single(f => f.Side == FeedSide.Right);
    scene.Launder(0, 1300f, rightFace.Facing, rightFace.Offset);
    var right = new JObject {
      ["pieces"] = 1,
      ["cavity"] = new JArray(
        JObject.Parse(
          """{ "x1": 12, "y1": 10, "z1": 4, "x2": 22, "y2": 14, "z2": 9 }"""
        )
      ),
      ["feeds"] = JArray.Parse(
        """
        [
          { "kind": "tap", "boxes": [[23, 12, 12, 25, 14, 14]] },
          { "kind": "gate", "boxes": [[22, 13, 6, 25, 14, 12]], "into": 1 }
        ]
        """
      ),
    };
    Assert.True(
      scene.Interact(Pattern(scene, LeftFeeds, LeftCavity, right: right))
    );
    Assert.Equal(FeedSide.Right, scene.Entity.FeedSide);
    Assert.Equal(1, scene.Entity.Spec!.Pieces);
    scene.Launder(100, 1300f, rightFace.Facing, rightFace.Offset);
    scene.Tick();
    var view = new View(scene);
    HasRightShape(scene, view);
    view.Sync();

    Assert.Equal([23f, 22f], view.Feeds.Select(f => f.Box.X1));
    Assert.All(view.Feeds, f => Assert.True(View.Drawn(f.Surface)));
    Assert.Equal(12f, scene.Entity.Spec!.Cavity[0].X1);
  }

  // The drawing of the right filling stands in the assets of both sides.
  private static void HasRightShape(SandStationScene scene, View view) {
    foreach (ICoreAPI api in new ICoreAPI[] { scene.World.Api, view.Api })
      api.Assets.Exists(Arg.Any<AssetLocation>()).Returns(true);
  }

  // Fails when a pour with the canal on the left takes the entry's right.
  [Fact]
  public void A_pour_fed_on_the_left_keeps_the_left_feeds() {
    var scene = Placed(feedSides: true);
    var right = new JObject {
      ["pieces"] = 1,
      ["cavity"] = new JArray(
        JObject.Parse(
          """{ "x1": 12, "y1": 10, "z1": 4, "x2": 22, "y2": 14, "z2": 9 }"""
        )
      ),
      ["feeds"] = new JArray(),
    };
    Assert.True(
      scene.Interact(Pattern(scene, LeftFeeds, LeftCavity, right: right))
    );

    Assert.Equal(2, scene.Entity.Spec!.Pieces);
    Assert.Equal(7f, new View(scene).Sync().Feeds[0].Box.X1);
  }

  // The metal of the closed fixture's 8-voxel cavity with half its units poured: the brim is divided between full and empty.
  private const float HalfFull = (8f - MoldFeedRun.Freeboard) / 2f;

  private static (View View, ClosedStation Station) Closed(
    string feeds = ClosedFeeds
  ) {
    var scene = Placed(make: () => new ClosedStation());
    Assert.True(
      scene.Interact(
        Pattern(
          scene,
          feeds,
          "{ \"x1\": 10, \"y1\": 0, \"z1\": 0, \"x2\": 20, \"y2\": 8, \"z2\": 6 }",
          pieces: 1,
          share: 20,
          mould: "closed"
        )
      )
    );
    return (new View(scene), (ClosedStation)scene.Entity);
  }

  // Fails when a closed pour draws the gate under its cope, leaves out its sprue, fills a riser before the metal
  // reaches its foot, or leaves the head out of them.
  [Fact]
  public void A_closed_pour_draws_metal_in_the_sprue_and_the_risers() {
    var (view, _) = Closed();
    view.Scene.Pour(50, 1300f);
    view.Sync();
    Assert.True(view.Wet(0));
    Assert.False(view.Wet(1));
    Assert.False(view.Wet(2));
    Assert.Equal(HalfFull, view.Height(0), 0.02f);

    view.Scene.Pour(50, 1300f);
    view.Sync();
    Assert.Equal(8f - MoldFeedRun.Freeboard, view.Height(2), 0.02f);

    view.Scene.Pour(20, 1300f);
    view.Sync();
    Assert.Equal(9f - MoldFeedRun.Freeboard, view.Height(0), 0.02f);
    Assert.Equal(9f - MoldFeedRun.Freeboard, view.Height(2), 0.02f);
    Assert.False(view.Wet(1));
  }

  // Fails when a closed pour with a tap hides the tap under the cope, or keeps the tap's metal over a thrown-back cope.
  [Fact]
  public void A_closed_pour_draws_its_tap_and_cuts_it_at_the_parting() {
    var (view, station) = Closed(ClosedTapFeeds);
    view.Scene.Pour(50, 1300f);
    view.Sync();
    MoltenSurfaceRenderer[] tap =
    [
      .. view.Feeds.Where(f => f.Feed == 2).Select(f => f.Surface),
    ];
    Assert.Equal(2, tap.Length);
    Assert.All(tap, s => Assert.True(View.Drawn(s)));
    Assert.True(view.Wet(0));
    Assert.False(view.Wet(1));

    station.Parted = 5f;
    view.Sync();
    Assert.All(
      view.Feeds.Where(f => f.Feed == 2),
      f => Assert.False(View.Drawn(f.Surface))
    );
    Assert.Equal(HalfFull, view.Height(0), 0.02f);
  }

  // Fails when metal hangs in the air over a thrown-back cope: the riser and the piece above the parting.
  [Fact]
  public void A_parted_mould_draws_its_metal_cut_off_at_the_parting() {
    var (view, station) = Closed();
    view.Scene.Pour(120, 1300f);
    station.Parted = 5f;
    view.Sync();

    Assert.False(view.Wet(2));
    Assert.Equal(5f, view.Height(0), 0.02f);
    Assert.Equal(3f - MoldFeedRun.Freeboard, view.Height(1), 0.02f);
    Assert.Equal(5f, View.HeightOf(Assert.Single(view.Pieces)), 0.02f);
  }

  // Fails when a riser holds a level before the metal reaches its foot, or stands at a level other than the metal's, held
  // to the riser's top.
  [Fact]
  public void A_riser_has_no_level_until_the_metal_reaches_its_foot() {
    var (view, _) = Closed();
    var spec = (MoldSpec)
      ReflectionHelpers.GetProperty(view.Scene.Entity, "Spec")!;
    const int Sprue = 0;
    const int Riser = 2;

    float?[] low = MoldFeedRun.Levels(spec, 1, 50, 0);
    Assert.Null(low[Riser]);
    Assert.Equal(HalfFull, low[Sprue]!.Value, 0.02f);

    float?[] reached = MoldFeedRun.Levels(spec, 1, 100, 0);
    Assert.Equal(8f - MoldFeedRun.Freeboard, reached[Riser]!.Value, 0.02f);

    float?[] topped = MoldFeedRun.Levels(spec, 1, 120, 0);
    Assert.Equal(9f - MoldFeedRun.Freeboard, topped[Riser]!.Value, 0.02f);
  }

  // Fails when the metal runs out from the first tap though it comes in at the second.
  [Fact]
  public void The_run_starts_at_the_tap_the_metal_comes_in_at() {
    MoldFeed Cut(MoldFeedKind kind, float x1, float x2) =>
      new(kind, [new Cuboidf(x1, 13f, 0f, x2, 14f, 2f)]);
    MoldFeed[] feeds =
    [
      Cut(MoldFeedKind.Tap, 0f, 2f),
      Cut(MoldFeedKind.Runner, 2f, 6f),
      Cut(MoldFeedKind.Runner, 6f, 9f),
      Cut(MoldFeedKind.Tap, 9f, 11f),
      Cut(MoldFeedKind.Runner, 20f, 22f),
    ];

    Assert.Equal([0, 1, 2, 3, 4], MoldFeedRun.Run(feeds, 0).Order);
    Assert.Equal([3, 2, 1, 0, 4], MoldFeedRun.Run(feeds, 1).Order);
  }

  // Fails when a sprue a tap feeds is taken for a way in of its own: the second canal's pour would start at it.
  [Fact]
  public void A_sprue_is_no_way_in_where_the_spec_has_a_tap() {
    MoldFeed Cut(MoldFeedKind kind, float x1, float x2) =>
      new(kind, [new Cuboidf(x1, 13f, 0f, x2, 14f, 2f)]);
    MoldFeed[] feeds =
    [
      Cut(MoldFeedKind.Runner, 4f, 6f),
      Cut(MoldFeedKind.Sprue, 2f, 4f),
      Cut(MoldFeedKind.Tap, 0f, 2f),
    ];

    Assert.Equal([2, 1, 0], MoldFeedRun.Run(feeds, 0).Order);
    Assert.Equal([2, 1, 0], MoldFeedRun.Run(feeds, 1).Order);
    Assert.Equal([1, 0], MoldFeedRun.Run(feeds[..2], 0).Order);
  }

  // Fails when a malformed right entry is accepted, or its fault is not named.
  [Fact]
  public void A_right_entry_may_change_only_how_the_pour_is_laid() {
    SandStationScene.Build();
    JsonObject Mold(JObject right) =>
      new(
        SandStationScene.Mold(
          "run",
          pieces: 2,
          cavityJson: LeftCavity,
          feeds: JArray.Parse(LeftFeeds),
          right: right
        )
      );

    Assert.False(
      CastingTestData.TryParse(
        Mold(new JObject { ["shape"] = "test:other" }),
        SandStationScene.Station,
        JobRegistry.Shared,
        out _,
        out string? shape
      )
    );
    Assert.Contains("'right' may change only", shape);
    Assert.False(
      CastingTestData.TryParse(
        Mold(new JObject { ["pieces"] = 0 }),
        SandStationScene.Station,
        JobRegistry.Shared,
        out _,
        out string? pieces
      )
    );
    Assert.StartsWith("right: pieces", pieces);
  }

  private static bool Dry(View view) =>
    view.Sync().Feeds.All(f => !View.Drawn(f.Surface));

  private static TreeAttribute Saved(SandStationScene scene) {
    var tree = new TreeAttribute();
    scene.Entity.ToTreeAttributes(tree);
    return tree;
  }

  private static void Load(SandStationScene scene, TreeAttribute tree) =>
    scene.Entity.FromTreeAttributes(tree, scene.World.World);

  // Fails when a hand pour draws metal in the tap, the runners or the gates, or an empty canal at the tap counts as
  // one that fed.
  [Fact]
  public void A_hand_pour_draws_metal_in_the_pieces_alone() {
    View view = Open();
    view.Scene.Launder(0, 1300f);
    view.Scene.Tick();
    view.Scene.HandPour(150, 1300f);

    Assert.Equal(150, view.Scene.Molten.CellAmount);
    Assert.True(Dry(view));
    Assert.All(view.Pieces, p => Assert.True(View.Drawn(p)));

    view.Scene.HandPour(50, 1300f);
    Assert.True(Dry(view));
  }

  // Fails when a canal's pour leaves the cuts dry.
  [Fact]
  public void A_canal_pour_draws_metal_in_its_tap_and_runners() {
    View view = Open();
    view.Scene.Feed(40, 1300f);
    view.Sync();

    Assert.True(view.Wet(Tap));
    Assert.True(view.Wet(Runner));
  }

  // Fails when a ladle's top-up forgets the canal that fed the mould.
  [Fact]
  public void A_ladle_after_a_canal_keeps_the_runners_drawn() {
    View view = Open();
    view.Scene.Feed(40, 1300f);
    view.Scene.HandPour(60, 1300f);
    view.Sync();

    Assert.Equal(100, view.Scene.Molten.CellAmount);
    Assert.True(view.Wet(Tap));
    Assert.True(view.Wet(Branch));
  }

  // Fails when the fed face is not saved (a hand pour then reads the canal at its tap as having fed) or not read back.
  [Fact]
  public void The_fed_faces_are_saved_and_loaded() {
    View view = Open();
    view.Scene.Launder(0, 1300f);
    view.Scene.Tick();
    view.Scene.HandPour(40, 1300f);
    Load(view.Scene, Saved(view.Scene));
    Assert.True(Dry(view));

    view.Scene.Feed(20, 1300f);
    TreeAttribute fed = Saved(view.Scene);
    fed.SetInt("cc_joined", 0);
    Load(view.Scene, fed);
    Assert.False(Dry(view));
  }

  // Fails when a half poured mould saved without fed faces draws its cuts dry beside a canal, or wet with none.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_half_poured_save_from_before_reads_a_canal_at_the_tap_as_fed(
    bool canal
  ) {
    View view = Open();
    if (canal)
      view.Scene.Launder(0, 1300f);
    view.Scene.Tick();
    view.Scene.HandPour(40, 1300f);
    TreeAttribute old = Saved(view.Scene);
    old.RemoveAttribute("cc_fedfaces");

    Load(view.Scene, old);

    Assert.Equal(canal, !Dry(view));
  }

  // Fails when the faces read off an old save of an empty mould outlast the pour's first metal.
  [Fact]
  public void The_first_metal_of_a_pour_forgets_the_faces_fed_before() {
    View view = Open();
    view.Scene.Launder(0, 1300f);
    view.Scene.Tick();
    TreeAttribute old = Saved(view.Scene);
    old.RemoveAttribute("cc_fedfaces");
    Load(view.Scene, old);

    view.Scene.HandPour(40, 1300f);

    Assert.True(Dry(view));
  }

  // Fails when a shake-out, or an impression dropped on load, keeps the faces the pour was fed at.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_fed_faces_go_with_the_pour(bool shakenOut) {
    View view = Open();
    view.Scene.Feed(200, 1300f);
    Assert.Equal(1, Saved(view.Scene).GetInt("cc_fedfaces"));

    if (shakenOut) {
      view.Scene.CoolToHardened();
      Assert.True(view.Scene.Interact(null));
      Assert.Null(view.Scene.LastError);
    } else {
      TreeAttribute gone = Saved(view.Scene);
      gone.SetString("cc_pattern", "test:gone");
      view.Scene.World.Log.Expect(EnumLogType.Warning, "cc_pattern");
      Load(view.Scene, gone);
    }

    Assert.Equal(0, Saved(view.Scene).GetInt("cc_fedfaces"));
  }

  private const string TwoTaps = """
    [
      { "kind": "tap", "boxes": [[7, 12, 12, 9, 14, 14]] },
      { "kind": "tap", "boxes": [[7, 12, -8, 9, 14, -6]] },
      { "kind": "runner", "boxes": [[7, 13, -6, 9, 14, 12]] },
      { "kind": "gate", "boxes": [[9, 13.5, 6, 10, 14, 7]], "into": 1 }
    ]
    """;

  // Fails when the tap of a face no canal has fed draws metal, or the taps are matched to the wrong faces.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void Only_the_tap_of_a_fed_face_draws_metal(int face) {
    var scene = SandStationScene.Build(
      launderFaces: """[{ "z": -4, "turns": 2 }]"""
    );
    ItemStack pattern = Pattern(
      scene,
      TwoTaps,
      LeftCavity.Split("}, ")[0] + "}",
      pieces: 1
    );
    Assert.True(scene.Interact(pattern));
    var view = new View(scene);
    LaunderFace fed = scene.Entity.LaunderFaces[face];
    scene.Launder(100, 1300f, fed.Facing, fed.Offset);
    scene.Tick();
    view.Sync();

    Assert.Equal(100, scene.Molten.CellAmount);
    Assert.True(view.Wet(face));
    Assert.False(view.Wet(1 - face));
    Assert.True(view.Wet(2));
  }
}
