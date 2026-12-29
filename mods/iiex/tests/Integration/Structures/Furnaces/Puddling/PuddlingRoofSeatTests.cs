using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling roof's seat over the fire bridge: a click on a face of the firebox or hearth that looks
/// at the seat places the roof and no other block, and the roof goes down turned to the furnace.</summary>
public class PuddlingRoofSeatTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  private static TestWorld Stand() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in (ExBlockDef[])
        [
          ExDefinitions
            .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
            .Single(),
          BlockPuddlingRoof.Definitions("iiex").Single(),
          BlockPuddlingFirebox.Definitions("iiex").Single(),
          BlockPuddlingHearth.Definitions("iiex").Single(),
          .. PuddlingMirrorDefinitions.Definitions("iiex"),
        ]
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  // The roof's seat from a part; a mirrored part has it at the opposite x.
  private static Vec3i SeatFrom(string part) =>
    part switch {
      "puddlingfirebox" => new(1, 2, -1),
      "puddlingfireboxmirror" => new(-1, 2, -1),
      "puddlinghearth" => new(-1, 2, -1),
      _ => new(1, 2, -1),
    };

  private static BlockPos SeatOf(string part, string side) {
    Vec3i seat = SeatFrom(part);
    Vec3i off = ExOrientation.RotateOffset(
      seat.X,
      seat.Y,
      seat.Z,
      ExOrientation.AngleFromSide(side)
    );
    return Origin.AddCopy(off.X, off.Y, off.Z);
  }

  private static (TestWorld World, TestPlayer Player, Block Roof) Furnace(
    string part,
    string side
  ) {
    TestWorld world = Stand();
    world.RegisterItem("game:mortar");
    world.RegisterItem("game:refractorybrick-fired-tier1");
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    Block block = world.World.GetBlock(
      new AssetLocation($"iiex:furnace-{part}-{side}")
    );
    block.DoPlaceBlock(
      world.World,
      player.Player,
      new BlockSelection {
        Position = Origin.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      new ItemStack(block)
    );
    Block roof = world.World.GetBlock(
      new AssetLocation("iiex:furnace-puddlingroof-n")
    );
    player.Hold(new ItemStack(roof));
    return (world, player, roof);
  }

  // The cells of the part standing next to its seat, with the face of each that looks at the seat.
  private static List<(BlockPos Cell, BlockFacing Face)> SeatNeighbours(
    TestWorld world,
    string part,
    string side
  ) {
    BlockPos seat = SeatOf(part, side);
    return
    [
      .. BlockFacing
        .ALLFACES.Select(f => (Cell: seat.AddCopy(f.Opposite), Face: f))
        .Where(c =>
          world.GetBlockEntity(c.Cell) is BlockEntityStructureFiller be
          && be.Principal.Equals(Origin)
        ),
    ];
  }

  private static bool Swallowed(
    TestWorld world,
    TestPlayer player,
    BlockPos cell,
    BlockFacing face
  ) =>
    world
      .World.BlockAccessor.GetBlock(cell)
      .OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = cell.Copy(), Face = face }
      );

  // Fails when the part's AttachesHeldBlock answers false, or reads another cell than the seat: the roof held on
  // a face looking at the seat is swallowed.
  [Theory]
  [InlineData("puddlingfirebox", "n", 3)]
  [InlineData("puddlingfirebox", "e", 3)]
  [InlineData("puddlingfireboxmirror", "n", 3)]
  [InlineData("puddlingfireboxmirror", "e", 3)]
  [InlineData("puddlinghearth", "n", 0)]
  public void The_roof_is_not_swallowed_on_a_face_looking_at_its_seat(
    string part,
    string side,
    int expected
  ) {
    var (world, player, _) = Furnace(part, side);
    var cells = SeatNeighbours(world, part, side);

    Assert.Equal(expected, cells.Count);
    foreach (var (cell, face) in cells)
      Assert.False(Swallowed(world, player, cell, face), $"{cell} {face}");
  }

  // Fails when the roof check is dropped: a brick held on the same faces is let through.
  [Theory]
  [InlineData("puddlingfirebox", "n")]
  [InlineData("puddlingfirebox", "e")]
  [InlineData("puddlingfireboxmirror", "n")]
  public void A_brick_is_swallowed_on_a_face_looking_at_the_seat(
    string part,
    string side
  ) {
    var (world, player, _) = Furnace(part, side);
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "game:brick", 903))
    );

    foreach (var (cell, face) in SeatNeighbours(world, part, side))
      Assert.True(Swallowed(world, player, cell, face), $"{cell} {face}");
  }

  // Fails when a face that does not look at the seat lets the roof through: the bridge's side face.
  [Fact]
  public void The_roof_is_swallowed_on_a_face_not_looking_at_its_seat() {
    var (world, player, _) = Furnace("puddlingfirebox", "n");
    BlockPos bridge = Origin.AddCopy(1, 1, -1);

    Assert.True(Swallowed(world, player, bridge, BlockFacing.NORTH));
  }

  private static string PlacedSide(
    TestWorld world,
    TestPlayer player,
    Block roof,
    BlockPos seat,
    string look
  ) {
    BlockFacing at = BlockFacing.FromCode(look)!;
    player.Entity.Pos.SetPos(
      seat.X + 0.5 - (at.Normali.X * 5),
      seat.Y + 0.5,
      seat.Z + 0.5 - (at.Normali.Z * 5)
    );
    string failure = "";
    Assert.True(
      roof.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(roof),
        new BlockSelection {
          Position = seat.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0, 0.5),
          DidOffset = true,
        },
        ref failure
      ),
      failure
    );
    return world.World.BlockAccessor.GetBlock(seat).Variant["side"];
  }

  // Fails when the roof's click on the bridge top does not end with the roof standing at its seat, turned east.
  [Fact]
  public void A_click_on_the_bridge_top_places_the_roof_at_its_seat() {
    var (world, player, roof) = Furnace("puddlingfirebox", "e");
    BlockPos seat = SeatOf("puddlingfirebox", "e");
    Vec3i bridge = ExOrientation.RotateOffset(1, 1, -1, 90);

    Assert.False(
      Swallowed(
        world,
        player,
        Origin.AddCopy(bridge.X, bridge.Y, bridge.Z),
        BlockFacing.UP
      )
    );
    Assert.Equal("e", PlacedSide(world, player, roof, seat, "north"));
  }

  // Fails when the look wins over the furnace: the roof placed on a furnace turns with the player.
  [Theory]
  [InlineData("puddlingfirebox", "n")]
  [InlineData("puddlingfirebox", "e")]
  [InlineData("puddlingfirebox", "s")]
  [InlineData("puddlingfirebox", "w")]
  [InlineData("puddlinghearth", "e")]
  [InlineData("puddlinghearth", "w")]
  [InlineData("puddlingfireboxmirror", "e")]
  [InlineData("puddlinghearthmirror", "w")]
  public void The_roof_on_a_furnace_takes_the_furnaces_turn_whatever_the_look(
    string part,
    string side
  ) {
    foreach (string look in new[] { "north", "east", "south", "west" }) {
      var (world, player, roof) = Furnace(part, side);

      Assert.Equal(
        side,
        PlacedSide(world, player, roof, SeatOf(part, side), look)
      );
    }
  }

  // Fails when the furnace's turn is applied away from a furnace: the roof placed in the open ignores the look.
  [Fact]
  public void The_roof_away_from_a_furnace_takes_the_look() {
    TestWorld world = Stand();
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    Block roof = world.World.GetBlock(
      new AssetLocation("iiex:furnace-puddlingroof-n")
    );
    var sides = new List<string>();
    foreach (string look in new[] { "north", "east", "south", "west" }) {
      BlockPos at = Origin.AddCopy(sides.Count * 20, 0, 0);
      sides.Add(PlacedSide(world, player, roof, at, look));
    }

    Assert.Equal(4, sides.Distinct().Count());
  }
}
