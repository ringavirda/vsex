using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.Lathe;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's hold across a moving carriage: a feed that crosses into the next cell goes on, a cancel
/// ends it at once, a step on another control ends it, and the carriage's box is the drawn one on the client.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheHoldTests : IClassFixture<IiexWorld> {
  private const string Blank = "test:blank";
  private const float DrawTick = 1f / 32f;
  private const int DrawTicksPerCut = 8;

  private readonly LatheStationTests _lathe;

  public LatheHoldTests(IiexWorld shared) {
    _lathe = new LatheStationTests(shared);
  }

  private IWorldAccessor Client() {
    var world = Substitute.For<IWorldAccessor>();
    world.Side.Returns(EnumAppSide.Client);
    world.BlockAccessor.Returns(_lathe.World.Accessor);
    return world;
  }

  private bool Cancel(
    LatheStationTests.Stand s,
    IWorldAccessor world,
    TestPlayer player,
    EnumItemUseCancelReason reason
  ) =>
    s.Block.OnBlockInteractCancel(
      0.5f,
      world,
      player.Player,
      LatheStationTests.Aim(s, BlockLathe.TurretControl),
      reason
    );

  // Fails when the lathe's cancel is the game's: a hold whose aim crossed into the next cell of the carriage ends
  // (mutant: the OnBlockInteractCancel override removed).
  [Fact]
  public void A_moved_away_cancel_keeps_a_hold_with_the_aim_on_the_carriage() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    BlockSelection aim = LatheStationTests.Aim(s, BlockLathe.TurretControl);
    aim.Position = s.Lathe.Drive.Copy();
    player.Player.CurrentBlockSelection.Returns(aim);

    bool ended = Cancel(s, Client(), player, EnumItemUseCancelReason.MovedAway);

    Assert.False(ended);
    Assert.Equal(
      s.Lathe.Drive,
      player.Player.Entity.Controls.HandUsingBlockSel.Position
    );
    Assert.Equal(
      BlockLathe.TurretControl,
      player.Player.Entity.Controls.HandUsingBlockSel.SelectionBoxId
    );
  }

  // Fails when a cancel leaves the lathe held until the lapse (mutant: the Release in OnBlockInteractCancel dropped).
  [Fact]
  public void An_accepted_cancel_stops_the_lathe_before_the_lapse() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    _lathe.Turn(s);
    _lathe.WindIn(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    _lathe.World.FireBlockEntityTicks(0.25f);
    double cut = s.Lathe.Progress;
    Assert.True(cut > 0d);

    bool ended = Cancel(
      s,
      _lathe.World.World,
      player,
      EnumItemUseCancelReason.ReleasedMouse
    );
    _lathe.World.FireBlockEntityTicks(0.25f);

    Assert.True(ended);
    Assert.Equal(cut, s.Lathe.Progress);
  }

  // Fails when the step is not held to the control latched (mutant: HeldControl drops its ControlHold.Keeps
  // call).
  [Fact]
  public void A_hold_latched_on_the_turret_ends_on_a_step_over_the_tailstock() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    player.Player.Entity.Controls.HandUse = EnumHandInteract.BlockInteract;

    Assert.True(_lathe.Step(s, player, BlockLathe.TurretControl));
    Assert.False(_lathe.Step(s, player, BlockLathe.TailstockControl));
  }

  private bool ClientStep(
    LatheStationTests.Stand s,
    TestPlayer player,
    BlockSelection aim
  ) {
    player.Player.CurrentBlockSelection.Returns(aim);
    return ((IFillerInteractionTarget)s.Block).OnFillerInteractStep(
      0.5f,
      Client(),
      player.Player,
      aim,
      s.Pos
    );
  }

  // Fails when the hold ends once the carriage has left the still aim behind, on either hand (mutant: the
  // OnStructure arm of ControlHold.Keeps dropped).
  [Theory]
  [InlineData("lathe")]
  [InlineData("lathemirror")]
  public void A_hold_on_the_turret_outlasts_the_carriage_leaving_the_aim(
    string hand
  ) {
    _lathe.Hand = hand;
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    _lathe.Mount(s);
    TestPlayer player = _lathe.Player();
    Assert.True(_lathe.Start(s, player, BlockLathe.TurretControl));
    player.Player.Entity.Controls.HandUse = EnumHandInteract.BlockInteract;
    BlockSelection still = LatheStationTests.Aim(s, BlockLathe.TurretControl);
    still.SelectionBoxId = null;

    Assert.True(ClientStep(s, player, still));

    BlockSelection away = still.Clone();
    away.Position = s.Pos.AddCopy(0, 40, 0);
    Assert.False(ClientStep(s, player, away));
  }

  // Fails when the lathe tells a run its loads hold still as one with no drive, or the reverse (mutant: Evaluate's
  // Overloaded arm dropped).
  [Theory]
  [InlineData(500f, "exlib:machine-tool-info-overload")]
  [InlineData(0f, "exlib:machine-tool-info-nodrive")]
  public void A_standing_run_is_told_by_whether_it_is_driven(
    float driveNm,
    string line
  ) {
    LatheStationTests.Stand s = _lathe.Stood();
    _lathe.Mount(s);
    MpRunSeed.Turn(
      _lathe.World,
      s.Lathe.Drive,
      0f,
      driveNm: driveNm,
      standingNm: 800f
    );

    Assert.True(_lathe.Start(s, _lathe.Player(), BlockLathe.TurretControl));

    Assert.Contains(line, s.Lathe.InfoLine());
  }

  private static float Gap(Cuboidf a, Cuboidf b) =>
    new[]
    {
      a.X1 - b.X1,
      a.X2 - b.X2,
      a.Y1 - b.Y1,
      a.Y2 - b.Y2,
      a.Z1 - b.Z1,
      a.Z2 - b.Z2,
    }.Max(System.Math.Abs);

  // A lathe that plays the client's part on feed-l1: it draws at DrawTick and the cut ticks credit by the
  // drawn frame.
  private sealed class Drive {
    public readonly LatheStationTests.Stand S;

    public float ClientWidest;
    public float SyncedWidest;
    public bool Cutting;

    public Drive(LatheStationTests lathe) {
      S = lathe.Stood(true, LatheStationTests.Job(clip: "feed-l1"));
      S.Lathe.Drawn = true;
      lathe.Turn(S);
      S.Lathe.Shown(LathePose.Idle);
    }

    public void Run(int ticks) {
      for (int i = 0; i < ticks; i++) {
        S.Lathe.Retarget(S.Lathe.CurrentPose);
        if (S.Lathe.Due() is { } next)
          S.Lathe.Shown(next);
        S.Lathe.Advance(DrawTick);
        Measure();
      }
    }

    public void Sync(IWorldAccessor world) {
      var tree = new TreeAttribute();
      S.Lathe.ToTreeAttributes(tree);
      S.Lathe.FromTreeAttributes(tree, world);
    }

    public void RunUntil(System.Func<bool> done, int most) {
      for (int i = 0; i < most && !done(); i++)
        Run(1);
      Assert.True(done());
    }

    private float Synced(float seconds) =>
      LathePose.PassFrame(
        (float)S.Lathe.Progress + S.Lathe.ProgressRate * seconds,
        S.Lathe.Far
      );

    private Cuboidf Turret((string Clip, float Frame)? pose) =>
      LatheStationTests.BoxAt(S.Block, BlockLathe.TurretControl, pose);

    private void Measure() {
      string shown = S.Lathe.ShownClip!;
      Cuboidf drawn = Turret(LatheHoldFeedTests.DrawnRest(S.Lathe));
      Cuboidf client = Turret(LatheStationTests.PoseOf(S.Lathe.Motion));
      ClientWidest = System.Math.Max(ClientWidest, Gap(client, drawn));
      if (Cutting && S.Lathe.MountClip is { } mount && mount.Clip == shown) {
        float nearest = float.MaxValue;
        for (int i = 0; i <= 10; i++)
          nearest = System.Math.Min(
            nearest,
            Gap(
              Turret(
                (mount.Clip, Synced(FeedCarry.DrawAheadSeconds * i / 10f))
              ),
              drawn
            )
          );
        SyncedWidest = System.Math.Max(SyncedWidest, nearest);
      }
    }
  }

  private void Hold(Drive d, TestPlayer player) {
    Assert.True(_lathe.Start(d.S, player, BlockLathe.TurretControl));
    d.Cutting = true;
    for (int i = 0; i < 400 && LatheStationTests.Piece(d.S) == Blank; i++) {
      bool winding = d.S.Lathe.Frame < LathePose.WindInFrames;
      Assert.True(_lathe.Step(d.S, player, BlockLathe.TurretControl));
      _lathe.World.FireBlockEntityTicks(0.25f);
      d.Sync(_lathe.World.World);
      if (winding)
        Assert.Equal(0d, d.S.Lathe.Progress);
      d.Run(DrawTicksPerCut);
    }
    d.Cutting = false;
    Assert.NotEqual(Blank, LatheStationTests.Piece(d.S));
  }

  // Fails when the client's pose or the drawing strays over the click tolerance from the synced span (mutant:
  // Motion's `_active` arms removed; mutant: the drawing's extrapolation and cap multiplied by 4).
  [Fact]
  public void The_carriage_box_is_the_drawn_one_from_mount_to_run_back() {
    var d = new Drive(_lathe);
    d.Run(5);
    _lathe.Mount(d.S);
    d.RunUntil(() => d.S.Lathe.Frame >= LathePose.WindInFrames, 400);
    Hold(d, _lathe.Player());

    d.S.Lathe.TakeFromChuck();
    d.S.Lathe.SendHome();
    d.RunUntil(() => d.S.Lathe.ShownClip == LathePose.Idle, 800);

    Assert.True(
      d.ClientWidest <= 0.75f,
      $"the client's box strayed {d.ClientWidest:0.000} voxels from the drawing"
    );
    Assert.True(d.SyncedWidest > 0f);
    Assert.True(
      d.SyncedWidest <= ControlHold.ClickToleranceVoxels,
      $"the synced box strayed {d.SyncedWidest:0.000} voxels from the drawing"
    );
  }

  // Fails when a cut held through the wind-in leaves the box behind the drawing (mutant: Motion's `_active` arms
  // removed, so the box stands at the synced progress while the drawing winds in).
  [Fact]
  public void The_carriage_box_is_the_drawn_one_when_held_through_the_wind_in() {
    var d = new Drive(_lathe);
    d.Run(5);
    _lathe.Mount(d.S);
    d.Run(96);
    Assert.True(d.S.Lathe.Frame < LathePose.WindInFrames);
    Hold(d, _lathe.Player());

    d.RunUntil(() => d.S.Lathe.Frame == LathePose.FeedLastFrame, 800);

    Assert.True(
      d.ClientWidest <= 0.75f,
      $"the client's box strayed {d.ClientWidest:0.000} voxels from the drawing"
    );
  }

  // Fails when ControlAim.Selection (through LookAt) finds no chuck box in cell (0,1,0) with the piece mounted or taken
  // (mutant: the chuck box's id renamed in the layout file).
  [Fact]
  public void The_chuck_cell_selects_the_chuck_with_a_piece_mounted_and_with_it_taken() {
    LatheStationTests.Stand s = _lathe.Stood();
    _lathe.Mount(s);
    TestPlayer player = _lathe.Player();
    BlockPos cell = s.Pos.UpCopy();

    player.LookAt(cell, BlockLathe.ChuckControl);
    string? mounted = player.Player.CurrentBlockSelection?.SelectionBoxId;
    Assert.True(_lathe.Start(s, player, BlockLathe.ChuckControl));
    Assert.Null(LatheStationTests.Piece(s));
    player.LookAt(cell, BlockLathe.ChuckControl);
    string? taken = player.Player.CurrentBlockSelection?.SelectionBoxId;

    Assert.Equal(BlockLathe.ChuckControl, mounted);
    Assert.Equal(BlockLathe.ChuckControl, taken);
  }
}
