using System.Linq;
using ExpandedLib.FastForwarding;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>The iiex plants are fast-forward groups: the machines that share a pipe or a molten run replay and freeze together.</summary>
public class PlantGroupTests {
  #region Fixtures

  internal sealed class SteamPlant {
    public readonly Scene Scene = new Scene().Network(
      "pipe",
      s => new PipeNetwork(s)
    );
    public readonly BoilerFixture Boiler;
    public readonly BlockEntityEngineWatt Main;
    public readonly BlockEntityEngineWatt Second;

    public SteamPlant() {
      Boiler = new BoilerFixture(Scene, new BlockPos(0, 8, 34));
      BlockPos attach = Boiler.SteamPipeAttachPos;
      EnginePlant.Pipe(Scene, attach, "dn", 50);
      BlockPos bend = attach.AddCopy(0, 0, -1);
      EnginePlant.Pipe(Scene, bend, "us", 51);
      BlockPos riser = bend.UpCopy();
      EnginePlant.Pipe(Scene, riser, "dne", 52);
      for (int x = 1; x < 3; x++)
        EnginePlant.Pipe(
          Scene,
          riser.AddCopy(x, 0, 0),
          x < 2 ? "we" : "wn",
          52 + x
        );

      Main = Engine(attach.AddCopy(0, 0, -2), 60);
      Second = Engine(attach.AddCopy(2, 0, -2), 70);

      Scene.Build();
      Boiler.Prime(BoilerState.Heating, water: 1000f, steam: 2100f);
    }

    private BlockEntityEngineWatt Engine(BlockPos pos, int id) {
      var block = TestBlocks.Configure(
        new BlockEngineWatt { Attributes = ShippedAttributes.EngineWatt },
        "iiex:enginewatt-n",
        id,
        ("side", "north")
      );
      var engine = new BlockEntityEngineWatt {
        Pos = pos.Copy(),
        Block = block,
      };
      Scene.Machine(pos, block, engine);
      RccFake.Complete(engine);
      Scene.World.Place(
        block.SteamInletPos(pos),
        Scene.World.Filler,
        new BlockEntityStructureFiller {
          Principal = pos.Copy(),
          PortFace = block.SteamInletFace.Code[..1],
          PortNetworkType = "pipe",
        }
      );

      return engine;
    }
  }

  #endregion

  // Fails when an engine stops recording the main it shares with the boiler, so the pipe splits the plant in two.
  [Fact]
  public void The_steam_plant_is_one_group() {
    var plant = new SteamPlant();

    plant.Scene.Step(5);

    var group = plant.Scene.World.FastForwardGroupOf(plant.Boiler.Be.Pos);
    Assert.Contains(plant.Main.Pos, group);
    Assert.Contains(plant.Second.Pos, group);
  }

  // Fails when the tunnel door's tick is a plain listener, so it joins no group and drips through a replay on its own.
  [Fact]
  public void The_blast_plant_is_one_group() {
    var plant = new BlastPlant();

    plant.Run(5);

    var group = plant.Furnace.World.FastForwardGroupOf(plant.Furnace.Core.Pos);
    Assert.Contains(plant.Furnace.Hopper.Pos, group);
    Assert.Contains(plant.Blower.Pos, group);
    Assert.Contains(plant.Furnace.IronCanal.Pos, group);
    Assert.Contains(plant.Tap.Pos, group);
  }
}
