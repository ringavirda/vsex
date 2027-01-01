using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling roof in the hand at the firebox or hearth: a plain click on a part turns the roof and lays
/// nothing, any other block is swallowed, and a sneak click lays the roof turned to the furnace.</summary>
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
    world.RegisterItem("iiex:castsoleplate-full");
    world.RegisterItem("iiex:castplate-casing");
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

  private static MegablockStandControl Control() =>
    new(Substitute.For<IClientNetworkChannel>());

  // Fails when a cell of the part swallows the click, or when the game goes on to lay the roof after it (mutant:
  // Chooses answers false).
  [Theory]
  [InlineData("puddlingfirebox", "n")]
  [InlineData("puddlingfirebox", "e")]
  [InlineData("puddlingfireboxmirror", "n")]
  [InlineData("puddlingfireboxmirror", "e")]
  [InlineData("puddlinghearth", "n")]
  public void A_plain_click_on_any_face_of_a_part_goes_to_the_roof_in_the_hand(
    string part,
    string side
  ) {
    var (world, player, _) = Furnace(part, side);
    MegablockStandControl control = Control();
    BlockSelection? aim = null;
    player.Player.CurrentBlockSelection.Returns(_ => aim);
    var cells = new List<BlockPos>();
    world.World.BlockAccessor.WalkBlocks(
      Origin.AddCopy(-4, 0, -4),
      Origin.AddCopy(4, 4, 4),
      (block, x, y, z) => {
        if (block is BlockStructureFiller)
          cells.Add(new BlockPos(x, y, z));
      }
    );

    Assert.NotEmpty(cells);
    foreach (BlockPos cell in cells)
      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        aim = new BlockSelection { Position = cell, Face = face };
        Assert.False(Swallowed(world, player, cell, face), $"{cell} {face}");
        Assert.True(
          control.TakeUnanswered(world.World, player.Player),
          $"{cell} {face}"
        );
      }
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

    var cells = SeatNeighbours(world, part, side);
    Assert.Equal(3, cells.Count);
    foreach (var (cell, face) in cells)
      Assert.True(Swallowed(world, player, cell, face), $"{cell} {face}");
  }

  // Fails when the click on the bridge's side face is swallowed and the roof keeps its turn (mutant: Chooses dropped
  // from the filler's OnBlockInteractStart).
  [Fact]
  public void A_plain_click_on_the_bridges_side_face_turns_the_roof_in_the_hand() {
    var (world, player, roof) = Furnace("puddlingfirebox", "n");
    BlockPos bridge = Origin.AddCopy(1, 1, -1);
    var aim = new BlockSelection {
      Position = bridge,
      Face = BlockFacing.NORTH,
      HitPosition = new Vec3d(0.5, 0.5, 0),
    };
    player.Player.CurrentBlockSelection.Returns(aim);
    player.Entity.Pos.SetPos(bridge.X + 0.5, bridge.Y, bridge.Z - 4);
    string? Shown() =>
      CollectibleBehaviorMegablockPreview
        .Aim(world.World, roof, player.Player, aim)
        ?.Placed.Variant["side"];
    MegablockStands.ResetForWorld();
    MegablockStandControl control = Control();
    EnumHandling handled = EnumHandling.PassThrough;
    string? before = Shown();
    control.OnAction(
      world.World,
      player.Player,
      EnumEntityAction.InWorldRightMouseDown,
      true,
      ref handled
    );

    Assert.False(Swallowed(world, player, bridge, BlockFacing.NORTH));
    Assert.True(control.TakeUnanswered(world.World, player.Player));

    Assert.NotNull(before);
    Assert.NotEqual(before, Shown());
    MegablockStands.ResetForWorld();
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

  // Fails when the roof's sneak click on the bridge top does not end with the roof standing at its seat, turned east.
  [Fact]
  public void A_sneak_click_on_the_bridge_top_places_the_roof_at_its_seat() {
    var (world, player, roof) = Furnace("puddlingfirebox", "e");
    BlockPos seat = SeatOf("puddlingfirebox", "e");
    Vec3i bridge = ExOrientation.RotateOffset(1, 1, -1, 90);
    player.Entity.Controls.ShiftKey = true;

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
