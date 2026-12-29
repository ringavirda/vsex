using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Structural;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The wall bracket placed against a wall: which face it is clicked on, which way the player looks, and whether the wall accepts it, and what the bracket does when the wall goes.</summary>
public class StructuralBracketPlacementTests {
  private static readonly BlockPos Cell = new(64, 64, 64);

  private static ExBlockDef SolidWall() =>
    ExBlockDef
      .Create("iiex", "testwall", "structural/testwall")
      .Material(EnumBlockMaterial.Stone)
      .SideSolid(true);

  private static TestWorld Loaded(out Block wall) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockBehaviorExOrientable).Assembly,
      typeof(BlockCastIronBracket).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    ExBlockDef bracket = StructuralDefinitions
      .Definitions("iiex")
      .Single(d => d.Code == "castiron-bracket");
    foreach (
      DefinitionCodes.Registered variant in DefinitionCodes.Expand(bracket)
    )
      world.DefineBlock(bracket, variant);
    ExBlockDef solid = SolidWall();
    wall = world.DefineBlock(solid, DefinitionCodes.Expand(solid).Single());
    return world;
  }

  private static string Place(
    TestWorld world,
    BlockFacing face,
    int dx,
    int dz,
    out string failure
  ) {
    var player = world.Player();
    player.GameMode = EnumGameMode.Creative;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Cell.X + 0.5 + dx,
      Cell.Y + 0.5,
      Cell.Z + 0.5 + dz
    );
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:castiron-bracket-n")
    );
    failure = "";
    bool placed = block.TryPlaceBlock(
      world.World,
      player.Player,
      new ItemStack(block),
      new BlockSelection {
        Position = Cell.Copy(),
        Face = face,
        HitPosition = new Vec3d(0.5, face == BlockFacing.UP ? 1 : 0.5, 0.5),
      },
      ref failure
    );
    return placed ? world.GetBlock(Cell).Code.ToString() : "";
  }

  [Theory]
  [InlineData("west", "iiex:castiron-bracket-e")]
  [InlineData("east", "iiex:castiron-bracket-w")]
  [InlineData("north", "iiex:castiron-bracket-s")]
  [InlineData("south", "iiex:castiron-bracket-n")]
  // Fails when a facing whose wall is missing is offered (mutant: Allows returns true).
  public void A_side_click_with_one_wall_puts_the_back_plate_on_it(
    string face,
    string expected
  ) {
    TestWorld world = Loaded(out Block wall);
    BlockFacing clicked = BlockFacing.FromCode(face)!;
    world.Accessor.SetBlock(wall.Id, Cell.AddCopy(clicked.Opposite));

    string placed = Place(world, clicked, 0, 3, out _);

    Assert.Equal(expected, placed);
  }

  [Theory]
  [InlineData("north", 3, 0, "iiex:castiron-bracket-n")]
  [InlineData("west", 0, 3, "iiex:castiron-bracket-w")]
  // Fails when the candidate whose back plate is on the clicked wall is not offered first in a corner (mutant: CandidateRank returns 0).
  public void Bracket_InACornerTheClickedWallComesFirst(
    string wallSide,
    int dx,
    int dz,
    string expected
  ) {
    TestWorld world = Loaded(out Block wall);
    world.Accessor.SetBlock(wall.Id, Cell.AddCopy(BlockFacing.NORTH));
    world.Accessor.SetBlock(wall.Id, Cell.AddCopy(BlockFacing.WEST));
    BlockPos clicked = Cell.AddCopy(BlockFacing.FromCode(wallSide)!);
    BlockFacing clickedFace = BlockFacing.FromCode(wallSide)!.Opposite;
    Block bracket = world.World.GetBlock(
      new AssetLocation("iiex:castiron-bracket-n")
    );
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      Cell.X + 0.5 + dx,
      Cell.Y + 0.5,
      Cell.Z + 0.5 + dz
    );

    IReadOnlyList<AssemblyCandidate> offered = HandAssemblyCandidates.Of(
      world.World,
      player.Player,
      bracket,
      new BlockSelection {
        Position = clicked,
        Face = clickedFace,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );

    Assert.Equal(2, offered.Count);
    Assert.Equal(expected, offered[0].Block.Code.ToString());
  }

  [Theory]
  [InlineData("up", 0, 3, 0, -1, "iiex:castiron-bracket-n")]
  [InlineData("down", 3, 0, -1, 0, "iiex:castiron-bracket-w")]
  [InlineData("up", 0, -3, 0, 1, "iiex:castiron-bracket-s")]
  [InlineData("up", -3, 0, 1, 0, "iiex:castiron-bracket-e")]
  // Fails when a top or bottom click puts the plate anywhere but on the wall the player looks toward (mutant: the clicked face's opposite used for a vertical face).
  public void A_top_or_bottom_click_puts_the_back_plate_on_the_wall_looked_toward(
    string face,
    int dx,
    int dz,
    int wallX,
    int wallZ,
    string expected
  ) {
    TestWorld world = Loaded(out Block wall);
    world.Accessor.SetBlock(wall.Id, Cell.AddCopy(wallX, 0, wallZ));

    string placed = Place(world, BlockFacing.FromCode(face)!, dx, dz, out _);

    Assert.Equal(expected, placed);
  }

  [Theory]
  [InlineData("west")]
  [InlineData("up")]
  // Fails when a placement with only air behind it is offered a facing (mutant: Allows returns true).
  public void Bracket_NoWallNoCandidate(string face) {
    TestWorld world = Loaded(out _);

    string placed = Place(
      world,
      BlockFacing.FromCode(face)!,
      0,
      3,
      out string failure
    );

    Assert.Equal("", placed);
    Assert.Equal("exlib-handassembly-notoffered", failure);
  }

  [Theory]
  [InlineData("west")]
  [InlineData("up")]
  // Fails when a wall block whose face toward the bracket is not solid takes the plate: only the face check refuses it, a block stands there (mutant: the face check dropped).
  public void A_wall_whose_face_is_not_solid_refuses_the_placement(string face) {
    TestWorld world = Loaded(out _);
    Block open = world.World.GetBlock(
      new AssetLocation("iiex:castiron-bracket-n")
    );
    world.Accessor.SetBlock(
      open.Id,
      Cell.AddCopy(face == "west" ? BlockFacing.EAST : BlockFacing.NORTH)
    );

    string placed = Place(
      world,
      BlockFacing.FromCode(face)!,
      0,
      3,
      out string failure
    );

    Assert.Equal("", placed);
    Assert.Equal("exlib-handassembly-notoffered", failure);
  }

  [Fact]
  // Fails when the bracket stays in the air after its wall is removed (mutant: OnNeighbourBlockChange removed), or drops other than itself.
  public void The_bracket_breaks_and_drops_itself_when_its_wall_goes() {
    TestWorld world = Loaded(out Block wall);
    BlockPos wallPos = Cell.AddCopy(BlockFacing.NORTH);
    world.Accessor.SetBlock(wall.Id, wallPos);
    Assert.Equal(
      "iiex:castiron-bracket-n",
      Place(world, BlockFacing.SOUTH, 0, 3, out _)
    );

    world.Accessor.SetBlock(world.Air.Id, wallPos);
    world.GetBlock(Cell).OnNeighbourBlockChange(world.World, Cell, wallPos);

    Assert.Same(world.Air, world.GetBlock(Cell));
    Assert.Equal(
      "iiex:castiron-bracket-n",
      Assert.Single(world.Drops).Collectible.Code.ToString()
    );
  }

  [Fact]
  // Fails when the bracket breaks on a neighbour change that leaves its wall in place (mutant: the hook breaking the block on any neighbour).
  public void The_bracket_stays_when_another_neighbour_changes() {
    TestWorld world = Loaded(out Block wall);
    world.Accessor.SetBlock(wall.Id, Cell.AddCopy(BlockFacing.NORTH));
    Place(world, BlockFacing.SOUTH, 0, 3, out _);
    BlockPos other = Cell.AddCopy(BlockFacing.EAST);
    world.Accessor.SetBlock(wall.Id, other);

    world.GetBlock(Cell).OnNeighbourBlockChange(world.World, Cell, other);

    Assert.Equal(
      "iiex:castiron-bracket-n",
      world.GetBlock(Cell).Code.ToString()
    );
    Assert.Empty(world.Drops);
  }
}
