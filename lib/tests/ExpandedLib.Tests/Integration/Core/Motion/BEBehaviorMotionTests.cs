using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="BEBehaviorMotion"/> on the <see cref="PartMeshes"/> fixture: the states a machine gives,
/// and the parts and matrices that come out, the still body in the chunk among them.</summary>
[Collection(ExHarmonyCollection.Name)]
public class BEBehaviorMotionTests : IDisposable {
  private static readonly BlockPos Here = new(0, 64, 0);

  private static readonly string Fixture = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Data",
    "Harness",
    "PartMeshesFixture"
  );

  private readonly int _mainThread = RuntimeEnv.MainThreadId;
  private readonly TestWorld _world = new();
  private readonly ClientTwin _twin;
  private readonly BlockEntity _entity;
  private readonly BEBehaviorMotion _motion;
  private readonly ShapeMotion _shape;
  private float _frame = 15f;
  private readonly List<MultiTextureMeshRef> _uploads = [];

  public BEBehaviorMotionTests() {
    RuntimeEnv.MainThreadId = Environment.CurrentManagedThreadId;
    _world.RegisterClass("test-motion", typeof(PlainEntity));
    _world.RegisterClass("test-partmeshes", typeof(PlainEntity));
    _world.LoadAssets(Fixture);
    _world.ClientAssets(
      "partmeshes",
      Path.Combine(Fixture, "assets", "partmeshes")
    );
    _world.ClientTesselates = true;
    IClientPlayer player = Substitute.For<IClientPlayer>();
    player.PlayerUID.Returns(Guid.NewGuid().ToString());
    player.Entity.Returns(
      new EntityPlayer { CameraPos = new Vec3d(0.5, 64.5, 0.5) }
    );
    Capi.World.Player.Returns(player);
    Capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => {
        _uploads.Add(new MultiTextureMeshRef([], []));
        return _uploads[^1];
      });
    Block block = _world.World.GetBlock(
      new AssetLocation("partmeshes:press-n")
    )!;
    _world.Accessor.SetBlock(block.BlockId, Here, new ItemStack(block));
    _twin = ClientTwin.Stand(_world, _world.GetBlockEntity(Here)!)[0];
    _entity = _twin.Twin;
    _motion = Behaviour(Capi);
    _shape = ShapeMotion.From(
      ExpandedLib.Helpers.ExMeshCache.LoadShape(
        Capi,
        ExpandedLib.Helpers.ExMeshCache.ShapePathOf(block)
      )!
    );
  }

  public void Dispose() {
    _world.Dispose();
    RuntimeEnv.MainThreadId = _mainThread;
  }

  private ICoreClientAPI Capi => _world.ClientApi;

  private MotionRenderer Renderer => MotionRenderer.For(Capi);

  private BEBehaviorMotion Behaviour(ICoreAPI api) {
    var behaviour = new BEBehaviorMotion(_entity);
    _entity.Behaviors.Add(behaviour);
    behaviour.Initialize(api, new JsonObject(new JObject()));
    return behaviour;
  }

  // The press is unbuilt, so a machine that wants the whole shape says so.
  private static readonly System.Func<string[]?, string[]?> Whole = _ => null;

  private MotionSetup Cycling() =>
    new() { State = () => MotionState.At("cycle", _frame), Compose = Whole };

  private void Step(float seconds) =>
    Renderer.OnRenderFrame(seconds, EnumRenderStage.Before);

  // The chunk takes the body, and the next frame shows what goes with it.
  private DrawnCell Chunk() {
    DrawnCell cell = DrawnCell.Of(_twin);
    Step(0f);
    return cell;
  }

  private void Drive(MotionSetup setup) {
    _motion.Drive(setup);
    Chunk();
  }

  private int Redraws =>
    Capi
      .World.BlockAccessor.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == nameof(IBlockAccessor.MarkBlockDirty)
      );

  private void Build(int stage) {
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", stage);
    _entity
      .GetBehavior<ExRightClickConstructable>()
      .FromTreeAttributes(tree, Capi.World);
  }

  // The faces of the whole shape as far as the given stage, the way the block's construction draws it.
  private string[] Stage(int stage) {
    string[] added = ["Shell/*", "Frame/*", "Dial/*"];
    Shape shape = ExpandedLib.Helpers.ExMeshCache.LoadShape(
      Capi,
      ExpandedLib.Helpers.ExMeshCache.ShapePathOf(_entity.Block)
    )!;
    Capi.Tesselator.TesselateShape(
      new TesselationMetaData {
        SelectiveElements = added[..(stage + 1)],
        TexSource = Capi.Tesselator.GetTextureSource(_entity.Block),
        TypeForLogging = "stage",
      },
      shape,
      out MeshData mesh
    );
    return MeshFaces.Of(mesh);
  }

  // What is on screen: the body the chunk took last and the parts the renderer holds, at rest.
  private string[] Shown(DrawnCell chunk) =>
    MeshFaces.Of([
      .. chunk.Meshes.Select(m => m.Mesh),
      .. _motion.Parts.Select(p => p.Mesh),
    ]);

  // The matrices the renderer would write with the camera at the principal's cell.
  private List<float[]> Drawn() =>
    [
      .. _motion.Parts.Select(p =>
      {
        p.NextFrame();
        p.TakePose(MotionView.For(Capi).Look());
        return p.Matrix(new Vec3d(Here.X, Here.Y, Here.Z));
      }),
    ];

  private static float[] Blocks(Matrix4x4 m) =>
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
      m.M41 / 16,
      m.M42 / 16,
      m.M43 / 16,
      m.M44,
    ];

  private static void Same(float[] expected, float[] actual) {
    for (int i = 0; i < 16; i++)
      Assert.Equal(expected[i], actual[i], 4);
  }

  // Fails when the poses, a set of meshes or the stage warm parses the shape file for itself.
  [Fact]
  public void The_poses_the_drawing_and_the_warm_read_the_shape_file_once() {
    AssetLocation path = ExpandedLib.Helpers.ExMeshCache.ShapePathOf(
      _entity.Block
    );
    ShapeMotion.ResetForWorld();
    Capi.Assets.ClearReceivedCalls();

    Drive(new MotionSetup());
    _motion.WarmStages(3);
    _twin.Frames(0.05f, 3);

    Assert.Equal(3, PartMeshes.Of(Capi).Count);
    Assert.Single(
      Capi.Assets.ReceivedCalls(),
      c =>
        c.GetMethodInfo().Name == nameof(IAssetManager.TryGet)
        && path.Equals(c.GetArguments()[0])
    );
  }

  // Fails when the warm reads the base build's stages alone: each refit stage is then cut at its click.
  [Fact]
  public void The_warm_covers_each_refit_stage_over_the_finished_base() {
    BlockPos there = new(4, 64, 0);
    Block block = _world.World.GetBlock(
      new AssetLocation("partmeshes:refitpress")
    )!;
    _world.Accessor.SetBlock(block.BlockId, there, new ItemStack(block));
    ClientTwin twin = ClientTwin.Stand(_world, _world.GetBlockEntity(there)!)[
      0
    ];
    var motion = new BEBehaviorMotion(twin.Twin);
    twin.Twin.Behaviors.Add(motion);
    motion.Initialize(Capi, new JsonObject(new JObject()));
    motion.Drive(new MotionSetup());

    motion.WarmStages(8);
    twin.Frames(0.05f, 3);

    Assert.Equal(4, PartMeshes.Of(Capi).Count);
  }

  private readonly Queue<Action> _cuts = new();

  // Cuts wait here in place of a worker; Land runs them and hands them back.
  private PartMeshes Deferred() {
    PartMeshes meshes = PartMeshes.Of(Capi);
    meshes.Run = _cuts.Enqueue;
    return meshes;
  }

  private void Land() {
    while (_cuts.Count > 0)
      _cuts.Dequeue()();
  }

  // Makes the unbuilt stage what the block's own mesh shows, and gives that mesh.
  private MeshData OwnMesh(params string[] shown) {
    string[] elements = shown.Length > 0 ? shown : ["Shell/*"];
    _entity.Block.Shape.SelectiveElements = elements;
    Capi.Tesselator.TesselateShape(
      new TesselationMetaData {
        SelectiveElements = elements,
        TexSource = Capi.Tesselator.GetTextureSource(_entity.Block),
        TypeForLogging = "own",
      },
      ExpandedLib.Helpers.ExMeshCache.LoadShape(
        Capi,
        ExpandedLib.Helpers.ExMeshCache.ShapePathOf(_entity.Block)
      )!,
      out MeshData mesh
    );
    Capi.TesselatorManager.GetDefaultBlockMesh(_entity.Block).Returns(mesh);
    return mesh;
  }

  // Fails when a placed machine cuts its meshes where it is placed, or stands invisible until they land.
  [Fact]
  public void A_placed_machine_stands_as_its_blocks_own_mesh_until_the_cut_lands() {
    MeshData own = OwnMesh();
    PartMeshes meshes = Deferred();

    Drive(new MotionSetup());

    Assert.Same(own, Assert.Single(DrawnCell.Of(_twin).Meshes).Mesh);
    Assert.Empty(_motion.Parts);
    Assert.Equal(0, meshes.Count);
    Assert.Single(_cuts);

    int redraws = Redraws;
    Land();
    Assert.Equal(redraws + 1, Redraws);
    Assert.Equal(1, meshes.Count);
    DrawnCell cell = Chunk();
    Assert.DoesNotContain(cell.Meshes, m => ReferenceEquals(m.Mesh, own));
    Assert.Equal(Stage(0), Shown(cell));
  }

  // Fails when a block shape that lists an element twice is taken for another drawing.
  [Fact]
  public void A_block_naming_an_element_twice_still_stands_for_its_machine() {
    MeshData own = OwnMesh();
    _entity.Block.Shape.SelectiveElements = ["Shell/*", "Shell/*"];
    Deferred();
    _motion.Drive(new MotionSetup { Compose = _ => ["Shell/*"] });

    Assert.Same(own, Assert.Single(DrawnCell.Of(_twin).Meshes).Mesh);
  }

  // Fails when a machine placed where the meshes are already held asks for them again instead of drawing.
  [Fact]
  public void A_machine_whose_meshes_are_held_draws_them_at_once() {
    MeshData own = OwnMesh();
    PartMeshes meshes = Deferred();
    Drive(new MotionSetup());
    Land();
    Chunk();

    Behaviour(Capi).Drive(new MotionSetup());

    Assert.Empty(_cuts);
    Assert.Equal(1, meshes.Count);
    Assert.DoesNotContain(Chunk().Meshes, m => ReferenceEquals(m.Mesh, own));
  }

  // Fails when a machine asked again for the same drawing asks for a second cut and redraw.
  [Fact]
  public void A_machine_refreshed_while_waiting_asks_once() {
    OwnMesh();
    Deferred();
    Drive(new MotionSetup());
    int redraws = Redraws;

    _motion.Refresh();

    Assert.Equal(redraws, Redraws);
    Assert.Single(_cuts);
  }

  // Fails when a stage built while the first cut is out waits for it, or the late cut replaces the newer stage.
  [Fact]
  public void A_stage_built_before_the_cut_lands_is_drawn_at_once() {
    OwnMesh();
    PartMeshes meshes = Deferred();
    Drive(new MotionSetup());

    Build(1);

    Assert.Equal(Stage(1), Shown(Chunk()));
    int uploads = _uploads.Count;
    Land();
    Assert.Equal(uploads, _uploads.Count);
    Assert.Equal(1, meshes.Count);
    Assert.Equal(Stage(1), Shown(Chunk()));
  }

  // Fails when a removed machine's cut still uploads or draws.
  [Fact]
  public void A_machine_removed_while_its_cut_is_out_takes_nothing() {
    OwnMesh("Shell/*", "Frame/*", "Dial/*");
    PartMeshes meshes = Deferred();
    Build(2);
    Drive(new MotionSetup());
    Assert.Single(_cuts);

    _motion.OnBlockRemoved();
    Land();

    Assert.Empty(_uploads);
    Assert.Equal(0, meshes.Count);
  }

  // Fails when the guard of the row is dropped: the block's own mesh would not show what the machine draws.
  [Theory]
  [InlineData("own body")]
  [InlineData("hidden")]
  [InlineData("textures")]
  [InlineData("attachment")]
  [InlineData("other elements")]
  [InlineData("meshes held")]
  [InlineData("held clip")]
  [InlineData("moved offset")]
  public void A_machine_the_blocks_mesh_cannot_stand_for_is_cut_at_once(
    string differs
  ) {
    MeshData own = OwnMesh();
    PartMeshes meshes = Deferred();
    if (differs == "other elements")
      _entity.Block.Shape.SelectiveElements = ["Frame/*"];
    using PartMeshLease? held =
      differs == "meshes held"
        ? meshes.Acquire(
          new PartMeshSpec(_entity.Block) { Elements = ["Shell/*"] }
        )
        : null;

    Drive(
      new MotionSetup {
        State = differs switch {
          "held clip" => () => MotionState.At("cycle", 15f),
          "moved offset" => () =>
            new MotionState(
              [],
              [new MotionOffset("Dial", new Vector3(0f, 1f, 0f), default)]
            ),
          _ => null,
        },
        OwnBody = differs == "own body",
        Hidden = differs == "hidden" ? () => ["Nothing"] : null,
        Textures =
          differs == "textures"
            ? () =>
              new MotionTextures(
                "own",
                () => Capi.Tesselator.GetTextureSource(_entity.Block)
              )
            : null,
        Attachments =
          differs == "attachment" ? () => [new MotionAttachment(own)] : null,
      }
    );

    Assert.Empty(_cuts);
    Assert.Equal(1, meshes.Count);
  }

  // Fails when a state that leaves every element at rest is taken for a pose.
  [Fact]
  public void A_machine_whose_clip_stands_at_rest_still_stands_in() {
    MeshData own = OwnMesh();
    Deferred();

    Drive(
      new MotionSetup {
        State = () =>
          new MotionState(
            [new MotionClip("lift", 0f)],
            [new MotionOffset("Dial", default, default)]
          ),
      }
    );

    Assert.Same(own, Assert.Single(DrawnCell.Of(_twin).Meshes).Mesh);
    Assert.Single(_cuts);
  }

  // Fails when a clip played after the stand-in was taken waits for the cut at the rest pose.
  [Fact]
  public void A_clip_played_while_standing_in_draws_the_machine_at_once() {
    MeshData own = OwnMesh();
    Deferred();
    Drive(new MotionSetup());

    _motion.Play("cycle", 0f, from: 0.5f);
    Step(0f);

    Assert.DoesNotContain(Chunk().Meshes, m => ReferenceEquals(m.Mesh, own));
    Assert.NotNull(_motion.Shown);
  }

  // Fails when the redraw is asked while the chunk is still told to take the block's own mesh: a tesselation at the
  // mark then leaves the stand-in in the chunk and the parts never come.
  [Fact]
  public void A_chunk_tesselated_at_the_mark_takes_the_cut() {
    OwnMesh();
    Deferred();
    Drive(new MotionSetup());
    Capi.World.BlockAccessor.When(a =>
        a.MarkBlockDirty(Arg.Any<BlockPos>(), Arg.Any<IPlayer>())
      )
      .Do(_ => DrawnCell.Of(_twin));

    Land();
    Step(0f);

    Assert.NotNull(_motion.Shown);
  }

  // Fails when a drawn machine whose old meshes are freed falls back to the block's mesh.
  [Fact]
  public void A_drawn_machine_cuts_a_stage_it_returns_to_at_once() {
    OwnMesh();
    Deferred();
    Drive(new MotionSetup());
    Land();
    Chunk();
    Build(1);
    Chunk();

    Build(0);

    Assert.Empty(_cuts);
    Assert.Equal(Stage(0), Shown(Chunk()));
  }

  // Fails when a machine waiting for the chunk to take its first body falls back to the block's mesh.
  [Fact]
  public void A_machine_not_yet_taken_by_the_chunk_cuts_its_next_stage_at_once() {
    OwnMesh();
    Deferred();
    Build(1);
    _motion.Drive(new MotionSetup());

    Build(0);

    Assert.Empty(_cuts);
    Assert.Equal(Stage(0), Shown(Chunk()));
  }

  // Fails when a cut that cannot be made is asked for again and again, or passes unsaid.
  [Fact]
  public void An_absent_shape_found_by_the_worker_is_said_once() {
    _entity.Block.Shape.SelectiveElements = ["Shell/*"];
    _entity.Block.Shape.Base = new AssetLocation("partmeshes:nowhere");
    Deferred();
    _world.Log.Expect(EnumLogType.Error, "Shape for block");

    _motion.Drive(new MotionSetup());
    Assert.Single(_cuts);
    _cuts.Dequeue()();

    Assert.Empty(_cuts);
    Assert.Single(
      _world.Log.Errors,
      m => m.StartsWith("Shape for block partmeshes:press-n")
    );
  }

  // Fails when a pose is computed again with the state unchanged, or not computed again when it has changed.
  [Fact]
  public void A_part_is_posed_only_when_the_state_changes() {
    Drive(Cycling());
    Drawn();
    long posed = PoseCounter.Count;

    Step(0.1f);
    Drawn();
    Assert.Equal(posed, PoseCounter.Count);

    _frame = 7f;
    Step(0.1f);
    Drawn();
    Assert.Equal(posed + _motion.Parts.Count, PoseCounter.Count);
  }

  // Fails when the box a part is culled over is swept again for a set that has it.
  [Fact]
  public void A_second_machine_of_one_set_sweeps_nothing() {
    Drive(Cycling());
    long posed = PoseCounter.Count;
    BEBehaviorMotion second = Behaviour(Capi);

    second.Drive(Cycling());

    Assert.Equal(posed, PoseCounter.Count);
  }

  // Fails when a part takes another's pose, the state is not asked again after a frame, or a carried mesh leaves
  // out the element it rides on or its own place.
  [Fact]
  public void The_parts_and_what_they_carry_stand_as_the_state_says() {
    Matrix4x4 place = Matrix4x4.CreateTranslation(0, 3, 0);
    var piece = new MotionAttachment(CubeMeshUtil.GetCube()) {
      Element = "Frame/Arm",
      Place = () => place,
    };
    Drive(
      new MotionSetup {
        State = Cycling().State,
        Compose = Whole,
        Attachments = () => [piece],
        Sourced = ["Dial/Needle"],
      }
    );

    foreach (float frame in new[] { 15f, 7f }) {
      _frame = frame;
      Step(0.1f);
      MotionState now = MotionState.At("cycle", frame);
      List<float[]> drawn = Drawn();

      Assert.Equal(4, drawn.Count);
      Same(Blocks(_shape.Pose(now, "Frame/Arm")), drawn[0]);
      Same(Blocks(_shape.Pose(now, "Frame/Arm/Boss/Claw")), drawn[1]);
      Same(Blocks(Matrix4x4.Identity), drawn[2]);
      Same(Blocks(place * _shape.Pose(now, "Frame/Arm")), drawn[3]);
    }
  }

  // Fails when a rebuild starts the clip in play over, or leaves the old parts in the renderer.
  [Fact]
  public void A_rebuild_keeps_the_frame_and_drops_the_old_meshes() {
    string[] hidden = [];
    Drive(new MotionSetup { Hidden = () => hidden, Compose = Whole });
    _motion.Play("cycle", 2f);
    Step(0.5f);
    Matrix4x4 arm = _motion.PoseOf("Frame/Arm");
    Assert.Equal(2, Renderer.GroupCount);

    hidden = ["Claw"];
    _motion.Refresh();
    Chunk();

    Assert.Equal(0.25f, _motion.Played("cycle")!.Value, 4);
    Assert.Equal(arm, _motion.PoseOf("Frame/Arm"));
    Assert.Single(_motion.Parts);
    Assert.Equal(1, Renderer.GroupCount);
    Assert.Equal(1, PartMeshes.Of(Capi).Count);
    Same(Blocks(arm), Drawn()[0]);
  }

  // Fails when a refresh that changes nothing builds the parts anew, which loses a paused part its pose.
  [Fact]
  public void A_refresh_that_changes_nothing_keeps_the_parts() {
    Drive(Cycling());
    MotionPart[] before = [.. _motion.Parts];

    _motion.Refresh();

    Assert.Equal(before, _motion.Parts);
    Assert.Equal(1, PartMeshes.Of(Capi).Count);
  }

  // Fails when one of two clips is left out or its weight is dropped.
  [Fact]
  public void A_clip_in_play_adds_to_the_stated_one_by_their_weights() {
    _motion.Drive(
      new MotionSetup {
        State = () => new MotionState([new MotionClip("cycle", 15f, 0.5f)]),
      }
    );
    _motion.Play("cycle", 1f, from: 7f / 29f);

    Assert.Equal(
      _shape.Pose(
        new MotionState([
          new MotionClip("cycle", 15f, 0.5f),
          new MotionClip("cycle", 7f),
        ]),
        "Frame/Arm"
      ),
      _motion.PoseOf("Frame/Arm")
    );
  }

  // Fails when the turned clip stays in play, the way back does not start from the same place, a clip not held stays
  // past its end, or a clip moves while the game is paused.
  [Fact]
  public void A_clip_turned_back_half_way_runs_back_from_there_and_goes() {
    _motion.Drive(new MotionSetup());
    _motion.Play("open", 1f);
    Step(0.25f);
    Capi.IsGamePaused.Returns(true);
    Step(0.25f);
    Capi.IsGamePaused.Returns(false);
    Assert.Equal(0.25f, _motion.Played("open")!.Value, 4);

    _motion.TurnBack("open", "shut", 1f, hold: false);

    Assert.Null(_motion.Played("open"));
    Assert.Equal(0.75f, _motion.Played("shut")!.Value, 4);
    Step(0.3f);
    Assert.Null(_motion.Played("shut"));
    Assert.Null(_motion.Motion);
  }

  private float Weight(string clip) =>
    _motion.Motion?.Clips.FirstOrDefault(c => c.Clip == clip).Weight ?? 0f;

  // Fails when a play comes in whole, a stopped one goes at once or still answers as in play, or one played again
  // while it fades starts over from the rest place.
  [Fact]
  public void A_play_eases_in_and_a_stopped_one_eases_out() {
    _motion.Drive(new MotionSetup());
    _motion.Play("open", 1f, easeIn: 5f, easeOut: 4f);
    Assert.Equal(0f, Weight("open"));
    Step(0.1f);
    Assert.Equal(0.5f, Weight("open"), 4);
    Step(0.1f);
    Assert.Equal(0.75f, Weight("open"), 4);

    float frame = _motion.Motion!.Clips[0].Frame;
    _motion.Stop("open");

    Assert.Null(_motion.Played("open"));
    Assert.Equal(0.75f, Weight("open"), 4);
    Step(0.1f);
    Assert.Equal(0.45f, Weight("open"), 4);
    Assert.Equal(frame, _motion.Motion!.Clips[0].Frame);
    _motion.Play("open", 1f, easeIn: 5f, easeOut: 4f);
    Assert.Equal(0.45f, Weight("open"), 4);
    _motion.Stop("open");
    for (int i = 0; i < 30; i++)
      Step(0.1f);
    Assert.Empty(_motion.Motion?.Clips ?? []);
  }

  // Fails when a throw caught mid way starts at the first frame or leaves the other end in, one with the other end
  // arrived or not in play starts part way, or a clip already in play starts over.
  [Fact]
  public void A_throw_caught_mid_way_goes_back_from_where_it_stands() {
    _motion.Drive(new MotionSetup());
    _motion.Throw("open", "shut", 1f);
    Assert.Equal(0f, _motion.Played("open")!.Value, 4);

    _motion.Play("shut", 0f, easeOut: 4f);
    _motion.Stop("open");
    _motion.Throw("open", "shut", 1f);

    Assert.Equal(0f, Weight("shut"));
    Assert.Equal(0f, _motion.Played("open")!.Value, 4);
    Step(0.25f);
    _motion.Throw("open", "shut", 1f);
    Assert.Equal(0.25f, _motion.Played("open")!.Value, 4);

    _motion.Play("open", 1f, from: 0.25f, easeOut: 4f);
    _motion.Throw("shut", "open", 1f);

    Assert.Equal(0f, Weight("open"));
    Assert.Equal(0.75f, _motion.Played("shut")!.Value, 4);
    Step(0.1f);
    Assert.Equal(0.85f, _motion.Played("shut")!.Value, 4);
  }

  // Fails when the caught clip stays in, the way back starts mirrored (0.25) or at frame 0, an arrived one or one with
  // nothing in play starts part way, a clip in play starts over, or a missing element passes.
  [Fact]
  public void A_throw_by_element_goes_back_from_where_the_element_stands() {
    _motion.Drive(new MotionSetup());
    _motion.Play("drop", 1f, from: 0.75f);
    _motion.Throw("lift", "drop", 1f, "Frame/Arm");

    Assert.Null(_motion.Played("drop"));
    Assert.Equal(0.375f, _motion.Played("lift")!.Value, 0.006f);
    Step(0.1f);
    float after = _motion.Played("lift")!.Value;
    _motion.Throw("lift", "drop", 1f, "Frame/Arm");
    Assert.Equal(after, _motion.Played("lift")!.Value);

    _motion.Play("lift", 0f);
    _motion.Throw("drop", "lift", 1f, "Frame/Arm");
    Assert.Equal(0f, _motion.Played("drop")!.Value);

    _motion.Stop("drop");
    _motion.Throw("lift", "drop", 1f, "Frame/Arm");
    Assert.Equal(0f, _motion.Played("lift")!.Value);
    Assert.Throws<ArgumentException>(() =>
      _motion.Throw("drop", "lift", 1f, "Frame/None")
    );
  }

  // Fails when a move back runs as one forward, one caught part way starts over, a stopped or absent clip starts
  // anywhere but the first frame, or a move in no time takes any.
  [Fact]
  public void A_clip_moved_to_a_place_goes_there_from_where_it_stands_and_holds() {
    _motion.Drive(new MotionSetup());
    _motion.MoveTo("open", 1f, 1f);
    Assert.Equal(0f, _motion.Played("open")!.Value, 4);
    Step(0.5f);
    Assert.Equal(0.5f, _motion.Played("open")!.Value, 4);

    _motion.MoveTo("open", 0f, 1f);
    Assert.Equal(0.5f, _motion.Played("open")!.Value, 4);
    Step(0.2f);
    Assert.Equal(0.3f, _motion.Played("open")!.Value, 4);
    Step(1f);
    Assert.Equal(0f, _motion.Played("open")!.Value, 4);

    _motion.Play("shut", 0f, from: 0.6f, easeOut: 4f);
    _motion.Stop("shut");
    _motion.MoveTo("shut", 1f, 1f);
    Assert.Equal(0f, _motion.Played("shut")!.Value, 4);

    _motion.MoveTo("shut", 2f, 0f);
    Assert.Equal(1f, _motion.Played("shut")!.Value, 4);
    Step(5f);
    Assert.Equal(1f, _motion.Played("shut")!.Value, 4);
  }

  // Fails when a clip not held goes on reaching its end in spite of an ease out, fades before its end, or stays
  // once faded.
  [Fact]
  public void A_play_not_held_eases_out_past_its_end() {
    _motion.Drive(new MotionSetup());
    _motion.Play("open", 0.2f, hold: false, easeOut: 2f);

    Step(0.2f);

    Assert.Equal(1f, _motion.Played("open"));
    Assert.Equal(1f, Weight("open"));
    Step(0.1f);
    Assert.Equal(0.8f, Weight("open"), 4);
    for (int i = 0; i < 50; i++)
      Step(0.1f);
    Assert.Null(_motion.Played("open"));
  }

  // Fails when the still body is added to the chunk or a redraw is asked for it, or the parts wait for a chunk that
  // will never ask the behaviour.
  [Fact]
  public void An_entity_that_draws_its_own_body_gets_the_parts_alone() {
    var chunk = Substitute.For<ITerrainMeshPool>();

    _motion.Drive(new MotionSetup { OwnBody = true, Compose = Whole });

    Assert.NotEmpty(_motion.Parts);
    Assert.Equal(0, Redraws);
    Assert.False(_motion.OnTesselation(chunk, _world.DrawTesselator));
    chunk.DidNotReceive().AddMeshData(Arg.Any<MeshData>(), Arg.Any<int>());
  }

  // Fails when the parts or their meshes outlive the block, or the frame clock still reaches it.
  [Fact]
  public void A_block_gone_leaves_nothing_behind() {
    Drive(Cycling());
    _motion.Play("open", 1f);

    _motion.OnBlockUnloaded();
    Step(0.5f);

    Assert.Empty(_motion.Parts);
    Assert.Equal(0, Renderer.GroupCount);
    Assert.Equal(0, PartMeshes.Of(Capi).Count);
    Assert.Equal(0f, _motion.Played("open")!.Value);
  }

  // Fails when a server draws, runs a clip of its own, or cannot say where an element stands.
  [Fact]
  public void A_server_states_the_same_motion_and_draws_nothing() {
    BEBehaviorMotion server = Behaviour(_world.Api);
    server.Drive(
      new MotionSetup {
        State = Cycling().State,
        Values = name => name == "turn" ? 90f : null,
      }
    );
    server.Play("open", 1f);

    Assert.Empty(server.Parts);
    Assert.Null(server.Played("open"));
    Assert.Equal(15f, Assert.Single(server.Motion!.Clips).Frame);
    Assert.Equal(90f, server.MotionValue("turn"));
    Assert.Equal(
      _shape.Pose(MotionState.At("cycle", 15f), "Frame/Arm"),
      server.PoseOf("Frame/Arm")
    );
  }

  // Fails when a part is drawn before the chunk has its body, taken away before the chunk has lost it, or parts wait
  // for a frame that never gives them: any of these shows a face twice or not at all between two calls.
  [Fact]
  public void A_stage_step_shows_every_face_once_between_any_two_calls() {
    Build(0);
    _motion.Drive(new MotionSetup { Sourced = ["Dial/Needle"] });
    DrawnCell chunk = Chunk();
    Assert.Equal(Stage(0), Shown(chunk));

    foreach (int stage in new[] { 1, 2, 0 }) {
      string[] before = Shown(chunk);
      int redraws = Redraws;

      Build(stage);
      Assert.Equal(redraws + 1, Redraws);
      Assert.Equal(before, Shown(chunk));
      Step(0.1f);
      Assert.Equal(before, Shown(chunk));
      chunk = DrawnCell.Of(_twin);
      Step(0.1f);

      Assert.Equal(Stage(stage), Shown(chunk));
      Assert.Equal(1, PartMeshes.Of(Capi).Count);
    }
  }

  // Fails when the parts are drawn before the chunk took the body, or come with the tesselation thread's call itself.
  [Fact]
  public void The_parts_come_with_the_frame_after_the_chunk() {
    _motion.Drive(Cycling());
    Step(0.1f);
    Assert.Empty(_motion.Parts);

    DrawnCell chunk = DrawnCell.Of(_twin);
    Assert.True(chunk.SkipsBlockMesh);
    Assert.Empty(_motion.Parts);

    Step(0.1f);
    Assert.Equal(2, _motion.Parts.Count);
  }

  // Fails when a stage taken back before the chunk was redrawn leaves the passed one waiting, holds its meshes or
  // draws its parts.
  [Fact]
  public void A_step_taken_back_before_the_redraw_keeps_what_is_drawn() {
    Build(1);
    _motion.Drive(new MotionSetup { Sourced = ["Dial/Needle"] });
    DrawnCell chunk = Chunk();
    int parts = _motion.Parts.Count;
    int redraws = Redraws;

    Build(2);
    Build(1);

    Assert.Equal(redraws + 2, Redraws);
    Assert.Equal(1, PartMeshes.Of(Capi).Count);
    Assert.Equal(Stage(1), Shown(chunk));
    chunk = Chunk();
    Assert.Equal(Stage(1), Shown(chunk));
    Assert.Equal(parts, _motion.Parts.Count);
  }

  // Fails when a running machine, or a change of what it carries alone, asks for the chunk again, or an attachment
  // waits for a redraw nobody asked for.
  [Fact]
  public void A_running_machine_asks_for_no_redraw() {
    MotionAttachment[] carried = [];
    Drive(
      new MotionSetup {
        State = Cycling().State,
        Compose = Whole,
        Attachments = () => carried,
      }
    );
    int redraws = Redraws;

    for (int tick = 0; tick < 200; tick++) {
      _frame = tick % 30;
      _motion.Refresh();
      Step(0.05f);
    }
    carried = [new MotionAttachment(CubeMeshUtil.GetCube())];
    _motion.Refresh();

    Assert.Equal(redraws, Redraws);
    Assert.Equal(3, _motion.Parts.Count);
  }

  // Fails when the waiting stage's meshes outlive the block.
  [Fact]
  public void A_block_gone_with_a_stage_waiting_frees_both() {
    Build(1);
    Drive(new MotionSetup());
    Build(2);

    _motion.OnBlockUnloaded();

    Assert.Equal(0, PartMeshes.Of(Capi).Count);
    Assert.Equal(0, Renderer.GroupCount);
  }

  // Fails when a block with no construction keeps its own mesh under the body and the parts.
  [Fact]
  public void A_driven_block_with_no_construction_draws_no_mesh_of_its_own() {
    _entity.Behaviors.Remove(_entity.GetBehavior<ExRightClickConstructable>());
    _motion.Drive(Cycling());

    Assert.True(DrawnCell.Of(_twin).SkipsBlockMesh);
  }

  // Fails when the construction draws its own mesh under a Motion that draws the shape without having subscribed to
  // its stages.
  [Fact]
  public void The_construction_adds_no_mesh_while_the_behaviour_draws() {
    ExRightClickConstructable built =
      _entity.GetBehavior<ExRightClickConstructable>();
    _entity.Behaviors.Remove(built);
    _motion.Drive(new MotionSetup());
    _entity.Behaviors.Add(built);
    ITerrainMeshPool pool = Substitute.For<ITerrainMeshPool>();

    bool skips = built.OnTesselation(pool, _world.DrawTesselator);

    Assert.True(skips);
    Assert.Empty(pool.ReceivedCalls());
  }

  // Fails when an exchange to a facing that shares the set leaves the chunk the body at the old turn.
  [Fact]
  public void An_exchanged_block_turns_the_body_in_the_chunk() {
    Drive(new MotionSetup { Compose = Whole });
    MeshData north = Assert.Single(Chunk().Meshes).Mesh;
    _entity.OnExchanged(
      _world.World.GetBlock(new AssetLocation("partmeshes:press-e"))
    );
    int redraws = Redraws;

    _motion.Refresh();

    Assert.Equal(redraws + 1, Redraws);
    Assert.Equal(
      MeshFaces.Of(
        north
          .Clone()
          .Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0f, 270f * GameMath.DEG2RAD, 0f)
      ),
      MeshFaces.Of(Assert.Single(Chunk().Meshes).Mesh)
    );
  }

  // Fails when the textures are asked once and kept, or their key is left out of the meshes' own.
  [Fact]
  public void A_texture_changed_is_drawn_from_the_next_refresh() {
    string? metal = "iron";
    var made = new List<string>();
    Drive(
      new MotionSetup { Compose = Whole, Textures = () => Worn(metal, made) }
    );
    _motion.Refresh();
    Assert.Equal(["iron"], made);
    int redraws = Redraws;

    metal = "brass";
    _motion.Refresh();

    Assert.Equal(["iron", "brass"], made);
    Assert.Equal(redraws + 1, Redraws);
  }

  // Fails when a warm keeps the textures of the call that started it.
  [Fact]
  public void A_warm_stage_wears_what_the_machine_wears_when_it_is_built() {
    string metal = "iron";
    var made = new List<string>();
    Drive(new MotionSetup { Textures = () => Worn(metal, made) });
    _motion.WarmStages(3);
    made.Clear();

    metal = "brass";
    _twin.Frames(0.05f, 3);

    Assert.Equal(["brass", "brass", "brass"], made);
  }

  private MotionTextures? Worn(string? metal, List<string> made) =>
    metal == null
      ? null
      : new MotionTextures(
        metal,
        () => {
          made.Add(metal);
          return Capi.Tesselator.GetTextureSource(_entity.Block);
        }
      );

  // Fails when an exchange to a facing that shares the meshes moves the parts before the chunk turns the body.
  [Fact]
  public void An_exchanged_blocks_parts_wait_for_the_chunk() {
    Drive(Cycling());
    MotionPart[] before = [.. _motion.Parts];
    _entity.OnExchanged(
      _world.World.GetBlock(new AssetLocation("partmeshes:press-e"))
    );

    _motion.Refresh();
    Step(0.1f);
    Assert.Equal(before, _motion.Parts);

    Chunk();
    Assert.Equal(2, _motion.Parts.Count);
    Assert.DoesNotContain(before[0], _motion.Parts);
  }

  // Fails when the parts of a drawing that waits for the chunk are posed by the exchanged block's parts and state.
  [Fact]
  public void A_drawing_waiting_to_be_replaced_holds_its_last_pose() {
    float turn = 0f;
    Exchanging(
      () => turn,
      drum => {
        turn = 0.5f;
        Step(0.1f);
        List<float[]> before = Drawn();
        MotionPart[] old = [.. _motion.Parts];

        _entity.OnExchanged(drum);
        _motion.Refresh();
        turn = 1f;
        Step(0.1f);
        List<float[]> held = Drawn();

        Assert.Equal(old, _motion.Parts);
        for (int i = 0; i < old.Length; i++)
          Same(before[i], held[i]);
        Chunk();
        Assert.DoesNotContain(old[0], _motion.Parts);
        Assert.NotEqual(Blocks(Matrix4x4.Identity), Assert.Single(Drawn()));
      }
    );
  }

  // Fails when the drawn parts are posed by the moving parts of the block now there, which their shape may lack.
  [Fact]
  public void A_frame_between_an_exchange_and_the_refresh_poses_the_old_parts() {
    float turn = 0f;
    Exchanging(
      () => turn,
      drum => {
        List<float[]> before = Drawn();
        _entity.OnExchanged(drum);
        turn = 0.5f;
        Step(0.1f);

        Assert.NotEqual(before, Drawn());
      }
    );
  }

  // A block of a second shape, the drawn one and it each with a layout that swings an element of its own.
  private void Exchanging(System.Func<float> turn, Action<Block> exchange) {
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      at.ToString() switch {
        "partmeshes:layouts/swing.json" => Swing("Dial/Needle"),
        "partmeshes:layouts/drum.json" => Swing("Drum/Wheel"),
        _ => repository?.Invoke(at),
      };
    try {
      Block drum = _world.World.GetBlock(
        new AssetLocation("partmeshes:press-e")
      )!;
      drum.Shape.Base = new AssetLocation("partmeshes:drum");
      drum.Attributes = JsonObject.FromJson(
        """{ "layout": "partmeshes:drum" }"""
      );
      _entity.Block.Attributes = JsonObject.FromJson(
        """{ "layout": "partmeshes:swing" }"""
      );
      _entity.Block.BlockEntityBehaviors = [];
      drum.BlockEntityBehaviors = [];
      Drive(new MotionSetup { Compose = Whole, Values = _ => turn() });
      exchange(drum);
    } finally {
      LayoutTexts.Fallback = repository;
    }
  }

  private static string Swing(string element) =>
    $$"""
      {
        "schema": 1,
        "moving": {
          "swung": { "element": "{{element}}", "source": "value", "value": "turn",
            "from": [0, 0], "to": [1, 180], "axis": "y" }
        },
        "cells": [
          { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 4, 16] }] }
        ]
      }
      """;

  // Fails when leaving the world keeps a mesh, an upload of what is carried or a part in the renderer.
  [Fact]
  public void Leaving_the_world_gives_up_everything_drawn() {
    Drive(
      new MotionSetup {
        Compose = Whole,
        Attachments = () => [new MotionAttachment(CubeMeshUtil.GetCube())],
      }
    );
    MultiTextureMeshRef carried = _uploads[^1];

    Capi.Event.LeaveWorld += Raise.Event<System.Action>();

    Assert.True(carried.Disposed);
    Assert.Empty(_motion.Parts);
    Assert.Equal(0, Renderer.GroupCount);
    Assert.Equal(0, PartMeshes.Of(Capi).Count);
  }

  // Fails when the parts answer as drawn before the chunk has taken their body.
  [Fact]
  public void Nothing_is_shown_before_the_chunk_has_the_body() {
    _motion.Drive(Cycling());
    Step(0.1f);
    Assert.Null(_motion.Shown);

    Chunk();

    Assert.Equal(2, _motion.Shown!.Parts.Count);
  }

  // Fails when a refresh that throws keeps the meshes or the uploads it had made.
  [Fact]
  public void A_refresh_with_an_unknown_element_leaves_what_was_drawn() {
    string[] hidden = [];
    MotionAttachment[] carried = [];
    Drive(
      new MotionSetup {
        Compose = Whole,
        Hidden = () => hidden,
        Attachments = () => carried,
      }
    );
    MotionPart[] before = [.. _motion.Parts];
    int uploads = _uploads.Count;

    hidden = ["Claw"];
    carried =
    [
      new MotionAttachment(CubeMeshUtil.GetCube()),
      new MotionAttachment(CubeMeshUtil.GetCube()) { Element = "Frame/Gone" },
    ];
    Assert.Throws<ArgumentException>(_motion.Refresh);

    Assert.Equal(1, PartMeshes.Of(Capi).Count);
    Assert.All(_uploads.Skip(uploads), upload => Assert.True(upload.Disposed));
    Assert.Equal(before, _motion.Parts);
  }

  // Fails when the block shape's offset is left out of the body, the parts or what the drive law draws.
  [Fact]
  public void The_block_shapes_offset_moves_the_body_and_the_parts() {
    _entity.Block.Shape.offsetX = 0.25f;
    _motion.Drive(new MotionSetup { Compose = Whole });
    MeshData body = Assert.Single(Chunk().Meshes).Mesh;

    Assert.Equal(
      0.25f,
      Enumerable.Range(0, body.VerticesCount).Min(i => body.xyz[i * 3]),
      4
    );
    Assert.All(Drawn(), m => Assert.Equal(0.25f, m[12], 4));
    Assert.Equal(0.25f, DriveDrawing.Of(_world, _entity)!.Model[12], 4);
  }

  // Every vertex of the part, where the matrix puts it, lies in the box the part is culled by.
  private static void Covers(MotionPart part, float[] m) {
    Cuboidd reach = part.Reach;
    for (int i = 0; i < part.Mesh.VerticesCount; i++) {
      float x = part.Mesh.xyz[i * 3];
      float y = part.Mesh.xyz[i * 3 + 1];
      float z = part.Mesh.xyz[i * 3 + 2];
      double X = Here.X + m[0] * x + m[4] * y + m[8] * z + m[12];
      double Y = Here.Y + m[1] * x + m[5] * y + m[9] * z + m[13];
      double Z = Here.Z + m[2] * x + m[6] * y + m[10] * z + m[14];
      Assert.InRange(X, reach.X1 - 1e-4, reach.X2 + 1e-4);
      Assert.InRange(Y, reach.Y1 - 1e-4, reach.Y2 + 1e-4);
      Assert.InRange(Z, reach.Z1 - 1e-4, reach.Z2 + 1e-4);
    }
  }

  // Fails when a value part that turns is measured at its two ends only.
  [Fact]
  public void A_value_parts_box_holds_it_half_way_through_its_turn() {
    const string Layout = """
      {
        "schema": 1,
        "moving": {
          "needle": { "element": "Dial/Needle", "source": "value", "value": "turn",
            "from": [0, 0], "to": [1, 180], "axis": "y" }
        },
        "cells": [
          { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 4, 16] }] }
        ]
      }
      """;
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      at.ToString() == "partmeshes:layouts/swing.json"
        ? Layout
        : repository?.Invoke(at);
    try {
      _entity.Block.Attributes = JsonObject.FromJson(
        """{ "layout": "partmeshes:swing" }"""
      );
      _entity.Block.BlockEntityBehaviors = [];
      float turn = 0f;
      Drive(new MotionSetup { Compose = Whole, Values = _ => turn });
      MotionPart needle = _motion.Parts[2];

      turn = 0.5f;
      Step(0.1f);

      Covers(needle, Drawn()[2]);
    } finally {
      LayoutTexts.Fallback = repository;
    }
  }

  // Fails when only the sourced element's own part is widened, or what rides on it is not.
  [Fact]
  public void What_rides_on_a_sourced_element_keeps_its_box_where_it_is_moved() {
    float moved = 0f;
    Drive(
      new MotionSetup {
        Compose = Whole,
        Sourced = ["Frame"],
        State = () =>
          new MotionState(
            [],
            [new MotionOffset("Frame", Vector3.Zero, new Vector3(moved, 0, 0))]
          ),
        Attachments = () =>
          [
            new MotionAttachment(CubeMeshUtil.GetCube())
            {
              Element = "Frame/Rod",
            },
          ],
      }
    );

    moved = 10f;
    Step(0.1f);
    List<float[]> drawn = Drawn();

    Assert.Equal(4, drawn.Count);
    for (int i = 0; i < drawn.Count; i++)
      Covers(_motion.Parts[i], drawn[i]);
  }

  // Fails when the level is not drawn in steps, a changed level is not taken up, the light is not turned toward the
  // colour, or a carried mesh's glow is not asked.
  [Fact]
  public void A_parts_glow_is_drawn_in_steps_and_colours_its_light() {
    Capi.World.BlockAccessor.GetLightRGBs(
        Arg.Any<int>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      )
      .Returns(new Vec4f(0.2f, 0.2f, 0.2f, 1f));
    int level = 100;
    Drive(
      new MotionSetup {
        Compose = Whole,
        Glow = path =>
          path == "Frame/Arm"
            ? new MotionGlow(level) { Color = [1f, 0f, 0f] }
            : null,
        Attachments = () =>
          [
            new MotionAttachment(CubeMeshUtil.GetCube())
            {
              Glow = () => new MotionGlow(255),
            },
          ],
      }
    );
    MotionPart arm = _motion.Parts[0];
    Drawn();

    Assert.Equal([102, 0, 255], _motion.Parts.Select(p => p.Glow));
    Vec4f light = arm.Light();
    Assert.Equal(0.2f + 0.8f * 0.4f, light.R, 4);
    Assert.Equal(0.2f * 0.6f, light.G, 4);
    Assert.Equal(1f, light.A, 4);

    level = 0;
    Step(0.1f);
    Drawn();

    Assert.Equal(0, arm.Glow);
    Assert.Equal(0.2f, arm.Light().R, 4);
  }

  private sealed class PlainEntity : BlockEntity;
}
