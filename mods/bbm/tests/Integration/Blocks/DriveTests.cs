using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The built blower turned by a shaft, blowing into a cast main: the air it gives and the torque it asks.</summary>
public class DriveTests : LoadedTest {
  internal enum Main {
    None,
    DeadEnd,
    Leaking,
  }

  private const float PortRadS = 21.4f * GameMath.TWOPI / 60f;

  // Torque at 6.9 kPa, and at 3 kPa.
  private const float CeilingNm = 1375.6f;
  private const float ThreeKPaNm = 598.1f;

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_turned_blower_gives_the_main_the_air_of_its_speed(string side) {
    var rig = new Rig(World, side);
    rig.Turn();

    float speed = rig.Speed;
    Assert.Equal(PortRadS, speed, 0.01f);
    // 279 L/s at 21.4 rpm.
    Assert.Equal(279.2, rig.Blown(), 1.0);
    Assert.True(rig.Pipes.State!.Volume > 0f);
    Assert.Equal("Air", rig.Pipes.State.MediumType);
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_bare_outlet_shows_the_air_leaving_its_face(string side) {
    var rig = new Rig(World, side, Main.None);
    rig.Turn();
    World.World.ClearReceivedCalls();

    rig.BlowerTick();

    BlockFacing face = rig.AirFace;
    var wisp = Assert.Single(Wisps());
    Assert.Equal(rig.Pos.UpCopy(4), rig.AirCell);
    Assert.Equal(
      rig.AirCell.ToVec3d()
        .Add(0.5, 0.5, 0.5)
        .Add(face.Normalf.ToVec3d() * 0.5),
      wisp.MinPos.AddCopy(0.1, 0.1, 0.1)
    );
    Assert.True(
      wisp.MinVelocity.X * face.Normalf.X + wisp.MinVelocity.Z * face.Normalf.Z
        > 1f
    );
    Assert.Single(
      World.World.ReceivedCalls(),
      c => c.GetMethodInfo().Name == "PlaySoundAt"
    );
  }

  [Fact]
  public void A_joined_outlet_shows_no_air() {
    var rig = new Rig(World);
    rig.Turn();
    World.World.ClearReceivedCalls();

    rig.BlowerTick();

    Assert.Empty(Wisps());
  }

  [Fact]
  public void A_bare_outlet_shows_no_air_while_the_shaft_stands() {
    var rig = new Rig(World, main: Main.None, driven: false);
    rig.Turn();
    World.World.ClearReceivedCalls();

    rig.BlowerTick();

    Assert.Empty(Wisps());
  }

  private IEnumerable<SimpleParticleProperties> Wisps() =>
    World
      .World.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "SpawnParticles")
      .Select(c => (SimpleParticleProperties)c.GetArguments()[0]!);

  [Fact]
  public void Its_load_is_the_torque_of_the_mains_gauge() {
    var rig = new Rig(World);
    rig.Turn();

    BlastMain.RecordSettle(rig.Pipes, 3f, rig.World.World.ElapsedMilliseconds);
    rig.BlowerTick();

    Assert.Equal(ThreeKPaNm, rig.LoadNm, 0.1f);
  }

  [Fact]
  public void A_dead_headed_main_stops_the_air_at_the_ceiling_and_keeps_the_load() {
    var rig = new Rig(World);
    rig.Turn();
    for (int i = 0; i < 5; i++)
      rig.BlowerTick();
    float volume = rig.Pipes.State!.Volume;

    rig.BlowerTick();

    Assert.Equal(volume, rig.Pipes.State.Volume, 0.01f);
    Assert.Equal(
      6.9f,
      BlastOperatingPoint.GaugeKPa(rig.Pipes.State.Pressure),
      0.01f
    );
    Assert.Equal(CeilingNm, rig.LoadNm, 0.1f);
  }

  [Theory]
  [InlineData(nameof(Main.Leaking))]
  [InlineData(nameof(Main.None))]
  public void A_main_that_holds_nothing_loads_nothing(string main) {
    var rig = new Rig(World, main: Enum.Parse<Main>(main));
    rig.Turn();

    rig.BlowerTick();

    Assert.Equal(0f, rig.LoadNm, 1f);
  }

  [Fact]
  public void An_open_connector_loads_nothing_whatever_gauge_was_left() {
    var rig = new Rig(World, main: Main.None);
    rig.Turn();

    BlastMain.RecordSettle(rig.Pipes, 3f, rig.World.World.ElapsedMilliseconds);
    rig.BlowerTick();

    Assert.Equal(0f, rig.LoadNm);
  }

  [Fact]
  public void A_main_taken_away_takes_the_load_with_it() {
    var rig = new Rig(World);
    rig.Turn();
    for (int i = 0; i < 5; i++)
      rig.BlowerTick();

    rig.World.Networks.RemoveNode(rig.World.Accessor, rig.AirCell);
    rig.BlowerTick();

    Assert.Equal(0f, rig.LoadNm);
  }

  [Fact]
  public void A_shaft_at_rest_blows_nothing() {
    var rig = new Rig(World, driven: false);
    rig.Turn();

    Assert.Equal(0.0, rig.Blown());
  }

  [Fact]
  public void An_unfinished_blower_on_a_turning_shaft_blows_nothing() {
    var rig = new Rig(World, stages: BuildingTests.Stages.Length - 1);
    rig.Turn();

    Assert.Equal(PortRadS, rig.Speed, 0.01f);
    Assert.Equal(0.0, rig.Blown());
    Assert.Equal(0f, rig.LoadNm);
  }

  [Fact]
  public void The_shaft_port_couples_from_the_driveshaft_stage() {
    // Stages paid after the placed bed: walls, soles, bearings.
    var rig = new Rig(World, stages: 3);
    rig.Turn();
    Assert.Equal(0f, rig.Speed);

    BuildingTests.Pay(rig.World, rig.Player, rig.Pos, BuildingTests.Stages[3]);
    rig.Turn();

    Assert.Equal(PortRadS, rig.Speed, 0.01f);
  }

  [Fact]
  public void A_reloaded_blower_joins_its_shaft_again() {
    var rig = new Rig(World);
    var accessor = rig.World.Accessor;
    var saved = new TreeAttribute();
    rig.World.GetBlockEntity(rig.Pos)!.ToTreeAttributes(saved);
    string entityClass = rig.World.GetBlock(rig.Pos).EntityClass;

    // The port's cell walks the graph while its machine is away, as in a chunk load.
    rig.World.Unload(rig.Pos);
    rig.World.Networks.RebuildFromRoot(accessor, rig.ShaftCell, "mpshaft");
    accessor.SpawnBlockEntity(entityClass, rig.Pos);
    rig.Turn();
    Assert.Equal(0f, rig.Speed);

    rig.World.Reload(rig.Pos, tree => tree.MergeTree(saved));
    rig.Turn();

    Assert.Equal(PortRadS, rig.Speed, 0.01f);
  }

  // Fails when the share is taken over another speed than 30 turns a minute.
  [Theory]
  [InlineData(PortRadS, 71)]
  [InlineData(4f, 127)]
  public void Every_box_of_a_turned_blower_shows_the_air_it_delivers(
    float radS,
    int share
  ) {
    var rig = new Rig(World, radS: radS);
    rig.Turn();
    double blown = rig.Blown();

    BlockPos[] cells = rig.Cells();
    Assert.True(cells.Length > 1);
    Assert.All(
      cells,
      cell => {
        foreach (
          int box in Enumerable.Range(
            0,
            World.GetBlock(cell).GetSelectionBoxes(World.Accessor, cell)?.Length
              ?? 0
          )
        ) {
          object[] line = Assert.Single(rig.Lines(cell, box, BlowingKey));
          Assert.Equal(blown, Litres(line), 0.1);
          Assert.Equal(share, (int)line[1]);
        }
      }
    );
  }

  // Fails when the speed is not synced (mutant: its Persist attribute taken away).
  [Fact]
  public void A_client_reads_the_speed_the_server_blew_at() {
    var rig = new Rig(World);
    ClientTwin twin = ClientTwin.Stand(World, World.GetBlockEntity(rig.Pos)!)[
      0
    ];
    rig.Turn();
    twin.Sync();
    TestLang.Service.ClearReceivedCalls();

    twin.Twin.GetBlockInfo(rig.Player.Player, new StringBuilder());

    Assert.Equal(279.2, Litres(Assert.Single(Rig.Asked(BlowingKey))), 1.0);
  }

  // Fails when a standing shaft shows no line, or a blowing one.
  [Fact]
  public void A_blower_with_a_standing_shaft_reads_idle() {
    var rig = new Rig(World, driven: false);
    rig.Turn();

    Assert.Single(rig.Lines(rig.Pos, 0, IdleKey));
    Assert.Empty(rig.Lines(rig.Pos, 0, BlowingKey));
  }

  // Fails when the built guard is dropped.
  [Fact]
  public void An_unfinished_blower_shows_neither_line() {
    var rig = new Rig(World, stages: BuildingTests.Stages.Length - 1);
    rig.Turn();

    Assert.Empty(rig.Lines(rig.Pos, 0, IdleKey));
    Assert.Empty(rig.Lines(rig.Pos, 0, BlowingKey));
  }

  private const string BlowingKey = "iiex:blower-info-blowing";
  private const string IdleKey = "iiex:blower-info-idle";

  private static double Litres(object[] line) =>
    double.Parse(((string)line[0]).Split(' ')[0], CultureInfo.InvariantCulture);

  internal sealed class Rig {
    public TestWorld World { get; }
    public TestPlayer Player { get; }
    public BlockPos Pos { get; } = new(100, 10, 100);
    public BlockPos ShaftCell { get; }
    public BlockPos AirCell { get; }
    public BlockFacing AirFace { get; }
    public BlockPos? PipePos { get; }

    public Rig(
      TestWorld world,
      string side = "n",
      Main main = Main.DeadEnd,
      bool driven = true,
      int? stages = null,
      BlockFacing? pipeAt = null,
      float radS = PortRadS
    ) {
      World = world;
      Player = World.Player();
      Player.Entity.LocalEyePos.Returns(new Vec3d());
      Stand(BlockFacing.FromFirstLetter(side));
      Place($"bbm:blower-fire-{side}", Pos);
      Assert.Equal(
        $"bbm:blower-fire-{side}",
        World.GetBlock(Pos).Code.ToString()
      );

      (ShaftCell, BlockFacing shaftFace) = PortCell(port: true);
      (AirCell, BlockFacing airFace) = PortCell(port: false);
      AirFace = airFace;

      airFace = pipeAt ?? airFace;
      BlockPos shaft = ShaftCell.AddCopy(shaftFace);
      Place(
        $"iiex:mpenergy-shaft-main-{(shaftFace.Axis == EnumAxis.X ? "we" : "ns")}",
        shaft,
        shaftFace
      );
      if (driven) {
        BlockEntity driver = World.GetBlockEntity(shaft)!;
        driver.Behaviors.Add(
          new MpTestSource(driver) { StallNm = 1e9f, FreeRadS = radS }
        );
      }

      if (main != Main.None) {
        BlockPos pipe = AirCell.AddCopy(airFace);
        PipePos = pipe;
        Place(
          $"iiex:pipe-cast-straight-{(airFace.Axis == EnumAxis.X ? "we" : "ns")}",
          pipe,
          airFace
        );
        if (main == Main.DeadEnd)
          Place("game:rock-granite", pipe.AddCopy(airFace));
      }

      foreach (
        var stage in BuildingTests.Stages[
          ..(stages ?? BuildingTests.Stages.Length)
        ]
      )
        BuildingTests.Pay(World, Player, Pos, stage);
    }

    public PipeNetwork Pipes => (PipeNetwork)World.NetworkAt(AirCell)!;

    public float Speed =>
      MathF.Abs(
        MpRun.Read(World.Networks, NodeKey.Centre(ShaftCell)).SpeedRadS
      );

    public float LoadNm =>
      ((IMpEnergyConsumer)World.GetBlockEntity(Pos)!).LoadTorque(Speed);

    // Ten seconds of the networks and the machine's tick.
    public void Turn() {
      for (int i = 0; i < 10; i++) {
        World.Tick();
        BlowerTick();
      }
    }

    // The machine's own cell and every filler of it.
    public BlockPos[] Cells() {
      var cells = new List<BlockPos> { Pos };
      for (int x = -6; x <= 6; x++)
        for (int y = 0; y <= 6; y++)
          for (int z = -6; z <= 6; z++) {
            BlockPos cell = Pos.AddCopy(x, y, z);
            if (
              World.GetBlockEntity(cell)
                is BlockEntityStructureFiller { Principal: { } principal }
              && principal.Equals(Pos)
            )
              cells.Add(cell);
          }
      return [.. cells];
    }

    // The arguments of each line of the key in the placed info of the box looked at.
    public object[][] Lines(BlockPos cell, int box, string key) {
      Player.Player.CurrentBlockSelection.Returns(
        new BlockSelection { Position = cell.Copy(), SelectionBoxIndex = box }
      );
      TestLang.Service.ClearReceivedCalls();
      World.GetBlock(cell).GetPlacedBlockInfo(World.World, cell, Player.Player);
      return Asked(key);
    }

    public static object[][] Asked(string key) =>
      [
        .. TestLang
          .Service.ReceivedCalls()
          .Where(c => c.GetMethodInfo().Name == "Get")
          .Select(c => c.GetArguments())
          .Where(a => (string?)a[0] == key)
          .Select(a => (object[])a[1]!),
      ];

    public void BlowerTick() => World.FireBlockEntityTicks(1f);

    // Litres offered to the main over one second.
    public double Blown() {
      double before = Pipes.OfferedTotalLitres;
      BlowerTick();
      return Pipes.OfferedTotalLitres - before;
    }

    // A normal breast wheel built and fully open on one stream of rapid water, its port against the shaft's free end.
    public BlockEntityBreastWheel Wheel() {
      BlockPos port = ShaftCell.AddCopy(BlockFacing.EAST, 2);
      var block = (BlockBreastWheel)
        World.World.GetBlock(
          new AssetLocation("iiex:mpenergy-breastwheel-normal-cream-w")
        )!;
      BlockPos origin = port.SubCopy(block.PortCell(new BlockPos(0, 0, 0)));
      Stand(BlockFacing.WEST);
      Place(block.Code.ToString(), origin);
      var wheel = (BlockEntityBreastWheel)World.GetBlockEntity(origin)!;
      // The intake cell of the north wheel, turned with the block.
      Vec3i intake = ExOrientation.RotateOffset(
        new Vec3i(4, 3, 0),
        ExOrientation.AngleFromSide("w")
      );
      World.Accessor.SetBlock(
        World.World.GetBlock(new AssetLocation("game:rapidwater-still-7"))!.Id,
        origin.AddCopy(intake.X, intake.Y, intake.Z)
      );
      RccFake.Complete(wheel);
      wheel.MarkDirty(true);
      wheel.TurnSluice(BlockEntityBreastWheel.SluiceNotches);
      return wheel;
    }

    // A placed machine takes its side from where the player stands.
    private void Stand(BlockFacing side) =>
      Player.Entity.Pos.SetPos(
        Pos.ToVec3d().Add(0.5, 0, 0.5).Add(side.Normalf.ToVec3d() * -10)
      );

    // The face is that of the block aimed at, which lies behind it from pos.
    private void Place(string code, BlockPos pos, BlockFacing? face = null) {
      var location = new AssetLocation(code);
      Block? block = World.World.GetBlock(location);
      Assert.True(block != null, code);
      // Survival refuses a hand-assembled part outside its tool; creative places it through the same
      // cell checks.
      EnumGameMode mode = Player.GameMode;
      Player.GameMode = EnumGameMode.Creative;
      string failure = "";
      Assert.True(
        block.TryPlaceBlock(
          World.World,
          Player.Player,
          new ItemStack(block),
          new BlockSelection {
            Position = pos.Copy(),
            Face = face ?? BlockFacing.UP,
            HitPosition = new Vec3d(0.5, 1, 0.5),
          },
          ref failure
        ),
        $"{code} at {pos}: {failure}"
      );
      Player.GameMode = mode;
      Assert.Equal(code, World.GetBlock(pos).Code.ToString());
    }

    private (BlockPos, BlockFacing) PortCell(bool port) {
      for (int x = -6; x <= 6; x++)
        for (int y = 0; y <= 6; y++)
          for (int z = -6; z <= 6; z++) {
            BlockPos cell = Pos.AddCopy(x, y, z);
            if (
              World.GetBlockEntity(cell)?.GetBehavior<BEBehaviorNetworkMember>()
                is not { } member
              || World.GetBlock(cell) is not BlockStructureFiller
              || member is BEBehaviorMpDrivePort != port
            )
              continue;
            return (
              cell,
              Array.Find(
                BlockFacing.ALLFACES,
                f => member.HasConnectorAt(World.Accessor, cell, f)
              )!
            );
          }
      throw new Xunit.Sdk.XunitException("The blower hosts no such port.");
    }
  }
}
