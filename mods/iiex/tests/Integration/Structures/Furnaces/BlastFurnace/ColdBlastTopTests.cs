using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cold blast furnace's top part: the bill of its five stages, the 41 filler cells of its footprint,
/// the stages an alpha tree is read at, the door control that wakes only at the last stage and the charging door it
/// stands as in the furnace.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ColdBlastTopTests {
  private const string Brick =
    "@(game:burnedbrick-black|game:burnedbrick-brown|game:burnedbrick-cream|game:burnedbrick-gray"
    + "|game:burnedbrick-orange|game:burnedbrick-red|game:burnedbrick-tan|game:burnedbrick-clinker"
    + "|game:burnedbrick-fire|game:refractorybrick-fired-tier1|game:refractorybrick-fired-tier2"
    + "|game:refractorybrick-fired-tier3)";
  private const string Mortar = "game:mortar";

  private static ExBlockDef Def() =>
    BlockColdBlastTop.Definitions("iiex").Single();

  private static JArray Stages() => DefinitionStages.Of(Def());

  private static JObject Construction() =>
    (JObject)
      DefinitionLayouts.Resolved(Def())["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == nameof(ExRightClickConstructable)
      )["properties"]!;

  private static JObject Shape(string part) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          part + ".json"
        )
      )
    );

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  // Fails when the door cell is not one full cube for collision and selection, or its shut leaf leaves the cell's west
  // face (mutation: the collision cut in two in coldblasttop.json).
  [Fact]
  public void Door_cell_is_one_full_body_with_its_leaf_on_the_west_face() {
    CellBoxes door = LayoutCells.Principal(Def())!;
    foreach (Cuboidf[] boxes in new[] { door.Collision!, door.Selection! }) {
      Cuboidf box = Assert.Single(boxes);
      Assert.Equal(
        [0f, 0f, 0f, 1f, 1f, 1f],
        [box.X1, box.Y1, box.Z1, box.X2, box.Y2, box.Z2]
      );
    }
    DoorLeaf leaf = Assert.Single(door.Doors!);
    Assert.Equal(TunnelDoorVerbs.DoorControl, leaf.Control);
    Assert.True(Assert.Single(leaf.Shut).X2 <= 0f);
  }

  // Fails when a door clip stops ending on Hold (mutant: the open clip's onAnimationEnd changed), which would
  // snap the shutter back to its rest pose.
  [Theory]
  [InlineData("coldblasttop")]
  [InlineData("cupolatop")]
  public void Door_poses_end_on_hold(string part) {
    JObject shape = Shape(part);
    JArray anims = (JArray)shape["animations"]!;

    foreach (string clip in new[] { "open", "closed" }) {
      JToken anim = anims.Single(a => (string)a["code"]! == clip);
      Assert.Equal("Hold", (string?)anim["onAnimationEnd"]);
    }
  }

  // Fails when the grid recipe outputs another block than the top, or stops paying the diagram, three plates, the
  // pull hook and eight nails.
  [Fact]
  public void ColdBlastTop_RecipeOutputs() {
    JToken recipe = FurnaceRecipeDefinitions
      .Definitions("iiex")
      .Select(d => d.ToJson())
      .SelectMany(j => j is JArray a ? a : [j])
      .Single(r => (string)r["name"]! == "Blast Furnace Top");

    Assert.Equal(
      "iiex:furnace-coldblasttop-n",
      (string)recipe["output"]!["code"]!
    );
    Assert.Equal(
      "iiex:diagram-furnace-blast",
      (string)recipe["attributes"]!["diagram"]!
    );
    JToken ingredients = recipe["ingredients"]!;
    Assert.Equal("game:metalplate-*", (string)ingredients["P"]!["code"]!);
    Assert.Equal(3, (int)ingredients["P"]!["quantity"]!);
    Assert.Equal("iiex:pullhook", (string)ingredients["R"]!["code"]!);
    Assert.Equal(
      "game:metalnailsandstrips-*",
      (string)ingredients["N"]!["code"]!
    );
    Assert.Equal(8, (int)ingredients["N"]!["quantity"]!);
    Assert.Null(ingredients["H"]);
  }

  // Fails when a stage pays another bill than the page's, or a brick stage takes a brick outside the part's twelve
  // (mutants: stage 3 at 16 bricks, the bolts of stage 1 not paid).
  [Fact]
  public void Stages_PayThePageBill() {
    JArray stages = Stages();

    Assert.Equal(5, stages.Count);
    Assert.Empty(Paid(stages[0]));
    Assert.Equal(
      new Dictionary<string, int> {
        [Brick] = 15,
        [Mortar] = 2,
        ["game:metalplate-iron"] = 1,
        ["iiex:bolt"] = 1,
      },
      Paid(stages[1])
    );
    Assert.Equal(
      new Dictionary<string, int> {
        [Brick] = 16,
        [Mortar] = 2,
        ["game:plank-*"] = 1,
        ["iiex:bolt"] = 2,
        ["iiex:lever"] = 1,
      },
      Paid(stages[2])
    );
    Assert.Equal(
      new Dictionary<string, int> { [Brick] = 15, [Mortar] = 2 },
      Paid(stages[3])
    );
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:chain-iron"] = 1,
        ["game:metalplate-iron"] = 1,
      },
      Paid(stages[4])
    );
  }

  // Fails when a brick face of the shape draws another texture than the paid one, or the definition loses the binding
  // (mutants: Y11EBrick on a fire1 code, PaidTexture dropped).
  [Fact]
  public void The_brick_is_drawn_as_paid() {
    JObject shape = Shape("coldblasttop");

    Assert.Equal(
      ["common", "iron5", "oak1"],
      ((JObject)shape["textures"]!).Properties().Select(p => p.Name).Order()
    );
    Assert.Equal(
      ["#common", "#iron5", "#oak1"],
      shape
        .Descendants()
        .OfType<JProperty>()
        .Where(p => p.Name == "texture")
        .Select(p => (string)p.Value!)
        .Distinct()
        .Order()
    );
    Assert.All(
      new[] { "Y10WBrick", "Y11EBrick" },
      name =>
        Assert.All(
          shape
            .Descendants()
            .OfType<JObject>()
            .Single(e => (string?)e["name"] == name)[
            "faces"
          ]!.Children<JProperty>(),
          face => Assert.Equal("#common", (string?)face.Value["texture"])
        )
    );
    Assert.Equal(
      "common-{common}",
      (string?)Construction()["paidTextures"]!["common"]
    );
  }

  // Fails when the five banding groups or the shutter's group leave the shape's root (mutant: Band4 still inside
  // Stage4).
  [Fact]
  public void The_shape_keeps_its_bands_outside_the_stages() {
    Assert.Equal(
      [
        "Stage0",
        "Stage1",
        "Stage2",
        "Stage3",
        "Stage4",
        "Band0",
        "Band1",
        "Band2",
        "Band3",
        "Band4",
        "OldY12Brick",
        "OldY12Band",
      ],
      Shape("coldblasttop")["elements"]!.Select(e => (string?)e["name"])
    );
  }

  // Fails when a tree saved with a stage's number loads at another stage, or an old banded part without its five
  // bands (mutants: Numbered dropped, a Gone row without its mark, "bands" read as "door-shutter").
  [Theory]
  [InlineData(0, 0, 0)]
  [InlineData(3, 3, 0)]
  [InlineData(4, 3, 31)]
  [InlineData(5, 4, 31)]
  public void AnAlphaStageNumber_ReadsAsItsStage(
    int number,
    int stage,
    int bands
  ) {
    var world = new TestWorld();
    var be = new BlockEntityTunnelDoor {
      Pos = new BlockPos(0, 0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "stub:numbered", 5004),
    };
    be.Initialize(world.Api);
    var properties = new JsonObject(Construction());
    var part = new ExRightClickConstructable(be) { properties = properties };
    part.Initialize(world.Api, properties);
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", number);

    part.FromTreeAttributes(tree, world.World);

    Assert.Equal(stage, part.CurrentCompletedStage);
    Assert.Equal(bands, tree.GetInt("bands"));
  }

  // Fails when a control of the door is live below the last stage: the shutter would answer a
  // part still being built (mutant: the door control at stage 0).
  [Fact]
  public void Door_WorksOnlyBuilt() {
    BlockControl[] rows =
    [
      .. LayoutCells.Controls(Def()).Where(c => c.Kind != "part"),
    ];

    Assert.Equal(2, rows.Length);
    Assert.All(
      rows,
      r =>
        Assert.Equal(
          DefinitionStages.Last(BlockColdBlastTop.Definitions),
          r.Stage
        )
    );
    Assert.Equivalent(
      new[] { TunnelDoorVerbs.DoorControl, TunnelDoorVerbs.TallyControl },
      rows.Select(r => r.Id).ToArray()
    );
  }

  // Fails when a cell of the drawing is missing from the footprint, or the open shaft cell of a ring or the
  // principal is listed as a filler (mutants: one filler of y12 dropped, the cell of y14 dropped).
  [Fact]
  public void Footprint_IsTheDrawing() {
    var cells = BlockColdBlastTop
      .Footprint.Select(c => (c.X, c.Y, c.Z))
      .ToHashSet();

    Assert.Equal(41, cells.Count);
    Assert.Contains((2, 0, 0), cells);
    Assert.Contains((2, 2, 1), cells);
    Assert.Contains((0, 2, 1), cells);
    Assert.Contains((0, 2, -1), cells);
    Assert.Contains((2, 2, -1), cells);
    Assert.Equal(8, cells.Count(c => c.Item2 == 2));
    Assert.Equal(9, cells.Count(c => c.Item2 == 3));
    Assert.Equal(9, cells.Count(c => c.Item2 == 4));
    Assert.DoesNotContain((1, 0, 0), cells);
    Assert.DoesNotContain((1, 1, 0), cells);
    Assert.DoesNotContain((1, 2, 0), cells);
    Assert.DoesNotContain((0, 0, 0), cells);
  }

  // Fails when the furnace's charging-door role does not land on the top part's principal at (-1,10,0) (mutant:
  // the ChargeDoor role left off that cell).
  [Fact]
  public void ChargeDoor_ResolvesToTheTop() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    FurnaceLayoutRig.BandHearth(furnace);
    var structure = StructureRig.Around(
      world,
      furnace,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      0
    );
    var (pos, wanted) = structure.Cells.Single(c =>
      c.Wanted == ColdBlastFurnaceLayout.TopCode
    );
    Block block = TestBlocks.Configure(
      new BlockColdBlastTop(),
      wanted,
      80,
      ("side", "n")
    );
    var door = new BlockEntityTunnelDoor { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, door);
    world.Attach(door);
    door.OnBlockPlaced();
    FurnaceLayoutRig.BandTop(door);
    structure.Complete();

    Assert.NotNull(furnace.ChargeDoorEntity);
    Assert.Same(door, furnace.ChargeDoorEntity);
    Assert.IsType<BlockColdBlastTop>(door.Block);
    Assert.Equal(structure.Cell(-1, 10, 0), door.Pos);
  }

  private static (TestWorld World, TestPlayer Player, BlockPos Pos) Built(
    string side
  ) {
    BreakReturnsTests.Register();
    foreach (BlockFacing from in BlockFacing.HORIZONTALS) {
      var stood = BreakReturnsTests.StandBlock(
        Def(),
        "iiex:furnace-coldblasttop-n",
        4,
        aim: (_, player, at, _) =>
          player.Entity.Pos.SetPos(
            at.X + 0.5 + 3 * from.Normali.X,
            at.Y,
            at.Z + 0.5 + 3 * from.Normali.Z
          )
      );
      if (stood.World.Accessor.GetBlock(stood.Pos).Variant["side"] != side)
        continue;
      stood.World.World.Side.Returns(EnumAppSide.Server);
      return stood;
    }
    throw new Xunit.Sdk.XunitException($"no stand places the top -{side}");
  }

  private static (int, int, int)[] Sorted(IEnumerable<BlockPos> cells) =>
    [.. cells.Select(p => (p.X, p.Y, p.Z)).Order()];

  private static BlockPos Throat(BlockPos door, string side) {
    Vec3i off = ExOrientation.RotateOffset(
      1,
      0,
      0,
      ExOrientation.AngleFromSide(side)
    );
    return door.AddCopy(off.X, 0, off.Z);
  }

  private static Cuboidf[] Boxes(TestWorld world, BlockPos cell) =>
    world.Accessor.GetBlock(cell).GetCollisionBoxes(world.Accessor, cell);

  private static bool Covers(Cuboidf[] boxes, float x, float y, float z) =>
    boxes.Any(b =>
      x > b.X1 && x < b.X2 && y > b.Y1 && y < b.Y2 && z > b.Z1 && z < b.Z2
    );

  // Fails when a turned top reads its courses unturned (mutant: CourseCells turns its cells by 0).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_course_is_the_cells_round_the_throat_at_each_turn(string side) {
    var (world, _, pos) = Built(side);
    var door = (BlockEntityTunnelDoor)world.GetBlockEntity(pos)!;
    BlockPos throat = Throat(pos, side);

    for (int course = 0; course < 5; course++) {
      List<BlockPos> wanted = [];
      for (int x = -1; x <= 1; x++)
        for (int z = -1; z <= 1; z++)
          if (course >= 3 || x != 0 || z != 0)
            wanted.Add(throat.AddCopy(x, course, z));
      Assert.Equal(Sorted(wanted), Sorted(door.Course(throat.UpCopy(course))));
    }
  }

  // Fails when a cell of y12 loses its step, the chimney closes the shaft's bore, or a chimney wall leaves its cell
  // (mutants: the box of (1,2,-1) to the cell's face, one amid (1,3,0), those of (2,3,0) dropped).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_steps_and_the_bore_hold_at_each_turn(string side) {
    var (world, _, pos) = Built(side);
    BlockPos throat = Throat(pos, side);

    foreach (BlockFacing out_ in BlockFacing.HORIZONTALS) {
      Cuboidf[] boxes = Boxes(world, throat.AddCopy(out_).UpCopy(2));
      bool Outer(float depth, float y) =>
        Covers(
          boxes,
          0.5f + out_.Normali.X * (0.5f - depth / 16f),
          y,
          0.5f + out_.Normali.Z * (0.5f - depth / 16f)
        );

      Assert.False(Outer(1.5f, 0.25f));
      Assert.True(Outer(2.5f, 0.25f));
      Assert.False(Outer(5.5f, 0.75f));
      Assert.True(Outer(6.5f, 0.75f));
    }
    foreach (int course in new[] { 3, 4 }) {
      Assert.Empty(Boxes(world, throat.UpCopy(course)));
      foreach (BlockFacing out_ in BlockFacing.HORIZONTALS) {
        Cuboidf[] boxes = Boxes(world, throat.AddCopy(out_).UpCopy(course));
        // The wall stands 2 to 6 voxels out from the bore cell's face.
        bool Wall(float depth) =>
          Covers(
            boxes,
            0.5f + out_.Normali.X * (depth / 16f - 0.5f),
            0.25f,
            0.5f + out_.Normali.Z * (depth / 16f - 0.5f)
          );

        Assert.False(Wall(1f));
        Assert.True(Wall(3f));
        Assert.True(Wall(5f));
        Assert.False(Wall(7f));
      }
    }
  }

  // Fails when a layer of the furnace's layout reaches the chimney over the throat (mutant: a layer added for y13).
  [Fact]
  public void The_two_top_courses_are_in_no_layout() {
    var world = new TestWorld();
    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    var structure = StructureRig.Around(
      world,
      furnace,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      0
    );

    Assert.Equal(furnace.Pos.Y + 12, structure.Cells.Max(c => c.Pos.Y));
  }

  // Fails when the top is placed with a cell of its chimney taken, or its outline marks another cell (mutant: layer 4
  // with its middle cell alone).
  [Theory]
  [InlineData(0, 0)]
  [InlineData(1, 0)]
  [InlineData(-1, 1)]
  public void A_block_at_the_chimney_head_refuses_the_top(int x, int z) {
    var (world, player, pos) = Built("n");
    BlockPos second = pos.AddCopy(8, 0, 0);
    Block block = world.Accessor.GetBlock(pos);
    BlockPos head = Throat(second, "n").AddCopy(x, 4, z);
    world.Accessor.SetBlock(world.Accessor.GetBlock(pos).BlockId, head);
    var aimed = new BlockSelection {
      Position = second.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    IReadOnlyList<BlockPos> Refused() =>
      CollectibleBehaviorMegablockPreview
        .Footprint(world.World, block, player.Player, aimed.Clone())
        .Refuse;
    bool Place(out string failure) {
      string code = "";
      bool placed = block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        aimed.Clone(),
        ref code
      );
      failure = code;
      return placed;
    }

    Assert.Equal([head], Refused());
    Assert.False(Place(out string refused));
    Assert.Equal("notenoughspace", refused);

    world.Accessor.SetBlock(0, head);
    Assert.Empty(Refused());
    Assert.True(Place(out string failed), failed);
  }

  // Fails when a broken top leaves a cell of its chimney behind (mutant: a break that clears the lower three layers).
  [Theory]
  [InlineData("n", false)]
  [InlineData("e", true)]
  [InlineData("s", false)]
  [InlineData("w", true)]
  public void Breaking_the_top_frees_every_cell(string side, bool fromTheHead) {
    var (world, player, pos) = Built(side);
    BlockPos[] cells =
    [
      .. BlockColdBlastTop
        .Footprint.Select(c =>
          ExOrientation.RotateOffset(
            c.X,
            c.Y,
            c.Z,
            ExOrientation.AngleFromSide(side)
          )
        )
        .Select(c => pos.AddCopy(c.X, c.Y, c.Z)),
    ];
    Assert.Equal(41, cells.Length);
    Assert.All(cells, c => Assert.NotEqual(0, world.Accessor.GetBlock(c).Id));

    BreakReturnsTests.RegisterPaid(world, Def(), 4);
    world.Accessor.BreakBlock(
      fromTheHead ? Throat(pos, side).AddCopy(1, 4, 1) : pos,
      player.Player
    );

    Assert.All(
      cells.Append(pos),
      c => Assert.Equal(0, world.Accessor.GetBlock(c).Id)
    );
  }

  // Fails when a brick of the finished top stands in a cell it does not claim (mutant: layer 4 with its middle cell
  // alone).
  [Fact]
  public void No_brick_is_drawn_outside_the_claimed_cells() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "furnace",
      "coldblasttop.json"
    );
    // The shape is drawn a quarter turn back from the footprint's north.
    IEnumerable<(int, int, int)> claimed = BlockColdBlastTop
      .Footprint.Select(c => ExOrientation.RotateOffset(c.X, c.Y, c.Z, 90))
      .Append(new Vec3i())
      .Select(c => (c.X, c.Y, c.Z));

    Assert.Empty(
      DrawnFootprint.UnclaimedOf(
        path,
        "#common",
        claimed,
        "OldY12Brick",
        "OldY12Band"
      )
    );
  }
}
