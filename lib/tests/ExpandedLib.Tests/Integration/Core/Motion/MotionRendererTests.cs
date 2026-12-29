using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="MotionRenderer"/> on a render API that records: what a frame draws, poses and lights for a
/// part in view, out of it and paused.</summary>
/// <remarks>The camera stands in the cell 0, 64, 0 and looks north with a view 90 degrees wide and high; the sun
/// looks at the same cell from far off.</remarks>
[Collection(ExHarmonyCollection.Name)]
public class MotionRendererTests {
  private const int ViewDistance = 128;

  private static readonly EnumRenderStage[] FrameStages =
  [
    EnumRenderStage.Before,
    EnumRenderStage.ShadowFar,
    EnumRenderStage.ShadowNear,
    EnumRenderStage.Opaque,
  ];

  private static readonly float[] SunProjection =
  [
    2,
    0,
    0,
    0,
    0,
    3,
    0,
    0,
    0,
    0,
    4,
    0,
    0,
    0,
    0,
    1,
  ];

  private static readonly float[] SunView =
  [
    1,
    0,
    0,
    0,
    0,
    1,
    0,
    0,
    0,
    0,
    1,
    0,
    5,
    6,
    7,
    1,
  ];

  private static readonly float[] NearProjection =
  [
    5,
    0,
    0,
    0,
    0,
    6,
    0,
    0,
    0,
    0,
    7,
    0,
    0,
    0,
    0,
    1,
  ];

  private readonly float[] _answer = new float[16];
  private bool _near;
  private readonly string _player = Guid.NewGuid().ToString();
  private readonly ICoreClientAPI _capi = Substitute.For<ICoreClientAPI>();
  private readonly EntityPlayer _eyes = new() {
    CameraPos = new Vec3d(0.5, 64.5, 0.5),
  };
  private readonly FrustumCulling _culler = new();
  private readonly List<Upload> _uploads = [];
  private readonly List<Drawn> _draws = [];
  private readonly List<(MultiTextureMeshRef Mesh, float[] Matrix)> _shadows =
  [];
  private readonly List<BlockPos> _lightReads = [];
  private int _lit;
  private readonly Dictionary<(int X, int Y, int Z), int> _absorbs = [];
  private readonly MotionRenderer _renderer;
  private IShaderProgram _program = Substitute.For<IShaderProgram>();
  private readonly Dictionary<MeshRef, float[]> _written = [];
  private int _page;
  private double _shadowRange = 60;
  private int _poses;
  private Matrix4x4 _pose = Matrix4x4.Identity;

  public MotionRendererTests() {
    _capi.ObjectCache.Returns(new Dictionary<string, object>());
    IClientPlayer player = Substitute.For<IClientPlayer>();
    player.PlayerUID.Returns(_player);
    player.Entity.Returns(_eyes);
    _capi.World.Player.Returns(player);
    _culler.UpdateViewDistance(ViewDistance);
    StubBlocks();
    StubRender();
    _renderer = MotionRenderer.For(_capi);
  }

  private MotionView View => MotionView.For(_capi);

  private void StubBlocks() {
    IBlockAccessor blocks = _capi.World.BlockAccessor;
    blocks
      .GetBlock(Arg.Any<BlockPos>())
      .Returns(ci => {
        BlockPos at = ci.Arg<BlockPos>();
        return new Block {
          LightAbsorption = _absorbs.GetValueOrDefault(
            (at.X, at.InternalY, at.Z)
          ),
        };
      });
    blocks
      .GetLightRGBsAsInt(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>())
      .Returns(ci =>
        HashCode.Combine(
          ci.ArgAt<int>(0),
          ci.ArgAt<int>(1),
          ci.ArgAt<int>(2),
          _lit
        )
      );
    blocks
      .GetLightRGBs(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int>())
      .Returns(ci => {
        _lightReads.Add(
          new BlockPos(ci.ArgAt<int>(0), ci.ArgAt<int>(1), ci.ArgAt<int>(2))
        );
        return new Vec4f(
          ci.ArgAt<int>(0),
          ci.ArgAt<int>(1),
          ci.ArgAt<int>(2),
          1 + _lit
        );
      });
  }

  private void StubRender() {
    IRenderAPI render = _capi.Render;
    render.DefaultFrustumCuller.Returns(_culler);
    render.CurrentProjectionMatrix.Returns(_ =>
      Answer(_near ? NearProjection : SunProjection)
    );
    render.CurrentModelviewMatrix.Returns(_ => Answer(SunView));
    render
      .UploadMesh(Arg.Any<MeshData>())
      .Returns(ci => {
        MeshData mesh = ci.Arg<MeshData>();
        var upload = new Upload(mesh.Flags.Take(mesh.VerticesCount).ToArray());
        _uploads.Add(upload);
        return upload;
      });
    render
      .When(r => r.UpdateMesh(Arg.Any<MeshRef>(), Arg.Any<MeshData>()))
      .Do(ci => {
        CustomMeshDataPartFloat floats = ci.Arg<MeshData>().CustomFloats;
        _written[ci.Arg<MeshRef>()] = floats
          .Values.Take(floats.Count)
          .ToArray();
      });
    render
      .When(r => r.RenderMeshInstanced(Arg.Any<MeshRef>(), Arg.Any<int>()))
      .Do(ci =>
        _draws.Add(
          new Drawn(
            (Upload)ci.Arg<MeshRef>(),
            ci.ArgAt<int>(1),
            _page,
            _written[ci.Arg<MeshRef>()]
          )
        )
      );
    float[] sun = [];
    IShaderProgram map = Substitute.For<IShaderProgram>();
    map.When(p => p.UniformMatrix("mvpMatrix", Arg.Any<float[]>()))
      .Do(ci => sun = [.. ci.Arg<float[]>()]);
    render.CurrentActiveShader.Returns(map);
    render
      .When(r =>
        r.RenderMultiTextureMesh(Arg.Any<MultiTextureMeshRef>(), "tex2d")
      )
      .Do(ci => _shadows.Add((ci.Arg<MultiTextureMeshRef>(), sun)));
    StubProgram();
    _capi.Shader.GetProgramByName("instanced").Returns(_ => _program);
  }

  // The game answers either matrix in the same array.
  private float[] Answer(float[] matrix) {
    matrix.CopyTo(_answer, 0);
    return _answer;
  }

  private void StubProgram() =>
    _program
      .When(p => p.BindTexture2D(Arg.Is("tex"), Arg.Any<int>(), Arg.Is(0)))
      .Do(ci => _page = ci.ArgAt<int>(1));

  private void Frame() {
    foreach (EnumRenderStage stage in FrameStages) {
      _near = stage == EnumRenderStage.ShadowNear;
      bool shadow =
        stage is EnumRenderStage.ShadowFar or EnumRenderStage.ShadowNear;
      Vec3d eye = _eyes.CameraPos;
      double[] place =
      [
        1,
        0,
        0,
        0,
        0,
        1,
        0,
        0,
        0,
        0,
        1,
        0,
        -eye.X,
        -eye.Y,
        -eye.Z,
        1,
      ];
      const double near = 0.1;
      const double far = 1000;
      double[] seen = shadow
        ? [0.001, 0, 0, 0, 0, 0.001, 0, 0, 0, 0, 0.001, 0, 0, 0, 0, 1]
        :
        [
          1,
          0,
          0,
          0,
          0,
          1,
          0,
          0,
          0,
          0,
          (far + near) / (near - far),
          -1,
          0,
          0,
          2 * far * near / (near - far),
          0,
        ];
      _culler.CalcFrustumEquations(
        new BlockPos((int)eye.X, (int)eye.Y, (int)Math.Floor(eye.Z)),
        seen,
        place
      );
      _culler.shadowRangeX = _culler.shadowRangeZ = _shadowRange;
      _renderer.OnRenderFrame(0.016f, stage);
    }
  }

  private MotionPart Part(
    BlockPos cell,
    MeshData? mesh = null,
    Cuboidf? path = null,
    Vec3f? turn = null,
    params BlockPos[] footprint
  ) {
    var part = Unadded(cell, mesh, path, turn, null, footprint);
    _renderer.Add(part);
    return part;
  }

  private MotionPart Glowing(
    BlockPos cell,
    MeshData mesh,
    System.Func<MotionGlow?> glow
  ) {
    var part = Unadded(cell, mesh, null, null, glow, []);
    _renderer.Add(part);
    return part;
  }

  private MotionPart Unadded(
    BlockPos cell,
    MeshData? mesh,
    Cuboidf? path,
    Vec3f? turn,
    System.Func<MotionGlow?>? glow,
    BlockPos[] footprint,
    bool workItem = false
  ) =>
    new(
      mesh ?? Box(0, 0, 0, 1, 1, 1),
      new MultiTextureMeshRef([], []),
      cell,
      turn ?? new Vec3f(),
      path ?? new Cuboidf(0, 0, 0, 1, 1, 1),
      () => {
        _poses++;
        return _pose;
      },
      new MotionLight(View, footprint),
      glow: glow,
      workItem: workItem
    );

  // One quad through two opposite corners of the box.
  private static MeshData Box(
    float x1,
    float y1,
    float z1,
    float x2,
    float y2,
    float z2,
    int page = 1,
    int flags = 0
  ) {
    var mesh = new MeshData(4, 6, false, true, false, true);
    mesh.SetXyz([x1, y1, z1, x2, y1, z1, x2, y2, z2, x1, y2, z2]);
    mesh.SetUv([0, 0, 1, 0, 1, 1, 0, 1]);
    mesh.SetVerticesCount(4);
    mesh.SetIndices([0, 1, 2, 0, 2, 3]);
    mesh.SetIndicesCount(6);
    mesh.SetTexPos(
      new TextureAtlasPosition {
        x1 = 0,
        y1 = 0,
        x2 = 1,
        y2 = 1,
        atlasTextureId = page,
      }
    );
    mesh.TextureIndicesCount = 1;
    for (int i = 0; i < 4; i++)
      mesh.Flags[i] = flags;
    return mesh;
  }

  private void Dirty(int x, int y, int z) =>
    _capi.Event.ChunkDirty += Raise.Event<ChunkDirtyDelegate>(
      new Vec3i(x, y, z),
      Substitute.For<IWorldChunk>(),
      EnumChunkDirtyReason.MarkedDirty
    );

  private static Vector3[] Vertices(MeshData mesh) =>
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(i => new Vector3(
          mesh.xyz[i * 3],
          mesh.xyz[i * 3 + 1],
          mesh.xyz[i * 3 + 2]
        )),
    ];

  private static Vector3 Through(float[] m, Vector3 v) =>
    new(
      m[0] * v.X + m[4] * v.Y + m[8] * v.Z + m[12],
      m[1] * v.X + m[5] * v.Y + m[9] * v.Z + m[13],
      m[2] * v.X + m[6] * v.Y + m[10] * v.Z + m[14]
    );

  private static void Near(
    IEnumerable<Vector3> expected,
    IEnumerable<Vector3> actual
  ) {
    foreach ((Vector3 e, Vector3 a) in expected.Zip(actual, (e, a) => (e, a)))
      Assert.True(Vector3.Distance(e, a) < 1e-4f, $"expected {e}, was {a}");
  }

  #region What a frame costs

  // Fails when a pass reads the player or the culler once a part.
  [Fact]
  public void A_frame_reads_the_eye_as_often_for_many_parts_as_for_one() {
    Part(new BlockPos(0, 64, -10));
    Frame();
    _capi.Render.ClearReceivedCalls();
    Frame();
    int one = EyeReads();
    for (int i = 1; i < 5; i++)
      Part(new BlockPos(i, 64, -10));
    Frame();
    _capi.Render.ClearReceivedCalls();

    Frame();

    Assert.Equal(one, EyeReads());
  }

  private int EyeReads() =>
    _capi
      .Render.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "get_DefaultFrustumCuller");

  // Fails when a part with no upload is drawn in a shadow pass, or is left out of the opaque one.
  [Fact]
  public void A_part_with_no_upload_casts_no_shadow() {
    MotionPart part = new(
      Box(0, 0, 0, 1, 1, 1),
      null,
      new BlockPos(0, 64, -10),
      new Vec3f(),
      new Cuboidf(0, 0, 0, 1, 1, 1),
      () => _pose,
      new MotionLight(View, [])
    );
    _renderer.Add(part);

    Frame();

    Assert.Single(_draws);
    Assert.Empty(_shadows);

    MotionPart caster = Part(new BlockPos(1, 64, -10));
    Frame();
    Assert.Equal(2, _shadows.Count);
    _renderer.Remove(caster);
    _capi.Render.ClearReceivedCalls();
    Frame();

    _ = _capi.Render.DidNotReceive().CurrentModelviewMatrix;
  }

  // Fails when a part is drawn out of the frustum or the range of the pass, when a shadow pass is skipped, when a
  // culled part is posed or lit, or when the passes of one frame do not share a pose.
  [Theory]
  [InlineData(0, -10, 1, 2, 1)] // in view
  [InlineData(0, 10, 0, 2, 1)] // behind, its shadow in range
  [InlineData(0, 100, 0, 0, 0)] // behind and past the shadows
  [InlineData(60, -10, 0, 0, 0)] // beside the view
  [InlineData(0, -128, 1, 0, 1)] // the last cell of the view distance
  [InlineData(0, -132, 0, 0, 0)] // past it
  public void A_part_costs_its_draws_and_one_pose_only_where_it_shows(
    int x,
    int z,
    int opaque,
    int shadows,
    int poses
  ) {
    Part(new BlockPos(x, 64, z));

    Frame();

    Assert.Equal(opaque, _draws.Count);
    Assert.Equal(shadows, _shadows.Count);
    Assert.Equal(poses, _poses);
    Assert.Equal(opaque, _lightReads.Count);
  }

  // Fails when the pose taken in one frame is kept into the next.
  [Fact]
  public void A_part_in_view_is_posed_anew_each_frame() {
    Part(new BlockPos(0, 64, -10));

    Frame();
    _pose = Matrix4x4.CreateTranslation(8, 0, 0);
    Frame();

    Assert.Equal(2, _poses);
    Assert.Equal(-0.5f, _draws[0].Matrix(0)[12]);
    Assert.Equal(0f, _draws[1].Matrix(0)[12]);
  }

  // Fails when the frustum is asked for the box the part has at rest, or for the path unturned.
  [Theory]
  [InlineData(0, 1)]
  [InlineData(180, 0)]
  public void A_part_whose_path_reaches_into_view_is_drawn(
    float turn,
    int drawn
  ) {
    Part(
      new BlockPos(30, 64, -10),
      path: new Cuboidf(-25, 0, 0, 1, 1, 1),
      turn: new Vec3f(0, turn, 0)
    );

    Frame();

    Assert.Equal(drawn, _draws.Count);
  }

  // Fails when a client gets a second renderer, a stage is not registered, or nothing drawn still takes the shader.
  [Fact]
  public void One_renderer_a_client_draws_nothing_when_it_holds_no_part() {
    Assert.Same(_renderer, MotionRenderer.For(_capi));
    foreach (EnumRenderStage stage in FrameStages)
      _capi
        .Event.Received(1)
        .RegisterRenderer(_renderer, stage, Arg.Any<string>());

    Frame();

    _program.DidNotReceive().Use();
    _capi.Render.DidNotReceive().GlDisableCullFace();
  }

  // Fails when exlib's client start does not make the renderer.
  [Fact]
  public void The_client_start_of_exlib_registers_the_renderer() {
    using var world = new TestWorld();
    IChatCommandApi commands = Substitute.For<IChatCommandApi>();
    commands.Parsers.Returns(new CommandArgumentParsers(world.ClientApi));
    world.ClientApi.ChatCommands.Returns(commands);
    var exlib = new ExpandedLibModSystem();
    ReflectionHelpers.SetProperty(
      exlib,
      nameof(ModSystem.Mod),
      world.Mods.GetMod("exlib")!
    );
    exlib.Start(world.ClientApi);
    try {
      exlib.StartClientSide(world.ClientApi);

      world
        .ClientApi.Event.Received(1)
        .RegisterRenderer(
          Arg.Any<MotionRenderer>(),
          EnumRenderStage.Opaque,
          Arg.Any<string>()
        );
    } finally {
      exlib.Dispose();
    }
  }

  // Fails when a program the game has reloaded is drawn with, or one that stands is fetched each frame.
  [Fact]
  public void A_reloaded_shader_is_fetched_again() {
    Part(new BlockPos(0, 64, -10));
    Frame();
    Frame();
    _capi.Shader.Received(1).GetProgramByName("instanced");

    _program.Disposed.Returns(true);
    _program = Substitute.For<IShaderProgram>();
    Frame();

    _program.Received(1).Use();
  }

  #endregion

  #region Far pause

  // Fails when a far part is posed again, when one that has no pose yet gets none, when coming near keeps the old
  // pose, or when the poses missed are asked for afterwards.
  [Fact]
  public void A_part_past_the_pause_keeps_its_pose_until_the_player_is_near() {
    ExPreferences.SetForPlayer(_player, "motionpause", "48");
    Part(new BlockPos(0, 64, -60));

    Frame();
    _pose = Matrix4x4.CreateTranslation(16, 0, 0);
    Frame();
    Frame();

    Assert.Equal(1, _poses);
    Assert.Equal([-0.5f, -0.5f, -0.5f], _draws.Select(d => d.Matrix(0)[12]));

    _eyes.CameraPos = new Vec3d(0.5, 64.5, -30);
    Frame();

    Assert.Equal(2, _poses);
    Assert.Equal(0.5f, _draws[^1].Matrix(0)[12]);
  }

  // Fails when a player who chose no distance has far parts stand still (mutant: the preference's default 48).
  [Theory]
  [InlineData(null, 2)]
  [InlineData("48", 1)]
  public void A_far_part_moves_unless_a_distance_is_chosen(
    string? blocks,
    int poses
  ) {
    if (blocks != null)
      ExPreferences.SetForPlayer(_player, "motionpause", blocks);
    Part(new BlockPos(0, 64, -100));

    Frame();
    _pose = Matrix4x4.CreateTranslation(16, 0, 0);
    Frame();

    Assert.Equal(poses, _poses);
  }

  // Fails when the distance is taken to another point than the nearest of the path, when the distance itself
  // pauses, or when 0 pauses everything.
  [Theory]
  [InlineData(null, -100, false)]
  [InlineData("48", -49, false)]
  [InlineData("48", -50, true)]
  [InlineData("16", -17, false)]
  [InlineData("16", -18, true)]
  [InlineData("0", -120, false)]
  public void The_pause_counts_from_the_nearest_point_of_the_path(
    string? blocks,
    int z,
    bool paused
  ) {
    _eyes.CameraPos = new Vec3d(0.5, 64.5, 0);
    if (blocks != null)
      ExPreferences.SetForPlayer(_player, "motionpause", blocks);

    MotionPart part = Part(new BlockPos(0, 64, z));

    Assert.Equal(paused, View.Paused(part.Reach));
  }

  // Fails when an axis is left out of the distance.
  [Theory]
  [InlineData(60, 64, 0)]
  [InlineData(-60, 64, 0)]
  [InlineData(0, 124, 0)]
  [InlineData(0, 64, 60)]
  public void The_pause_counts_along_every_axis(int x, int y, int z) {
    ExPreferences.SetForPlayer(_player, "motionpause", "48");

    Assert.True(View.Paused(Part(new BlockPos(x, y, z)).Reach));
  }

  #endregion

  #region Drawn together

  // Fails when instances that have not changed are uploaded again, or a change of place or of count is not.
  [Fact]
  public void Instances_are_uploaded_only_when_they_change() {
    MotionPart first = Part(new BlockPos(0, 64, -10));
    MotionPart second = Part(new BlockPos(1, 64, -10), first.Mesh);

    Frame();
    Frame();
    Assert.Equal(1, Updates);
    Assert.Equal(2, _draws.Count);

    _eyes.CameraPos = new Vec3d(0.6, 64.5, 0.5);
    Frame();
    Assert.Equal(2, Updates);

    _renderer.Remove(second);
    Frame();
    Assert.Equal(3, Updates);
  }

  // Fails when changed instances are written into a buffer drawn in the last two frames, when every change makes a new
  // upload, when parts at rest hold more than one, or when an upload outlives its part.
  [Fact]
  public void Changed_instances_go_to_the_upload_drawn_longest_ago() {
    MotionPart part = Part(new BlockPos(0, 64, -10));
    Frame();
    Frame();
    Assert.Single(_uploads);

    for (int i = 1; i <= 6; i++) {
      _eyes.CameraPos = new Vec3d(0.5 + i * 0.1, 64.5, 0.5);
      Frame();
    }

    Assert.Equal(
      [0, 0, 1, 2, 0, 1, 2, 0],
      _draws.Select(d => _uploads.IndexOf(d.Mesh))
    );
    Assert.Equal(
      [0, 0, -0.1f, -0.2f, -0.3f, -0.4f, -0.5f, -0.6f],
      _draws.Select(d =>
        MathF.Round(d.Matrix(0)[12] - _draws[0].Matrix(0)[12], 3)
      )
    );
    _renderer.Remove(part);
    Assert.Equal([true, true, true], _uploads.Select(u => u.Disposed));
  }

  // Fails when a mesh made anew for more instances goes on in the old round, or makes an upload it does not draw.
  [Fact]
  public void A_mesh_outgrown_starts_again_with_one_upload() {
    MotionPart first = Part(new BlockPos(0, 64, -10));
    for (int i = 0; i < 3; i++) {
      _eyes.CameraPos = new Vec3d(0.5 + i * 0.1, 64.5, 0.5);
      Frame();
    }
    for (int i = 0; i < 64; i++)
      Part(new BlockPos(i % 8, 64, -20 - i / 8), first.Mesh);

    Frame();

    Assert.Equal([true, true, true, false], _uploads.Select(u => u.Disposed));
    Assert.Equal(65, _draws[^1].Count);
    Assert.Same(_uploads[3], _draws[^1].Mesh);
  }

  private int Updates =>
    _capi
      .Render.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == nameof(IRenderAPI.UpdateMesh));

  // Fails when parts of one mesh take a draw each, or an instance is written over another's.
  [Fact]
  public void Parts_of_one_mesh_are_one_draw() {
    MeshData mesh = Box(0, 0, 0, 1, 1, 1);
    for (int i = 0; i < 70; i++)
      Part(new BlockPos(i % 7, 64, -20 - i / 7), mesh);

    Frame();

    Drawn draw = Assert.Single(_draws);
    Assert.Equal(70, draw.Count);
    Assert.Equal(
      Enumerable.Range(0, 70).Select(i => (i % 7 - 0.5f, -20 - i / 7 - 0.5f)),
      Enumerable
        .Range(0, 70)
        .Select(i => (draw.Matrix(i)[12], draw.Matrix(i)[14]))
    );
    Assert.Equal(140, _shadows.Count);
  }

  // Fails when an instance out of view is counted or written.
  [Fact]
  public void A_part_out_of_view_is_left_out_of_the_draw_of_its_mesh() {
    MeshData mesh = Box(0, 0, 0, 1, 1, 1);
    Part(new BlockPos(0, 64, 10), mesh);
    Part(new BlockPos(3, 64, -10), mesh);

    Frame();

    Drawn draw = Assert.Single(_draws);
    Assert.Equal(1, draw.Count);
    Assert.Equal(2.5f, draw.Matrix(0)[12]);
  }

  // Fails when a mesh's pages are drawn with one page bound.
  [Fact]
  public void A_mesh_on_two_atlas_pages_is_two_draws() {
    MeshData mesh = Box(0, 0, 0, 1, 1, 1, page: 1);
    mesh.AddMeshData(Box(0, 0, 0, 1, 1, 1, page: 2));
    Part(new BlockPos(0, 64, -10), mesh);
    Part(new BlockPos(1, 64, -10), mesh);

    Frame();

    Assert.Equal([(1, 2), (2, 2)], _draws.Select(d => (d.Page, d.Count)));
  }

  #endregion

  #region Heat

  private readonly List<(int Glow, Vec4f Colour, float X)> _worked = [];

  private IStandardShaderProgram StubStandard() {
    IStandardShaderProgram standard = Substitute.For<IStandardShaderProgram>();
    int glow = 0;
    Vec4f colour = new();
    float x = 0;
    standard
      .When(s => s.ExtraGlow = Arg.Any<int>())
      .Do(ci => glow = ci.Arg<int>());
    standard
      .When(s => s.RgbaGlowIn = Arg.Any<Vec4f>())
      .Do(ci => colour = ci.Arg<Vec4f>());
    standard
      .When(s => s.ModelMatrix = Arg.Any<float[]>())
      .Do(ci => x = ci.Arg<float[]>()[12]);
    _capi
      .Render.PreparedStandardShader(
        Arg.Any<int>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      )
      .Returns(standard);
    _capi
      .Render.When(r =>
        r.RenderMultiTextureMesh(Arg.Any<MultiTextureMeshRef>(), "tex")
      )
      .Do(_ => _worked.Add((glow, colour, x)));
    return standard;
  }

  // Fails when a hot work piece is instanced (mutant: DrawOpaque keeps it in _seen) or not drawn by HeatShader.Work, a
  // shader stays in use (mutants: each Stop dropped) or the piece is kept after the frame (mutant: _hot not cleared).
  [Fact]
  public void A_hot_work_piece_is_drawn_by_itself_at_its_temperature() {
    IStandardShaderProgram standard = StubStandard();
    MeshData mesh = Box(0, 0, 0, 1, 1, 1);
    float temp = 900f;
    Glowing(new BlockPos(0, 64, -10), mesh, () => null);
    Glowing(
      new BlockPos(2, 64, -10),
      mesh,
      () => new MotionGlow(120) { WorkTempC = temp }
    );

    Frame();

    Assert.Equal(1, Assert.Single(_draws).Count);
    var hot = Assert.Single(_worked);
    float[] colour = HeatGlow.Color(900f, held: false);
    Assert.Equal(HeatGlow.Vertex(900f), hot.Glow);
    Assert.Equal(
      (colour[0], colour[1], colour[2]),
      (hot.Colour.R, hot.Colour.G, hot.Colour.B)
    );
    Assert.Equal(HeatGlow.Vertex(900f) / 255f, hot.Colour.A);
    Assert.Equal(1.5f, hot.X);
    Received.InOrder(() => {
      _program.Stop();
      _capi.Render.PreparedStandardShader(
        Arg.Any<int>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      );
      standard.Stop();
    });
    Assert.Empty(
      (List<MotionPart>)
        typeof(MotionRenderer)
          .GetField("_hot", BindingFlags.Instance | BindingFlags.NonPublic)!
          .GetValue(MotionRenderer.For(_capi))!
    );

    int uploads = _uploads.Count;
    _worked.Clear();
    temp = 700f;
    Frame();

    Assert.Equal(HeatGlow.Vertex(700f), Assert.Single(_worked).Glow);
    Assert.Equal(uploads, _uploads.Count);
  }

  // Fails when a piece under the glow is still drawn by itself (mutant: AskGlow drops the Vertex test).
  [Fact]
  public void A_cold_work_piece_is_drawn_with_its_mesh() {
    StubStandard();
    MeshData mesh = Box(0, 0, 0, 1, 1, 1);
    Glowing(new BlockPos(0, 64, -10), mesh, () => null);
    Glowing(
      new BlockPos(2, 64, -10),
      mesh,
      () => new MotionGlow(0) { WorkTempC = HeatGlow.ColdC }
    );

    Frame();

    Assert.Equal(2, Assert.Single(_draws).Count);
    Assert.Empty(_worked);
  }

  // Fails when a work item is instanced or drawn by the standard shader, a cold one is left to its mesh (mutant: no
  // workItem branch in AskGlow), the shader stays in use (no EndWork) or the piece is kept (no _items.Clear).
  [Theory]
  [InlineData(20f)]
  [InlineData(900f)]
  public void A_work_item_is_drawn_by_the_anvil_s_shader(float temp) {
    IStandardShaderProgram standard = StubStandard();
    IShaderProgram work = Substitute.For<IShaderProgram>();
    _capi
      .ModLoader.GetModSystem<SurvivalCoreSystem>()
      .Returns(new SurvivalCoreSystem { smithingWorkItemShader = work });
    var drawn = new List<float>();
    work.When(p => p.UniformMatrix("modelMatrix", Arg.Any<float[]>()))
      .Do(ci => drawn.Add(ci.Arg<float[]>()[12]));
    MeshData mesh = Box(0, 0, 0, 1, 1, 1);
    MotionPart item = Unadded(
      new BlockPos(2, 64, -10),
      mesh,
      null,
      null,
      () => new MotionGlow(120) { WorkTempC = temp },
      [],
      workItem: true
    );
    _renderer.Add(item);
    Part(new BlockPos(0, 64, -10), mesh);

    Frame();

    Assert.Equal(1, Assert.Single(_draws).Count);
    Assert.Single(_worked);
    work.Received(1).Use();
    work.Received(1).Uniform("extraGlow", HeatGlow.Vertex(temp));
    work.Received(1).Stop();
    standard.DidNotReceive().Stop();
    Assert.Equal(1.5f, drawn[0]);

    _worked.Clear();
    _renderer.Remove(item);
    Frame();

    Assert.Empty(_worked);
  }

  #endregion

  #region Place

  // Fails when a side is turned wrong, when the pose is taken after the turn, or when the pose's voxels are read as
  // blocks. The game's own mesh rotation is the reference.
  [Theory]
  [InlineData(0, 0, 0)]
  [InlineData(0, 90, 0)]
  [InlineData(0, 180, 0)]
  [InlineData(0, 270, 0)]
  [InlineData(90, 90, 0)]
  [InlineData(0, 90, 90)]
  public void A_part_stands_as_its_mesh_posed_then_turned_with_the_block(
    float x,
    float y,
    float z
  ) {
    MeshData mesh = Box(0.125f, 0.25f, 0.375f, 0.5f, 0.75f, 0.875f);
    _pose =
      Matrix4x4.CreateRotationZ(0.5f) * Matrix4x4.CreateTranslation(3, 5, -2);
    MeshData posed = mesh.Clone();
    Vector3[] moved =
    [
      .. Vertices(mesh).Select(v => Vector3.Transform(v * 16, _pose) / 16),
    ];
    for (int i = 0; i < moved.Length; i++)
      moved[i].CopyTo(posed.xyz, i * 3);
    posed.Rotate(
      new Vec3f(0.5f, 0.5f, 0.5f),
      x * GameMath.DEG2RAD,
      y * GameMath.DEG2RAD,
      z * GameMath.DEG2RAD
    );
    Vector3[] stands =
    [
      .. Vertices(posed).Select(v => v + new Vector3(1.5f, -0.5f, -10.5f)),
    ];

    Part(new BlockPos(2, 64, -10), mesh, turn: new Vec3f(x, y, z));
    Frame();

    float[] drawn = Assert.Single(_draws).Matrix(0);
    Near(stands, Vertices(mesh).Select(v => Through(drawn, v)));
    Near(
      stands.Select(v => new Vector3(
        2 * (v.X + 5),
        3 * (v.Y + 6),
        4 * (v.Z + 7)
      )),
      Vertices(mesh).Select(v => Through(_shadows[0].Matrix, v))
    );
  }

  // Fails when a pass's projection is read after its view was asked, when a pass is left out, or when the shadow keeps
  // the pose of an earlier frame.
  [Fact]
  public void Each_shadow_pass_takes_a_part_at_its_pose_through_its_own_sun() {
    MeshData mesh = Box(0.125f, 0.25f, 0.375f, 0.5f, 0.75f, 0.875f);
    Part(new BlockPos(2, 64, -10), mesh);
    foreach (float turned in new[] { 0.5f, 1.25f }) {
      _pose = Matrix4x4.CreateRotationZ(turned);
      Vector3[] stands =
      [
        .. Vertices(mesh)
          .Select(v =>
            Vector3.Transform(v, _pose) + new Vector3(6.5f, 5.5f, -3.5f)
          ),
      ];
      _shadows.Clear();
      Frame();

      Assert.Equal(2, _shadows.Count);
      Near(
        stands.Select(v => v * new Vector3(2, 3, 4)),
        Vertices(mesh).Select(v => Through(_shadows[0].Matrix, v))
      );
      Near(
        stands.Select(v => v * new Vector3(5, 6, 7)),
        Vertices(mesh).Select(v => Through(_shadows[1].Matrix, v))
      );
    }
  }

  // Fails when a pose is left out of the box, when only the last counts, or when its voxels are read as blocks.
  [Fact]
  public void The_path_box_holds_the_mesh_in_every_pose() {
    MeshData mesh = Box(0, 0, 0, 1, 0.5f, 1);

    Cuboidf path = MotionPart.PathOf(
      mesh,
      [
        Matrix4x4.CreateTranslation(8, 0, 0),
        Matrix4x4.CreateRotationZ(MathF.PI / 2),
        Matrix4x4.Identity,
      ]
    );

    Near(
      [new Vector3(-0.5f, 0, 0), new Vector3(1.5f, 1, 1)],
      [
        new Vector3(path.X1, path.Y1, path.Z1),
        new Vector3(path.X2, path.Y2, path.Z2),
      ]
    );
    Assert.Equal(new Cuboidf(0, 0, 0, 1, 0.5f, 1), MotionPart.PathOf(mesh, []));
  }

  #endregion

  #region Light

  // Fails when the light is the principal's cell's, or is read again with the part still in the cell.
  [Fact]
  public void A_part_takes_the_light_of_the_cell_its_middle_is_in() {
    var cell = new BlockPos(0, 64, -10);
    Part(cell, Box(0.25f, 0, 0, 0.75f, 1, 1));

    foreach (float voxels in new[] { 0f, 7f, 9f, 20f, -9f }) {
      _pose = Matrix4x4.CreateTranslation(voxels, 0, 0);
      Frame();
    }

    Assert.Equal([0f, 0f, 1f, 1f, -1f], _draws.Select(d => d.Light(0)[0]));
    Assert.Equal([64f, -10f, 1f], _draws[0].Light(0)[1..]);
    Assert.Equal([0, 1, -1], _lightReads.Select(p => p.X));
  }

  // Fails when a dark cell's own light is taken, when the footprint is read in its order rather than by distance,
  // when a dark cell of it stands in, or when a block that lets some light through counts as dark.
  [Theory]
  [InlineData(32, "2", 1)]
  [InlineData(32, "2,1", 3)]
  [InlineData(32, "2,1,3,0", 2)]
  [InlineData(31, "2", 2)]
  public void A_part_in_a_dark_cell_takes_the_nearest_clear_cell(
    int absorbs,
    string dark,
    int lit
  ) {
    foreach (string x in dark.Split(','))
      _absorbs[(int.Parse(x), 64, -10)] = absorbs;
    BlockPos[] footprint =
    [
      .. new[] { 3, 1, 2, 0 }.Select(x => new BlockPos(x, 64, -10)),
    ];
    Part(
      new BlockPos(2, 64, -10),
      Box(0, 0, 0, 0.5f, 1, 1),
      footprint: footprint
    );

    Frame();

    Assert.Equal(lit, Assert.Single(_draws).Light(0)[0]);
  }

  // Fails when every part's light is read every frame, a part never gets its turn, or one that moved to another
  // cell waits for it.
  [Fact]
  public void The_lights_of_many_parts_are_read_in_turns() {
    MeshData mesh = Box(0, 0, 0, 1, 1, 1);
    for (int i = 0; i < 130; i++)
      Part(new BlockPos(i % 10, 64, -10 - i / 10), mesh);
    Frame();
    _lit = 1;
    int asks = 0;
    for (int frame = 0; frame < 3; frame++) {
      _capi.World.BlockAccessor.ClearReceivedCalls();
      _draws.Clear();
      Frame();
      asks += _capi
        .World.BlockAccessor.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "GetLightRGBsAsInt");
    }

    Assert.Equal(130, asks);
    Drawn drawn = Assert.Single(_draws);
    Assert.All(
      Enumerable.Range(0, drawn.Count),
      i => Assert.Equal(2f, drawn.Light(i)[3])
    );
    _pose = Matrix4x4.CreateTranslation(0, 16, 0);
    _draws.Clear();
    Frame();
    drawn = Assert.Single(_draws);
    Assert.All(
      Enumerable.Range(0, drawn.Count),
      i => Assert.Equal(65f, drawn.Light(i)[1])
    );
  }

  // Fails when a change of light is taken up only with an event, or an unchanged light is read into a new vector.
  [Fact]
  public void The_light_follows_a_change_that_raises_no_event() {
    var cell = new BlockPos(0, 64, -10);
    var light = new MotionLight(View, []);

    Vec4f first = light.At(cell.ToVec3d());
    Vec4f same = light.At(cell.ToVec3d());
    _lit = 5;
    Vec4f relit = light.At(cell.ToVec3d());

    Assert.Same(first, same);
    Assert.Equal([1f, 6f], [first.A, relit.A]);
    Assert.Equal(2, _lightReads.Count);
  }

  // Fails when the lit cell is kept though its own chunk or that of the cell that stands in for it is redrawn, or is
  // chosen again for any chunk's redraw.
  [Theory]
  [InlineData(1, true)]
  [InlineData(0, true)]
  [InlineData(7, false)]
  public void The_lit_cell_is_chosen_again_when_its_chunk_is_redrawn(
    int chunkX,
    bool chosen
  ) {
    var own = new BlockPos(32, 64, -5);
    var clear = new BlockPos(31, 64, -5);
    _absorbs[(32, 64, -5)] = 32;
    var light = new MotionLight(View, [clear]);

    light.At(own.ToVec3d());
    _absorbs.Clear();
    light.At(own.ToVec3d());
    Dirty(chunkX, 2, -1);
    light.At(own.ToVec3d());

    Assert.Equal(chosen ? [clear, own] : [clear], _lightReads);
  }

  // Fails when a height past the first dimension is read as the first one's.
  [Fact]
  public void The_light_is_that_of_the_points_dimension() {
    int height = BlockPos.DimensionBoundary + 64;
    _absorbs[(0, height, 0)] = 32;
    var light = new MotionLight(View, [new BlockPos(1, 64, 0, 1)]);

    light.At(new Vec3d(0.5, height + 0.5, 0.5));

    BlockPos read = Assert.Single(_lightReads);
    Assert.Equal((1, height), (read.X, read.InternalY));
  }

  #endregion

  #region Glow, removal, teardown

  // Fails when a glow reaches the other parts of the mesh, overwrites the shape's own, runs past 255 into the
  // other flags, or is written into the shared mesh.
  [Fact]
  public void A_glow_is_added_to_the_faces_of_its_part_alone() {
    const int other = 1 << 12;
    MeshData mesh = Box(0, 0, 0, 1, 1, 1, flags: other | 100);
    Part(new BlockPos(0, 64, -10), mesh);
    MotionPart hot = Part(new BlockPos(1, 64, -10), mesh);

    _renderer.Glow(hot, 50);
    Frame();

    Assert.Equal(
      [other | 100, other | 150],
      _draws.Select(d => d.Mesh.Flags[0]).Order()
    );
    Assert.All(_draws, d => Assert.Equal(1, d.Count));

    _draws.Clear();
    _renderer.Glow(hot, 200);
    Frame();

    Assert.Equal(
      [other | 100, other | 255],
      _draws.Select(d => d.Mesh.Flags[0]).Order()
    );
    Assert.Equal(other | 100, mesh.Flags[0]);
  }

  // Fails when a glow set to what it is uploads the mesh again, or one that changes keeps the old upload.
  [Fact]
  public void An_unchanged_glow_uploads_nothing() {
    MotionPart part = Part(new BlockPos(0, 64, -10));
    _renderer.Glow(part, 40);
    Frame();
    _renderer.Glow(part, 40);
    Frame();
    Assert.False(Assert.Single(_uploads).Disposed);

    _renderer.Glow(part, 0);
    Frame();

    Assert.Equal([true, false], _uploads.Select(u => u.Disposed));
  }

  // Fails when a part removed is still drawn, when the upload goes with the first of two parts or stays after the
  // last, or when a part the renderer does not hold takes one with it.
  [Fact]
  public void The_upload_goes_with_the_last_part_of_its_mesh() {
    MeshData mesh = Box(0, 0, 0, 1, 1, 1);
    MotionPart first = Part(new BlockPos(0, 64, -10), mesh);
    MotionPart second = Part(new BlockPos(1, 64, -10), mesh);
    Frame();

    _renderer.Remove(first);
    _renderer.Remove(first);
    Assert.False(Assert.Single(_uploads).Disposed);
    _draws.Clear();
    Frame();
    Assert.Equal(0.5f, Assert.Single(_draws).Matrix(0)[12]);

    _renderer.Remove(second);
    _renderer.Remove(second);
    Assert.All(_uploads, u => Assert.True(u.Disposed));
    Assert.Equal(0, _renderer.GroupCount);
  }

  // Fails when the teardown leaves a stage registered, an upload alive or the renderer in the client's cache.
  [Fact]
  public void Disposing_unregisters_every_stage_and_frees_the_uploads() {
    Part(new BlockPos(0, 64, -10));
    Frame();

    _renderer.Dispose();

    foreach (EnumRenderStage stage in FrameStages)
      _capi.Event.Received(1).UnregisterRenderer(_renderer, stage);
    Assert.True(Assert.Single(_uploads).Disposed);
    Assert.NotSame(_renderer, MotionRenderer.For(_capi));
  }

  #endregion

  private sealed class Upload(int[] flags) : MeshRef {
    public int[] Flags => flags;

    public override bool Initialized => true;
  }

  /// <summary>One instanced call: 4 floats of light, then 16 of matrix, an instance.</summary>
  private sealed record Drawn(Upload Mesh, int Count, int Page, float[] Values) {
    public float[] Light(int index) => Values[(index * 20)..(index * 20 + 4)];

    public float[] Matrix(int index) =>
      Values[(index * 20 + 4)..(index * 20 + 20)];
  }
}
