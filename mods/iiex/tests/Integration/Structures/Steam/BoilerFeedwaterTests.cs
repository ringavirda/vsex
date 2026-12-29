using ExpandedLib.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = IronIndustryExpanded.Structures.Steam.Boilers.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Feedwater enters the Cornish boiler through its west port cell and nowhere else.</summary>
public class BoilerFeedwaterTests {
  /// <summary>A north-facing boiler with an empty vessel, and one capped pipe cell holding 100 L of
  /// water across the face <paramref name="feed"/> names from the cell it names.</summary>
  private static (BoilerFixture Boiler, Scene Scene) FedAcross(
    System.Func<BoilerFixture, (BlockPos Cell, BlockFacing Face)> feed
  ) {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var boiler = new BoilerFixture(scene, new BlockPos(0, 8, 0));
    var (cell, face) = feed(boiler);

    BlockPos pipe = cell.AddCopy(face);
    EnginePlant.Pipe(scene, pipe, EnginePlant.Axis(face), 60);
    scene.Block(pipe.AddCopy(face), IiexScenes.Cap(61));
    scene.Build();
    scene
      .NetworkAt<PipeNetwork>(pipe)!
      .TryProduceLiquid(100f, 20f, 1f, scene.World.Accessor);

    boiler.Prime(BoilerState.Idle, water: 0f, steam: 0f);
    return (boiler, scene);
  }

  // Fails if the tick reads the feed across the principal's face instead of the port cell's.
  [Fact]
  public void Water_piped_to_the_west_port_fills_the_boiler() {
    var (boiler, scene) = FedAcross(b =>
      (b.Block.FeedwaterWorldPos(b.Be.Pos), b.Block.FeedwaterWorldFace)
    );

    scene.Step(3);

    Assert.True(
      boiler.WaterVolume > 0f,
      "water in the pipe at the west port never reached the vessel"
    );
  }

  // Fails if the principal still feeds on its old front face.
  [Fact]
  public void A_pipe_at_the_old_front_face_does_not_feed() {
    var (boiler, scene) = FedAcross(b =>
      (
        b.Be.Pos,
        ExOrientation.RotateFacing(BlockFacing.SOUTH, b.Block.StructureAngle)
      )
    );

    scene.Step(3);

    Assert.Equal(0f, boiler.WaterVolume);
  }
}
