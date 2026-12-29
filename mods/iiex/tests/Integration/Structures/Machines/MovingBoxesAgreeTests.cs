using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Newtonsoft.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The moving boxes of the machine tools: the server's and two clients' agree, and the pose each side reads
/// them at.</summary>
[Collection(IiexWorldCollection.Name)]
public class MovingBoxesAgreeTests : IClassFixture<IiexWorld> {
  private const float PeriodJoules = 140_000_000f;
  private const string Flat = "test:agreeflat";
  private const string Planed = "test:agreeflatdone";

  // Heavy enough that the standing and cut torques do not slow the run, kg*m^2.
  private const float HeavyInertia = 1e9f;

  // One game tick of the run, s; the network and the angle packet come every fourth, the cut tick every fifth.
  private const float Tick = 0.05f;

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;
  private readonly LatheStationTests _lathe;
  private readonly DrillPressStationTests _press;
  private readonly Item _cutter;

  public MovingBoxesAgreeTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _lathe = new LatheStationTests(shared);
    _press = new DrillPressStationTests(shared);
    _world.RegisterItem(Flat);
    _world.RegisterItem(Planed);
    _cutter = _world.RegisterItem("test:agreecutter");
  }

  private class Shaper : BlockEntityShaper, IMpEnergyStorage {
    float IMpEnergyStorage.Inertia => HeavyInertia;

    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();

    public Shaper() =>
      JobSet.Contribute([
        new MachiningJob(
          "plane",
          Flat,
          Planed,
          1,
          "castiron",
          null,
          PeriodJoules,
          0,
          1,
          null,
          [],
          [],
          "feed-lapfaces"
        ),
      ]);

    protected override JobRegistry Jobs =>
      _bridge.Of(
        ToolJobBridge.Shipped("iiex:shaper"),
        JobSet,
        Materials,
        Api?.World
      );

    public BlockPos Drive => DriveCell;

    public MpRunReading Run => ReadDrive();
  }

  private sealed class ClientShaper : Shaper {
    protected override bool OnClient => true;
  }

  private sealed class ServerPress : BlockEntityDrillingPress {
    public readonly TestCuts JobSet = new();
    private readonly ToolJobBridge _bridge = new();

    protected override JobRegistry Jobs =>
      _bridge.Of(
        ToolJobBridge.Shipped("iiex:drillpress"),
        JobSet,
        Materials,
        Api?.World
      );
  }

  private static Shape ShapeOf(string machine) =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          machine + ".json"
        )
      )
    )!;

  private (Shaper Entity, BlockPos Pos, Block Block) Stood(bool built = true) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 3);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-shaper-n")
    );
    BlockLayouts.Bind(block, ShapeMotion.From(ShapeOf("shaper")));
    var shaper = new Shaper();
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, shaper);
    _world.Initialize(shaper);
    if (built)
      RccFake.Complete(shaper);
    shaper.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = new ItemStack(
      _cutter
    );
    return (shaper, pos, block);
  }

  private void Seed(BlockPos drive, float speed, double angle) {
    MpRunSeed.Turn(_world, drive, speed, inertia: HeavyInertia, angle: angle);
    var net = (MpShaftNetwork)_world.NetworkAt(drive)!;
    ReflectionHelpers.SetField(net, "_anchorTopology", -1);
    _world.Networks.ListenerTick(_world.Accessor, 4 * Tick);
  }

  private void Plane(Shaper shaper) {
    shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation(Flat))!
    );
    Assert.True(shaper.TryStart());
  }

  private void Sync(BlockEntity from, BlockEntity to) {
    var tree = new TreeAttribute();
    from.ToTreeAttributes(tree);
    to.FromTreeAttributes(tree, _world.World);
    // A client world has no item registry to resolve the synced stacks in.
    var held = (BlockEntityMachineTool)from;
    for (int slot = 0; slot < held.Inventory.Count; slot++)
      ((BlockEntityMachineTool)to).Inventory[slot].Itemstack = held.Inventory[
        slot
      ].Itemstack;
  }

  // The lathe's render frame without the renderer: the same swap and advance.
  internal sealed class LatheDraw {
    private readonly LatheStationTests.TestLathe _lathe;

    public LatheDraw(LatheStationTests.TestLathe lathe) {
      _lathe = lathe;
      lathe.Shown(LathePose.Idle);
    }

    public void Frame(float dt) {
      _lathe.Retarget(_lathe.CurrentPose);
      if (_lathe.Due() is { } next)
        _lathe.Shown(next);
      _lathe.Advance(dt);
    }
  }

  private static float[] Voxels(Block block, BlockEntity entity) =>
    [
      .. MovingBoxes
        .At(block, entity, 0, false)
        .SelectMany(found =>
          new[]
          {
            found.Box.X1,
            found.Box.Y1,
            found.Box.Z1,
            found.Box.X2,
            found.Box.Y2,
            found.Box.Z2,
          }
        )
        .Select(v => v * 16f),
    ];

  private static float Apart(float[] a, float[] b) {
    Assert.Equal(a.Length, b.Length);
    return a.Zip(b, (x, y) => Math.Abs(x - y)).Max();
  }

  // Fails when a client's ram or turret stands elsewhere than the server's by more than the server's moves in one
  // network tick (mutant: the run angle packet not handed to the clients).
  [Fact]
  public void Two_clients_hold_their_moving_boxes_where_the_server_does() {
    var shaper = Stood();
    LatheStationTests.Stand lathe = _lathe.Stood(
      true,
      LatheStationTests.Job(clip: "feed-l1")
    );
    var clients = Enumerable
      .Range(0, 2)
      .Select(_ => {
        var world = new TestWorld();
        var ram = new ClientShaper();
        ToolJobBridge.Stock(world, ram.JobSet.All, _world);
        world.Place(shaper.Pos, shaper.Block, ram);
        world.Initialize(ram);
        RccFake.Complete(ram);
        ram.GetBehavior<BEBehaviorTurningParts>()!.Api = world.ClientApi;
        LatheStationTests.HoldShape(world);
        var turret = new LatheStationTests.TestLathe { Drawn = true };
        ToolJobBridge.Stock(
          world,
          [LatheStationTests.Job(clip: "feed-l1")],
          _world
        );
        turret.JobSet.Contribute([LatheStationTests.Job(clip: "feed-l1")]);
        world.Place(lathe.Pos, lathe.Block, turret);
        world.Initialize(turret);
        LatheConstructionTests.Plant(turret, LatheConstructionTests.Stages - 1);
        return (
          World: world,
          Shaper: ram,
          Lathe: turret,
          Draw: new LatheDraw(turret)
        );
      })
      .ToArray();

    MpRunAngles.SetServerSend(packet => {
      foreach (var client in clients)
        MpRunAngles.For(client.World.ClientApi).Receive(packet, 0);
    });
    try {
      Plane(shaper.Entity);
      _lathe.Mount(lathe);
      Seed(shaper.Entity.Drive, 1f, 1d);

      List<float[]>[] server =
      [
        [],
        [],
      ];
      float[] furthest = [0f, 0f];
      for (int tick = 1; tick <= 200; tick++) {
        if (tick % 4 == 0)
          _world.Networks.ListenerTick(_world.Accessor, 4 * Tick);
        if (tick % 5 == 0)
          _world.FireBlockEntityTicks(5 * Tick);
        float[][] now =
        [
          Voxels(shaper.Block, shaper.Entity),
          Voxels(lathe.Block, lathe.Lathe),
        ];
        foreach (var client in clients) {
          if (tick % 5 == 0 || tick == 1) {
            Sync(shaper.Entity, client.Shaper);
            Sync(lathe.Lathe, client.Lathe);
          }
          MpRunAngles.For(client.World.ClientApi).Advance(Tick, 0);
          client.Shaper.OnRenderFrame(Tick, EnumRenderStage.Before);
          client.Draw.Frame(Tick);
          furthest[0] = Math.Max(
            furthest[0],
            Apart(now[0], Voxels(shaper.Block, client.Shaper))
          );
          furthest[1] = Math.Max(
            furthest[1],
            Apart(now[1], Voxels(lathe.Block, client.Lathe))
          );
        }
        server[0].Add(now[0]);
        server[1].Add(now[1]);
      }

      for (int machine = 0; machine < 2; machine++) {
        List<float[]> seen = server[machine];
        float travel = Enumerable
          .Range(5, seen.Count - 5)
          .Max(t => Apart(seen[t], seen[t - 5]));
        float range = seen.Max(box => Apart(box, seen[0]));
        Assert.True(range > 3f * travel, $"{machine}: moved {range}, {travel}");
        Assert.True(
          furthest[machine] <= travel + 0.01f,
          $"{machine}: {furthest[machine]} apart, one tick is {travel}"
        );
      }
    } finally {
      MpRunAngles.SetServerSend(null);
      foreach (var client in clients)
        client.World.Dispose();
    }
  }

  // Fails when the server's previous pose is the present one (mutant: PreviousMotion returns Motion), or a client's
  // is not (mutant: the OnClient branch of PreviousMotion dropped).
  [Fact]
  public void The_shapers_previous_pose_is_a_cut_tick_back_on_the_server_only() {
    var s = Stood();
    using var world = new TestWorld();
    var client = new ClientShaper();
    ToolJobBridge.Stock(world, client.JobSet.All, _world);
    world.Place(s.Pos, s.Block, client);
    world.Initialize(client);
    RccFake.Complete(client);
    client.GetBehavior<BEBehaviorTurningParts>()!.Api = world.ClientApi;
    Plane(s.Entity);
    MpRunAngles.SetServerSend(packet =>
      MpRunAngles.For(world.ClientApi).Receive(packet, 0)
    );
    try {
      Seed(s.Entity.Drive, 4f, 2d);
    } finally {
      MpRunAngles.SetServerSend(null);
    }

    MpRunReading run = s.Entity.Run;
    Assert.Equal(4f, run.DrawnSpeedRadS, 3);
    Assert.Equal(
      s.Entity.TurningFrame(run.DrawnAngleRad, 60),
      s.Entity.Motion!.Clips[0].Frame,
      3
    );
    Assert.Equal(
      s.Entity.TurningFrame(run.DrawnAngleRad - 4d * 0.25d, 60),
      s.Entity.PreviousMotion!.Clips[0].Frame,
      3
    );

    Sync(s.Entity, client);
    // A turned drive: a client holds no run, so its reading stands at angle 0.
    Assert.NotEqual(
      client.TurningFrame(0d, 60),
      client.Motion!.Clips[0].Frame,
      3f
    );
    Assert.Equal(client.Motion!.Clips, client.PreviousMotion!.Clips);
  }

  // Fails when the mounted job's clip is not framed at the cut's progress (mutant: the server's fraction taken as 0).
  [Fact]
  public void The_shapers_feed_clip_stands_at_the_cuts_progress() {
    var s = Stood();
    Plane(s.Entity);
    var tree = new TreeAttribute();
    s.Entity.ToTreeAttributes(tree);
    tree.SetDouble("toolJoules", PeriodJoules / 4d);
    s.Entity.FromTreeAttributes(tree, _world.World);
    float fraction = s.Entity.MountClip!.Value.Fraction;

    Assert.True(fraction > 0.1f, $"fraction {fraction}");
    Assert.Equal(
      new MotionClip("feed-lapfaces", HeldToolPose.JobFrame(fraction, 120)),
      s.Entity.Motion!.Clips[1]
    );
  }

  // Fails when an unbuilt shaper poses its ram (mutant: the IsConstructed guard dropped) or answers null, which sends
  // the box lookups to DrawnMotion (mutant: the guard returning null).
  [Fact]
  public void An_unbuilt_shaper_has_no_pose() {
    var shaper = Stood(built: false).Entity;
    Assert.Empty(shaper.Motion!.Clips);
    Assert.Empty(shaper.PreviousMotion!.Clips);
  }

  // Fails when the press's bed box stays at rest in a clip that lowers the bed (mutant: the press's Motion null).
  [Fact]
  public void The_beds_box_follows_the_job_clip() {
    DrillPressStationTests.Stand s = _press.Stood();
    BlockPos pos = s.Pos.AddCopy(0, 0, 8);
    BlockLayouts.Bind(s.Block, ShapeMotion.From(ShapeOf("drillingpress")));
    var press = new ServerPress();
    press.JobSet.Contribute([
      new MachiningJob(
        "drill",
        DrillPressStationTests.Blank,
        DrillPressStationTests.Drilled,
        1,
        "castiron",
        null,
        PeriodJoules,
        0,
        1,
        null,
        [],
        [],
        "feed-line16"
      ),
    ]);
    s.Block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, s.Block, press);
    _world.Initialize(press);
    Assert.Empty(press.Motion!.Clips);

    press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation(DrillPressStationTests.Blank))!
    );

    float[] bed = Voxels(s.Block, press);
    float[] lowered = [2f, 3.25f, 12f, 14f, 8.25f, 24f];
    Assert.True(Apart(lowered, bed) < 0.01f, $"bed at {string.Join(" ", bed)}");
  }
}
