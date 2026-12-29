using System.Collections.Generic;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Cells a standing part takes and gives back.</summary>
public class StructureClaimTests {
  private sealed class Part : BlockFilledMegastructure {
    public override int StructureAngle => 0;
  }

  private sealed class Holder : BlockEntity, IClaimedCells {
    public readonly List<FillerCell> Held = [];
    public IReadOnlyList<FillerCell> ClaimedCells => Held;
  }

  private static readonly BlockPos At = new(8, 4, 8);

  private static (TestWorld World, Part Block, Holder Entity) Standing() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.Register(world.Filler);
    world.RegisterBlockEntityFactory(
      "test.Filler",
      () => new BlockEntityStructureFiller()
    );
    world.Filler.EntityClass = "test.Filler";
    Part block = TestBlocks.Configure(new Part(), "test:part", 91);
    var entity = new Holder();
    world.Place(At, block, entity);
    return (world, block, entity);
  }

  private static List<FillerCell> Three() =>
    [
      new(At.UpCopy(1), false, null),
      new(At.UpCopy(2), false, null),
      new(At.UpCopy(3), false, null),
    ];

  private static bool Linked(TestWorld world, BlockPos cell) =>
    world.Accessor.GetBlockEntity(cell) is BlockEntityStructureFiller be
    && At.Equals(be.Principal);

  // Fails when the cells are laid one by one (mutant: Claim lays each cell that is not refused).
  [Fact]
  public void One_taken_cell_of_three_refuses_all_and_lays_none() {
    var (world, _, _) = Standing();
    world.Place(
      At.UpCopy(2),
      TestBlocks.Configure(new Block(), "test:rock", 92)
    );

    var refusing = FootprintClaims.Claim(world.World, At, Three());

    Assert.Equal([At.UpCopy(2)], refusing);
    Assert.False(Linked(world, At.UpCopy(1)));
    Assert.False(Linked(world, At.UpCopy(3)));
  }

  // Fails when an unloaded cell is read as the air the accessor answers (mutant: the chunk check dropped).
  [Fact]
  public void An_unloaded_cell_refuses() {
    var (world, block, _) = Standing();
    BlockPos far = At.AddCopy(64, 0, 0);
    world.UnloadChunkAt(far);

    var refusing = FootprintClaims.Refusing(
      world.World,
      block,
      At,
      [new FillerCell(far, false, null)]
    );

    Assert.Equal([far], refusing);
  }

  // Fails when a cell with an entity in it is taken (mutant: the EntityInTheWay check dropped).
  [Fact]
  public void A_cell_with_an_entity_in_it_refuses() {
    var (world, block, _) = Standing();
    world.Filler.CollisionBoxes = [Cuboidf.Default()];
    world
      .World.GetIntersectingEntities(
        Arg.Is<BlockPos>(p => p.Equals(At.UpCopy(2))),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns([Substitute.For<Entity>()]);

    var refusing = FootprintClaims.Refusing(world.World, block, At, Three());

    Assert.Equal([At.UpCopy(2)], refusing);
  }

  // Fails when a held cell refuses its own part (mutant: Holds dropped from Refusing), or is laid anew
  // (mutant: Holds dropped from Claim).
  [Fact]
  public void A_held_cell_refuses_nothing_and_is_not_laid_again() {
    var (world, _, _) = Standing();
    FootprintClaims.Claim(world.World, At, Three());
    var held = (BlockEntityStructureFiller)
      world.Accessor.GetBlockEntity(At.UpCopy(1));
    held.AllowAttach = true;

    var refusing = FootprintClaims.Claim(world.World, At, Three());

    Assert.Empty(refusing);
    Assert.True(held.AllowAttach);
  }

  // Fails when Free clears nothing (mutant: its body emptied).
  [Fact]
  public void Free_gives_the_cells_back() {
    var (world, _, _) = Standing();
    FootprintClaims.Claim(world.World, At, Three());

    FootprintClaims.Free(world.World, At, Three());

    Assert.Equal(0, world.Accessor.GetBlock(At.UpCopy(1)).Id);
    Assert.Equal(0, world.Accessor.GetBlock(At.UpCopy(3)).Id);
  }

  // Fails when ReservedCells leaves the claimed cells out (mutant: the AddRange dropped), so breaking the part
  // leaves them standing.
  [Fact]
  public void Breaking_the_part_clears_every_claimed_cell() {
    var (world, block, entity) = Standing();
    FootprintClaims.Claim(world.World, At, Three());
    entity.Held.AddRange(Three());

    block.OnBlockRemoved(world.World, At);

    foreach (FillerCell cell in Three())
      Assert.Equal(0, world.Accessor.GetBlock(cell.Pos).Id);
  }
}
