using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The constructed animator's stage warm on a client twin: it fills the mesh cache a stage
/// click reads, a few stages a tick, and leaves the live animator alone.</summary>
public class ConstructedAnimatorWarmTests {
  private const float Tick = 0.05f;

  private static readonly BlockPos Here = new(0, 64, 0);

  private static readonly string Fixture = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Data",
    "Harness",
    "StageWarmFixture"
  );

  private static (TestWorld World, ClientTwin Twin) Stand(
    Type? entity = null,
    string code = "stand"
  ) {
    var world = new TestWorld();
    world.RegisterClass("test-stagewarm", entity ?? typeof(WarmEntity));
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.LoadAssets(Fixture);
    world.ClientAssets(
      "stagewarm",
      Path.Combine(Fixture, "assets", "stagewarm")
    );
    world.ClientTesselates = true;
    Block block = world.World.GetBlock(new AssetLocation("stagewarm:" + code));
    world.Accessor.SetBlock(block.BlockId, Here, new ItemStack(block));
    return (world, ClientTwin.Stand(world, world.GetBlockEntity(Here)!)[0]);
  }

  private static ConcurrentDictionary<
    string,
    (MeshData Mesh, Shape Shape)
  > Cache(ClientTwin twin) =>
    (ConcurrentDictionary<string, (MeshData, Shape)>)
      twin.Twin.Api.ObjectCache["exlib-constructed-meshes"];

  private static void Pay(TestWorld world, ClientTwin twin, int stage) {
    StructureBreaks.Pay(
      world,
      Here,
      world.GetBlock(Here),
      world.GetBlockEntity(Here)!.GetBehavior<ExRightClickConstructable>(),
      stage,
      StructureBreaks.Payment.CreativeWithCtrl,
      []
    );
    twin.Sync();
  }

  // Fails when the warm skips the cache store: the stage keys stay missing and each stage click tesselates.
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  public void The_warm_leaves_every_stage_key_cached_and_a_stage_click_builds_no_mesh(
    int stage
  ) {
    (TestWorld world, ClientTwin twin) = Stand();
    using TestWorld _ = world;
    var entity = (WarmEntity)twin.Twin;
    int stages =
      twin.Twin.GetBehavior<ExRightClickConstructable>().StageCount + 1;
    Assert.Equal(1, ConstructedAnimator.CachedMeshes(twin.Twin.Api));

    entity.Animator.WarmStages(stages);
    twin.Frames(Tick, 1);

    Assert.Equal(stages, ConstructedAnimator.CachedMeshes(twin.Twin.Api));
    var before = Cache(twin).ToDictionary(p => p.Key, p => p.Value.Mesh);
    AnimatorBase live = twin.Animator!;
    Pay(world, twin, stage);
    Assert.Equal(before.Keys.Order(), Cache(twin).Keys.Order());
    foreach (var (key, mesh) in before)
      Assert.Same(mesh, Cache(twin)[key].Mesh);
    Assert.NotSame(live, twin.Animator);
  }

  // Fails when the warm reads the base build's stages alone: a refit stage click tesselates.
  [Fact]
  public void The_warm_covers_each_refit_stage_over_the_finished_base() {
    (TestWorld world, ClientTwin twin) = Stand(code: "refitstand");
    using TestWorld _ = world;
    world.RegisterItem("game:beam");
    Pay(world, twin, 1);
    var entity = (WarmEntity)twin.Twin;

    entity.Animator.WarmStages(8);
    twin.Frames(Tick, 1);

    Assert.Equal(4, ConstructedAnimator.CachedMeshes(twin.Twin.Api));
    var before = Cache(twin).ToDictionary(p => p.Key, p => p.Value.Mesh);
    ExRightClickConstructable behavior = world
      .GetBlockEntity(Here)!
      .GetBehavior<ExRightClickConstructable>();
    Assert.Null(behavior.MarkRefit("stagewarm:hood").Code);
    TestPlayer payer = world.Player("refitter");
    payer.GameMode = EnumGameMode.Creative;
    payer.CtrlHeld = true;
    for (int stage = 0; stage < 2; stage++) {
      var handling = EnumHandling.PassThrough;
      AnimatorBase live = twin.Animator!;
      behavior.OnBlockInteractStart(
        world.World,
        payer.Player,
        new BlockSelection { Position = Here },
        ref handling
      );
      twin.Sync();
      Assert.NotSame(live, twin.Animator);
      Assert.Equal(before.Keys.Order(), Cache(twin).Keys.Order());
    }
    Assert.Equal(
      ExRefitState.Complete,
      behavior.RefitStateOf("stagewarm:hood")
    );
  }

  // Fails when a texture source alone stops the warm, or when a source that answers one is warmed.
  [Theory]
  [InlineData(typeof(UnskinnedWarmEntity), true)]
  [InlineData(typeof(SkinnedWarmEntity), false)]
  public void The_warm_follows_what_the_texture_source_answers(
    Type entityClass,
    bool warmed
  ) {
    (TestWorld world, ClientTwin twin) = Stand(entityClass);
    using TestWorld _ = world;
    var entity = (WarmEntity)twin.Twin;
    int stages =
      twin.Twin.GetBehavior<ExRightClickConstructable>().StageCount + 1;
    int built = ConstructedAnimator.CachedMeshes(twin.Twin.Api);

    entity.Animator.WarmStages(stages);
    twin.Frames(Tick, 1);

    Assert.Equal(
      warmed ? stages : built,
      ConstructedAnimator.CachedMeshes(twin.Twin.Api)
    );
  }

  // Fails when the warm drains the queue in one tick: the first tick caches every stage.
  [Fact]
  public void The_warm_spreads_the_stages_over_ticks() {
    (TestWorld world, ClientTwin twin) = Stand();
    using TestWorld _ = world;
    var entity = (WarmEntity)twin.Twin;

    entity.Animator.WarmStages(1);
    AnimatorBase live = twin.Animator!;
    twin.Frames(Tick, 1);
    Assert.Equal(2, ConstructedAnimator.CachedMeshes(twin.Twin.Api));
    twin.Frames(Tick, 1);
    Assert.Equal(3, ConstructedAnimator.CachedMeshes(twin.Twin.Api));
    twin.Frames(Tick, 3);
    Assert.Equal(3, ConstructedAnimator.CachedMeshes(twin.Twin.Api));
    Assert.Same(live, twin.Animator);
  }

  // Fails when Dispose leaves the warm listener running: the stages are cached after the entity is gone.
  [Fact]
  public void Dispose_stops_a_warm_in_flight() {
    (TestWorld world, ClientTwin twin) = Stand();
    using TestWorld _ = world;
    var entity = (WarmEntity)twin.Twin;

    entity.Animator.WarmStages(1);
    entity.Animator.Dispose();
    twin.Frames(Tick, 3);

    Assert.Equal(1, ConstructedAnimator.CachedMeshes(twin.Twin.Api));
  }

  // Fails when the warm tick tesselates a queued key without rechecking the cache: a key a sibling or a stage click built is built again and its mesh replaced.
  [Fact]
  public void Two_entities_warming_together_build_one_mesh_per_key() {
    var world = new TestWorld();
    using TestWorld _ = world;
    world.RegisterClass("test-stagewarm", typeof(WarmEntity));
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.LoadAssets(Fixture);
    world.ClientAssets(
      "stagewarm",
      Path.Combine(Fixture, "assets", "stagewarm")
    );
    world.ClientTesselates = true;
    Block block = world.World.GetBlock(new AssetLocation("stagewarm:stand"));
    BlockPos there = new(4, 64, 0);
    world.Accessor.SetBlock(block.BlockId, Here, new ItemStack(block));
    world.Accessor.SetBlock(block.BlockId, there, new ItemStack(block));
    ClientTwin[] twins = ClientTwin.Stand(
      world,
      world.GetBlockEntity(Here)!,
      world.GetBlockEntity(there)!
    );
    int stages =
      twins[0].Twin.GetBehavior<ExRightClickConstructable>().StageCount + 1;
    foreach (ClientTwin twin in twins)
      ((WarmEntity)twin.Twin).Animator.WarmStages(stages);

    Pay(world, twins[0], 1);
    var before = Cache(twins[0]).ToDictionary(p => p.Key, p => p.Value.Mesh);
    twins[0].Frames(Tick, 3);

    Assert.Equal(stages, ConstructedAnimator.CachedMeshes(twins[0].Twin.Api));
    foreach (var (key, mesh) in before)
      Assert.Same(mesh, Cache(twins[0])[key].Mesh);
  }

  private class WarmEntity : BlockEntity {
    public ConstructedAnimator Animator { get; private set; } = null!;

    public override void Initialize(ICoreAPI api) {
      base.Initialize(api);
      if (api is not ICoreClientAPI)
        return;
      Animator = new ConstructedAnimator(this, texSource: Source);
      Animator.Initialize();
    }

    protected virtual Func<ITexPositionSource?>? Source => null;
  }

  private sealed class UnskinnedWarmEntity : WarmEntity {
    protected override Func<ITexPositionSource?>? Source => () => null;
  }

  private sealed class SkinnedWarmEntity : WarmEntity {
    protected override Func<ITexPositionSource?>? Source =>
      () => ((ICoreClientAPI)Api).Tesselator.GetTextureSource(Block);
  }
}
