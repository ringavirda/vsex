using System.Text;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using PipesAndPowerExpanded;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using SteelmakingExpanded.BlockStructures.BlastFurnace.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// What the twin-tub and the engine air blower do and read with steam, water or their own full
/// pressure in the pipe run they feed.
/// </summary>
public class BlowerLineTests {
  private const string Blowing = "smex:mpblower-info-blowing";
  private const string EngineBlowing = "smex:engineairblower-info-blowing";
  private const string Steam = "smex:blower-info-steam";
  private const string Water = "smex:blower-info-water";
  private const string Full = "smex:blower-info-full";

  #region Twin-tub blower

  [Fact]
  public void The_twin_tub_gives_nothing_to_a_run_that_holds_steam() {
    var (world, blower, net) = Turning();
    Hold(net, "Steam", 0.5f);

    world.FireBlockEntityTicks();

    Assert.Equal(0.5f * net.State!.MaxVolume, net.State.Volume, 3);
    Assert.Equal("Steam", net.State.MediumType);
    Assert.Equal(Steam, Line(blower));
  }

  [Fact]
  public void The_twin_tub_reads_the_water_in_its_run() {
    var (world, blower, net) = Turning();
    Hold(net, "Water", 0.5f);

    world.FireBlockEntityTicks();

    Assert.Equal(Water, Line(blower));
  }

  [Fact]
  public void The_twin_tub_reads_a_run_at_its_pressure() {
    var (world, blower, net) = Turning();
    Hold(net, "Air", SmexValues.MpBlowerMaxPressure);

    world.FireBlockEntityTicks();

    Assert.Equal(Full, Line(blower));
  }

  [Fact]
  public void The_twin_tub_blows_through_a_run_with_an_open_end() {
    var (world, blower, net) = Turning();
    Hold(net, "Air", 1f, openings: 1);

    world.FireBlockEntityTicks();

    Assert.Equal(Blowing, Line(blower));
  }

  [Fact]
  public void The_twin_tub_blows_again_once_the_steam_is_out() {
    var (world, blower, net) = Turning();
    Hold(net, "Steam", 0.5f);
    world.FireBlockEntityTicks();
    Hold(net, "", 0f);

    world.FireBlockEntityTicks();

    Assert.Equal("Air", net.State!.MediumType);
    Assert.True(net.State.Volume > 0f);
    Assert.Equal(Blowing, Line(blower));
  }

  [Fact]
  public void What_stops_the_twin_tub_reaches_the_client() {
    var (world, blower, net) = Turning();
    Hold(net, "Steam", 0.5f);
    world.FireBlockEntityTicks();
    var sent = new TreeAttribute();
    blower.ToTreeAttributes(sent);
    Hold(net, "", 0f);
    world.FireBlockEntityTicks();
    Assert.Equal(Blowing, Line(blower));

    blower.FromTreeAttributes(sent, world.World);

    Assert.Equal(Steam, Line(blower));
  }

  #endregion

  #region Engine air blower

  [Fact]
  public void The_engine_blower_gives_nothing_to_a_run_that_holds_steam() {
    var plant = Running(out _);
    Hold(plant.BlastNet!, "Steam", 0.5f);

    Work(plant);

    Assert.Equal(0.5f * plant.BlastNet!.State!.MaxVolume, plant.BlastVolume, 3);
    Assert.Equal("Steam", plant.BlastMedium);
    Assert.Equal(Steam, Line(plant.Blower));
  }

  [Fact]
  public void The_engine_blower_reads_the_water_in_its_run() {
    var plant = Running(out _);
    Hold(plant.BlastNet!, "Water", 0.5f);

    Work(plant);

    Assert.Equal(Water, Line(plant.Blower));
  }

  [Fact]
  public void The_engine_blower_reads_a_run_at_its_pressure() {
    var plant = Running(out _);
    Hold(
      plant.BlastNet!,
      "Air",
      plant.Engine.InletPressure * PpexValues.SteamEngineEfficiency
    );

    Work(plant);

    Assert.Equal(Full, Line(plant.Blower));
  }

  [Fact]
  public void What_stops_the_engine_blower_reaches_the_client() {
    var plant = Running(out Scene scene);
    Hold(plant.BlastNet!, "Steam", 0.5f);
    Work(plant);
    var sent = new TreeAttribute();
    plant.Blower.ToTreeAttributes(sent);
    Hold(plant.BlastNet!, "", 0f);
    Work(plant);
    Assert.Equal(EngineBlowing, Line(plant.Blower));

    plant.Blower.FromTreeAttributes(sent, scene.World.World);

    Assert.Equal(Steam, Line(plant.Blower));
  }

  #endregion

  private static (TestWorld, BlockEntityMpBlower, PipeNetwork) Turning() {
    var (world, blower, portCell) = BlowerPortReissueTests.Load();
    var block = (BlockMpBlower)blower.Block;
    BlockPos main = block
      .BlastOutletWorldPos(blower.Pos)
      .AddCopy(block.OutletFace);
    world.Place(
      main,
      PipeTestWorld.MakePipe(
        orientation: block.OutletFace.Axis == EnumAxis.Z ? "ns" : "we",
        id: 402
      ),
      new BlockEntityPipe()
    );
    world.Place(main.AddCopy(block.OutletFace), PpexScenes.Cap(403));
    world.Initialize(world.GetBlockEntity(main)!);
    world.AddNode(main, "pipe");

    world.FireBlockEntityTicks();
    var filler = (BlockEntityStructureFiller)world.GetBlockEntity(portCell)!;
    ReflectionHelpers.SetField(
      filler.GetBehavior<BEBehaviorMPFillerPort>()!,
      "network",
      new MechanicalNetwork { Speed = 1f }
    );
    return (world, blower, (PipeNetwork)world.NetworkAt(main)!);
  }

  private static AirBlowerPlant Running(out Scene scene) {
    scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var plant = new AirBlowerPlant(scene, new BlockPos(0, 8, 0));
    scene.Build();
    plant.RunWithSteam(7f, 4);
    Assert.True(plant.Engine.AvailablePower > 0f);
    return plant;
  }

  private static void Work(AirBlowerPlant plant) =>
    ReflectionHelpers.Invoke(plant.Blower, "OnProductionTick", 1f);

  private static void Hold(
    PipeNetwork net,
    string medium,
    float atm,
    int openings = 0
  ) {
    float capacity = net.Nodes.Count * IndustryValues.LitresPerPipe;
    net.RestoreState(
      new PipeNetworkState {
        Volume = atm * capacity,
        MaxVolume = capacity,
        MediumType = medium,
        Pressure = atm,
        OpeningsCount = openings,
      }
    );
  }

  private static string Line(BlockEntity be) {
    var dsc = new StringBuilder();
    be.GetBlockInfo(null!, dsc);
    return dsc.ToString().Trim();
  }
}
