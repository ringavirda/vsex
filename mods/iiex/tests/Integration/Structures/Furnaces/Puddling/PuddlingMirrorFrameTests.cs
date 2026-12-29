using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cells of a puddling furnace of the mirrored hand, its firebox east of the hearth on a north turn.
/// Every expected position is the drawing's with x negated, then turned; the hearth stands at (0, 16, 0).</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingMirrorFrameTests {
  private static readonly BlockPos Origin = new(0, 16, 0);

  // The hearth of the mirrored hand, its drawn layout reflected across x.
  private static Block MirroredHearthBlock(string side) {
    Block block = TestBlocks.Configure(
      new BlockPuddlingHearth(),
      $"iiex:furnace-puddlinghearthmirror-{side[0]}",
      1,
      ("type", "puddlinghearthmirror"),
      ("side", side)
    );
    var attributes = (JObject)
      BlockPuddlingHearth
        .Definitions("iiex")
        .Single()
        .ToJson()["attributes"]!
        .DeepClone();
    foreach (
      JToken offset in (JArray)attributes["multiblockStructure"]!["offsets"]!
    )
      offset["x"] = -(int)offset["x"]!;
    block.Attributes = new JsonObject(attributes);
    return block;
  }

  private static BlockEntityPuddlingFurnace Furnace(
    out TestWorld world,
    string side = "north"
  ) {
    world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    var furnace = new BlockEntityPuddlingFurnace {
      Pos = Origin.Copy(),
      Block = MirroredHearthBlock(side),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    return furnace;
  }

  private static BlockEntityPuddlingFirebox Fire(
    TestWorld world,
    BlockPos pos,
    string side = "north"
  ) {
    var fire = new BlockEntityPuddlingFirebox { Pos = pos };
    fire.Block = TestBlocks.Configure(
      new BlockPuddlingFirebox(),
      $"iiex:furnace-puddlingfireboxmirror-{side[0]}",
      2,
      ("type", "puddlingfireboxmirror"),
      ("side", side)
    );
    world.Place(pos, fire.Block, fire);
    world.Attach(fire);
    return fire;
  }

  private static BlockPos At(int x, int y, int z) => Origin.AddCopy(x, y, z);

  private static PuddlingCasingLayout.Row Casing(int x, int y, int z) =>
    PuddlingCasingLayout.Rows.Single(r => r.Cell.Equals(new Vec3i(x, y, z)));

  private static StackFoot.Row Foot(int x, int y, int z) =>
    StackFoot.Rows.Single(r => r.Cell.Equals(new Vec3i(x, y, z)));

  #region Cells

  [Fact]
  public void The_cased_cells_and_their_faces_are_reflected() {
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world);
    BlockEntityPuddlingFirebox fire = Fire(world, At(2, 0, 0));

    Assert.Equal(At(-1, 0, -2), furnace.CellPos(Casing(1, 0, -2)));
    Assert.Equal(At(3, 1, -1), fire.CellPos(Casing(-3, 1, -1)));
    Assert.Equal("e", fire.FaceOf(Casing(-3, 1, -1)));
    Assert.Equal("n", furnace.FaceOf(Casing(1, 0, -2)));
    var cells = furnace.CasingCells().ToDictionary(c => c.Row, c => c.Cell);
    Assert.Equal(At(3, 1, -1), cells[Casing(-3, 1, -1)]);
    Assert.Equal(At(-1, 2, 0), cells[Casing(1, 2, 0)]);
    Assert.Same(fire, furnace.FirePart);
  }

  [Fact]
  public void A_turned_mirrored_furnace_reflects_before_it_turns() {
    BlockEntityPuddlingFurnace furnace = Furnace(out TestWorld world, "west");
    BlockEntityPuddlingFirebox fire = Fire(world, At(0, 0, -2), "west");

    Assert.Same(fire, furnace.FirePart);
    Assert.Equal(At(-1, 1, -3), fire.CellPos(Casing(-3, 1, -1)));
    Assert.Equal("n", fire.FaceOf(Casing(-3, 1, -1)));
    Assert.Equal(At(-2, 0, 1), furnace.CellPos(Casing(1, 0, -2)));
    Assert.Equal(At(-1, 1, 4), furnace.FootCellPos(Foot(4, 1, -1)));
  }

  [Fact]
  public void The_foot_cells_their_walls_and_kinds_are_reflected() {
    BlockEntityPuddlingFurnace furnace = Furnace(out _);

    Assert.Equal(At(-4, 1, -1), furnace.FootCellPos(Foot(4, 1, -1)));
    Assert.Equal("w", furnace.FootSide(Foot(4, 1, -1)));
    Assert.Equal("n", furnace.FootSide(Foot(4, 2, -2)));
    Assert.Equal(
      "stackfootcolumntopcornerw",
      furnace.FootKind(Foot(4, 2, -2))
    );
  }

  #endregion

  #region Lining

  private static IEnumerable<(int, int, int, string)> Course(
    ILinedPart part,
    int course
  ) =>
    part
      .Lining.CellsOf(course)
      .Select(c => (c.Pos.X, c.Pos.Y, c.Pos.Z, c.Side))
      .Order();

  private static IEnumerable<(int, int, int)> Asked(ILinedPart part) =>
    part.Lining.Asked.Select(a => (a.At.X, a.At.Y, a.At.Z)).Order();

  [Fact]
  public void The_hearth_parts_lining_is_reflected() {
    ILinedPart part = Furnace(out _);

    Assert.Equal(
      new[] {
        (-1, 1, -2, "n"),
        (-1, 1, 0, "s"),
        (0, 1, -2, "n"),
        (0, 1, 0, "s"),
      },
      Course(part, 1)
    );
    Assert.Equal(
      new[] { (-1, 1, -2), (-1, 1, 0), (-1, 2, -2), (0, 1, -2), (0, 2, -2) },
      Asked(part)
    );
  }

  [Fact]
  public void The_fire_ends_lining_is_reflected() {
    TestWorld world = new();
    ILinedPart part = Fire(world, At(2, 0, 0));

    Assert.Equal(
      new[] {
        (-1, 1, -2, "n"),
        (-1, 1, -1, "e"),
        (-1, 1, 0, "s"),
        (0, 1, -2, "n"),
        (0, 1, 0, "s"),
        (1, 1, -1, "e"),
      },
      Course(part, 1)
    );
    Assert.Equal(
      new[] {
        (-1, 1, -2),
        (-1, 1, -1),
        (-1, 1, 0),
        (-1, 2, -2),
        (0, 1, -2),
        (0, 2, -2),
        (0, 2, 0),
        (1, 1, -2),
        (1, 1, -1),
        (1, 1, 0),
        (1, 2, -2),
        (1, 2, -1),
        (1, 2, 0),
        (-1, 2, 0),
      }.Order(),
      Asked(part)
    );
  }

  [Fact]
  public void The_foots_corners_are_reflected() {
    BlockEntityPuddlingFurnace furnace = Furnace(out _);
    var lining = (LiningFurnace)
      ReflectionHelpers.GetProperty(furnace, "FootLining")!;

    Assert.Equal(
      new[] {
        (-4, 1, -2, "east", "south"),
        (-4, 1, 0, "east", "north"),
        (-4, 2, -2, "east", "south"),
        (-4, 2, 0, "east", "north"),
      },
      lining
        .Corners.Select(c =>
          (c.At.X, c.At.Y, c.At.Z, c.First.Code, c.Second.Code)
        )
        .Order()
    );
  }

  [Fact]
  public void A_foot_cell_is_asked_by_the_hearth_of_its_own_hand() {
    var mirrored = new TestWorld();
    mirrored.Place(Origin, MirroredHearthBlock("north"));
    var drawn = new TestWorld();
    drawn.Place(Origin, PuddlingBed.Furnace(new TestWorld()).Block);

    Assert.Equal(
      Origin,
      LiningCourse.At(mirrored.Accessor, At(-3, 1, -2))?.Hearth
    );
    Assert.Null(LiningCourse.At(mirrored.Accessor, At(3, 1, -2)));
    Assert.Equal(
      Origin,
      LiningCourse.At(drawn.Accessor, At(3, 1, -2))?.Hearth
    );
    Assert.Null(LiningCourse.At(drawn.Accessor, At(-3, 1, -2)));
  }

  #endregion
}
