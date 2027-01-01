using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>What a blast leaves of the machines and pipes of ppex, asked of the loaded blocks.</summary>
public class BlownUpMachineTests {
  private static readonly BlockPos At = new(500, 20, 500);

  private static void Explode(TestWorld world, BlockPos pos) {
    world
      .GetBlock(pos)
      .OnBlockExploded(
        world.World,
        pos.Copy(),
        pos.AddCopy(3, 0, 0),
        EnumBlastType.RockBlast,
        null
      );
    world.World.BulkBlockAccessor.Commit();
  }

  private static List<BlockPos> Fillers(TestWorld world) {
    var cells = new List<BlockPos>();
    for (int x = -8; x <= 8; x++)
      for (int y = -8; y <= 8; y++)
        for (int z = -8; z <= 8; z++)
          if (
            world.GetBlock(At.AddCopy(x, y, z)) is BlockStructureFiller filler
            && filler.Id != 0
          )
            cells.Add(At.AddCopy(x, y, z));
    return cells;
  }

  // Fails for a machine whose block leaves the fillers out of OnBlockExploded: its unseen solid cells stay.
  [Theory]
  [InlineData("ppex:boilercornish-")]
  [InlineData("ppex:boilerlancashire-")]
  [InlineData("ppex:enginewatt-")]
  [InlineData("ppex:enginecornish-")]
  [InlineData("ppex:mpfluidpump-")]
  [InlineData("ppex:manualfluidpump-")]
  public void A_blown_up_machine_takes_its_unseen_cells_with_it(string machine) {
    Block[] sides =
    [
      .. LoadedLine.Blocks.Where(b =>
        b.Code.ToString().StartsWith(machine, StringComparison.Ordinal)
      ),
    ];
    Assert.NotEmpty(sides);
    foreach (Block block in sides) {
      var world = new TestWorld();
      BlockPos other = At.AddCopy(0, 7, 0);
      world.PlaceFiller(other);
      world.Place(At, block);
      block.OnBlockPlaced(world.World, At, null);
      List<BlockPos> own = [.. Fillers(world).Where(c => !c.Equals(other))];
      Assert.True(own.Count > 0, block.Code + " raised no fillers");
      foreach (BlockPos cell in own)
        world.PlaceFiller(cell, principal: At);

      Explode(world, At);

      Assert.Equal(0, world.GetBlock(At).Id);
      Assert.Equal(other, Assert.Single(Fillers(world)));
    }
  }

  // Fails when a blown-up pipe stays a node of its run, or gives nothing back.
  [Fact]
  public void A_blown_up_pipe_leaves_the_run_and_drops() {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    Block pipe = OrientedPartsScene.Loaded("ppex:pipe-straight-ns-iron");
    BlockPos[] run = [At.NorthCopy(), At, At.SouthCopy()];
    foreach (BlockPos pos in run) {
      var be = new BlockEntityPipe();
      world.Place(pos, pipe, be);
      world.Initialize(be);
    }
    Assert.Same(world.NetworkAt(run[0]), world.NetworkAt(run[2]));
    world.World.Rand.Returns(new Lucky());

    Explode(world, At);

    Assert.Equal(0, world.GetBlock(At).Id);
    Assert.Null(world.NetworkAt(At));
    Assert.NotNull(world.NetworkAt(run[0]));
    Assert.NotSame(world.NetworkAt(run[0]), world.NetworkAt(run[2]));
    Assert.Equal(
      "ppex:pipe-straight-ns-iron",
      Assert.Single(world.Drops).Collectible.Code.ToString()
    );
  }

  /// <summary>Passes every draw, so what a blast may drop it does drop.</summary>
  private sealed class Lucky : Random {
    public override double NextDouble() => 0.0;
  }
}
