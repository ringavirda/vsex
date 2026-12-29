using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>A cupola on its north tuyere's pipe run, blown by a twin tub blower that a vanilla water wheel turns.</summary>
internal sealed class CupolaPlant {
  public readonly CupolaRig Rig;
  public readonly BlockEntityTwinTubMPBlower Blower;

  public CupolaPlant(int charge = 0) {
    Rig = new CupolaRig(charge, topStood: true);
    TestWorld world = Rig.World;

    var pipe = PipeTestWorld.MakePipe(orientation: "ns", id: 130);
    BlockPos run = Rig.Structure.Cell(0, 2, -2);
    world.Place(
      run,
      pipe,
      new BlockEntityPipe { Pos = run.Copy(), Block = pipe }
    );
    world.AddNode(run, "pipe");

    var blowerBlock = TestBlocks.Configure(
      new BlockTwinTubMPBlower(),
      "iiex:furnace-twintubblower-s",
      131,
      ("type", "twintubblower"),
      ("orientation", "s")
    );
    blowerBlock.SetNetworkTypeForTest("twintubblower");
    blowerBlock.ApplyOrientationForTest("s");
    Blower = new BlockEntityTwinTubMPBlower();
    BlockPos blastCell = run.NorthCopy();
    BlockPos blowerPos = blastCell.AddCopy(0, -1, -2);
    world.Place(blowerPos, blowerBlock, Blower);
    world.AddNode(blowerPos, "pipe");
    var member = new BlockEntityPipe { Pos = blastCell.Copy(), Block = pipe };
    world.Place(blastCell, pipe, member);
    world.AddNode(blastCell, "pipe");
    world.Place(
      blastCell.NorthCopy(),
      TestBlocks.Configure(new Block(), "game:rock-granite", 134)
    );
    BlastPlant.StandWheel(world, blowerPos.UpCopy());
    world.Initialize(Blower);
    RccFake.Complete(Blower);
  }
}
