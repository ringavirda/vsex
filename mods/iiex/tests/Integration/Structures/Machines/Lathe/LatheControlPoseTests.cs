using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's control pose and the bed control: the pose the tracked boxes follow, and a click on the bed.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheControlPoseTests : IClassFixture<IiexWorld> {
  private readonly LatheStationTests _lathe;

  public LatheControlPoseTests(IiexWorld shared) {
    _lathe = new LatheStationTests(shared);
  }

  // Fails when a lathe with nothing mounted answers a pose.
  [Fact]
  public void An_empty_lathe_has_no_pose() {
    LatheStationTests.Stand s = _lathe.Stood(true);

    Assert.Empty(s.Lathe.Motion!.Clips);
  }

  // Fails when the pose reads frame 0 or another clip than the mounted piece's (mutant: Motion returns frame 0).
  [Fact]
  public void A_mounted_lathe_poses_its_clip_at_the_cut_progress() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    _lathe.WindIn(s);
    SetProgress(s.Lathe, _lathe.World.World, 0.5);

    Assert.Equal(0.5, s.Lathe.Progress, 3);
    Assert.Equal(
      ("feed-l1", LathePose.PassFrame(0.5f, false)),
      LatheStationTests.PoseOf(s.Lathe.Motion)!.Value,
      (a, b) => a.Item1 == b.Item1 && System.Math.Abs(a.Item2 - b.Item2) < 0.01f
    );
  }

  // Fails when the bevel blank's feed leaves the carriage's box at rest (mutant: the turret part's element in the
  // layout is one no clip keys).
  [Fact]
  public void The_bevel_feed_moves_the_carriage_box() {
    LatheStationTests.Stand s = _lathe.Stood(true);

    Cuboidf rest = LatheStationTests.BoxAt(
      s.Block,
      BlockLathe.TurretControl,
      null
    );
    Cuboidf fed = LatheStationTests.BoxAt(
      s.Block,
      BlockLathe.TurretControl,
      ("feed-l7", 60f)
    );

    Assert.Equal(10f, rest.X1, 2);
    Assert.Equal(7.232f, fed.X1, 2);
  }

  // Fails when a click on the bed reaches the chuck's handler (mutant: the bed routed to UseChuck).
  [Fact]
  public void A_click_on_the_bed_does_nothing_and_has_no_help() {
    LatheStationTests.Stand s = _lathe.Stood(true);
    TestPlayer player = _lathe.Player(_lathe.Stack("test:blank"));

    Assert.False(_lathe.Start(s, player, BlockLathe.BedControl));

    Assert.Null(LatheStationTests.Piece(s));
    Assert.Empty(
      ((IFillerInteractionTarget)s.Block).GetFillerInteractionHelp(
        _lathe.World.World,
        LatheStationTests.Aim(s, BlockLathe.BedControl),
        player.Player,
        s.Pos
      )
    );
  }

  // Fails when the carriage's box stays at rest after the cut has run (mutant: Motion returns null).
  [Fact]
  public void A_click_off_the_carriage_is_refused() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    _lathe.WindIn(s);
    SetProgress(s.Lathe, _lathe.World.World, 1.0);
    _lathe.Second(3);
    TestPlayer player = _lathe.Player();
    BlockSelection rest = LatheStationTests.Aim(s, BlockLathe.TurretControl);
    Cuboidf box = LatheStationTests.BoxAt(
      s.Block,
      BlockLathe.TurretControl,
      null
    );
    rest.HitPosition = new Vec3d((box.X1 + box.X2) / 32f, 0.5, 0.0);

    Assert.False(
      ((IFillerInteractionTarget)s.Block).OnFillerInteractStart(
        _lathe.World.World,
        player.Player,
        rest,
        s.Pos
      )
    );
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
  }

  private bool ClickAt(
    LatheStationTests.Stand s,
    TestPlayer player,
    float[] voxels
  ) =>
    ((IFillerInteractionTarget)s.Block).OnFillerInteractStart(
      _lathe.World.World,
      player.Player,
      new BlockSelection {
        Position = s.Pos,
        SelectionBoxId = BlockLathe.TurretControl,
        HitPosition = new Vec3d(
          voxels[0] / 16f,
          voxels[1] / 16f,
          voxels[2] / 16f
        ),
      },
      s.Pos
    );

  // The point on box, a twentieth of a voxel inside its face on the axis the two boxes differ most, that lies furthest
  // from toward; the box's centre on the other axes. Returns the distance from it to toward on that axis.
  private static (float[] Point, float Distance) Furthest(
    Cuboidf box,
    Cuboidf toward
  ) {
    float[] lo = [box.X1, box.Y1, box.Z1];
    float[] hi = [box.X2, box.Y2, box.Z2];
    float[] tlo = [toward.X1, toward.Y1, toward.Z1];
    float[] thi = [toward.X2, toward.Y2, toward.Z2];
    int axis = 0;
    for (int a = 1; a < 3; a++)
      if (
        System.Math.Abs(tlo[a] + thi[a] - lo[a] - hi[a])
        > System.Math.Abs(tlo[axis] + thi[axis] - lo[axis] - hi[axis])
      )
        axis = a;
    float[] point = [.. lo.Zip(hi, (l, h) => (l + h) / 2f)];
    bool above = tlo[axis] + thi[axis] > lo[axis] + hi[axis];
    point[axis] = above ? lo[axis] + 0.05f : hi[axis] - 0.05f;
    float distance = above ? tlo[axis] - point[axis] : point[axis] - thi[axis];
    return (point, distance);
  }

  // Fails when a click inside the box swept in the last cut tick is refused or one beyond it is admitted (mutant:
  // PreviousMotion returns Motion; mutant: the server's Motion arm answers (shown, _frame)).
  [Fact]
  public void A_click_lands_anywhere_the_carriage_swept_in_the_last_cut_tick() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    double before = 0d;
    for (int i = 0; i < 3; i++) {
      before = s.Lathe.Progress;
      Assert.True(_lathe.Step(s, player, BlockLathe.TurretControl));
      _lathe.World.FireBlockEntityTicks(1f);
    }
    Assert.True(s.Lathe.Progress > before);
    Assert.Equal(LathePose.PassFrame((float)before, false), s.Lathe.Frame, 3);
    Cuboidf At(float frame) =>
      LatheStationTests.BoxAt(
        s.Block,
        BlockLathe.TurretControl,
        ("feed-l1", frame)
      );
    Cuboidf previous = At(s.Lathe.Frame);
    Cuboidf current = At(LathePose.PassFrame((float)s.Lathe.Progress, false));
    (float[] onPrevious, float behind) = Furthest(previous, current);
    (float[] onCurrent, float ahead) = Furthest(current, previous);
    Assert.True(behind > ControlHold.ClickToleranceVoxels, $"{behind:0.00}");
    Assert.True(ahead > ControlHold.ClickToleranceVoxels, $"{ahead:0.00}");
    float reach = 0f;
    float top = 0f;
    float depth = 0f;
    for (
      float f = s.Lathe.Frame;
      f <= LathePose.PassFrame((float)s.Lathe.Progress, false) + 1f;
      f++
    ) {
      Cuboidf box = At(f);
      reach = System.Math.Max(reach, box.X2);
      top = System.Math.Max(top, box.Y2);
      depth = System.Math.Max(depth, box.Z2);
    }
    float margin = ControlHold.ClickToleranceVoxels + 0.5f;
    float[] beyond = [reach + margin, top + margin, depth + margin];
    _lathe.Stop(s, player, BlockLathe.TurretControl);

    Assert.True(ClickAt(s, player, onPrevious));
    _lathe.Stop(s, player, BlockLathe.TurretControl);
    Assert.True(ClickAt(s, player, onCurrent));
    _lathe.Stop(s, player, BlockLathe.TurretControl);
    Assert.False(ClickAt(s, player, beyond));
  }

  internal static void SetProgress(
    BlockEntityLathe lathe,
    IWorldAccessor world,
    double fraction
  ) {
    var tree = new TreeAttribute();
    lathe.ToTreeAttributes(tree);
    tree.SetDouble("toolJoules", 1e-3);
    lathe.FromTreeAttributes(tree, world);
    tree.SetDouble("toolJoules", 1e-3 * fraction / lathe.Progress);
    lathe.FromTreeAttributes(tree, world);
  }
}
