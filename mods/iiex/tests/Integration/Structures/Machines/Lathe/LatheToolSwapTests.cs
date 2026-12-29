using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The tool the lathe's swivelling box shows at each frame of a feed clip, the live centre a faceplate or chock
/// mount leaves out, the elements the lathe poses by code, and the swap of the tool as the client draws it.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheToolSwapTests : IClassFixture<IiexWorld> {
  private const string Slug = "iiex:bushblank-brass";
  private const string Clip = "feed-l6";
  private const float Dt = 1f / 60f;

  private static readonly string[] Bar = ["BarPacking", "BoringBar"];
  private static readonly string[] LongBar = ["BarPacking", "BoringBarLong"];
  private static readonly string[] Blade =
  [
    "BladePacking",
    "BladeShim",
    "PartingBlade",
  ];
  private static readonly string[] Rod = ["CutterRod"];
  private static readonly string[] Centre = ["LiveCentre", "LiveCentreTip"];

  private readonly LatheStationTests _stations;
  private readonly TestWorld _world;

  public LatheToolSwapTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared);
    _world = shared.World;
    _world.ClientTesselates = true;
  }

  private static MachiningJob L6() =>
    TestCuts.Shipped.All.Single(j => j.Matches("turn", Slug));

  private LatheStationTests.Stand Showing(
    string? clip,
    float frame,
    bool tool = true,
    params string[] pieces
  ) {
    LatheStationTests.Stand s = _stations.Stood(
      tool,
      [
        L6(),
        .. ToolJobBridge.ShippedCuts([
          .. pieces,
          "iiex:rollingmill-chock",
          "iiex:rollingmill-screwboxblank-threaded",
        ]),
      ]
    );
    ReflectionHelpers.SetField(s.Lathe, "_active", clip);
    ReflectionHelpers.SetField(s.Lathe, "_frame", frame);
    return s;
  }

  private static string[] HiddenTools(BlockEntityLathe lathe) =>
    [.. (lathe.HiddenElements() ?? []).Where(e => !e.StartsWith("ChipPile"))];

  private static string[] Tools(params string[][] kept) =>
    [
      .. new[] { Rod, Bar, LongBar, Blade }
        .SelectMany(t => t)
        .Except(kept.SelectMany(t => t)),
    ];

  // Fails when a span's first frame moves (mutant: the blade starts at 75 for 74 in the bush's job file).
  [Theory]
  [InlineData(Clip, 0f, nameof(Bar))]
  [InlineData(Clip, 73f, nameof(Bar))]
  [InlineData(Clip, 74f, nameof(Blade))]
  [InlineData(Clip, 112f, nameof(Blade))]
  [InlineData(Clip, 113f, nameof(Rod))]
  [InlineData(Clip, 119f, nameof(Rod))]
  [InlineData("feed-l14", 113f, nameof(Bar))]
  [InlineData("feed-l14", 114f, nameof(Rod))]
  [InlineData("feed-l21", 113f, nameof(Bar))]
  [InlineData("feed-l21", 114f, nameof(Rod))]
  [InlineData("feed-l4", 60f, nameof(Rod))]
  [InlineData("idle", 0f, nameof(Rod))]
  public void The_box_shows_the_tool_of_the_frames_span(
    string clip,
    float frame,
    string shown
  ) {
    LatheStationTests.Stand s = Showing(clip, frame);

    string[] kept = shown switch {
      nameof(Bar) => Bar,
      nameof(Blade) => Blade,
      _ => Rod,
    };
    Assert.Equal(Tools(kept), HiddenTools(s.Lathe));
  }

  // Fails when the packing the two bars share is hidden with the one not shown (mutant: Except takes the elements of every entry but the shown one's).
  [Fact]
  public void The_long_bar_keeps_its_packing() {
    Assert.Equal(Tools(LongBar), LatheTools.Except(LatheTools.BoringBarLong));
  }

  // Fails when a tool name the table does not hold throws (mutant: Except indexes the table).
  [Fact]
  public void An_unknown_tool_leaves_out_every_tool() {
    Assert.Equal(Tools(), LatheTools.Except("NoSuchTool"));
  }

  // Fails when a lathe without a cutter shows a tool (mutant: the cutter's rule hides the cutter rod alone) or the port lip goes unhidden (mutant: HiddenElements leaves the port lip out).
  [Theory]
  [InlineData(Clip, 0f)]
  [InlineData(Clip, 80f)]
  [InlineData("idle", 0f)]
  public void A_lathe_without_a_cutter_hides_every_tool(
    string clip,
    float frame
  ) {
    LatheStationTests.Stand s = Showing(clip, frame, tool: false);

    Assert.Equal(Tools(), HiddenTools(s.Lathe));
  }

  // Fails when the mount check is dropped (mutant: CentreOut returns false) or one of the two seats is read as between centres.
  [Theory]
  [InlineData("iiex:bush-brass", true)]
  [InlineData("iiex:rollingmill-chock", true)]
  [InlineData("iiex:rollingmill-screwblank", false)]
  public void The_live_centre_is_hidden_on_a_faceplate_or_chock_mount(
    string piece,
    bool hidden
  ) {
    LatheStationTests.Stand s = Showing("idle", 0f, pieces: piece);
    _stations.Mount(s, piece);

    Assert.Equal(hidden, Centre.All(HiddenTools(s.Lathe).Contains));
    Assert.Equal(!hidden, Centre.All(c => !HiddenTools(s.Lathe).Contains(c)));
  }

  // The elements the lathe poses by code that carry a key of their own: the swivel, the clamps, the handwheels, the
  // slides and the tailstock.
  private static readonly string[] Posed =
  [
    "ToolBox",
    "Clamp1",
    "Clamp2",
    "Handle",
    "HandleTop",
    "HandleSpindle",
    "Turret",
    "TurretTop",
    "StaticSpindle",
    "PoppetBarrel",
  ];

  // The tools, their packings, the dogs and the live centre hang under a keyed element and move with its joint.
  private static readonly string[] Carried =
  [
    "BarPacking",
    "BoringBar",
    "BoringBarLong",
    "BladePacking",
    "BladeShim",
    "PartingBlade",
    "CutterRod",
    "Dog1Foot",
    "Dog2Foot",
    "LiveCentre",
    "LiveCentreTip",
  ];

  private static List<string> Jointless(
    Shape shape,
    IEnumerable<string> names,
    bool keyed = true
  ) {
    var faults = new List<string>();
    foreach (string name in names) {
      ShapeElement? element = shape.GetElementByName(name);
      if (element is null)
        faults.Add($"{name} is not in the shape");
      else if (element.JointId <= 0)
        faults.Add($"{name} has no joint");
      else if (
        keyed
        && !shape.Animations.Any(a =>
          a.KeyFrames.Any(k => k.Elements.ContainsKey(name))
        )
      )
        faults.Add($"{name} is keyed in no clip");
    }
    return faults;
  }

  // Fails when an element the lathe poses is keyed in no clip and has no joint (mutant: ChipPile1, which no clip keys,
  // added to the list).
  [Fact]
  public void Every_element_the_lathe_poses_has_a_joint() {
    Shape shape = LatheHoldFeedTests.LoadShape();

    Assert.Empty(Jointless(shape, Posed));
    Assert.Empty(Jointless(shape, Carried, keyed: false));
  }

  // Fails when the check passes an unkeyed element (mutant: Jointless reports nothing).
  [Fact]
  public void A_clamp_keyed_in_no_clip_is_found_without_a_joint() {
    Shape shape = LatheHoldFeedTests.LoadShape();
    Assert.Empty(Jointless(shape, ["Clamp1"]));

    Shape bare = LatheHoldFeedTests.LoadShape(unkeyed: ["Clamp1"]);

    Assert.Equal(["Clamp1 is keyed in no clip"], Jointless(bare, ["Clamp1"]));
  }

  // The carriers are not shape elements: each rides its piece's matrix.
  // Fails when a between-centres piece loses its carrier or its anchor (mutant: the screw blank's mount names neither).
  [Fact]
  public void A_between_centres_piece_is_drawn_with_its_carrier_at_its_anchor() {
    LatheStationTests.Stand s = _stations.Stood(
      true,
      [L6(), .. ToolJobBridge.ShippedCuts("iiex:rollingmill-screwblank")]
    );
    _stations.Mount(s, "iiex:rollingmill-screwblank");

    var draw = s.Lathe.MountedDraw()!.Value;

    Assert.Equal("iiex:lathe/carrier-s", draw.Carrier);
    Assert.Equal("centres", draw.Anchor.Name);
  }

  private static float[] Flat(Matrix4x4 m) =>
    [
      m.M11,
      m.M12,
      m.M13,
      m.M14,
      m.M21,
      m.M22,
      m.M23,
      m.M24,
      m.M31,
      m.M32,
      m.M33,
      m.M34,
      m.M41,
      m.M42,
      m.M43,
      m.M44,
    ];

  private static float[] Matrix(BlockEntity lathe, string element) =>
    Flat(lathe.GetBehavior<BEBehaviorMotion>()!.PoseOf(element));

  private static float Travel(float[] a, float[] b) =>
    a.Zip(b, (x, y) => MathF.Abs(x - y)).Max();

  // The most each element's pose moves between two neighbouring frames of the clip, played alone.
  private static Dictionary<string, float> ClipTravel(
    string clip,
    params string[] elements
  ) {
    ShapeMotion motion = ShapeMotion.From(LatheHoldFeedTests.LoadShape());
    int last = motion.Frames(clip) - 1;
    var previous = new Dictionary<string, float[]>();
    var widest = elements.ToDictionary(e => e, _ => 0f);
    for (int f = 0; f <= last; f++)
      foreach (string e in elements) {
        float[] now = Flat(motion.Pose(MotionState.At(clip, f), e));
        if (previous.TryGetValue(e, out float[]? before))
          widest[e] = MathF.Max(widest[e], Travel(before, now));
        previous[e] = now;
      }
    return widest;
  }

  // Fails when the rebuilt drawing restarts the clip at another frame than the client had reached (mutant: Redraw shows the
  // saved frame again).
  [Fact]
  public void The_swap_of_the_tool_shows_no_jump_in_the_post_the_tool_or_the_piece() {
    LatheStationTests.Stand s = _stations.Stood(true, L6());
    _stations.Mount(s, Slug);
    ClientTwin twin = ClientTwin.Stand(_world, s.Lathe)[0];
    var lathe = (BlockEntityLathe)twin.Twin;
    LatheConstructionTests.Plant(lathe, LatheConstructionTests.Stages - 1);
    ReflectionHelpers.SetField(s.Lathe, "_active", Clip);
    ReflectionHelpers.SetField(s.Lathe, "_frame", 62f);
    s.Lathe.MarkDirty();
    Assert.True(twin.Sync());
    twin.Frames(Dt, 3);
    Assert.Equal(Clip, lathe.ShownClip);
    ReflectionHelpers.SetField(lathe, "_frame", 62f);

    float[] Piece() {
      var (_, anchor, spindle, rotation, _, _) = lathe.MountedDraw()!.Value;
      float angle = (float)(
        ReflectionHelpers.GetProperty(lathe, "SpindleAngleRad") ?? 0f
      );
      return MachineAnchors.Compose(anchor, rotation, spindle, angle);
    }

    var rows =
      new List<(string Tool, float[] Post, float[] Shown, float[] Piece)>();
    foreach (float frame in new[] { 72f, 73f, 74f, 75f, 76f }) {
      ReflectionHelpers.SetField(lathe, "_frame", frame);
      lathe.Carry.Set((frame - 20f) / 99f);
      ((IRenderer)lathe).OnRenderFrame(0f, EnumRenderStage.Before);
      twin.Frames(Dt, 1);
      string tool = lathe.ToolShown;
      rows.Add((tool, Matrix(lathe, "ToolBox"), Matrix(lathe, tool), Piece()));
    }

    Assert.Equal(
      [
        LatheTools.BoringBar,
        LatheTools.BoringBar,
        LatheTools.PartingBlade,
        LatheTools.PartingBlade,
        LatheTools.PartingBlade,
      ],
      rows.Select(r => r.Tool)
    );
    Dictionary<string, float> clip = ClipTravel(
      Clip,
      "ToolBox",
      LatheTools.BoringBar,
      LatheTools.PartingBlade
    );
    for (int i = 1; i < rows.Count; i++) {
      Assert.True(
        Travel(rows[i - 1].Post, rows[i].Post) <= clip["ToolBox"] + 1e-3f,
        $"the post jumped between frames {71 + i} and {72 + i}"
      );
      string tool = rows[i].Tool;
      if (rows[i - 1].Tool == tool)
        Assert.True(
          Travel(rows[i - 1].Shown, rows[i].Shown) <= clip[tool] + 1e-3f,
          $"the {tool} jumped between frames {71 + i} and {72 + i}"
        );
      Assert.True(
        Travel(rows[i - 1].Piece, rows[i].Piece) <= 1e-3f,
        $"the piece jumped between frames {71 + i} and {72 + i}"
      );
    }
  }

  // Fails when the turning parts sit on the drive filler, off the principal the network names the run on (mutant).
  [Fact]
  public void A_drive_turning_through_the_network_turns_the_train_on_the_client() {
    LatheStationTests.Stand s = _stations.Stood(true, L6());
    s.Lathe.Unloaded = true;
    _stations.Turn(s);
    BlockPos drive = s.Lathe.Drive;
    var sent = new List<MpRunAnglePacket>();
    MpRunAngles.SetServerSend(sent.Add);
    try {
      ((MpShaftNetwork)_world.NetworkAt(drive)!).OnTick(
        _world.Accessor,
        0.2f,
        _world.Networks
      );
    } finally {
      MpRunAngles.SetServerSend(null);
    }
    MpRunAnglePacket packet = Assert.Single(sent);
    ClientTwin twin = ClientTwin.Stand(_world, s.Lathe)[0];
    var lathe = (BlockEntityLathe)twin.Twin;
    LatheConstructionTests.Plant(lathe, LatheConstructionTests.Stages - 1);
    var rcc = lathe.GetBehavior<ExRightClickConstructable>()!;
    rcc.GetType()
      .GetProperty("shape")!
      .SetValue(
        rcc,
        new CompositeShape {
          Base = lathe.Block.Shape.Base,
          SelectiveElements = ["Base/*", "GearGroup/*", "SpindleGroup/*"],
        }
      );
    twin.Sync();
    MpRunAngles angles = MpRunAngles.For(_world.ClientApi);
    angles.Receive(packet, 0);

    void Frame() {
      angles.Advance(Dt, 0);
      ((IRenderer)lathe).OnRenderFrame(Dt, EnumRenderStage.Before);
      twin.Frames(Dt, 1);
    }

    Frame();
    float frameBefore = (float)
      ReflectionHelpers.GetField(lathe, "_cycleFrame")!;
    float[] shaft = Matrix(lathe, "Shaft4");
    for (int i = 0; i < 30; i++)
      Frame();

    float frameAfter = (float)ReflectionHelpers.GetField(lathe, "_cycleFrame")!;
    Assert.NotEqual(frameBefore, frameAfter);
    Assert.True(Travel(shaft, Matrix(lathe, "Shaft4")) > 1e-3f);
  }
}
