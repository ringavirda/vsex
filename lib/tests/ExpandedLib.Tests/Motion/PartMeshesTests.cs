using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="PartMeshes"/> on the game's own tesselator: which faces go to the still body and which to
/// each moving part, who shares a set, and when it is freed.</summary>
[Collection(ExHarmonyCollection.Name)]
public class PartMeshesTests : IDisposable {
  private const float Tick = 0.05f;

  private static readonly BlockPos Here = new(0, 64, 0);

  private static readonly string Fixture = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Harness",
    "Fixtures",
    "PartMeshesFixture"
  );

  private readonly int _mainThread = RuntimeEnv.MainThreadId;
  private readonly TestWorld _world = new();
  private readonly ClientTwin _twin;
  private readonly List<MeshData> _uploads = [];

  public PartMeshesTests() {
    RuntimeEnv.MainThreadId = Environment.CurrentManagedThreadId;
    _world.RegisterClass("test-partmeshes", typeof(PlainEntity));
    _world.LoadAssets(Fixture);
    _world.ClientAssets(
      "partmeshes",
      Path.Combine(Fixture, "assets", "partmeshes")
    );
    _world.ClientTesselates = true;
    Capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(ci => {
        _uploads.Add(ci.Arg<MeshData>());
        return new MultiTextureMeshRef([], []);
      });
    Block block = Press("n");
    _world.Accessor.SetBlock(block.BlockId, Here, new ItemStack(block));
    _twin = ClientTwin.Stand(_world, _world.GetBlockEntity(Here)!)[0];
  }

  public void Dispose() {
    _world.Dispose();
    RuntimeEnv.MainThreadId = _mainThread;
  }

  private ICoreClientAPI Capi => _world.ClientApi;

  private PartMeshes Meshes => PartMeshes.Of(Capi);

  private ExConstructionStage[] Stages =>
    _twin.Twin.GetBehavior<ExRightClickConstructable>().Construction.Stages;

  private Block Press(string side) =>
    _world.World.GetBlock(new AssetLocation("partmeshes:press-" + side));

  private PartMeshSpec Whole(string side = "n") =>
    new(Press(side)) { Sourced = ["Dial/Needle"] };

  private string[] WholeFaces(string[]? elements, params string[] hidden) {
    Shape shape = ExMeshCache.LoadShape(
      Capi,
      ExMeshCache.ShapePathOf(Press("n"))
    )!;
    foreach (string name in hidden)
      shape.RemoveElementByName(name);
    Capi.Tesselator.TesselateShape(
      new TesselationMetaData {
        SelectiveElements = elements,
        TexSource = Capi.Tesselator.GetTextureSource(Press("n")),
        TypeForLogging = "whole",
      },
      shape,
      out MeshData mesh
    );
    return MeshFaces.Of(mesh);
  }

  private static string[] AllFaces(PartMeshSet set) =>
    MeshFaces.Of([set.Body, .. set.Parts.Select(p => p.Mesh)]);

  // Fails when a nested part is also left in its parent, when a part's children or its parents' placing are lost, or
  // when an element filter is not passed on.
  [Theory]
  [InlineData(null, "Claw,Arm,Needle")]
  [InlineData("Shell/*", "")]
  [InlineData("Shell/*;Frame/*", "Claw,Arm")]
  [InlineData("Frame/Arm/*;Dial", "Claw,Arm")]
  public void The_body_and_the_parts_hold_exactly_the_faces_of_the_whole_shape(
    string? elements,
    string parts
  ) {
    string[]? drawn = elements?.Split(';');

    using PartMeshLease lease = Meshes.Acquire(
      Whole() with {
        Elements = drawn,
      }
    )!;

    Assert.Equal(WholeFaces(drawn), AllFaces(lease.Set));
    Assert.Equal(
      parts.Split(',', StringSplitOptions.RemoveEmptyEntries).Order(),
      lease.Set.Parts.Select(p => p.Element).Order()
    );
  }

  // Fails when the earlier of two elements named Arm moves, when Boss is dropped from the arm that carries it, or when
  // the needle, which no clip keys, stays in the body.
  [Fact]
  public void Each_part_holds_its_element_down_to_the_next_moving_one() {
    using PartMeshLease lease = Meshes.Acquire(Whole())!;

    Assert.Equal(
      [("Frame/Arm", 6), ("Frame/Arm/Boss/Claw", 6), ("Dial/Needle", 3)],
      lease.Set.Parts.Select(p => (p.Path, MeshFaces.Of(p.Mesh).Length))
    );
    Assert.Equal(15, MeshFaces.Of(lease.Set.Body).Length);
    Assert.Equal(lease.Set.Parts.Select(p => p.Mesh), _uploads);
  }

  // Fails when hidden elements are drawn, or stay out of the key.
  [Fact]
  public void A_hidden_element_goes_with_its_children_and_makes_a_set_of_its_own() {
    using PartMeshLease whole = Meshes.Acquire(Whole())!;
    using PartMeshLease cut = Meshes.Acquire(
      Whole() with {
        Hidden = ["claw"],
      }
    )!;

    Assert.NotSame(whole.Set, cut.Set);
    Assert.Equal(WholeFaces(null, "Claw"), AllFaces(cut.Set));
    Assert.Equal(
      ["Frame/Arm", "Dial/Needle"],
      cut.Set.Parts.Select(p => p.Path)
    );
  }

  // Fails when the key names the block or its turn: each turn of a machine would hold meshes of its own.
  [Fact]
  public void Two_blocks_that_draw_alike_share_one_mesh() {
    using PartMeshLease north = Meshes.Acquire(Whole("n"))!;
    using PartMeshLease east = Meshes.Acquire(Whole("e"))!;

    Assert.NotEqual(Press("n").BlockId, Press("e").BlockId);
    Assert.Same(north.Set, east.Set);
    Assert.Equal(3, _uploads.Count);
    Assert.Equal(1, Meshes.Count);
  }

  // Fails when a release is not counted: the set goes with the first user or stays after the last.
  [Fact]
  public void The_last_user_to_leave_frees_the_meshes() {
    PartMeshLease first = Meshes.Acquire(Whole())!;
    PartMeshLease second = Meshes.Acquire(Whole())!;
    PartMeshSet set = first.Set;

    first.Dispose();
    first.Dispose();
    Assert.Equal(1, Meshes.Count);
    Assert.All(set.Parts, p => Assert.False(p.Ref.Disposed));

    second.Dispose();
    Assert.Equal(0, Meshes.Count);
    Assert.All(set.Parts, p => Assert.True(p.Ref.Disposed));

    using PartMeshLease again = Meshes.Acquire(Whole())!;
    Assert.NotSame(set, again.Set);
  }

  // Fails when a lease given up off the main thread frees its meshes there.
  [Fact]
  public void A_lease_given_up_off_the_main_thread_is_freed_on_it() {
    PartMeshLease lease = Meshes.Acquire(Whole())!;
    var queued = new List<Action>();
    Capi.Event.When(e =>
        e.EnqueueMainThreadTask(Arg.Any<Action>(), Arg.Any<string>())
      )
      .Do(ci => queued.Add(ci.Arg<Action>()));
    RuntimeEnv.MainThreadId = Environment.CurrentManagedThreadId + 1;

    lease.Dispose();
    Assert.All(lease.Set.Parts, p => Assert.False(p.Ref.Disposed));

    Assert.Single(queued)();
    Assert.All(lease.Set.Parts, p => Assert.True(p.Ref.Disposed));
    Assert.Equal(0, Meshes.Count);
  }

  // Fails when the machine's own source is not asked, or its key is left out of the set's.
  [Fact]
  public void A_machine_wearing_its_own_textures_shares_only_with_its_like() {
    MotionTextures Wears(string key) => new(key, () => new Named(key));
    using PartMeshLease plain = Meshes.Acquire(Whole())!;
    using PartMeshLease steel = Meshes.Acquire(
      Whole() with {
        Textures = Wears("steel"),
      }
    )!;
    using PartMeshLease brass = Meshes.Acquire(
      Whole() with {
        Textures = Wears("brass"),
      }
    )!;
    using PartMeshLease steelToo = Meshes.Acquire(
      Whole("e") with {
        Textures = Wears("steel"),
      }
    )!;

    Assert.Same(steel.Set, steelToo.Set);
    Assert.Equal(3, Meshes.Count);
    Assert.All(
      steel.Set.Parts,
      p => Assert.Equal([Named.PageOf("steel")], p.Mesh.TextureIds)
    );
    Assert.All(
      brass.Set.Parts,
      p => Assert.Equal([Named.PageOf("brass")], p.Mesh.TextureIds)
    );
  }

  // Fails when the key leaves out the block's textures, or names only the base of one with an overlay.
  [Fact]
  public void Blocks_of_other_textures_hold_their_own_meshes() {
    Block east = Press("e");
    var iron = new AssetLocation("game:block/metal/sheet/iron1");
    using PartMeshLease north = Meshes.Acquire(Whole("n"))!;

    east.Textures["iron"] = new CompositeTexture(
      new AssetLocation("game:block/metal/sheet/copper1")
    );
    using PartMeshLease copper = Meshes.Acquire(Whole("e"))!;
    east.Textures["iron"] = new CompositeTexture(iron) {
      Baked = new BakedCompositeTexture {
        BakedName = new AssetLocation(iron + "++0~rust"),
      },
    };
    using PartMeshLease rusted = Meshes.Acquire(Whole("e"))!;

    Assert.Equal(3, Meshes.Count);
  }

  private readonly Queue<Action> _cuts = new();
  private readonly Queue<Action> _posted = new();

  private PartMeshes Deferred() {
    PartMeshes meshes = Meshes;
    meshes.Run = _cuts.Enqueue;
    meshes.Post = _posted.Enqueue;
    return meshes;
  }

  private static void Drain(Queue<Action> jobs) {
    while (jobs.Count > 0)
      jobs.Dequeue()();
  }

  private void Land() {
    Drain(_cuts);
    Drain(_posted);
  }

  private int ShapeReads =>
    Capi
      .Assets.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == nameof(IAssetManager.TryGet)
        && ExMeshCache.ShapePathOf(Press("n")).Equals(c.GetArguments()[0])
      );

  // Fails when a warm cuts on the tick that asks for it, or uploads on the worker.
  [Fact]
  public void A_warmed_stage_is_cut_on_the_worker_and_uploaded_once_handed_back() {
    PartMeshes meshes = Deferred();
    using IDisposable warm = meshes.Warm(Whole(), Stages, perTick: 3);

    _twin.Frames(Tick, 1);
    Assert.Equal(3, _cuts.Count);
    Drain(_cuts);
    Assert.Empty(_uploads);
    Assert.Equal(0, meshes.Count);
    Drain(_posted);

    Assert.NotEmpty(_uploads);
    Assert.Equal(3, meshes.Count);
  }

  // Fails when cuts of one shape each read it, or the parsed shape is not kept for the next reader. The two reads are
  // the bytes on the main thread and the one load that parses them.
  [Fact]
  public void Cuts_of_one_shape_read_it_once_and_keep_it() {
    PartMeshes meshes = Deferred();
    ShapeMotion.ResetForWorld();
    Capi.Assets.ClearReceivedCalls();
    using IDisposable warm = meshes.Warm(Whole(), Stages, perTick: 3);

    _twin.Frames(Tick, 1);
    Land();
    Assert.NotNull(
      ExMeshCache.SharedShape(Capi, ExMeshCache.ShapePathOf(Press("n")))
    );

    Assert.Equal(3, meshes.Count);
    Assert.Equal(2, ShapeReads);
  }

  // Fails when a disposed warm still uploads what it asked for.
  [Fact]
  public void A_warm_disposed_with_a_cut_out_uploads_nothing() {
    PartMeshes meshes = Deferred();
    IDisposable warm = meshes.Warm(Whole(), Stages, perTick: 3);
    _twin.Frames(Tick, 1);

    warm.Dispose();
    Land();

    Assert.Empty(_uploads);
    Assert.Equal(0, meshes.Count);
  }

  // Fails when a cut handed back after the world is left uploads.
  [Fact]
  public void A_cut_handed_back_after_the_world_is_left_uploads_nothing() {
    PartMeshes meshes = Deferred();
    bool done = false;
    using IDisposable bake = meshes.Bake(Whole(), _ => done = true);

    Capi.Event.LeaveWorld += Raise.Event<Action>();
    Land();

    Assert.False(done);
    Assert.Empty(_uploads);
  }

  private readonly Queue<Action> _frames = new();

  private PartMeshes Framed() {
    PartMeshes meshes = Deferred();
    meshes.NextFrame = _frames.Enqueue;
    return meshes;
  }

  private void Frame() => _frames.Dequeue()();

  // Fails when the parts of cuts that land together are all uploaded at one frame.
  [Fact]
  public void Cuts_that_land_together_upload_a_few_parts_a_frame() {
    PartMeshes meshes = Framed();
    var made = new List<bool>();
    using IDisposable first = meshes.Bake(Whole(), made.Add);
    using IDisposable second = meshes.Bake(
      Whole() with {
        Hidden = ["claw"],
      },
      made.Add
    );

    Land();
    Assert.Empty(_uploads);
    Frame();
    Assert.Equal(2, _uploads.Count);
    Assert.Empty(made);
    Frame();
    Assert.Equal(4, _uploads.Count);
    Assert.Equal([true], made);
    Frame();
    Assert.Equal(5, _uploads.Count);
    Assert.Equal([true, true], made);
    Assert.Empty(_frames);
  }

  // Fails when a cut half uploaded keeps its meshes, or goes on uploading, once it is not wanted.
  [Theory]
  [InlineData("disposed")]
  [InlineData("world left")]
  [InlineData("built by a click")]
  public void A_cut_half_uploaded_and_not_wanted_gives_its_meshes_up(string why) {
    var refs = new List<MultiTextureMeshRef>();
    Capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => {
        refs.Add(new MultiTextureMeshRef([], []));
        return refs[^1];
      });
    PartMeshes meshes = Framed();
    bool? made = null;
    IDisposable bake = meshes.Bake(Whole(), ok => made = ok);
    Land();
    Frame();
    MultiTextureMeshRef[] half = [.. refs];
    Assert.Equal(2, half.Length);

    PartMeshLease? click = null;
    if (why == "disposed")
      bake.Dispose();
    else if (why == "world left")
      Capi.Event.LeaveWorld += Raise.Event<Action>();
    else
      click = meshes.Acquire(Whole());
    while (_frames.Count > 0)
      Frame();

    Assert.All(half, r => Assert.True(r.Disposed));
    Assert.Equal(why == "built by a click" ? 5 : 2, refs.Count);
    Assert.Equal(why == "built by a click" ? true : null, made);
    Assert.Equal(why == "built by a click" ? 1 : 0, meshes.Count);
    click?.Dispose();
  }

  // Fails when a client outside a test world uploads where the cut is handed back, not at a drawn frame.
  [Fact]
  public void A_clients_cut_is_uploaded_at_its_drawn_frames() {
    Capi.ObjectCache.Remove(StructureStanding.TestWorldKey);
    PartMeshes meshes = Deferred();
    MotionRenderer renderer = MotionRenderer.For(Capi);
    bool made = false;
    using IDisposable bake = meshes.Bake(Whole(), ok => made = ok);

    Land();
    Assert.Empty(_uploads);
    renderer.OnRenderFrame(0f, EnumRenderStage.Before);
    Assert.Equal(2, _uploads.Count);
    renderer.OnRenderFrame(0f, EnumRenderStage.Before);
    Assert.Equal(3, _uploads.Count);
    Assert.True(made);
    renderer.OnRenderFrame(0f, EnumRenderStage.Before);
    Assert.Equal(3, _uploads.Count);
  }

  // Fails when a stage is composed as the warm is asked, or while the shape it may read is still being parsed.
  [Fact]
  public void A_composed_warm_waits_for_the_shape_a_cut_is_parsing() {
    PartMeshes meshes = Deferred();
    int composed = 0;
    using IDisposable bake = meshes.Bake(Whole(), _ => { });
    using IDisposable warm = meshes.Warm(
      Whole(),
      Stages,
      compose: e => {
        composed++;
        return e;
      },
      perTick: 3
    );

    _twin.Frames(Tick, 2);
    Assert.Equal(0, composed);
    Land();
    _twin.Frames(Tick, 1);

    Assert.Equal(3, composed);
  }

  // Fails when a cut lands on meshes a click already built and uploads them again.
  [Fact]
  public void A_click_before_the_cut_lands_builds_once() {
    PartMeshes meshes = Deferred();
    bool made = false;
    using IDisposable bake = meshes.Bake(Whole(), ok => made = ok);
    using PartMeshLease click = meshes.Acquire(Whole())!;
    int uploads = _uploads.Count;

    Land();

    Assert.True(made);
    Assert.Equal(uploads, _uploads.Count);
    Assert.Equal(1, meshes.Count);
  }

  // Fails when meshes already held are cut again, or the caller is left waiting for them.
  [Fact]
  public void A_cut_of_meshes_already_held_answers_at_once() {
    PartMeshes meshes = Deferred();
    using PartMeshLease held = meshes.Acquire(Whole())!;
    bool made = false;

    using IDisposable bake = meshes.Bake(Whole(), ok => made = ok);

    Assert.True(made);
    Assert.Empty(_cuts);
  }

  // Fails when a shape that will not parse is parsed with no word of its file, or leaves the caller waiting.
  [Fact]
  public void A_cut_of_a_shape_that_will_not_parse_names_it_and_answers() {
    PartMeshes meshes = Deferred();
    AssetLocation path = ExMeshCache.ShapePathOf(Press("n"));
    ShapeMotion.ResetForWorld();
    Capi.Assets.TryGet(path, Arg.Any<bool>())
      .Returns(new Asset("{"u8.ToArray(), path, null!));
    _world.Log.Expect(EnumLogType.Error, "load shape file");
    bool? made = null;
    using IDisposable bake = meshes.Bake(Whole(), ok => made = ok);

    Land();

    Assert.False(made);
    Assert.Single(_world.Log.Errors, m => m.Contains(path.ToString()));
  }

  // Fails when a cut that throws on the worker escapes it, passes unsaid or leaves the caller waiting.
  [Fact]
  public void A_cut_that_fails_is_said_and_answered() {
    PartMeshes meshes = Deferred();
    _world.ClientTesselates = false;
    Capi.Tesselator.When(t =>
        t.TesselateShape(
          Arg.Any<TesselationMetaData>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>()
        )
      )
      .Do(_ => throw new InvalidOperationException("broken"));
    _world.Log.Expect(EnumLogType.Error, "Meshes of block");
    bool? made = null;
    using IDisposable bake = meshes.Bake(Whole(), ok => made = ok);

    Land();

    Assert.False(made);
    Assert.Single(_world.Log.Errors, m => m.StartsWith("Meshes of block"));
  }

  // Fails when a machine's own texture source is asked from a worker.
  [Fact]
  public void A_stage_wearing_the_machines_own_textures_is_made_on_the_main_thread() {
    PartMeshes meshes = Deferred();
    using IDisposable warm = meshes.Warm(
      Whole(),
      Stages,
      textures: () =>
        new MotionTextures(
          "own",
          () => Capi.Tesselator.GetTextureSource(Press("n"))
        )
    );

    _twin.Frames(Tick, 1);

    Assert.Empty(_cuts);
    Assert.Equal(1, meshes.Count);
  }

  // Fails when an absent shape throws, is held, or passes unsaid.
  [Fact]
  public void An_absent_shape_gives_no_meshes_and_an_error() {
    Block block = Press("e");
    block.Shape.Base = new AssetLocation("partmeshes:nowhere");

    _world.Log.Expect(EnumLogType.Error, "Shape for block");
    Assert.Null(Meshes.Acquire(Whole("e")));
    using IDisposable warm = Meshes.Warm(Whole("e"), Stages);
    _twin.Frames(Tick, 3);

    Assert.Equal(0, Meshes.Count);
    Assert.Single(
      _world.Log.Errors,
      m => m.StartsWith("Shape for block partmeshes:press-e")
    );
  }

  // Fails when the warm drains in one tick, builds a stage already held, or lets a stage go once it is made.
  [Fact]
  public void The_warm_makes_one_stage_a_tick_and_a_stage_click_builds_none() {
    PartMeshSpec bare = Whole() with { Elements = ["Shell/*"] };
    using PartMeshLease shown = Meshes.Acquire(bare)!;

    IDisposable warm = Meshes.Warm(Whole(), Stages);
    Assert.Equal(1, Meshes.Count);
    _twin.Frames(Tick, 1);
    Assert.Equal(2, Meshes.Count);
    _twin.Frames(Tick, 1);
    Assert.Equal(3, Meshes.Count);

    int uploads = _uploads.Count;
    using PartMeshLease last = Meshes.Acquire(
      Whole() with {
        Elements = ["Shell/*", "Frame/*", "Dial/*"],
      }
    )!;
    Assert.Equal(WholeFaces(null), AllFaces(last.Set));
    Assert.Equal(uploads, _uploads.Count);

    warm.Dispose();
    Assert.Equal(2, Meshes.Count);
  }

  // Fails when disposing leaves the listener running, or a stage held.
  [Fact]
  public void A_warm_disposed_in_flight_makes_and_holds_no_more() {
    IDisposable warm = Meshes.Warm(Whole(), Stages);
    _twin.Frames(Tick, 1);
    Assert.Equal(1, Meshes.Count);

    warm.Dispose();
    _twin.Frames(Tick, 3);

    Assert.Equal(0, Meshes.Count);
  }

  // Fails when the machine's refinement of a stage is not asked: stages that draw alike would be made twice.
  [Fact]
  public void Stages_a_machine_draws_alike_are_made_once() {
    using IDisposable warm = Meshes.Warm(
      Whole(),
      Stages,
      elements => [.. elements!.Where(e => e != "Frame/*")],
      perTick: 5
    );
    _twin.Frames(Tick, 1);

    Assert.Equal(2, Meshes.Count);
  }

  /// <summary>Answers every code on an atlas page of its own.</summary>
  private sealed class Named(string name) : ITexPositionSource {
    internal static int PageOf(string name) => 100 + name[0];

    public Size2i AtlasSize { get; } = new(256, 256);

    public TextureAtlasPosition this[string textureCode] =>
      new() {
        x2 = 1f,
        y2 = 1f,
        atlasTextureId = PageOf(name),
      };
  }

  private sealed class PlainEntity : BlockEntity;
}
