using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using PipesAndPowerExpanded.BlockStructures.Engine.BlockEntities;
using PipesAndPowerExpanded.BlockStructures.Engine.Blocks;
using SteelmakingExpanded.BlockStructures.Engine.BlockEntities;
using SteelmakingExpanded.BlockStructures.Engine.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// Models the hot-blast supply's air half: a Cornish engine driving the smex air-blower sub-machine.
/// With steam in the engine's band the blower pressurises Air on its left network; once that air
/// crosses the blast threshold (<see cref="SmexValues.BlastPressureThreshold"/>) it counts as Blast -
/// the boiler→engine→blower→blast chain that feeds the cowper stoves, blast-furnace tuyeres and the
/// Bessemer converter. The air blower lives in smex but bolts onto a ppex engine like any sub-machine.
/// </summary>
internal sealed class AirBlowerPlant {
  public readonly BlockEntityEngineCornish Engine;
  public readonly BlockEntityEngineAirBlower Blower;

  private readonly Scene _scene;
  private readonly BlockPos _inlet;
  private readonly BlockPos _blast;

  public AirBlowerPlant(Scene scene, BlockPos pos) {
    _scene = scene;

    var engineBlock = TestBlocks.Configure(
      new BlockEngineCornish(),
      "ppex:enginecornish-north",
      45,
      ("side", "north")
    );
    SaveFixtures.ShippedFastForward(
      engineBlock,
      "ppex/assets/ppex/blocktypes/engine/cornish.json"
    );
    Engine = new BlockEntityEngineCornish {
      Pos = pos.Copy(),
      Block = engineBlock,
    };
    scene.Machine(pos, engineBlock, Engine);
    RccFake.Complete(Engine);

    // The Cornish band is high (≥6 atm) - feed the inlet through steel (iron bursts at 5).
    BlockFacing inletFace = engineBlock.SteamInletFace;
    _inlet = pos.AddCopy(inletFace);
    EnginePlant.Pipe(
      scene,
      _inlet,
      EnginePlant.Axis(inletFace),
      46,
      material: "steel"
    );
    scene.Block(_inlet.AddCopy(inletFace), PpexScenes.Cap(47));

    BlockPos subPos = engineBlock.SubmachinePos(pos);
    var blowerBlock = TestBlocks.Configure(
      new BlockEngineAirBlower(),
      "smex:engineairblower-east",
      48,
      ("side", "east")
    );
    SaveFixtures.ShippedFastForward(
      blowerBlock,
      "smex/assets/smex/blocktypes/engine/airblower.json"
    );
    Blower = new BlockEntityEngineAirBlower {
      Pos = subPos.Copy(),
      Block = blowerBlock,
    };
    scene.Machine(subPos, blowerBlock, Blower);

    // Blast line: a sealed steel pipe on the blower's left face, oriented along that axis, so the
    // pressurised air it pushes is held instead of leaking.
    BlockFacing leftFace = ExOrientation.RotateFacing(
      BlockFacing.WEST,
      ExOrientation.AngleFromSide("east")
    );
    _blast = subPos.AddCopy(leftFace);
    EnginePlant.Pipe(
      scene,
      _blast,
      EnginePlant.Axis(leftFace),
      49,
      material: "steel"
    );
    scene.Block(_blast.AddCopy(leftFace), PpexScenes.Cap(50));
  }

  public AirBlowerPlant Steam(float atm) {
    _scene
      .NetworkAt<PipeNetwork>(_inlet)!
      .TryProduceGas(
        atm * 30f,
        150f,
        "Steam",
        _scene.World.Accessor,
        maxOutputPressure: atm
      );
    return this;
  }

  /// <summary>Holds the inlet at <paramref name="atm"/> for <paramref name="seconds"/> ticks (boiler stand-in).</summary>
  public AirBlowerPlant RunWithSteam(float atm, int seconds) {
    for (int i = 0; i < seconds; i++) {
      Steam(atm);
      _scene.Step(1);
    }
    return this;
  }

  public PipeNetwork? BlastNet => _scene.NetworkAt<PipeNetwork>(_blast);
  public string BlastMedium => BlastNet?.State?.MediumType ?? "";
  public float BlastPressure => BlastNet?.State?.Pressure ?? 0f;
  public float BlastVolume => BlastNet?.State?.Volume ?? 0f;
}
