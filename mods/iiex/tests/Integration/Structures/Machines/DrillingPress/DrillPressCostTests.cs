using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>What sixty drilling machines cost the motion layer a frame: poses, bytes, uploads and draws, on a render
/// API that counts and allocates nothing. Half stand behind the camera, within the shadows' range.</summary>
[Collection(IiexWorldCollection.Name)]
public class DrillPressCostTests : IClassFixture<IiexWorld> {
  private const string Mounted = "iiex:castlinegearblank-16";
  private const int Presses = 60;
  private const int Frames = 20;

  private readonly DrillPressStationTests _station;
  private readonly ITestOutputHelper _log;
  private MotionCostRig _rig = null!;
  private System.Action? _step;

  public DrillPressCostTests(IiexWorld shared, ITestOutputHelper log) {
    _station = new DrillPressStationTests(shared);
    _log = log;
  }

  private List<BlockEntityDrillingPress> _presses = [];

  private sealed record Sixty(
    List<BlockEntityDrillingPress> Twins,
    MotionRenderer Renderer,
    long LoadPoses
  );

  // Mutations this fails under are those of the two tests that call it.
  private Sixty Load() {
    TestWorld world = _station.World;
    world.ClientTesselates = true;
    world
      .ClientApi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    world
      .ClientApi.World.BlockAccessor.GetLightRGBs(
        Arg.Any<int>(),
        Arg.Any<int>(),
        Arg.Any<int>()
      )
      .Returns(new Vec4f());
    var piece = new ItemStack(
      world.World.GetItem(new AssetLocation(Mounted))
        ?? world.RegisterItem(Mounted)
    );
    // A twin lists the shipped jobs, again in the quiet world it is given below.
    ToolJobBridge.Stock(world, TestCuts.Shipped.All);
    _rig = new MotionCostRig(world);
    var twins = new List<BlockEntityDrillingPress>();
    long before = PoseCounter.Count;
    for (int n = 0; n < Presses; n++) {
      var at = new BlockPos(
        4 * (n % 15) - 28,
        0,
        (n < Presses / 2 ? -1 : 1) * (12 + 4 * (n % (Presses / 2) / 15))
      );
      DrillPressStationTests.Stand s = _station.Stood("feed-line16", at: at);
      var twin = (BlockEntityDrillingPress)
        ClientTwin.Stand(world, s.Press)[0].Twin;
      s.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = piece;
      var sent = new TreeAttribute();
      s.Press.ToTreeAttributes(sent);
      twin.FromTreeAttributes(sent, world.ClientApi.World);
      _rig.Take(world, twin, new Quiet<IBlockAccessor>());
      twins.Add(twin);
    }
    _presses = twins;
    Frame();
    return new Sixty(twins, _rig.Renderer, PoseCounter.Count - before);
  }

  private sealed record Cost(
    long Bytes,
    long Poses,
    int Uploads,
    int Instanced,
    int Shadows
  );

  private long Frame() => _rig.Frame(_step ??= Step);

  private void Step() {
    foreach (BlockEntityDrillingPress twin in _presses)
      twin.OnRenderFrame(0.016f, EnumRenderStage.Before);
  }

  private Cost Measure(Sixty sixty, System.Action<int> between) {
    // The first frames grow buffers and compile what a frame runs.
    for (int i = 0; i < 4; i++) {
      between(i);
      Frame();
    }
    long bytes = 0;
    long poses = PoseCounter.Count;
    int uploads = _rig.Uploads;
    int instanced = _rig.Render.Calls(nameof(IRenderAPI.RenderMeshInstanced));
    int shadows = _rig.Render.Calls(nameof(IRenderAPI.RenderMultiTextureMesh));
    for (int i = 0; i < Frames; i++) {
      between(i);
      bytes += Frame();
    }
    return new Cost(
      bytes / Frames,
      (PoseCounter.Count - poses) / Frames,
      (_rig.Uploads - uploads) / Frames,
      (_rig.Render.Calls(nameof(IRenderAPI.RenderMeshInstanced)) - instanced)
        / Frames,
      (_rig.Render.Calls(nameof(IRenderAPI.RenderMultiTextureMesh)) - shadows)
        / Frames
    );
  }

  private void Report(string scene, Sixty sixty, Cost cost) =>
    _log.WriteLine(
      $"{scene}: load {sixty.LoadPoses} poses, {sixty.Renderer.GroupCount} groups; a frame {cost.Poses} poses, "
        + $"{cost.Bytes} bytes, {cost.Uploads} uploads, {cost.Instanced} instanced draws, {cost.Shadows} shadow draws"
    );

  // Fails when each machine sweeps the reach of its parts, a pose at rest is computed again, when unchanged instances are uploaded again, when a frame allocates,
  // or when each machine draws its own copy of the mounted piece.
  [Fact]
  public void Sixty_presses_at_rest_cost_no_pose_byte_or_upload() {
    Sixty sixty = Load();

    Cost cost = Measure(sixty, _ => { });
    Report("rest", sixty, cost);

    Assert.True(sixty.LoadPoses <= 30 * Presses, $"{sixty.LoadPoses} poses");
    Assert.Equal(0, cost.Poses);
    Assert.Equal(0, cost.Uploads);
    Assert.Equal(0, cost.Bytes);
    Assert.Equal(sixty.Renderer.GroupCount, cost.Instanced);
    Assert.True(
      sixty.Renderer.GroupCount < 20,
      $"{sixty.Renderer.GroupCount} groups"
    );
  }

  // Fails when a part in motion allocates.
  [Fact]
  public void Sixty_presses_turning_allocate_nothing_a_frame() {
    Sixty sixty = Load();
    foreach (BlockEntityDrillingPress twin in sixty.Twins)
      twin.GetBehavior<BEBehaviorMotion>()!
        .Play(HeldToolPose.Cycle, 100f, hold: true);

    Cost cost = Measure(sixty, _ => { });
    Report("turning", sixty, cost);

    Assert.True(cost.Poses > 0);
    Assert.True(
      _rig.Blocks.Calls(nameof(IBlockAccessor.GetLightRGBsAsInt)) > 0
    );
    Assert.Equal(0, cost.Bytes);
    Assert.Equal(sixty.Renderer.GroupCount, cost.Instanced);
  }
}
