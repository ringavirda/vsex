using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The calcining kiln's draw eye: its door and register in the one cell, the hand a placed eye
/// takes, and the column it draws.</summary>
public class KilnEyeTests {
  private static readonly BlockPos Pos = new(0, 64, 0);

  // Through the opening: x 6..10, y 5..10 px, from just outside the face to inside the throat.
  private static readonly Cuboidf Opening = new(
    0.375f,
    0.3125f,
    -0.1f,
    0.625f,
    0.625f,
    0.9f
  );

  private static ExBlockDef Def() =>
    BlockChargeDoor
      .Definitions("iiex")
      .Single(d =>
        (string)d.ToJson()["variantgroups"]![0]!["states"]![0]! == "kilneye"
      );

  private static string Code(string hand, string side) =>
    $"iiex:furnace-kilneye-{hand}-{side}";

  private static Block EyeBlock(string hand, string side) {
    Block block = TestBlocks.Configure(
      new BlockChargeDoor(),
      Code(hand, side),
      95,
      ("type", "kilneye"),
      ("hand", hand),
      ("side", side)
    );
    JObject json = DefinitionLayouts.Resolved(Def());
    var attributes = (JObject)json["attributes"]!.DeepClone();
    attributes.Merge(json["attributesByType"]![$"*-{hand}-*"]!);
    block.Attributes = new JsonObject(attributes);
    return block;
  }

  private sealed class Scene {
    public readonly TestWorld World = new();
    public readonly Block Block;
    public readonly BlockEntityKilnEye Eye;

    public Scene(string hand) {
      World.World.Side.Returns(EnumAppSide.Server);
      Block = EyeBlock(hand, "n");
      Eye = new BlockEntityKilnEye { Pos = Pos, Block = Block };
      World.Place(Pos, Block, Eye);
      World.Attach(Eye);
    }

    public Cuboidf[] Collision() =>
      Block.GetCollisionBoxes(World.Accessor, Pos);
  }

  private static bool Reaches(Cuboidf[] boxes, Cuboidf probe) =>
    boxes.Any(b => b.Intersects(probe, 0, 0, 0));

  #region Door

  /// <summary>An open eye has no box across its opening, in either hand.</summary>
  // Fails when the open leaf's boxes are the shut ones (door box kept open).
  [Theory]
  [InlineData("left")]
  [InlineData("right")]
  public void Open_eye_leaves_the_opening_clear(string hand) {
    var scene = new Scene(hand);
    scene.Eye.ToggleMain();

    Assert.False(Reaches(scene.Collision(), Opening));
  }

  /// <summary>A shut eye closes its opening, in either hand.</summary>
  // Fails when the shut door has no box.
  [Theory]
  [InlineData("left")]
  [InlineData("right")]
  public void Shut_eye_closes_the_opening(string hand) {
    var scene = new Scene(hand);

    Assert.True(Reaches(scene.Collision(), Opening));
  }

  /// <summary>A click on the register's box slides the register and leaves the door; a click on the door's
  /// box swings the door and leaves the register; an open door has no register box.</summary>
  // Fails when the register is keyed on the door box: its click then swings the door.
  [Fact]
  public void Register_moves_on_its_own_box() {
    var scene = new Scene("left");
    TestPlayer player = TestPlayer.Create(scene.World);

    Assert.True(player.UseControl(Pos, BlockEntityKilnEye.RegisterControl));
    Assert.True(scene.Eye.RegisterOpen);
    Assert.False(scene.Eye.MainOpen);

    Assert.True(player.UseControl(Pos, BlockEntityKilnEye.DoorControl));
    Assert.True(scene.Eye.MainOpen);
    Assert.True(scene.Eye.RegisterOpen);

    Assert.Throws<System.ArgumentException>(() =>
      player.UseControl(Pos, BlockEntityKilnEye.RegisterControl)
    );
  }

  #endregion

  #region Hand

  private static string Hand(TestWorld world, string outward, double lateral) {
    BlockFacing facing = BlockFacing.FromCode(outward)!;
    return KilnEyeHand.Pick(
      world.Accessor,
      Pos,
      facing,
      facing.Axis == EnumAxis.X
        ? new Vec3d(0.5, 1, lateral)
        : new Vec3d(lateral, 1, 0.5)
    );
  }

  /// <summary>An eye placed with nothing beside it hangs on the side the player aims at, seen from in
  /// front of the eye.</summary>
  // Fails when the hand is fixed right: the left-aimed rows then come out right.
  [Theory]
  [InlineData("north", 0.8, "left")]
  [InlineData("north", 0.2, "right")]
  [InlineData("south", 0.2, "left")]
  [InlineData("south", 0.8, "right")]
  [InlineData("east", 0.8, "left")]
  [InlineData("east", 0.2, "right")]
  [InlineData("west", 0.2, "left")]
  [InlineData("west", 0.8, "right")]
  public void Hand_follows_the_aim(string outward, double lateral, string hand) {
    Assert.Equal(hand, Hand(new TestWorld(), outward, lateral));
  }

  /// <summary>A click on the side face of the brick beside the eye's cell reads in the cell's own frame: the east face of
  /// the west neighbour is the cell's west edge.</summary>
  // Fails when the offset is ignored: the hit then reads as the cell's east edge and the hand flips.
  [Fact]
  public void Hand_follows_the_aim_on_a_neighbour_face() {
    var selection = new BlockSelection {
      Position = Pos.Copy(),
      Face = BlockFacing.EAST,
      DidOffset = true,
      HitPosition = new Vec3d(1, 0.5, 0.5),
    };

    Assert.Equal(
      "left",
      KilnEyeHand.Pick(
        new TestWorld().Accessor,
        Pos,
        BlockFacing.SOUTH,
        KilnEyeHand.HitInCell(selection)
      )
    );
  }

  /// <summary>An eye placed against a neighbour eye hangs on the jamb away from it, whichever way the
  /// player aims.</summary>
  // Fails when the neighbour is ignored: the aim then decides.
  [Theory]
  [InlineData(1, 0.8, "right")]
  [InlineData(1, 0.2, "right")]
  [InlineData(-1, 0.8, "left")]
  [InlineData(-1, 0.2, "left")]
  public void Outer_eye_takes_outer_jamb(
    int beside,
    double lateral,
    string hand
  ) {
    var world = new TestWorld();
    world.Place(Pos.AddCopy(beside, 0, 0), EyeBlock("left", "n"));

    Assert.Equal(hand, Hand(world, "north", lateral));
  }

  /// <summary>The kiln's drawing takes either hand in every eye cell.</summary>
  // Fails when the layout admits the left hand only.
  [Theory]
  [InlineData("left")]
  [InlineData("right")]
  public void Eye_cell_takes_either_hand(string hand) {
    var kiln = new BlockEntityCalciningKiln();
    StructureRig rig = Stand(
      kiln,
      BlockKilnCore.Definitions("iiex").First(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-kilncore-fire",
      "north",
      complete: false
    );

    foreach (
      ((int x, int z) cell, string side) in new[]
      {
        ((0, 2), "s"),
        ((0, -2), "n"),
        ((-2, 0), "w"),
        ((2, 0), "e"),
      }
    )
      rig.Occupy(
        rig.Cell(cell.x, 1, cell.z),
        TestBlocks.Configure(new Block(), Code(hand, side), 901)
      );

    Assert.Equal(0, rig.Missing);
  }

  #endregion

  #region Placement

  /// <summary>An eye placed by a click from outside a wall faces the player, away from the kiln, on each of
  /// two walls.</summary>
  // Fails when the way the player looks is taken as the facing: the eye then faces inward.
  [Theory]
  [InlineData(0, 3, "s")]
  [InlineData(0, -3, "n")]
  [InlineData(3, 0, "e")]
  [InlineData(-3, 0, "w")]
  public void Eye_placed_from_outside_faces_the_player(
    int dx,
    int dz,
    string side
  ) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        Def(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    var player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(Pos.X + 0.5 + dx, Pos.Y, Pos.Z + 0.5 + dz);
    Block block = world.World.GetBlock(new AssetLocation(Code("left", "n")));
    string failure = "";

    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = Pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );

    Assert.Equal(side, world.GetBlock(Pos).Variant["side"]);
  }

  #endregion

  #region Column

  /// <summary>An eye on the kiln's back face tells its core the column beside it, at every facing.</summary>
  // Fails when ColumnOfEye steps one cell along the front's axis on every face: the back eye then
  // draws the column behind it, outside the shaft.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void Back_eye_pairs_its_column(string side) {
    var kiln = new BlockEntityCalciningKiln();
    StructureRig rig = Stand(
      kiln,
      BlockKilnCore.Definitions("iiex").First(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-kilncore-fire",
      side
    );

    foreach (int x in new[] { -1, 0, 1 }) {
      BlockPos cell = rig.Cell(x, 1, -2);
      var eye = new BlockEntityKilnEye {
        Pos = cell.Copy(),
        Block = EyeBlock("left", "n"),
      };
      rig.Occupy(cell, eye.Block, eye);

      Assert.Equal((x, -1), eye.Column);
    }
  }

  #endregion
}
