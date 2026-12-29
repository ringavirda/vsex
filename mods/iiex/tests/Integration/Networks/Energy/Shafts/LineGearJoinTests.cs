using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A line gear fitted by hand between a turning line and a standing one that carries a flywheel: the mesh brings
/// the two to one speed and no wheel on either line strips.</summary>
[Collection(IiexWorldCollection.Name)]
public class LineGearJoinTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  // In-game hours per second at the game's 60 to 1 clock.
  private const double HoursPerSecond = 60d / 3600d;

  private sealed class BreastWheel
    : BlockEntityCastIronShaft,
      IMpEnergyStorage,
      IMpEnergyProducer {
    private const float StallNm = 5000f;
    private const float FreeRadS = 3f;

    float IMpEnergyStorage.Inertia => 1.5f * IiexValues.FlywheelInertiaNormal;

    public float DriveTorque(float speed) =>
      StallNm * Math.Max(0f, 1f - speed / FreeRadS);

    public float DriveSlope(float speed) =>
      speed >= FreeRadS ? 0f : -StallNm / FreeRadS;
  }

  // A drive that falls with speed over a standing torque of 2,000 N*m, the main line's own load in the geared plant.
  private sealed class PlantWheel
    : BlockEntityCastIronShaft,
      IMpEnergyStorage,
      IMpEnergyProducer,
      IMpEnergyConsumer {
    private const float StallNm = 8000f;
    private const float FreeRadS = 3f;

    float IMpEnergyStorage.Inertia => 1.5f * IiexValues.FlywheelInertiaNormal;

    float IMpEnergyConsumer.StandingNm => 2000f;

    public float LoadTorque(float speed) => 0f;

    public float DriveTorque(float speed) =>
      StallNm * Math.Max(0f, 1f - speed / FreeRadS);

    public float DriveSlope(float speed) =>
      speed >= FreeRadS ? 0f : -StallNm / FreeRadS;
  }

  private sealed class StandingLoad(float nm)
    : BlockEntityCastIronShaft,
      IMpEnergyConsumer {
    float IMpEnergyConsumer.StandingNm => nm;

    public float LoadTorque(float speed) => 0f;
  }

  private sealed class Flywheel : BlockEntityCastIronShaft, IMpEnergyStorage {
    float IMpEnergyStorage.Inertia => IiexValues.FlywheelInertiaNormal;
  }

  private TestWorld World => shared.World;

  private Block Get(string code) {
    Block block = World.World.GetBlock(new AssetLocation(code));
    block.OnLoaded(World.Api);
    return block;
  }

  private void Line(
    BlockPos from,
    int length,
    BlockEntity? end = null,
    bool atStart = false
  ) {
    Block shaft = Get("iiex:mpenergy-shaft-main-ns");
    for (int dz = 0; dz < length; dz++) {
      BlockPos cell = from.AddCopy(0, 0, dz);
      if (dz == 0 || dz == length - 1)
        World.Place(
          cell.DownCopy(),
          World.World.GetBlock(new AssetLocation("game:rock-granite"))
        );
      World.World.BlockAccessor.SetBlock(shaft.BlockId, cell);
      if (dz != (atStart ? 0 : length - 1) || end == null)
        continue;
      World.Place(cell, shaft, end);
      World.Initialize(end);
      World.AddNode(cell, "mpshaft");
    }
  }

  private void Fit(BlockPos cell, int wheel) {
    foreach (string orientation in new[] { "ns", "we", "ud" })
      Get($"iiex:mpenergy-shaft-linegear{wheel}-{orientation}");
    TestPlayer player = World.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.OffHandSlot.Itemstack = new ItemStack(
      World.World.GetItem(new AssetLocation("game:hammer-iron"))
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      World.World.GetItem(new AssetLocation("iiex:shaftkey")),
      4
    );
    string code = $"iiex:linegear-{wheel}-main";
    player.Hold(new ItemStack(World.World.GetItem(new AssetLocation(code))));
    Type packetType = typeof(HandAssemblySpec).Assembly.GetType(
      "ExpandedLib.Assembling.AssemblyFit"
    )!;
    object packet = Activator.CreateInstance(packetType)!;
    foreach (
      var (name, value) in new (string, object)[]
      {
        ("X", cell.X),
        ("Y", cell.Y),
        ("Z", cell.Z),
        ("HitX", 0.5),
        ("HitY", 0.5),
        ("HitZ", 0.5),
        ("Slot", player.ActiveNumber),
        ("ItemCode", code),
      }
    )
      packetType.GetField(name)!.SetValue(packet, value);
    object? refusal = typeof(HandAssemblySpec)
      .Assembly.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod("Fit")!
      .Invoke(null, [World.World, player.Player, packet]);
    Assert.Equal(
      "",
      refusal?.GetType().GetField("Code")!.GetValue(refusal) as string ?? ""
    );
    Assert.Equal(wheel, Wheel(cell));
  }

  private int Wheel(BlockPos cell) =>
    World
      .World.BlockAccessor.GetBlockEntity(cell)
      .GetBehavior<BEBehaviorLineGear>()
      ?.Wheel
    ?? 0;

  private MpShaftNetwork Net(BlockPos cell) =>
    (MpShaftNetwork)World.NetworkAt(cell)!;

  private float Speed(BlockPos cell) =>
    Net(cell).Store.NodeSpeed(Net(cell).Store.IndexOf(NodeKey.Centre(cell)));

  private void Tick(IEnumerable<BlockPos> cells, float stepS, int steps) {
    for (int i = 0; i < steps; i++) {
      World.AdvanceHours(stepS * HoursPerSecond);
      foreach (var net in cells.Select(Net).Distinct().ToList())
        net.OnTick(World.Accessor, stepS, World.Networks);
    }
  }

  private float Strain(BlockPos cell) =>
    World
      .World.BlockAccessor.GetBlockEntity(cell)
      .GetBehavior<BEBehaviorMpMesh>()!
      .Meshes.Max(m => m.Strain);

  // A driven main ending in an L21, a counter shaft beside it turning at twice its speed through an L11, and a line in
  // the main's own axis with a flywheel, which an L16 on the counter shaft is to drive.
  private (BlockPos Big, BlockPos Small, BlockPos Near, BlockPos Far) Plant(
    BlockPos at
  ) {
    BlockPos main = at.AddCopy(0, 0, 4);
    BlockPos counter = at.AddCopy(1, 0, 0);
    Line(at, 3, new Flywheel(), atStart: true);
    Line(main, 4, new BreastWheel());
    Line(counter, 7);
    var plant = (
      Big: main.AddCopy(0, 0, 1),
      Small: counter.AddCopy(0, 0, 5),
      Near: counter.AddCopy(0, 0, 1),
      Far: at.AddCopy(0, 0, 1)
    );
    Fit(plant.Small, 11);
    Fit(plant.Big, 21);
    Fit(plant.Near, 16);
    return plant;
  }

  // Fails when the L16's catch strips the L11 that drives it (mutant: MpMesh.CatchTorque answers the ultimate).
  [Theory]
  [InlineData(12, 0.2f)]
  [InlineData(20, 0.1f)]
  public void An_l16_fitted_to_a_standing_flywheel_line_joins_it_to_the_turning_one(
    int y,
    float stepS
  ) {
    var (big, small, near, far) = Plant(new BlockPos(10, y, 8));
    BlockPos[] cells = [big, near, far];
    Tick(cells, stepS, (int)(60f / stepS));
    float turning = Math.Abs(Speed(near));
    Assert.True(turning > 4f);
    Assert.Equal(0f, Speed(far));

    Fit(far, 16);
    float seconds = 0f;
    while (Math.Abs(Speed(near) + Speed(far)) > 0.01f && seconds < 60f) {
      Tick(cells, stepS, 1);
      seconds += stepS;
    }
    float met = Math.Abs(Speed(near));
    Tick(cells, stepS, (int)(60f / stepS));

    Assert.Equal(
      (21, 11, 16, 16),
      (Wheel(big), Wheel(small), Wheel(near), Wheel(far))
    );
    Assert.InRange(seconds, 1f, 30f);
    Assert.InRange(met, 0.5f, turning);
    Assert.True(Math.Abs(Speed(far)) > met);
    Assert.Equal(-Speed(near), Speed(far), 0.01f);
    Assert.InRange(Strain(small), 0f, 0.002f);
    Assert.Equal(0f, Strain(far));
  }

  // The second walk's plant: the wheel's own 2,000 N*m, a line at x2 holding 2,020 at its port and one at x4 holding 1,950. Fails when the
  // load leaves out the lines past the gears (mutant: OpposingTorque sums the node's own), or the gear's drag is taken at the driven end's speed.
  [Fact]
  public void The_geared_plant_reads_its_whole_load_at_the_wheel_and_the_drag_at_the_gear() {
    BlockPos at = new(40, 12, 8);
    BlockPos main = at.AddCopy(0, 0, 4);
    BlockPos counter = at.AddCopy(1, 0, 0);
    BlockPos third = at.AddCopy(2, 0, 0);
    float step = 1f * LineGearMesh.Teeth(21) / LineGearMesh.Teeth(11);
    Line(main, 4, new PlantWheel());
    Line(counter, 7, new StandingLoad(2020f / step), atStart: true);
    Line(third, 7, new StandingLoad(1950f / (step * step)));
    Fit(counter.AddCopy(0, 0, 5), 11);
    Fit(main.AddCopy(0, 0, 1), 21);
    Fit(third.AddCopy(0, 0, 1), 11);
    Fit(counter.AddCopy(0, 0, 1), 21);
    BlockPos wheel = main.AddCopy(0, 0, 3);
    BlockPos gear = main.AddCopy(0, 0, 1);
    BlockPos[] cells = [main, counter, third];
    Tick(cells, 0.5f, 200);

    float load = MpRun.Read(World.Networks, NodeKey.Centre(wheel)).LoadNm;
    float speed = Speed(wheel);
    World
      .World.BlockAccessor.GetBlockEntity(gear)
      .GetBehavior<BEBehaviorLineGear>()!
      .WatchDrag();
    var tree = new TreeAttribute();
    World
      .World.BlockAccessor.GetBlockEntity(gear)
      .GetBehavior<BEBehaviorLineGear>()!
      .ToTreeAttributes(tree);
    float drag = tree.GetFloat("lineGearDragNm");

    Assert.InRange(speed, 0.05f, 2.5f);
    Assert.InRange(load, 5970f, 5970f * 1.35f);
    Assert.Equal(8000f * (1f - speed / 3f), load, load * 0.02f);
    Assert.Equal(load - 2000f, drag, load * 0.02f);
  }

  // Fails when a belt strung from a turning line to a standing flywheel slips at its whole life (mutant:
  // MpBeltWear.LifeJ divided by 100), or the belt's drag reads nothing (mutant: MpRun.DragNm answers 0).
  [Fact]
  public void A_belt_strung_to_a_standing_flywheel_brings_it_up_and_lasts() {
    BlockPos from = new(20, 12, 8);
    BlockPos to = from.AddCopy(4, 0, 0);
    Line(from, 3, new BreastWheel());
    Line(to, 3, new Flywheel());
    BlockPos[] cells = [from, to];
    Tick(cells, 0.2f, 300);
    Assert.Equal(0f, Speed(to));
    var belt = World
      .World.BlockAccessor.GetBlockEntity(from)
      .GetBehavior<BEBehaviorMpBelt>()!;
    belt.Connect(NodeKey.Centre(from), NodeKey.Centre(to), 1, 1);

    float seconds = 0f;
    while (Math.Abs(Speed(from) - Speed(to)) > 0.03f && seconds < 600f) {
      Tick(cells, 0.2f, 1);
      seconds += 0.2f;
    }

    Assert.False(belt.Broken);
    Assert.InRange(belt.Wear, 0.0001f, 0.1f);
    Assert.True(Speed(to) > 1f);
    Assert.True(MpRun.DragNm(World.Networks, from) > 0f);
  }
}
