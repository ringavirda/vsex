using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Rolls turned one after the other with the shipped jobs, each from the end the last cut left the turret
/// at: the boxes the server holds against the ones a client draws, and a press aimed at the drawn turret.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheFarEndTests(IiexWorld shared) : LatheMountPassKit(shared) {
  private const string RollBlank = "iiex:castrollerblank";
  private const float Tick = 0.25f;

  private static readonly string[] Moving =
  [
    BlockLathe.TurretControl,
    BlockLathe.TailstockControl,
    BlockLathe.CutterControl,
  ];

  private static MachiningJob[] RollJobs() =>
    [.. TestCuts.Shipped.All.Where(j => j.Matches("turn", RollBlank))];

  // A client's lathe beside the server's: the synced state, then the frames it draws.
  private sealed class Watcher : IDisposable {
    private readonly TestWorld _world = new();
    private readonly LatheStationTests.Stand _server;
    private readonly TestWorld _from;
    private readonly MovingBoxesAgreeTests.LatheDraw _draw;

    public LatheStationTests.TestLathe Lathe { get; } = new() { Drawn = true };

    public Watcher(LatheStationTests.Stand server, TestWorld from) {
      _server = server;
      _from = from;
      ToolJobBridge.Stock(_world, RollJobs(), from);
      LatheStationTests.HoldShape(_world);
      Lathe.JobSet.Contribute(RollJobs());
      _world.Place(server.Pos, server.Block, Lathe);
      _world.Initialize(Lathe);
      LatheConstructionTests.Plant(Lathe, LatheConstructionTests.Stages - 1);
      _draw = new MovingBoxesAgreeTests.LatheDraw(Lathe);
      // A lathe loaded with its chunk has shown no clip yet.
      ReflectionHelpers.SetField(Lathe, "_active", null);
    }

    public void Sync() {
      var tree = new TreeAttribute();
      _server.Lathe.ToTreeAttributes(tree);
      Lathe.FromTreeAttributes(tree, _from.World);
      // This world has no item registry to resolve the synced stacks in; the load reads the progress from them.
      for (int slot = 0; slot < _server.Lathe.Inventory.Count; slot++)
        Lathe.Inventory[slot].Itemstack = _server
          .Lathe
          .Inventory[slot]
          .Itemstack;
      Lathe.Carry.Synced((float)Lathe.Progress, Lathe.ProgressRate);
    }

    public void Frames() {
      for (int i = 0; i < 5; i++)
        _draw.Frame(Tick / 5f);
    }

    public void Show() {
      Sync();
      Frames();
    }

    public void Dispose() => _world.Dispose();
  }

  private static Cuboidf Box(
    LatheStationTests.Stand s,
    BlockEntity entity,
    string control
  ) => ControlBoxes.BoxesOf(s.Block, entity, control)[0];

  private static void Agree(
    LatheStationTests.Stand s,
    Watcher client,
    string when
  ) {
    foreach (string control in Moving) {
      Cuboidf held = Box(s, s.Lathe, control);
      Cuboidf drawn = Box(s, client.Lathe, control);
      float apart =
        16f
        * new[]
        {
          held.X1 - drawn.X1,
          held.Y1 - drawn.Y1,
          held.Z1 - drawn.Z1,
          held.X2 - drawn.X2,
          held.Y2 - drawn.Y2,
          held.Z2 - drawn.Z2,
        }.Max(Math.Abs);
      Assert.True(
        apart <= 0.05f,
        $"{when}: {control} {apart:0.00} voxels apart"
      );
    }
  }

  // A press at a point of the turret's box as the client draws it: 0 to 1 along each side.
  private static BlockSelection Press(
    LatheStationTests.Stand s,
    Watcher client,
    float x,
    float z
  ) {
    Cuboidf box = Box(s, client.Lathe, BlockLathe.TurretControl);
    return new BlockSelection {
      Position = s.Pos,
      SelectionBoxId = BlockLathe.TurretControl,
      HitPosition = new Vec3d(
        box.X1 + (box.X2 - box.X1) * x,
        (box.Y1 + box.Y2) / 2f,
        box.Z1 + (box.Z2 - box.Z1) * z
      ),
    };
  }

  private static void AcceptedAllOver(
    LatheStationTests.Stand s,
    Watcher client,
    string when
  ) {
    foreach (float x in new[] { 0.01f, 0.5f, 0.99f })
      foreach (float z in new[] { 0.01f, 0.5f, 0.99f })
        Assert.True(
          ControlHold.Admits(s.Block, s.Lathe, Press(s, client, x, z), s.Pos),
          $"{when}: a press at {x} {z} of the drawn turret is refused"
        );
  }

  // Fails when a taken or loaded roll lathe holds a box off the drawn one or refuses a press on the drawn turret
  // (mutants: Motion reports the shown clip where a twin is due; Target ignores the far end; a first clip shows at 0).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void Rolls_turned_from_both_ends_keep_the_boxes_where_they_are_drawn(
    string facing
  ) {
    _lathe.Facing = facing;
    LatheStationTests.Stand s = _lathe.Stood(true, RollJobs());
    using var client = new Watcher(s, _lathe.World);
    _lathe.Turn(s);
    client.Show();
    Assert.Equal(LatheRefusal.None, s.Lathe.SetPose(_lathe.Stack(RollBlank)));
    bool far = false;
    foreach (string roll in new[] { "flat-top", "flat-bottom", "grooved-top" }) {
      Assert.Equal(LatheRefusal.None, s.Lathe.Mount(Slot(RollBlank)));
      client.Show();
      TestPlayer player = _lathe.Player();
      player.HoldOffHand(_lathe.Stack("iiex:diagram-item-rollers" + roll));
      Assert.True(
        ((IFillerInteractionTarget)s.Block).OnFillerInteractStart(
          _lathe.World.World,
          player.Player,
          Press(s, client, 0.5f, 0.5f),
          s.Pos
        ),
        $"{roll}: the press on the drawn turret is refused"
      );
      for (int i = 0; i < 1500 && Piece(s) == RollBlank; i++) {
        _lathe.Turn(s);
        _lathe.Step(s, player, BlockLathe.TurretControl);
        _lathe.World.FireBlockEntityTicks(Tick);
        client.Show();
      }
      Assert.Equal("iiex:roll-" + roll, Piece(s));
      far = !far;
      Assert.Equal(far, s.Lathe.Far);
      _lathe.Stop(s, player, BlockLathe.TurretControl);
      _lathe.Second(3);
      client.Show();
      s.Lathe.TakeFromChuck();
      s.Lathe.TakeChips();
      client.Show();
      AcceptedAllOver(s, client, roll + " taken");
      Agree(s, client, roll + " taken");

      var saved = new TreeAttribute();
      s.Lathe.ToTreeAttributes(saved);
      LatheStationTests.Stand again = _lathe.Reloaded(saved, RollJobs());
      using var late = new Watcher(again, _lathe.World);
      late.Show();
      AcceptedAllOver(again, late, roll + " reloaded");
      Agree(again, late, roll + " reloaded");
    }
  }
}
