using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper on the motion layer: the poses it draws against the game's animator, its west cover's swing, the
/// piece on its arbor and what a frame at rest costs.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaperMotionTests : IClassFixture<IiexWorld> {
  private const float Dt = 1f / 32f;
  private const float Swing = 20f / 30f;

  // A blank the shipped machine mounts on the arbor, so its piece has a seat.
  private const string Blank = "iiex:linegearblank-16-drilled";

  private static string Input(string clip) =>
    clip == "feed-arbor-l16" ? Blank : "test:in-" + clip;

  private static readonly string[] Jobbed =
  [
    "feed-chock",
    "feed-lapfaces",
    "feed-camring",
    "feed-arbor-pinion",
    "feed-arbor-l16",
  ];

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;
  private readonly Item _cutter;

  public ShaperMotionTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    _cutter = _world.RegisterItem("test:shapercutter");
    _cutter.Durability = 3;
    _cutter.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, "cutter", null, 1))
    );
  }

  private sealed class TestShaper : BlockEntityShaper {
    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();
    private JobRegistry? _jobs;

    public TestShaper() =>
      JobSet.Contribute([
        .. Jobbed.Select(clip => new MachiningJob(
          clip.Contains("arbor") ? "slot" : "plane",
          Input(clip),
          "test:out-" + clip,
          1,
          "castiron",
          null,
          140_000_000f,
          0,
          1,
          null,
          [],
          [],
          clip
        )
        {
          Strokes = clip.Contains("arbor") ? 3 : null,
        }),
      ]);

    // Kept once the api stands: the bridge allocates, and a resting frame is measured.
    protected override JobRegistry Jobs {
      get {
        if (_jobs is not null)
          return _jobs;
        JobRegistry jobs = _bridge.Of(
          ToolJobBridge.Shipped("iiex:shaper"),
          JobSet,
          Materials,
          Api?.World
        );
        if (Api is not null)
          _jobs = jobs;
        return jobs;
      }
    }

    public BlockPos Drive => DriveCell;

    public double Angle => DriveAngleRad;

    public float? Spindle => SpindleAngleRad;

    public float Index => Kind!.Stroke.Index;

    public MachineSpindle? Arbor => Kind?.Spindle;

    public string? TextureKey => DrawnTextures()?.Key;

    public MotionState DrawnNow() => DrawnMotion();
  }

  private sealed record Stand(
    TestShaper Server,
    TestShaper Twin,
    BEBehaviorMotion Motion
  );

  private Stand Stood(bool coverOpen = false) {
    foreach (string clip in Jobbed) {
      if (_world.World.GetItem(new AssetLocation(Input(clip))) is null)
        _world.RegisterItem(Input(clip));
      _world.RegisterItem("test:out-" + clip);
    }
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 3);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-shaper-n")
    );
    TestShaper Made() {
      var be = new TestShaper();
      be.CreateBehaviors(block, _world.World);
      return be;
    }
    _world.RegisterBlockEntityFactory(block.EntityClass, Made);
    var server = Made();
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, server);
    _world.Initialize(server);
    RccFake.Complete(server);
    server.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = new(_cutter);
    MpRunSeed.Turn(_world, server.Drive, 5f);
    var net = (MpShaftNetwork)_world.NetworkAt(server.Drive)!;
    ReflectionHelpers.SetField(net, "_anchorTopology", -1);
    _world.Networks.ListenerTick(_world.Accessor, 0.2f);
    if (coverOpen)
      server.ToggleCover();
    _world.ClientTesselates = true;
    _world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    var twin = (TestShaper)ClientTwin.Stand(_world, server)[0].Twin;
    RccFake.Complete(twin);
    twin.GetBehavior<BEBehaviorTurningParts>()!.Api = _world.ClientApi;
    return new Stand(server, twin, twin.GetBehavior<BEBehaviorMotion>()!);
  }

  private void Sync(Stand s, double done = 0d) {
    var tree = new TreeAttribute();
    s.Server.ToTreeAttributes(tree);
    string? piece = s
      .Server.Inventory[BlockEntityMachineTool.WorkSlot]
      .Itemstack?.Collectible.Code.ToString();
    bool arbor = piece == Blank || piece?.Contains("arbor") == true;
    tree.SetDouble(
      "toolJoules",
      piece is not null && !arbor ? done * 140_000_000d : 0d
    );
    tree.SetDouble("toolTurns", arbor ? done * 3d : 0d);
    s.Twin.FromTreeAttributes(tree, _world.ClientApi.World);
  }

  private void Mount(Stand s, string clip) =>
    s.Server.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new(
      _world.World.GetItem(new AssetLocation(Input(clip)))!
    );

  // Turns the drive's run on the client by a frame.
  private void Turn(Stand s, double angle) {
    NodeKey run = NodeKey.Centre(s.Server.Drive);
    var angles = MpRunAngles.For(_world.ClientApi);
    angles.Receive(
      new MpRunAnglePacket {
        X = [run.Pos.X],
        Y = [run.Pos.Y],
        Z = [run.Pos.Z],
        Slot = [run.Slot],
        Angle = [(float)angle],
        Speed = [3.5f],
      },
      0
    );
    angles.Advance(Dt, 0);
    s.Twin.OnRenderFrame(Dt, EnumRenderStage.Before);
  }

  private static Shape Read() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "shaper.json"
        )
      )
    )!;

  private static (
    Shape Shape,
    Dictionary<string, ShapeElement> Elements
  ) Jointed() {
    Shape shape = Read();
    var elements = shape.CollectAndResolveReferences(null, "shaper");
    shape.ResolveAndFindJoints(null, "shaper", elements);
    return (shape, elements);
  }

  private static (
    ClientAnimator,
    Dictionary<string, AnimationMetaData>
  ) Playing(Shape shape, params string[] clips) =>
    (
      new ClientAnimator(
        () => 1,
        shape.Animations,
        shape.Elements,
        shape.JointsById
      ),
      clips.ToDictionary(
        c => c,
        c =>
          new AnimationMetaData {
            Code = c,
            Animation = c,
            AnimationSpeed = 0,
          }.Init()
      )
    );

  private static void Held(
    ClientAnimator animator,
    Dictionary<string, AnimationMetaData> playing,
    params (string Clip, float Frame)[] frames
  ) {
    animator.OnFrame(playing, 0f);
    foreach (var (clip, frame) in frames) {
      RunningAnimation state = animator.GetAnimationState(clip);
      state.BlendedWeight = 1f;
      state.CurrentFrame = frame;
    }
    animator.OnFrame(playing, 0f);
  }

  private static void SamePose(
    ClientAnimator animator,
    Dictionary<string, ShapeElement> elements,
    BEBehaviorMotion motion,
    string name,
    string when
  ) {
    ElementPose pose = All(animator.RootPoses)
      .Single(p => p.ForElement == elements[name]);
    Matrix4x4 game =
      Matrix(elements[name].inverseModelTransform!)
      * Matrix(pose.AnimModelMatrix);
    Matrix4x4 ours = motion.PoseOf(name);
    foreach (
      Vector3 point in new[]
      {
        Vector3.Zero,
        new Vector3(16, 0, 0),
        new Vector3(0, 16, 0),
        new Vector3(0, 0, 16),
      }
    ) {
      Vector3 expected = Vector3.Transform(point / 16f, game) * 16f;
      Vector3 at = Vector3.Transform(point, ours);
      Assert.True(
        Vector3.Distance(expected, at) < 0.01f,
        $"{name} {when}: the animator puts {point} at {expected}, we at {at}"
      );
    }
  }

  // Fails when the arbor turns at a sync and not on the frame the drawn ram comes to the index (mutant: SpindleAngleRad
  // reads StrokesDone).
  [Fact]
  public void The_arbor_indexes_on_the_frame_the_drawn_ram_comes_back() {
    Stand s = Stood();
    Mount(s, "feed-arbor-l16");
    Turn(s, 1d);
    var tree = new TreeAttribute();
    s.Server.ToTreeAttributes(tree);
    tree.SetBool("toolCutting", true);
    tree.SetDouble("toolTurns", 0d);
    tree.SetDouble("toolStrokeAngle", s.Twin.Angle);
    s.Twin.FromTreeAttributes(tree, _world.ClientApi.World);
    float index = s.Twin.Index * 60f;
    // 0 up to 60 from the index frame, falling to 0 as the clip comes to it from either side.
    float Past() => (s.Twin.TurningFrame(s.Twin.Angle, 60) - index + 60f) % 60f;
    int passes = 0;
    float before = Past();

    for (int i = 1; i <= 100; i++) {
      Turn(s, 1d + i * 0.4);
      float now = Past();
      if (System.Math.Abs(now - before) > 30f)
        passes++;
      before = now;
      // The first pass ends a stroke begun before the count.
      int teeth = System.Math.Clamp(passes - 1, 0, 3);
      Assert.Equal(teeth * 2d * System.Math.PI / 3d, s.Twin.Spindle!.Value, 4);
    }
    Assert.True(passes >= 3);
  }

  // Fails when the drawn clips leave out the stroke or the job's clip, name another stroke, or hold either at another
  // frame than the drive's angle and the drawn fraction give (mutant: DrawnMotion feeds the job's clip at fraction 0).
  [Theory]
  [InlineData(null, "cycle-empty")]
  [InlineData("feed-chock", "cycle")]
  [InlineData("feed-lapfaces", "cyclearbor")]
  [InlineData("feed-camring", "cycle-camring")]
  [InlineData("feed-arbor-pinion", "cyclearbor")]
  [InlineData("feed-arbor-l16", "cyclearbor-l16")]
  public void The_drawn_poses_are_the_animators(string? job, string stroke) {
    var (shape, elements) = Jointed();
    Stand s = Stood();
    ShapeMotion frames = ShapeMotion.From(Read());
    string[] keyed =
    [
      .. shape
        .Animations.SelectMany(a => a.KeyFrames)
        .SelectMany(k => k.Elements.Keys)
        .Distinct()
        .Where(elements.ContainsKey),
    ];
    if (job is not null)
      Mount(s, job);
    var (animator, playing) = Playing(shape, stroke, job ?? HeldToolPose.Idle);
    var angles = new HashSet<double>();

    for (int i = 0; i < 120; i++) {
      if (i % 30 == 0)
        Sync(s, i / 90d);
      Turn(s, i * 0.11 - 7);
      angles.Add(s.Twin.Angle);
      float cycle = HeldToolPose.CycleFrame(
        (float)s.Twin.Angle,
        1,
        0f,
        EnumAxis.X,
        BlockEntityShaper.CycleFramesPerTurn,
        frames.Frames(stroke)
      );
      Held(
        animator,
        playing,
        job is null
          ? [(stroke, cycle)]
          :
          [
            (stroke, cycle),
            (
              job,
              HeldToolPose.JobFrame(s.Twin.DrawnFraction, frames.Frames(job))
            ),
          ]
      );
      foreach (string name in keyed)
        SamePose(animator, elements, s.Motion, name, $"at {i}");
    }

    Assert.True(angles.Count > 100);
    Assert.Equal(job is null ? 0f : 1f, s.Twin.DrawnFraction, 3);
  }

  private void Cover(Stand s) {
    s.Server.ToggleCover();
    Sync(s);
  }

  private void Step(float seconds) =>
    MotionRenderer
      .For(_world.ClientApi)
      .OnRenderFrame(seconds, EnumRenderStage.Before);

  private static float? Opening(Stand s) =>
    s.Motion.Played(BlockEntityShaper.CoverClipCode);

  private static float? Shutting(Stand s) =>
    s.Motion.Played(BlockEntityShaper.CoverShutClipCode);

  // Fails when the cover snaps, swings at another speed, restarts on a sync that leaves it open, or starts a turned
  // swing from rest (mutants: SwingSeconds 1; SwingCover without its guard; Play in place of TurnBack).
  [Fact]
  public void The_cover_swings_from_where_it_stands() {
    var (shape, elements) = Jointed();
    Stand s = Stood();
    int last = ShapeMotion.From(Read()).Frames("coveropen") - 1;
    Assert.Null(Opening(s));
    Assert.Null(Shutting(s));

    Cover(s);
    Step(Swing / 4f);
    Sync(s);
    Assert.Equal(0.25f, Opening(s)!.Value, 3);
    var (animator, playing) = Playing(shape, "coveropen");
    Held(animator, playing, ("coveropen", 0.25f * last));
    SamePose(animator, elements, s.Motion, "WestCover", "a quarter open");

    Cover(s);
    Assert.Null(Opening(s));
    Assert.Equal(0.75f, Shutting(s)!.Value, 3);

    Step(Swing / 8f);
    Cover(s);
    Assert.Null(Shutting(s));
    Assert.Equal(0.125f, Opening(s)!.Value, 3);

    Step(Swing * 2f);
    Assert.Equal(1f, Opening(s));
    (animator, playing) = Playing(shape, "coveropen");
    Held(animator, playing, ("coveropen", last));
    SamePose(animator, elements, s.Motion, "WestCover", "open");

    Cover(s);
    Step(Swing / 2f);
    Assert.Equal(0.5f, Shutting(s)!.Value, 3);
    Step(Swing);
    Assert.Null(Shutting(s));
    Assert.Null(Opening(s));
    Assert.Equal(Matrix4x4.Identity, s.Motion.PoseOf("WestCover"));
  }

  // Fails when a shaper loaded with its cover open draws it shut (mutant: Initialize leaves out SwingCover).
  [Fact]
  public void A_loaded_open_cover_swings_open() {
    Stand s = Stood(coverOpen: true);

    Assert.Equal(0f, Opening(s));
    Step(Swing);
    Assert.Equal(1f, Opening(s));
  }

  // Fails when the piece is carried with no glow (mutant: Rides gives it none) or its temperature is read once or only
  // when set (mutants: MountedGlow keeps its first reading, or its reading leaves out TotalHours).
  [Fact]
  public void A_hot_mounted_piece_glows_as_it_cools() {
    Stand s = Stood();
    Mount(s, "feed-arbor-l16");
    Sync(s);
    Drawn(s.Motion);
    MeshData carried = Assert
      .Single(
        (IReadOnlyList<MotionAttachment>)
          typeof(BlockEntityMachineTool)
            .GetMethod(
              "PieceAttachments",
              BindingFlags.Instance | BindingFlags.NonPublic
            )!
            .Invoke(s.Twin, null)!
      )
      .Mesh;

    ItemStack held = s.Twin
      .Inventory[BlockEntityMachineTool.WorkSlot]
      .Itemstack!;
    foreach (float temp in new[] { 900f, 700f, 20f }) {
      held.Collectible.SetTemperature(_world.World, held, temp);
      Drawn(s.Motion);
      Assert.Equal(
        temp > 20f ? temp : null,
        s.Motion.Parts.Single(p => ReferenceEquals(p.Mesh, carried)).WorkTempC
      );
    }

    held.Collectible.SetTemperature(_world.World, held, 900f);
    Drawn(s.Motion);
    _world.AdvanceHours(1);
    Drawn(s.Motion);
    Assert.InRange(
      s.Motion.Parts.Single(p =>
        ReferenceEquals(p.Mesh, carried)
      ).WorkTempC!.Value,
      HeatGlow.ColdC,
      899f
    );
  }

  // Fails when the piece leaves out the arbor's turn or its mount, or is not handed to the behaviour (mutant:
  // SpindleAngleRad answers 0 on a gear job).
  [Fact]
  public void The_piece_turns_on_the_arbor_a_tooth_a_stroke() {
    Stand s = Stood();
    Mount(s, "feed-arbor-l16");
    Sync(s, 1d / 3d);
    Drawn(s.Motion);

    var (stack, anchor, _, turn) = ((
      ItemStack,
      MachineAnchor,
      string?,
      Vector3
    ))
      typeof(BlockEntityMachineTool)
        .GetMethod("Mounted", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(s.Twin, null)!;
    Assert.Null(anchor.Parent);
    MeshData raw = MachineToolRenderer.PieceMesh(
      _world.ClientApi,
      _world.ClientApi.Tesselator,
      stack
    )!;
    Assert.NotEqual(0, raw.VerticesCount);
    var carried =
      (IReadOnlyList<MotionAttachment>)
        typeof(BlockEntityMachineTool)
          .GetMethod(
            "PieceAttachments",
            BindingFlags.Instance | BindingFlags.NonPublic
          )!
          .Invoke(s.Twin, null)!;
    MeshData mesh = Assert.Single(carried).Mesh;
    Matrix4x4 game = Matrix(
      MachineAnchors.Compose(
        anchor,
        new Vec3f(),
        s.Twin.Arbor,
        2f * MathF.PI / 3f,
        null,
        turn
      )
    );

    Matrix4x4 ours = s
      .Motion.Parts.Single(p => ReferenceEquals(p.Mesh, mesh))
      .Moved();

    for (int v = 0; v < raw.VerticesCount * 3; v += 3) {
      Vector3 expected = Vector3.Transform(Vertex(raw, v), game);
      Vector3 at = Vector3.Transform(Vertex(mesh, v), ours);
      Assert.True(
        Vector3.Distance(expected, at) < 0.001f,
        $"the renderer puts the piece at {expected}, we at {at}"
      );
    }
  }

  // Fails when the cutter is drawn in the shape's own metal whatever is fitted (mutant: DrawnTextures answers null).
  [Fact]
  public void The_fitted_cutter_names_its_textures() {
    Stand s = Stood();

    Assert.Equal(
      "shaper-cutter|" + CutterTextureSource.CutterTexture,
      s.Twin.TextureKey
    );
    s.Server.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = null;
    Sync(s);
    Assert.Null(s.Twin.TextureKey);
  }

  // Fails when a frame of a shaper at rest allocates (mutant: DrawnMotion answers a new state each call).
  [Theory]
  [InlineData(null)]
  [InlineData("feed-lapfaces")]
  [InlineData("feed-arbor-pinion")]
  public void A_shaper_at_rest_allocates_nothing_on_a_frame(string? job) {
    Stand s = Stood();
    if (job is not null)
      Mount(s, job);
    Sync(s);
    for (int i = 0; i < 200; i++) {
      s.Twin.OnRenderFrame(0.1f, EnumRenderStage.Before);
      s.Twin.DrawnNow();
    }
    // The world's own api is a substitute, which allocates on every call.
    ICoreClientAPI quiet = new Quiet<ICoreClientAPI>()
      .Answer("Side", EnumAppSide.Client)
      .Answer("World", _world.ClientApi.World)
      .Answer("ObjectCache", _world.ClientApi.ObjectCache)
      .Object;
    s.Twin.Api = quiet;
    s.Twin.GetBehavior<BEBehaviorTurningParts>()!.Api = quiet;
    s.Twin.OnRenderFrame(0.016f, EnumRenderStage.Before);
    s.Twin.DrawnNow();

    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 60; i++) {
      s.Twin.OnRenderFrame(0.016f, EnumRenderStage.Before);
      s.Twin.DrawnNow();
    }

    Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
  }

  private void Drawn(BEBehaviorMotion motion) {
    motion.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      _world.DrawTesselator
    );
    Step(0f);
  }

  private static Vector3 Vertex(MeshData mesh, int at) =>
    new(mesh.xyz[at], mesh.xyz[at + 1], mesh.xyz[at + 2]);

  private static IEnumerable<ElementPose> All(List<ElementPose>? poses) =>
    (poses ?? []).SelectMany(p => All(p.ChildElementPoses).Prepend(p));

  private static Matrix4x4 Matrix(float[] m) =>
    new(
      m[0],
      m[1],
      m[2],
      m[3],
      m[4],
      m[5],
      m[6],
      m[7],
      m[8],
      m[9],
      m[10],
      m[11],
      m[12],
      m[13],
      m[14],
      m[15]
    );
}
