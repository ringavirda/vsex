using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using IronIndustryExpanded.Tests;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Whole-process scenarios combining structures and networks: a boiler charging an engine's steam main, and a
/// riser over shared pipe runs.</summary>
public class SteamPlantScenarioTests {
  #region Real boiler charging an engine's steam main

  [Fact]
  public void A_fired_boiler_charges_the_main_that_an_attached_engine_reads() {
    // Boiler steam outlet and the engine's south inlet meet at one bend pipe (down to the boiler,
    // north to the engine).
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var boiler = new BoilerFixture(scene, new BlockPos(0, 8, 0));
    BlockPos attach = boiler.SteamPipeAttachPos;

    // The shared steam main: a single junction pipe with a down connector (boiler) and a south
    // connector (the run continues north from here).
    EnginePlant.Pipe(scene, attach, "dn", 50);
    // One more cell of main, bent up: the engine's inlet stands one cell above its own cell.
    BlockPos bend = attach.AddCopy(0, 0, -1);
    EnginePlant.Pipe(scene, bend, "us", 51);
    // The riser's top, level with the engine's inlet filler: down to the bend, north into that filler.
    EnginePlant.Pipe(scene, bend.UpCopy(1), "dn", 52);

    // Watt engine at the far end of the main, its inlet face on the riser's top, two cells out to
    // clear the boiler's brick shell.
    var engine = BuildEngine(scene, attach.AddCopy(0, 0, -2));

    scene.Build();
    // 1000 L water + 2100 L steam in a 1600 L vessel gives steam/(Capacity-water) = 3.5 atm, in the
    // Watt band.
    boiler.Prime(BoilerState.Heating, water: 1000f, steam: 2100f);
    scene.Step(5);

    var steamMain = scene.NetworkAt<PipeNetwork>(attach)!;
    Assert.Equal("Steam", steamMain.State!.MediumType); // boiler charged the main
    Assert.True(
      engine.InletPressure > 0f,
      "the engine should read the boiler's steam"
    );
    Assert.False(
      engine.IsRunning,
      "an engine with nothing on its beam takes no steam"
    );
  }

  /// <summary>Stands a constructed Watt engine at <paramref name="enginePos"/>; the steam inlet is left open for an
  /// external main.</summary>
  private static BlockEntityEngineWatt BuildEngine(
    Scene scene,
    BlockPos enginePos
  ) {
    var engineBlock = TestBlocks.Configure(
      new BlockEngineWatt { Attributes = ShippedAttributes.EngineWatt },
      "iiex:enginewatt-n",
      60,
      ("side", "north")
    );
    var engine = new BlockEntityEngineWatt {
      Pos = enginePos.Copy(),
      Block = engineBlock,
    };
    scene.Machine(enginePos, engineBlock, engine);
    RccFake.Complete(engine);

    // The steam inlet's own footprint filler, one cell above the engine - the cell the risen main
    // couples against, not the engine's own.
    scene.World.Place(
      engineBlock.SteamInletPos(enginePos),
      scene.World.Filler,
      new BlockEntityStructureFiller {
        Principal = enginePos.Copy(),
        PortFace = engineBlock.SteamInletFace.Code[..1],
        PortNetworkType = "pipe",
      }
    );
    return engine;
  }

  #endregion

  #region Multi-layer manifold (exercises SceneDiagram.Stack)

  [Fact]
  public void A_three_layer_riser_with_a_top_arm_is_one_network() {
    // An L-shaped run: a two-cell vertical riser (Y) whose top elbow turns east into a horizontal arm (X).
    // Legend: I up-down pipe, L down+east elbow, = west-east pipe, # cap.
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var ud = PipeTestWorld.MakePipe(orientation: "ud", id: 70);
    var we = PipeTestWorld.MakePipe(orientation: "we", id: 71);
    var elbow = PipeTestWorld.MakePipe(orientation: "de", id: 72); // down + east connectors
    var cap = IiexScenes.Cap(73);
    BlockEntityPipe Be(BlockPos p, BlockPipe b) =>
      new() { Pos = p.Copy(), Block = b };

    new SceneDiagram()
      .On('I', p => scene.Node(p, ud, Be(p, ud), "pipe"))
      .On('=', p => scene.Node(p, we, Be(p, we), "pipe"))
      .On('L', p => scene.Node(p, elbow, Be(p, elbow), "pipe"))
      .On('#', p => scene.Block(p, cap))
      .Stack(
        baseY: 0,
        "I", // y=0: riser foot (charge point)
        "I", // y=1: riser
        "L==#" // y=2: elbow turning east into a capped horizontal arm
      );
    scene.Build();

    var foot = new BlockPos(0, 0, 0);
    var armEnd = new BlockPos(2, 2, 0);
    // The riser + elbow + arm resolve to a single network spanning X and Y.
    Assert.Same(
      scene.NetworkAt<PipeNetwork>(foot),
      scene.NetworkAt<PipeNetwork>(armEnd)
    );

    scene
      .NetworkAt<PipeNetwork>(foot)!
      .TryProduceGas(
        150f,
        150f,
        "Steam",
        scene.World.Accessor,
        maxOutputPressure: 10f
      );
    scene.Step();

    Assert.True(
      scene.EntityAt<BlockEntityPipe>(armEnd)!.Pressure > 0f,
      "steam at the riser foot should reach the far end of the top arm"
    );
  }

  #endregion
}
