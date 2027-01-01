using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Pipes.Segments;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cold blast furnace's hearth part: the recipe that places it with its bottom stone, the bill of its fourteen stages, the 86 filler cells of its footprint,
/// the nozzle each tuyere draws, the taps that wake only when built and what a broken part returns.</summary>
[Collection("RccSettings")]
public class ColdBlastHearthTests {
  private const string Code = "iiex:furnace-coldblasthearth-n";
  private const string Brick = "game:refractorybrick-fired-tier1";
  private const string Common = "game:burnedbrick-*";
  private const string Stored = "game:burnedbrick-{brick}";
  private const string Mortar = "game:mortar";
  private const string Plate = "game:metalplate-iron";
  private const string Rod = "game:rod-iron";
  private const string Nails = "game:metalnailsandstrips-iron";
  private const string Bolt = "iiex:bolt";
  private const string CastTuyere = "iiex:cast-tuyere";
  private const string RivetedPipe = "iiex:pipe-riveted-straight-ns";
  private const string Hammer = "game:hammer-iron";
  private const string RivetingSet = "iiex:rivetingset-iron";

  private static JObject Json() =>
    DefinitionLayouts.Resolved(
      BlockColdBlastHearth.Definitions("iiex").Single()
    );

  private static JArray Stages() =>
    DefinitionStages.Of(BlockColdBlastHearth.Definitions("iiex").Single());

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  // Fails when a tap stage draws a group textured as a material it does not pay: iron under a stage that pays brick
  // and clay only, brick or clay under a stage that pays a plate only, or a paid material no group of the stage shows.
  [Fact]
  public void Tap_stages_draw_the_materials_they_pay() {
    JArray stages = Stages();
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "coldblasthearth.json"
        )
      )
    );
    var textures = (JObject)shape["textures"]!;

    JToken Group(string path) {
      JToken level = shape["elements"]!;
      JToken? found = null;
      foreach (string name in path.Split('/')) {
        found = level.Single(e => (string?)e["name"] == name);
        level = found["children"]!;
      }
      return found!;
    }

    // A trough's clay lining is stopping packed on the plate stage's trough, not a paid material.
    IEnumerable<string> Textures(JToken element) =>
      ((string?)element["name"])?.StartsWith("Lining") == true
        ? []
        : (
          element["faces"] is JObject faces
            ? faces.Properties().Select(f => (string)f.Value["texture"]!)
            : []
        )
          .Concat(((JArray?)element["children"] ?? []).SelectMany(Textures))
          .Distinct();

    string Kind(string texture) =>
      ((string)textures[texture[1..]]!).Contains("block/metal/")
        ? "metal"
        : "ceramic";

    foreach (
      int stage in new[]
      {
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.BackStone
        ),
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SlagNotch
        ),
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SlagNotchPlate
        ),
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.Timpstone
        ),
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.TimpPlate
        ),
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.IronTap
        ),
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.IronTapPlate
        ),
      }
    ) {
      HashSet<string> paid = Paid(stages[stage])
        .Keys.Select(code =>
          code.Contains("metal")
          || code.Contains("rod")
          || code.Contains("bolt")
            ? "metal"
            : "ceramic"
        )
        .ToHashSet();
      string[] groups =
      [
        .. ((JArray)stages[stage]["addElements"]!).Select(e => (string)e!),
      ];
      HashSet<string> drawn = groups
        .SelectMany(g => Textures(Group(g)))
        .Select(Kind)
        .ToHashSet();
      Assert.True(
        drawn.SetEquals(paid),
        $"stage {stage} draws {string.Join("+", drawn)}, pays {string.Join("+", paid)}"
      );
    }
  }

  // Fails when a stage pays another count of bricks, common bricks, mortar, clay, bolts or iron than the page's bill.
  [Fact]
  public void Stages_PayThePageBill() {
    JArray stages = Stages();

    Assert.Equal(14, stages.Count);
    Assert.Empty(Paid(stages[0]));
    Assert.Equal(
      new Dictionary<string, int> { [Stored] = 48, [Mortar] = 6 },
      Paid(stages[1])
    );
    Assert.Equal(
      new Dictionary<string, int> { [Stored] = 57, [Mortar] = 8 },
      Paid(stages[2])
    );
    foreach (
      int tuyere in new[]
      {
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.NorthTuyere
        ),
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SouthTuyere
        ),
      }
    ) {
      Assert.Equal(
        new Dictionary<string, int> {
          ["@(iiex:riveted-tuyere|iiex:cast-tuyere)"] = 1,
        },
        Paid(stages[tuyere])
      );
      Assert.Null(stages[tuyere]["tool"]);
    }
    Assert.Equal(
      new Dictionary<string, int> { [Plate] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.NorthNozzle
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> { [Plate] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.SouthNozzle
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> { [Stored] = 2, [Mortar] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.BackStone
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> {
        [Stored] = 2,
        ["game:clay-fire"] = 12,
        [Bolt] = 1,
      },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.SlagNotch
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> { [Plate] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.SlagNotchPlate
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> { [Stored] = 2, [Mortar] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.Timpstone
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> {
        [Plate] = 1,
        [Rod] = 1,
        ["game:clay-fire"] = ColdBlastHearthLayout.TimpClay,
      },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.TimpPlate
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> {
        [Stored] = 2,
        ["game:clay-fire"] = 12,
        [Bolt] = 1,
      },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.IronTap
          )
        ]
      )
    );
    Assert.Equal(
      new Dictionary<string, int> { [Plate] = 1 },
      Paid(
        stages[
          DefinitionStages.Index(
            BlockColdBlastHearth.Definitions,
            ColdblasthearthLayout.Stages.IronTapPlate
          )
        ]
      )
    );
  }

  // Fails when the grid recipe stops placing the hearth in one common brick colour: a colour without its recipe,
  // another count of bricks or mortar, a hammer in the bill, or an output that carries no colour or another than its bricks.
  [Fact]
  public void CommonBrick_RecipePerColourCarriesItsColour() {
    JToken[] recipes =
    [
      .. FurnaceRecipeDefinitions
        .Definitions("iiex")
        .Select(d => d.ToJson())
        .SelectMany(j => j is JArray a ? a : [j])
        .Where(r => (string?)r["output"]?["code"] == Code),
    ];

    Assert.Equal(
      ["black", "brown", "cream", "gray", "orange", "red", "tan"],
      recipes.Select(r => (string)r["output"]!["attributes"]!["brick"]!)
    );
    foreach (JToken recipe in recipes) {
      string colour = (string)recipe["output"]!["attributes"]!["brick"]!;
      Dictionary<string, int> paid = ((JObject)recipe["ingredients"]!)
        .Properties()
        .Where(p => p.Value["isTool"] is null)
        .ToDictionary(
          p => (string)p.Value["code"]!,
          p => (int?)p.Value["quantity"] ?? 1
        );

      Assert.Equal(
        new Dictionary<string, int> {
          [$"game:burnedbrick-{colour}"] = 58,
          [Mortar] = 8,
        },
        paid
      );
      Assert.DoesNotContain(
        ((JObject)recipe["ingredients"]!).Properties(),
        p => ((string?)p.Value["code"])?.StartsWith("game:hammer") == true
      );
    }
  }

  // Fails when a course after placing takes any kind of common brick, or the paid texture stops following the
  // colour stored under brick.
  [Fact]
  public void CommonBrick_CoursesTakeTheStoredColour() {
    foreach (int index in new[] { 1, 2 }) {
      JToken course = ((JArray)Stages()[index]["requireStacks"]!).Single(t =>
        ((string)t["code"]!).StartsWith("game:burnedbrick-")
      );

      Assert.Equal(Stored, (string?)course["code"]);
      Assert.Null(course["storeWildCard"]);
    }
    Assert.Equal(
      "common-{brick}",
      (string?)Json().SelectToken("$..paidTextures.common")
    );
  }

  // Fails when placing lays no bottom stone, or lays it in another colour than the stack carries: cream for a stack
  // with none or a colour no common brick has.
  [Theory]
  [InlineData("red", "red")]
  [InlineData(null, "cream")]
  [InlineData("blue", "cream")]
  public void Placing_lays_the_bottom_stone_in_the_stacks_colour(
    string? carried,
    string laid
  ) {
    BreakReturnsTests.Register();
    var (world, _, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Code,
      0,
      stack => {
        if (carried != null)
          stack.Attributes.SetString(BlockColdBlastHearth.BrickKey, carried);
      }
    );
    var furnace = (BlockEntityBlastFurnaceCold)world.GetBlockEntity(pos)!;

    Assert.Equal(laid, furnace.Brick);
    Assert.Equal(0, furnace.Stage);
    Assert.Contains("Stage1/*", furnace.DrawnElements());
  }

  private static (
    BlockEntityBlastFurnaceCold Furnace,
    TestWorld World,
    TestPlayer Player
  ) Stand(int completed) {
    BreakReturnsTests.Register();
    var (world, player, pos) = BreakReturnsTests.StandBlock(
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Code,
      completed,
      // A player south of the cell lands the hearth east: its pass-throughs lie east and west of it.
      aim: (_, player, pos, _) =>
        player.Entity.Pos.SetPos(pos.X + 0.5, pos.Y + 0.5, pos.Z + 5.5)
    );
    return (
      (BlockEntityBlastFurnaceCold)world.GetBlockEntity(pos)!,
      world,
      player
    );
  }

  private static BlockSelection Sel(BlockEntityBlastFurnaceCold furnace) =>
    new() { Position = furnace.Pos.Copy() };

  // Fails when a stage of the layout file draws other groups than the built shape is pruned to (mutant: an
  // element dropped from a stage of coldblasthearth.json).
  [Fact]
  public void The_layout_stages_draw_the_groups_the_built_shape_keeps() {
    JArray stages = Stages();

    Assert.Equal(ColdBlastHearthLayout.StageElements.Length, stages.Count);
    for (int i = 0; i < stages.Count; i++)
      Assert.Equal(
        ColdBlastHearthLayout.StageElements[i].Select(e => e[..^"/*".Length]),
        ((JArray)stages[i]["addElements"]!).Select(e => (string)e!)
      );
  }

  // Fails when a tuyere is drawn as the other kind than it was paid: a cast tuyere north drawn as the riveted pipe; or
  // when a nozzle is drawn before its own stage, or as the other kind than its tuyere.
  [Fact]
  public void Nozzle_DrawsThePaidTuyere() {
    var (furnace, world, player) = Stand(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.NorthTuyere
      ) - 1
    );
    world.World.Side.Returns(EnumAppSide.Server);

    player.Interact(
      furnace.Pos,
      new ItemStack(world.RegisterItem(CastTuyere), 1)
    );

    Assert.Equal(HearthPartStages.Cast, furnace.TuyereNorth);
    string[] drawn = furnace.DrawnElements();
    Assert.Contains("Stage3/TuyereWCast/*", drawn);
    Assert.DoesNotContain("Stage3/TuyereWRiveted/*", drawn);
    Assert.DoesNotContain("Stage3/TuyereECast/*", drawn);
    Assert.DoesNotContain("Stage4/NozzleWCast/*", drawn);
    Assert.DoesNotContain(
      "Stage3/TuyereWCast/*",
      ColdBlastHearthLayout.DrawnElements(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.NorthTuyere
        ) - 1,
        HearthPartStages.Cast,
        null
      )
    );
    string[] nozzled = ColdBlastHearthLayout.DrawnElements(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.NorthNozzle
      ),
      HearthPartStages.Cast,
      HearthPartStages.Riveted
    );
    Assert.Contains("Stage4/NozzleWCast/*", nozzled);
    Assert.DoesNotContain("Stage4/NozzleWRiveted/*", nozzled);
    Assert.DoesNotContain("Stage4/NozzleERiveted/*", nozzled);
    Assert.Contains(
      "Stage4/NozzleERiveted/*",
      ColdBlastHearthLayout.DrawnElements(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SouthNozzle
        ),
        HearthPartStages.Cast,
        HearthPartStages.Riveted
      )
    );
  }

  // Fails when a nozzle stage takes another tool than the wrench, takes no iron plate, or sets the nozzle of the
  // wrong side first.
  [Fact]
  public void Nozzle_stages_take_a_plate_at_the_wrench_west_then_east() {
    var (furnace, world, player) = Stand(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.NorthNozzle
      ) - 1
    );
    world.World.Side.Returns(EnumAppSide.Server);
    ItemSlot plate = Stock(world, player, 1, Plate, 2);
    Item wrenchItem = world.RegisterItem("game:wrench-iron");
    wrenchItem.Durability = 100;
    Item hammerItem = world.RegisterItem(Hammer);
    hammerItem.Durability = 100;

    player.Interact(furnace.Pos, new ItemStack(hammerItem, 1));
    Assert.Equal(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.NorthNozzle
      ) - 1,
      furnace.Stage
    );
    Assert.Equal(2, plate.StackSize);

    player.Interact(furnace.Pos, new ItemStack(wrenchItem, 1));
    Assert.Equal(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.NorthNozzle
      ),
      furnace.Stage
    );
    Assert.Equal(1, plate.StackSize);

    player.Interact(furnace.Pos, new ItemStack(wrenchItem, 1));
    Assert.Equal(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.SouthNozzle
      ),
      furnace.Stage
    );
    Assert.Equal(0, plate.StackSize);
  }

  private static ItemSlot Stock(
    TestWorld world,
    TestPlayer player,
    int index,
    string code,
    int count
  ) {
    ItemSlot slot = player.Player.InventoryManager.GetHotbarInventory()[index];
    slot.Itemstack = new ItemStack(world.RegisterItem(code), count);
    return slot;
  }

  // Fails when a tap course or a stone beside it takes another tool than the trowel, a tap plate another than the
  // wrench, the timp plate another than the hammer, or a click pays with the wrong tool.
  [Fact]
  public void Tap_courses_take_the_trowel_and_their_plates_the_wrench() {
    var (furnace, world, player) = Stand(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.BackStone
      ) - 1
    );
    world.World.Side.Returns(EnumAppSide.Server);
    ItemSlot brick = Stock(world, player, 1, "game:burnedbrick-cream", 8);
    ItemSlot clay = Stock(world, player, 2, "game:clay-fire", 25);
    ItemSlot mortar = Stock(world, player, 3, Mortar, 2);
    ItemSlot plate = Stock(world, player, 4, Plate, 3);
    ItemSlot rod = Stock(world, player, 5, Rod, 2);
    ItemSlot bolt = Stock(world, player, 6, Bolt, 2);
    ItemStack Tool(string code) {
      Item item = world.RegisterItem(code);
      item.Durability = 100;
      return new ItemStack(item, 1);
    }
    ItemStack trowel = Tool("iiex:trowel-iron");
    ItemStack chisel = Tool("game:chisel-iron");
    ItemStack hammer = Tool(Hammer);
    ItemStack wrench = Tool("game:wrench-iron");
    int[] Left() =>
      [
        brick.StackSize,
        clay.StackSize,
        mortar.StackSize,
        plate.StackSize,
        rod.StackSize,
        bolt.StackSize,
      ];
    void Pays(ItemStack tool, int stage, params int[] left) {
      foreach (ItemStack other in new[] { trowel, chisel, hammer, wrench }) {
        if (other == tool)
          continue;
        int[] was = Left();
        player.Interact(furnace.Pos, other);
        Assert.Equal(stage - 1, furnace.Stage);
        Assert.Equal(was, Left());
      }
      player.Interact(furnace.Pos, tool);
      Assert.Equal(stage, furnace.Stage);
      Assert.Equal(left, Left());
    }

    Pays(
      trowel,
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.BackStone
      ),
      6,
      25,
      1,
      3,
      2,
      2
    );
    Pays(
      trowel,
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.SlagNotch
      ),
      4,
      13,
      1,
      3,
      2,
      1
    );
    Pays(
      wrench,
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.SlagNotchPlate
      ),
      4,
      13,
      1,
      2,
      2,
      1
    );
    Pays(
      trowel,
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.Timpstone
      ),
      2,
      13,
      0,
      2,
      2,
      1
    );
    Pays(
      hammer,
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.TimpPlate
      ),
      2,
      12,
      0,
      1,
      1,
      1
    );
    Pays(
      trowel,
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.IronTap
      ),
      0,
      0,
      0,
      1,
      1,
      0
    );
    Pays(
      wrench,
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.IronTapPlate
      ),
      0,
      0,
      0,
      0,
      1,
      0
    );
    Assert.True(furnace.IsConstructed);
  }

  // Fails when a cell of the 7x5x3 block is dropped from the footprint or one that is not the drawing's is added.
  [Fact]
  public void Footprint_IsTheDrawing() {
    var expected = new HashSet<(int, int, int)>(
      from x in Enumerable.Range(-3, 7)
      from y in Enumerable.Range(0, 3)
      from z in Enumerable.Range(-2, 5)
      where (x, y, z) != (0, 0, 0)
      where !(y < 2 && System.Math.Abs(x) == 3 && System.Math.Abs(z) < 2)
      where !(y == 1 && z == 0 && System.Math.Abs(x) != 2)
      where !(y == 2 && z == 0 && System.Math.Abs(x) < 2)
      select (x, y, z)
    );

    var cells = BlockColdBlastHearth
      .Footprint.Select(c => (c.X, c.Y, c.Z))
      .ToList();

    Assert.Equal(86, cells.Count);
    Assert.Equal(expected, cells.ToHashSet());
  }

  // The eight cells of the 95 cell footprint the arches gave up.
  private static IEnumerable<(int X, int Y, int Z)> Jambs() =>
    from x in new[] { -3, 3 }
    from y in new[] { 0, 1 }
    from z in new[] { -1, 1 }
    select (x, y, z);

  // Another machine of one filler cell, the offset in world axes.
  private sealed class OtherMachine(int x, int z) : Block, IFillerHost {
    public JsonObject? FillerOffsets =>
      new(JToken.Parse($"[{{ \"x\": {x}, \"y\": 0, \"z\": {z} }}]"));
    public int StructureAngle => 0;
  }

  // Fails when the load pass keeps a jamb filler of a hearth laid with 95 cells, at any stage, or clears a cell the
  // hearth still reserves or another machine's (mutants: a jamb in the footprint; ClearUnreserved clearing every cell).
  [Fact]
  public void LoadPass_FreesTheJambsAndKeepsAnothersFiller() {
    for (
      int completed = 0;
      completed <= DefinitionStages.Last(BlockColdBlastHearth.Definitions);
      completed++
    ) {
      var (furnace, world, _) = Stand(completed);
      BlockPos[] jambs = [.. Jambs().Select(c => Cell(furnace, c.X, c.Y, c.Z))];
      foreach (BlockPos at in jambs)
        world.PlaceFiller(at, null, furnace.Pos);

      BlockPos other = Cell(furnace, 5, 0, 1);
      BlockPos beside = Cell(furnace, 4, 0, 1);
      world.Place(
        other,
        TestBlocks.Configure(
          new OtherMachine(beside.X - other.X, beside.Z - other.Z),
          "test:othermachine",
          777
        )
      );
      world.PlaceFiller(beside, null, other);
      BlockPos[] kept =
      [
        .. BlockColdBlastHearth.Footprint.Select(c =>
          Cell(furnace, c.X, c.Y, c.Z)
        ),
      ];

      LoadPass.Run(world, [furnace.Pos, beside, .. jambs, .. kept]);

      Assert.All(jambs, at => Assert.Equal(0, world.Accessor.GetBlock(at).Id));
      Assert.Equal(other, FillerAt(world, beside)?.Principal);
      Assert.All(
        kept,
        at => Assert.Equal(furnace.Pos, FillerAt(world, at)?.Principal)
      );
      Assert.Equal(completed, furnace.Stage);
    }
  }

  private static BlockEntityStructureFiller? FillerAt(
    TestWorld world,
    BlockPos at
  ) => world.Accessor.GetBlockEntity(at) as BlockEntityStructureFiller;

  // Fails when a cell beside an arch still holds a filler, so no block goes there (mutant: one jamb back in Draw and
  // the footprint), or when a tap no longer pours into the canal under its spout with those cells taken.
  [Fact]
  public void ArchCells_TakeBlocksAndBothTapsStillPour() {
    var (furnace, world, _) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem("game:ingot-iron", 1500f);
    Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 778);
    FurnaceTapHole[] holes = [furnace.IronHole, furnace.SlagHole];
    var canals = new Dictionary<BlockPos, BlockEntityMoltenCanalStart>();

    foreach (
      BlockPos at in from x in new[] { -3, 3 }
                     from y in new[] { 0, 1 }
                     from z in new[] { -1, 0, 1 }
                     select Cell(furnace, x, y, z)
    ) {
      Assert.Equal(0, world.Accessor.GetBlock(at).Id);
      if (!holes.Any(h => at.Equals(h.SpoutPos()))) {
        world.Place(at, rock);
        continue;
      }
      var canal = new BlockEntityMoltenCanalStart {
        Block = TestBlocks.Configure(
          new Block(),
          "smex:moltencanalstart-ns",
          4,
          ("type", "start"),
          ("orientation", "ns")
        ),
      };
      world.Place(at, canal.Block, canal);
      world.Attach(canal);
      canals.Add(at, canal);
    }

    Assert.Equal(2, canals.Count);
    foreach (FurnaceTapHole hole in holes) {
      hole.SetPlugged(false);
      int accepted = hole.TryPourMetal(
        new ItemStack(
          world.World.GetItem(new AssetLocation("game:ingot-iron"))!,
          20
        ),
        1400f
      );

      Assert.True(accepted > 0);
      Assert.True(canals[hole.SpoutPos()!].CellAmount > 0);
    }
  }

  // Fails when the load pass over a lit hearth laid with 95 cells takes a blast port or the fire or leaves the
  // furnace unwhole, in four turns with the top turned against it (mutant: ClearUnreserved clearing every cell).
  [Theory]
  [InlineData("north")]
  [InlineData("west")]
  [InlineData("south")]
  [InlineData("east")]
  public void LoadPass_LeavesALitFurnaceWholeAndBlown(string side) {
    var scene = new ColdBlastFurnaceRig(side: side, topQuarter: 2)
      .PressuriseBlast()
      .BlowIn()
      .RunLive(10);
    // The stand-ins took the filler's code; the rig's attributes hold no filler cells.
    scene.World.Register(scene.World.Filler);
    scene.Core.Block.Attributes = new JsonObject(Json()["attributes"]!);
    BlockPos core = scene.Core.Pos;
    BlockPos[] jambs =
    [
      .. Jambs().Select(c => scene.Structure.Cell(c.X, c.Y, c.Z)),
    ];
    foreach (BlockPos at in jambs)
      scene.World.PlaceFiller(at, null, core);
    BlockPos[] ports =
    [
      scene.Structure.Cell(0, 2, -2),
      scene.Structure.Cell(0, 2, 2),
    ];
    var before = (
      scene.Core.ShaftChargeUnits,
      scene.Core.Pool.LiquidIronUnits,
      scene.Core.Pool.LiquidSlagUnits
    );

    LoadPass.Run(scene.World, [core, .. jambs, .. ports]);

    Assert.All(
      jambs,
      at => Assert.Equal(0, scene.World.Accessor.GetBlock(at).Id)
    );
    Assert.All(
      ports,
      at => {
        Assert.Equal(core, FillerAt(scene.World, at)?.Principal);
        Assert.NotNull(scene.World.NetworkAt(at));
      }
    );
    Assert.Equal(
      before,
      (
        scene.Core.ShaftChargeUnits,
        scene.Core.Pool.LiquidIronUnits,
        scene.Core.Pool.LiquidSlagUnits
      )
    );
    scene.RunLive(10);
    Assert.True(scene.Core.StructureComplete);
    Assert.True(scene.Core.BlownIn);
  }

  // Fails when a tap's control is live below the stage that builds it, or still hidden once that stage is paid:
  // the iron tap and the slag notch would answer a part still being built, or a built tap would not answer.
  [Fact]
  public void Taps_WorkOnlyBuilt() {
    JToken[] rows =
    [
      .. Json()
        .SelectTokens("$.attributes.controls[*]")
        .Where(r => (string?)r["kind"] == "control"),
    ];

    Assert.Equal(2, rows.Length);
    Assert.Equal(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.IronTap
      ),
      (int)rows.Single(r => (string?)r["id"] == "irontap")["stage"]!
    );
    Assert.Equal(
      DefinitionStages.Index(
        BlockColdBlastHearth.Definitions,
        ColdblasthearthLayout.Stages.SlagNotch
      ),
      (int)rows.Single(r => (string?)r["id"] == "slagnotch")["stage"]!
    );
    foreach (
      (string control, string canal) in new[]
      {
        (BlockColdBlastHearth.IronTapControl, "Stage7/IronTapCanal/*"),
        (BlockColdBlastHearth.SlagNotchControl, "Stage5/SlagTapCanal/*"),
      }
    ) {
      int built = System.Array.FindIndex(
        ColdBlastHearthLayout.StageElements,
        e => e.Any(g => canal.StartsWith(g[..^1]))
      );
      ExRightClickConstructable before = Stand(built - 1)
        .Furnace.GetBehavior<ExRightClickConstructable>()!;
      ExRightClickConstructable after = Stand(built)
        .Furnace.GetBehavior<ExRightClickConstructable>()!;

      Assert.Equal(ControlState.Hidden, before.StateOf(control));
      Assert.Null(after.StateOf(control));
    }
  }

  // Fails when a broken part returns no bricks, mortar or kit, returns a lost code whole, or returns the part without
  // the colour its bottom stone was laid in.
  [Fact]
  public void Break_DropsSetMetalAsBits() {
    const int completed = 2;
    var (furnace, world, player) = Stand(completed);
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        furnace.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.StoredWildCards["brick"] = "red";
    foreach (
      string code in new[] { Brick, Mortar, "game:burnedbrick-red", Code }
    )
      world.RegisterItem(code);

    world.Accessor.BreakBlock(furnace.Pos, player.Player);

    float ratio = IiexValues.RccBrokenDropsRatio;
    int Count(string code) =>
      world
        .Drops.Where(s => s.Collectible.Code.ToString() == code)
        .Sum(s => s.StackSize);
    Assert.Equal(1, Count(Code));
    Assert.Equal(
      "red",
      world
        .Drops.Single(s => s.Collectible.Code.ToString() == Code)
        .Attributes.GetString(BlockColdBlastHearth.BrickKey)
    );
    foreach (
      (string code, int[] paid) in new[]
      {
        ("game:burnedbrick-red", new[] { 48, 57 }),
        (Mortar, new[] { 6, 8 }),
      }
    )
      Assert.InRange(
        Count(code),
        paid.Sum(n => (int)System.Math.Floor(n * ratio)),
        paid.Sum(n => (int)System.Math.Ceiling(n * ratio))
      );
    Assert.Equal(0, Count(Brick));
    Assert.DoesNotContain(
      world.Drops,
      s => s.Collectible.Code.Path.StartsWith("ingot")
    );
  }

  private static BlockPos Cell(
    BlockEntityBlastFurnaceCold furnace,
    int x,
    int y,
    int z
  ) =>
    ExOrientation.GlobalPos(
      furnace.Pos,
      x,
      y,
      z,
      ExOrientation.AngleFromSide(furnace.Block.Variant["side"])
    );

  private static BlockEntityBlastFurnaceCold Built() {
    var (furnace, world, _) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    return furnace;
  }

  private static string Look(
    BlockEntityBlastFurnaceCold furnace,
    TestPlayer player,
    BlockPos cell
  ) {
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = cell.Copy() }
    );
    var text = new StringBuilder();
    furnace.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  // The info read with the player aimed at the hole's control box: the iron tap's or the slag notch's.
  private static string Look(
    BlockEntityBlastFurnaceCold furnace,
    TestPlayer player,
    FurnaceTapHole hole
  ) {
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = hole.Pos.Copy(),
        SelectionBoxId =
          hole == furnace.IronHole
            ? BlockColdBlastHearth.IronTapControl
            : BlockColdBlastHearth.SlagNotchControl,
      }
    );
    var text = new StringBuilder();
    furnace.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  private static (
    BlockEntityBlastFurnaceCold Furnace,
    TestWorld World,
    TestPlayer Player
  ) Readable(int completed) {
    var stood = Stand(completed);
    stood.World.World.ElapsedMilliseconds.Returns(10000L);
    ReflectionHelpers.SetProperty(
      stood.Furnace,
      nameof(stood.Furnace.StructureComplete),
      true
    );
    foreach (string metal in new[] { "pigiron", "slag" })
      stood.World.RegisterItem(
        MetalRegistry.MoltenItemOf(metal).ToString(),
        1500f
      );
    HearthRig.Register(stood.World, "iiex:hearthmetal-pigiron", 70);
    ReflectionHelpers.Invoke(stood.Furnace, "PoolIntoHearth", 80, 40);
    return stood;
  }

  // Fails when a plug is drawn before its tap's stage, kept after the hole opens, or left out while the hole stands
  // stopped (mutant: the iron plug guard drops its stage test, the slag plug ignores its flag).
  [Fact]
  public void Plugs_are_drawn_while_their_holes_stand_stopped() {
    string[] DrawnAt(int stage, bool iron, bool slag) =>
      ColdBlastHearthLayout.DrawnElements(stage, null, null, 0, iron, slag);

    Assert.DoesNotContain(
      "IronClayPlug/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.IronTap
        ) - 1,
        true,
        true
      )
    );
    Assert.Contains(
      "IronClayPlug/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.IronTap
        ),
        true,
        false
      )
    );
    Assert.DoesNotContain(
      "IronClayPlug/*",
      DrawnAt(
        DefinitionStages.Last(BlockColdBlastHearth.Definitions),
        false,
        true
      )
    );
    Assert.DoesNotContain(
      "SlagClayPlug/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SlagNotch
        ) - 1,
        true,
        true
      )
    );
    Assert.Contains(
      "SlagClayPlug/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SlagNotch
        ),
        false,
        true
      )
    );
    Assert.DoesNotContain(
      "SlagClayPlug/*",
      DrawnAt(
        DefinitionStages.Last(BlockColdBlastHearth.Definitions),
        true,
        false
      )
    );
  }

  // Fails when a clay breast is drawn before its tap's course or missing from it (mutant: a breast group dropped from
  // its stage).
  [Fact]
  public void Breasts_are_laid_with_their_tap_courses() {
    string[] DrawnAt(int stage) =>
      ColdBlastHearthLayout.DrawnElements(stage, null, null);

    Assert.DoesNotContain(
      "Stage5/SlagBreast/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SlagNotch
        ) - 1
      )
    );
    Assert.Contains(
      "Stage5/SlagBreast/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.SlagNotch
        )
      )
    );
    Assert.DoesNotContain(
      "Stage7/IronBreast/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.IronTap
        ) - 1
      )
    );
    Assert.Contains(
      "Stage7/IronBreast/*",
      DrawnAt(
        DefinitionStages.Index(
          BlockColdBlastHearth.Definitions,
          ColdblasthearthLayout.Stages.IronTap
        )
      )
    );
  }

  // Fails when the hearth's mesh key ignores a plug, so a pulled plug keeps its cached mesh (mutant: MeshKey drops
  // the iron or the slag plug state, or DrawnElements is handed no plug state).
  [Fact]
  public void Pulling_a_plug_changes_the_mesh_and_the_drawn_elements() {
    var (furnace, _, _) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    string key = furnace.MeshKey;
    Assert.Contains("IronClayPlug/*", furnace.DrawnElements());
    Assert.Contains("SlagClayPlug/*", furnace.DrawnElements());

    furnace.IronHole.SetPlugged(false);
    string ironPulled = furnace.MeshKey;
    Assert.NotEqual(key, ironPulled);
    Assert.DoesNotContain("IronClayPlug/*", furnace.DrawnElements());
    Assert.Contains("SlagClayPlug/*", furnace.DrawnElements());

    furnace.SlagHole.SetPlugged(false);
    Assert.NotEqual(ironPulled, furnace.MeshKey);
    Assert.DoesNotContain("SlagClayPlug/*", furnace.DrawnElements());
  }

  // Fails when the taps line leaves the readings (mutant: Taps null), reads one tap only, or changes with the cell
  // looked at while both taps stand plugged and nothing is under either; the slag notch adds its notch line alone.
  [Fact]
  public void EveryCell_ReadsBothTapsInOneLineAfterTheState() {
    var (furnace, _, player) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );

    string iron = Look(furnace, player, furnace.IronHole);
    string slag = Look(furnace, player, furnace.SlagHole);
    string body = Look(furnace, player, Cell(furnace, 1, 1, 0));

    Assert.Contains("tapnocoke", body);
    Assert.Contains(IiexLang.BfInfoTaps, body);
    Assert.Equal(body, iron);
    Assert.Equal(
      body,
      slag.Replace(IiexLang.BfInfoNotchunder + Environment.NewLine, "")
    );
    Assert.DoesNotContain(IiexLang.TapErrNocanal, body);
  }

  // Fails when the notch line reads by cell, not the aimed box, or misreads the slag (mutants: TapControls not overridden,
  // AppendNotchLine not called, LiquidSlagUnits for LiquidSlagAbove, the under branch dropped, the plug test flipped).
  [Fact]
  public void A_look_at_the_slag_notch_names_the_slag_over_it_or_the_pool_under_it() {
    var (furnace, world, player) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    BlockPos cell = furnace.SlagHole.Pos;
    CuboidfWithId notch = world
      .Accessor.GetBlock(cell)
      .GetSelectionBoxes(world.Accessor, cell)
      .OfType<CuboidfWithId>()
      .Single(b => b.Id == BlockColdBlastHearth.SlagNotchControl);
    Vec3d at = new(
      cell.X + (notch.X1 + notch.X2) / 2.0,
      cell.Y + (notch.Y1 + notch.Y2) / 2.0,
      cell.Z + (notch.Z1 + notch.Z2) / 2.0
    );
    Vec3d from = at.AddCopy(
      (at.X - cell.X - 0.5) * 8.0,
      0.0,
      (at.Z - cell.Z - 0.5) * 8.0
    );
    BlockSelection? aimed = new AABBIntersectionTest(
      new BellyHelveAimTests.Sight(world)
    ).GetSelectedBlock(from, at);
    Assert.Equal(BlockColdBlastHearth.SlagNotchControl, aimed?.SelectionBoxId);

    string Read(BlockSelection look) {
      player.Player.CurrentBlockSelection.Returns(look);
      ReflectionHelpers.SetField(furnace, "_cachedInfoText", null);
      TestLang.Service.ClearReceivedCalls();
      var text = new StringBuilder();
      furnace.GetBlockInfo(player.Player, text);
      return text.ToString();
    }
    void AssertNamed(string key, int units) =>
      TestLang
        .Service.Received()
        .Get(key, Arg.Is<object[]>(a => a.Length == 1 && (int)a[0] == units));

    Assert.Contains(IiexLang.BfInfoNotchunder, Read(aimed!));

    HearthPool pool = furnace.Pool;
    int cells = furnace.PoolCells.Count;
    int underNotch =
      (IiexValues.HearthSlagSpoutBand - pool.FloorBand)
      * cells
      * pool.UnitsPerBand;
    pool.AddLiquid(
      PoolMaterial.Slag,
      underNotch - pool.TotalUnits + 200,
      1500f
    );
    int over = pool.LiquidSlagAbove(IiexValues.HearthSlagSpoutBand, cells);
    Assert.Equal(200, over);
    Assert.True(pool.LiquidSlagUnits > over);

    string plugged = Read(aimed!);
    Assert.DoesNotContain(IiexLang.BfInfoNotchunder, plugged);
    Assert.DoesNotContain(IiexLang.BfInfoNotchstands, plugged);
    AssertNamed(IiexLang.BfInfoNotchruns, over);

    furnace.SlagHole.SetPlugged(false);
    string open = Read(aimed!);
    Assert.DoesNotContain(IiexLang.BfInfoNotchruns, open);
    AssertNamed(IiexLang.BfInfoNotchstands, over);

    string body = Read(new BlockSelection { Position = cell.Copy() });
    Assert.DoesNotContain("bf-info-notch", body);
  }

  // Fails when the missing canal is not named on an open tap, or is named on a plugged one or over a canal start.
  [Fact]
  public void OpenTap_WithNothingUnderIt_SaysSo() {
    var (furnace, world, player) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    FurnaceTapHole hole = furnace.IronHole;

    // The test language echoes the key, so the state's word is read off the call.
    void AssertNames(string state) =>
      TestLang
        .Service.Received()
        .Get(
          IiexLang.BfInfoTaps,
          Arg.Is<object[]>(a => a.Length == 2 && (string)a[0] == state)
        );

    TestLang.Service.ClearReceivedCalls();
    Assert.DoesNotContain(IiexLang.TapErrNocanal, Look(furnace, player, hole));
    AssertNames(IiexLang.TapClosed);
    hole.SetPlugged(false);
    world.World.ElapsedMilliseconds.Returns(12000L);
    TestLang.Service.ClearReceivedCalls();
    Assert.Contains(IiexLang.TapErrNocanal, Look(furnace, player, hole));
    AssertNames(IiexLang.TapOpen);
    world.World.ElapsedMilliseconds.Returns(14000L);
    var canal = new BlockEntityMoltenCanalStart();
    world.Place(
      hole.SpoutPos()!,
      TestBlocks.Configure(new Block(), "iiex:canalstart", 90),
      canal
    );
    Assert.DoesNotContain(IiexLang.TapErrNocanal, Look(furnace, player, hole));
  }

  private static readonly string PigIron = MetalRegistry
    .MoltenItemOf("pigiron")
    .ToString();

  private static void LadleUnder(
    TestWorld world,
    FurnaceTapHole hole,
    string metal,
    int units
  ) {
    world.RegisterItem("game:ingot-copper", 1084f);
    var ladle = new BlockEntityShankLadle {
      Pos = hole.SpoutPos()!.Copy(),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-shankladle-riveted-dried-n",
        95
      ),
    };
    world.Place(ladle.Pos, ladle.Block, ladle);
    world.Attach(ladle);
    int amount = units;
    ladle.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    ladle.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, metal, 1300f)!,
      ref amount,
      1300f
    );
  }

  private static void AssertFurnaceWaits(
    string text,
    string key,
    params string[] names
  ) {
    Assert.Contains(key, text);
    TestLang
      .Service.Received(1)
      .Get(
        key,
        Arg.Is<object[]>(a =>
          a.Length >= names.Length
          && names.Select((n, i) => (string)a[i] == n).All(same => same)
        )
      );
  }

  // Fails when the open tap names the two metals the wrong way round (mutant: the offered and the held name swapped).
  [Fact]
  public void OpenTap_OverALadleOfAnotherMetal_NamesBothMetals() {
    var (furnace, world, player) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    FurnaceTapHole hole = furnace.IronHole;
    hole.SetPlugged(false);
    LadleUnder(world, hole, "game:ingot-copper", 20);
    TestLang.Service.ClearReceivedCalls();

    string text = Look(furnace, player, hole);

    AssertFurnaceWaits(
      text,
      IiexLang.LadleWaitsFurnaceMetal,
      MoltenMetal.DisplayName(PigIron),
      MoltenMetal.DisplayName("game:ingot-copper")
    );
  }

  // Fails when a full ladle of the offered metal says nothing at the tap (mutant: the full branch dropped).
  [Fact]
  public void OpenTap_OverAFullLadle_NamesTheOfferedMetal() {
    var (furnace, world, player) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    FurnaceTapHole hole = furnace.IronHole;
    hole.SetPlugged(false);
    LadleUnder(world, hole, PigIron, IiexValues.ShankLadleMaxUnits);
    TestLang.Service.ClearReceivedCalls();

    string text = Look(furnace, player, hole);

    AssertFurnaceWaits(
      text,
      IiexLang.LadleWaitsFurnaceFull,
      MoltenMetal.DisplayName(PigIron)
    );
    Assert.DoesNotContain(IiexLang.LadleWaitsFurnaceMetal, text);
  }

  // Fails when a line prints for a ladle that takes the metal, or at a plugged tap (mutant: the lines printed whenever a
  // ladle stands under the spout, or the plug test dropped).
  [Fact]
  public void Tap_PrintsNoWaitingLine_WhenTheLadleTakesTheMetalOrTheTapIsPlugged() {
    var (furnace, world, player) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    FurnaceTapHole hole = furnace.IronHole;
    LadleUnder(world, hole, "game:ingot-copper", 20);

    string plugged = Look(furnace, player, hole);
    var (taking, takingWorld, takingPlayer) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    takingWorld.RegisterItem("game:ingot-copper", 1084f);
    taking.IronHole.SetPlugged(false);
    LadleUnder(takingWorld, taking.IronHole, PigIron, 20);
    string accepting = Look(taking, takingPlayer, taking.IronHole);

    Assert.DoesNotContain("iiex:ladle-waits", plugged);
    Assert.DoesNotContain("iiex:ladle-waits", accepting);
  }

  // Fails when a part still being built shows a tap it has not finished.
  [Fact]
  public void UnbuiltHearth_ShowsNoTapLines() {
    var (furnace, _, player) = Readable(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions) - 1
    );

    Assert.DoesNotContain("iiex:tap-", Look(furnace, player, furnace.IronHole));
  }

  // Stands in for the construction, which takes every click on an unbuilt part.
  private sealed class TakesEveryClick(Block block) : BlockBehavior(block) {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) {
      handling = EnumHandling.PreventDefault;
      return true;
    }
  }

  // Fails when the client passes a charge offered to an unbuilt hearth, so the server never says why, or the
  // construction takes it first (mutant: "unbuilt" registered as a rule).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void UnbuiltHearth_TakesAChargeClick(bool client) {
    var world = new TestWorld();
    var furnace = new BlockEntityBlastFurnaceCold {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockColdBlastHearth(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("type", "coldblasthearth"),
        ("side", "north")
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    PuddlingHearthBuildTests.Unbuild(furnace);
    furnace.Block.BlockBehaviors = [new TakesEveryClick(furnace.Block)];
    furnace.Block.CollectibleBehaviors = [.. furnace.Block.BlockBehaviors];
    world.World.Side.Returns(client ? EnumAppSide.Client : EnumAppSide.Server);
    var player = world.Player();
    player.Hold(new ItemStack(world.RegisterItem("game:coke")));

    Assert.True(
      furnace.Block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = furnace.Pos.Copy() }
      )
    );
    if (!client)
      player.ServerPlayer!.Received(1).SendIngameError("iiex-hearth-unbuilt");
  }

  // Fails when the construction takes a charge offered to an unbuilt cupola hearth before it is refused (mutant:
  // "unbuilt" registered as a rule).
  [Fact]
  public void UnbuiltCupolaHearth_RefusesACharge() {
    var world = new TestWorld();
    var furnace = new BlockEntityCupolaFurnace {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockCupolaHearth(),
        "iiex:furnace-cupolahearth-n",
        1,
        ("type", "cupolahearth"),
        ("side", "north")
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    PuddlingHearthBuildTests.Unbuild(furnace);
    furnace.Block.BlockBehaviors = [new TakesEveryClick(furnace.Block)];
    furnace.Block.CollectibleBehaviors = [.. furnace.Block.BlockBehaviors];
    var player = world.Player();
    player.Hold(new ItemStack(world.RegisterItem("game:coke")));

    furnace.Block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = furnace.Pos.Copy() }
    );

    player.ServerPlayer!.Received(1).SendIngameError("iiex-hearth-unbuilt");
  }

  // Fails when a built hearth takes a click with an item away from its tap-holes, or passes an empty hand there.
  [Theory]
  [InlineData(true, true)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(false, false)]
  public void AnUnusedItem_PassesTheBuiltHearth(bool client, bool holding) {
    var (furnace, world, player) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(client ? EnumAppSide.Client : EnumAppSide.Server);
    if (holding)
      player.Hold(new ItemStack(world.RegisterItem("game:stick")));

    Assert.Equal(
      !holding,
      furnace.Block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection { Position = furnace.Pos.Copy() }
      )
    );
  }

  // Fails when the pose names the hit cell, not the spout, or the cold blast copy gives no pose: the ghost stands in
  // the tap-hole's face while the ladle parks under the spout.
  [Theory]
  [InlineData("iron")]
  [InlineData("slag")]
  public void Ladle_PreviewsAtTheSpoutCell(string hole) {
    var (furnace, world, player) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    Block ladle = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      3,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );
    world.Register(ladle);
    player.Hold(new ItemStack(ladle));
    FurnaceTapHole tap = hole == "iron" ? furnace.IronHole : furnace.SlagHole;
    var block = (IFillerInteractionTarget)furnace.Block;

    var pose = block.ParkedPose(
      world.World,
      player.Player,
      new BlockSelection { Position = tap.Pos.Copy(), Face = BlockFacing.UP }
    );

    Assert.Equal(tap.SpoutPos(), pose!.Value.Cell);
    Assert.NotEqual(tap.Pos, pose.Value.Cell);
    Assert.Same(ladle, pose.Value.Placed);
    Assert.Null(pose.Value.Refusal);
  }

  // Fails when TapAt is not overridden: a part cell of the hearth then answers null and the furnace finds no tap.
  [Fact]
  public void TapAt_ReturnsTheHearthHole() {
    BlockEntityBlastFurnaceCold furnace = Built();
    BlockPos iron = Cell(furnace, 2, 1, 0);
    BlockPos slag = Cell(furnace, -2, 1, 0);

    Assert.Equal(iron, furnace.IronHole.Pos);
    Assert.Equal(slag, furnace.SlagHole.Pos);
    Assert.Same(furnace.IronHole, furnace.TapAt(iron));
    Assert.Same(furnace.SlagHole, furnace.TapAt(slag));
    Assert.Null(furnace.TapAt(Cell(furnace, 1, 1, 0)));
    Assert.True(furnace.IronHole.IsPlugged);
    Assert.True(furnace.SlagHole.IsPlugged);
  }

  // Fails when a built hearth sends a click on the iron tap to the construction payment: the rabble then opens
  // nothing, or the plug flag is left set.
  [Fact]
  public void Rabble_OpensTheIronTap() {
    var (furnace, world, player) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    player.Hold(
      new ItemStack(
        world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.RabbleCode)
      )
    );

    bool handled = (
      (IFillerInteractionTarget)furnace.Block
    ).OnFillerInteractStart(
      world.World,
      player.Player,
      Sel(furnace),
      furnace.IronHole.Pos
    );

    Assert.True(handled);
    Assert.False(furnace.IronHole.IsPlugged);
    Assert.True(furnace.SlagHole.IsPlugged);
  }

  // Fails when the tap's own box stops answering: a click on the iron tap's id then leaves it plugged, or its help
  // is empty.
  [Fact]
  public void TapBox_AtATapCell_OpensTheTapAndShowsItsHelp() {
    var (furnace, world, player) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    player.Hold(
      new ItemStack(
        world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.RabbleCode)
      )
    );
    var block = (IFillerInteractionTarget)furnace.Block;
    BlockSelection tap = Sel(furnace);
    tap.SelectionBoxId = BlockColdBlastHearth.IronTapControl;

    bool handled = block.OnFillerInteractStart(
      world.World,
      player.Player,
      tap,
      furnace.IronHole.Pos
    );

    Assert.True(handled);
    Assert.False(furnace.IronHole.IsPlugged);
    Assert.NotEmpty(
      block.GetFillerInteractionHelp(
        world.World,
        tap,
        player.Player,
        furnace.IronHole.Pos
      )
    );
  }

  // Fails when a pouring hole draws no surface on its trough, or draws it short of the cell inside the hole, past the
  // lip, off the lining's top or after the pour has stopped (mutation: the spout's run ended at the wall's face).
  [Theory]
  [InlineData("IronTrough", "iron", 16f)]
  [InlineData("SlagTrough", "slag", 0f)]
  public void Pour_LaysASurfaceOnTheTroughFromInsideTheHoleToTheLip(
    string trough,
    string hole,
    float holeZ
  ) {
    var (furnace, world, _) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem("game:ingot-iron", 1500f);
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        4,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    FurnaceTapHole tap = hole == "iron" ? furnace.IronHole : furnace.SlagHole;
    world.Place(tap.SpoutPos()!, start.Block, start);
    world.Attach(start);
    tap.SetPlugged(false);
    Assert.Null(tap.Surface);

    tap.TryPourMetal(
      new ItemStack(
        world.World.GetItem(new AssetLocation("game:ingot-iron"))!,
        20
      ),
      1400f
    );

    JToken lining = JObject
      .Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "furnace",
            "coldblasthearth.json"
          )
        )
      )
      .SelectToken(
        $"$..children[?(@.name=='{trough}')].children[?(@.name=='LiningFloor')].to"
      )!;
    var spout = (MoltenSpout)
      ReflectionHelpers.GetField(
        MoltenFlowGuards.PortStream(tap, "_port"),
        "_fixedSpout"
      )!;
    Cuboidf surface = tap.Surface!;
    Assert.Equal(
      spout.Lip.Z + (spout.Lip.Z < 0 ? -spout.Depth : spout.Depth) / 2f,
      spout.Lip.Z < 0 ? surface.Z1 : surface.Z2
    );
    Assert.Equal(holeZ, spout.Lip.Z < 0 ? surface.Z2 : surface.Z1);
    Assert.Equal((float)lining[1]! - 16f, surface.Y1);
    Assert.Equal(spout.SurfaceY, surface.Y2);

    tap.EndPour();
    Assert.Null(tap.Surface);
  }

  // The iron trough's far end lies two cells less half a voxel from its spout's lip, in voxels.
  private const float TroughEndToLip = 31.5f;

  // Fails when a spout sits off the drawing's or lands the pour short: the lip then leaves the shape's trough end, or
  // the stream's bottom face stays in the tap's own cell and never reaches the canal start in the cell below.
  [Fact]
  public void Drain_PoursAtTheSpout() {
    var (furnace, world, _) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem("game:ingot-iron", 1500f);
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        4,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    BlockPos spout = Cell(furnace, 3, 0, 0);
    world.Place(spout, start.Block, start);
    world.Attach(start);
    furnace.IronHole.SetPlugged(false);

    int accepted = furnace.IronHole.TryPourMetal(
      new ItemStack(
        world.World.GetItem(new AssetLocation("game:ingot-iron"))!,
        20
      ),
      1400f
    );

    var drawn = (JArray)
      JObject
        .Parse(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("iiex"),
              "shapes",
              "furnace",
              "coldblasthearth.json"
            )
          )
        )
        .SelectToken(
          "$..children[?(@.name=='IronTrough')].children[?(@.name=='Floor')].from"
        )!;
    var shaped = (MoltenSpout)
      ReflectionHelpers.GetField(
        MoltenFlowGuards.PortStream(furnace.IronHole, "_port"),
        "_fixedSpout"
      )!;
    Assert.Equal(
      System.Math.Abs((float)drawn[2]),
      System.Math.Abs(shaped.Lip.Z) + TroughEndToLip
    );
    Assert.True(shaped.Landing < 0f);
    Assert.Equal(spout, furnace.IronHole.SpoutPos());
    Assert.True(accepted > 0);
    Assert.True(start.CellAmount > 0);
  }

  // Fails when the blast mouths are left on the nozzle's own cells at z=+-1: the pipe then joins the nozzle, not
  // the main at the hearth's end cells.
  [Fact]
  public void BlastMouth_ReadsMain() {
    var offsets = (JArray)Json()["attributes"]!["fillerOffsets"]!;

    foreach ((int z, string face) in new[] { (-2, "north"), (2, "south") }) {
      JToken mouth = offsets.Single(o =>
        (int)o["x"]! == 0 && (int)o["y"]! == 2 && (int)o["z"]! == z
      );
      var behavior = ((JArray)mouth["behaviors"]!).Single();

      Assert.Equal("exlib.BEBehaviorNetworkMember", (string)behavior["code"]!);
      Assert.Equal(face, (string)behavior["face"]!);
      Assert.Equal("pipe", (string)behavior["properties"]!["networkType"]!);
    }
  }

  // Fails when the passthrough code is the cast-only one: a riveted pipe passthrough then cannot stand as the
  // furnace's wall connection.
  [Theory]
  [InlineData("iiex:pipe-riveted-passthrough-fire-ns", true)]
  [InlineData("iiex:pipe-cast-passthrough-red-we", true)]
  [InlineData("iiex:pipe-riveted-passthrough-tan-ud", true)]
  [InlineData("iiex:pipe-cast-passthroughbend-red-nw", false)]
  [InlineData("iiex:pipe-riveted-passthrough-blue-ns", false)]
  public void PassThrough_TakesRiveted(string code, bool accepted) =>
    Assert.Equal(
      accepted,
      WildcardUtil.Match(
        new AssetLocation(IiexCodes.PipePassthroughAny),
        new AssetLocation(code)
      )
    );

  private const string PlainPass = "iiex:pipe-cast-passthrough-red-we";
  private const string BandedEast = "iiex:pipe-cast-passthroughbanded-red-we-e";
  private const string BandedWest = "iiex:pipe-cast-passthroughbanded-red-we-w";

  private static (
    BlockEntityBlastFurnaceCold Furnace,
    TestWorld World,
    TestPlayer Player,
    BlockPos[] Passes
  ) Standing() {
    var (furnace, world, player) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    world.Register(
      new ItemBand { Code = new AssetLocation("iiex:band"), ItemId = 9001 }
    );
    HoldHammer(world, player);
    int id = 9100;
    foreach (string code in new[] { PlainPass, BandedEast, BandedWest }) {
      BlockPipePassthrough pass = TestBlocks.Configure(
        new BlockPipePassthrough(),
        code,
        id++,
        ("orientation", "we")
      );
      pass.BlockBehaviors = [new BlockBehaviorCoursePassthrough(pass)];
      pass.CollectibleBehaviors = [.. pass.BlockBehaviors];
      world.Register(pass);
    }
    BlockPos[] passes = [Cell(furnace, 0, 2, -3), Cell(furnace, 0, 2, 3)];
    foreach (BlockPos at in passes)
      world.Accessor.SetBlock(
        world.World.GetBlock(new AssetLocation(PlainPass)).BlockId,
        at
      );
    return (furnace, world, player, passes);
  }

  private static void HoldHammer(TestWorld world, TestPlayer player) {
    Item hammer = world.RegisterItem(Hammer);
    hammer.Tool = EnumTool.Hammer;
    hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
    player.HoldOffHand(new ItemStack(hammer));
  }

  private static IEnumerable<BlockPos> Level(
    BlockEntityBlastFurnaceCold furnace,
    int y
  ) =>
    BlockColdBlastHearth
      .Footprint.Where(c => c.Y == y)
      .Select(c => Cell(furnace, c.X, c.Y, c.Z));

  private static int Held(TestPlayer player, string code) =>
    player
      .Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
      .Sum(s => s.StackSize);

  // Fails when a part cell of the hearth is left out of the course: the course of a click on a part cell is then
  // empty, or runs from the walls to the pass-through without the cells between.
  [Fact]
  public void Course_PassesThroughThePart() {
    var (furnace, world, _, passes) = Standing();

    List<BlockPos>? course = BlockHoopedBrick.CourseOf(
      world.Accessor,
      Cell(furnace, 3, 2, 1),
      _ => false
    );

    Assert.NotNull(course);
    Assert.Equal(
      [.. Level(furnace, 2).Concat(passes).Select(p => p.ToString()).Order()],
      [.. course.Select(p => p.ToString()).Order()]
    );
  }

  // Fails when a band on the hearth asks the claim of the clicked cell alone (mutant: Band asks for ClickedCell only).
  [Fact]
  public void Band_LeavesACourseThatReachesIntoAClaim() {
    var (furnace, world, player, passes) = Standing();
    BlockPos cell = Cell(furnace, 3, 2, 1);
    var band = new ItemStack(
      world.World.GetItem(new AssetLocation("iiex:band"))
    );
    world
      .World.Claims.TryAccess(
        player.Player,
        Arg.Any<BlockPos>(),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(c => !c.Arg<BlockPos>().Equals(passes[0]));

    player.Interact(cell, band);

    Assert.Equal(CourseIron.None, furnace.IronAt(cell));
    Assert.Equal(PlainPass, world.GetBlock(passes[1]).Code.ToString());
  }

  // Fails when a broken pass-through takes the band off the part's course, or drops a band the course still wears.
  [Fact]
  public void Break_OfABandedPassThrough_LeavesTheBand() {
    var (furnace, world, player, passes) = Standing();
    BlockPos cell = Cell(furnace, 3, 2, 1);
    player.Interact(
      cell,
      new ItemStack(world.World.GetItem(new AssetLocation("iiex:band")))
    );
    Assert.Equal(CourseIron.Band, furnace.IronAt(cell));
    player.GameMode = EnumGameMode.Survival;
    int from = world.Drops.Count;

    world.Accessor.BreakBlock(passes[0], player.Player);

    Assert.Equal(0, world.GetBlock(passes[0]).Id);
    Assert.Equal(CourseIron.Band, furnace.IronAt(cell));
    Assert.Equal(BandedWest, world.GetBlock(passes[1]).Code.ToString());
    Assert.Equal(
      0,
      world
        .Drops.Skip(from)
        .Where(d => d.Collectible.Code.ToString() == "iiex:band")
        .Sum(d => d.StackSize)
    );
  }

  // Fails when the hearth's filler target ignores a band: the click on a part cell leaves the course plain, the
  // band unpaid and the pass-throughs laid plain.
  [Fact]
  public void Click_OnPartCell_BandsTheCourse() {
    var (furnace, world, player, passes) = Standing();
    ItemStack band = new(
      world.World.GetItem(new AssetLocation("iiex:band")),
      2
    );

    player.Interact(Cell(furnace, 3, 2, 1), band);

    Assert.True(furnace.IsBanded(2));
    Assert.False(furnace.IsBanded(0));
    Assert.False(furnace.IsBanded(1));
    Assert.Equal(1, Held(player, "iiex:band"));
    Assert.Equal(
      [BandedEast, BandedWest],
      passes.Select(p => world.Accessor.GetBlock(p).Code.ToString())
    );
  }

  // Fails when the part's course leaves out the principal's cell, or takes an iron other than the band or a second
  // one.
  [Fact]
  public void Part_AnswersForItsCourses() {
    var (furnace, world, _, _) = Standing();
    ICourseIron part = CourseIrons.At(world.Accessor, Cell(furnace, 3, 2, 1))!;

    Assert.Same(furnace, part);
    for (int y = 0; y < ColdBlastHearthLayout.BandGroups; y++)
      Assert.Equal(
        [
          .. Level(furnace, y)
            .Concat(y == 0 ? [furnace.Pos] : [])
            .Select(p => p.ToString())
            .Distinct()
            .Order(),
        ],
        [
          .. part.Course(Cell(furnace, 3, y, 1))
            .Select(p => p.ToString())
            .Order(),
        ]
      );
    BlockPos above = furnace.Pos.UpCopy(ColdBlastHearthLayout.BandGroups);
    Assert.Empty(part.Course(above));
    Assert.NotNull(part.Asks(above, CourseIron.Band).Refusal);

    BlockPos cell = Cell(furnace, 3, 2, 1);
    Assert.Null(part.Asks(cell, CourseIron.Band).Refusal);
    Assert.NotNull(part.Asks(cell, CourseIron.Hoop).Refusal);
    part.Set(cell, CourseIron.Hoop);
    Assert.Equal(CourseIron.None, part.IronAt(cell));
    part.Set(cell, CourseIron.Band);
    Assert.Equal(CourseIron.Band, part.IronAt(cell));
    Assert.NotNull(part.Asks(cell, CourseIron.Band).Refusal);
  }

  // Fails when a band is laid on a hearth course with no hammer in the off hand, or one is taken for it (mutant: the
  // hammer test in ItemBand.TryBand is removed, or BlockColdBlastHearth passes true for it).
  [Fact]
  public void Click_OnPartCell_WithoutAHammer_BandsNothing() {
    var (furnace, world, player, passes) = Standing();
    player.HoldOffHand(null);
    ItemStack band = new(
      world.World.GetItem(new AssetLocation("iiex:band")),
      2
    );

    player.Interact(Cell(furnace, 3, 2, 1), band);

    Assert.False(furnace.IsBanded(2));
    Assert.Equal(2, Held(player, "iiex:band"));
    foreach (BlockPos at in passes)
      Assert.Equal(PlainPass, world.Accessor.GetBlock(at).Code.ToString());
  }

  // Fails when a hoop on a hearth course hoops it, is refused in silence or under another code, or the band's
  // preview leaves out a cell the click bands.
  [Theory]
  [InlineData("iiex:hoop")]
  [InlineData("iiex:hoop-thin")]
  public void Click_OnPartCell_WithAHoop_SaysTheCourseTakesABand(string code) {
    var (furnace, world, player, passes) = Standing();
    world.Register(
      new ItemHoop { Code = new AssetLocation(code), ItemId = 9003 }
    );
    world.World.Api.Returns(world.ClientApi);
    ItemStack hoop = new(world.World.GetItem(new AssetLocation(code)), 2);
    BlockPos cell = Cell(furnace, 3, 2, 1);

    var (change, refuse) = ItemHoop.Preview(
      world.World,
      cell,
      code.EndsWith("-thin")
    );
    player.Interact(cell, hoop);

    Assert.Empty(change);
    Assert.Equal([cell], refuse);
    world
      .ClientApi.Received()
      .TriggerIngameError(
        Arg.Any<object>(),
        "iiex-courseband",
        Arg.Any<string>()
      );
    Assert.False(furnace.IsBanded(2));
    Assert.Equal(2, Held(player, code));
    Assert.Equal(
      [.. Level(furnace, 2).Concat(passes).Select(p => p.ToString()).Order()],
      [
        .. ItemBand
          .Preview(world.World, cell)
          .Change.Select(p => p.ToString())
          .Order(),
      ]
    );
  }

  // Fails when a small band on a hearth part cell bands the course (mutant: Asks takes any iron).
  [Fact]
  public void Click_OnPartCell_WithTheSmallBand_BandsNothing() {
    var (furnace, world, player, passes) = Standing();
    world.Register(
      new ItemBand { Code = new AssetLocation("iiex:band-thin"), ItemId = 9002 }
    );
    ItemStack band = new(
      world.World.GetItem(new AssetLocation("iiex:band-thin")),
      2
    );

    player.Interact(Cell(furnace, 3, 2, 1), band);

    Assert.False(furnace.IsBanded(2));
    Assert.Equal(2, Held(player, "iiex:band-thin"));
    foreach (BlockPos at in passes)
      Assert.Equal(PlainPass, world.Accessor.GetBlock(at).Code.ToString());
  }

  // Fails when a creative player needs the hammer on a hearth course with Ctrl held, or goes without it with no Ctrl
  // (mutant: the creative flag BlockColdBlastHearth passes to OffHandHammer.Held is false).
  [Fact]
  public void Click_OnPartCell_Creative_NeedsTheHammerWithoutCtrl() {
    var (furnace, world, player, _) = Standing();
    player.HoldOffHand(null);
    player.GameMode = EnumGameMode.Creative;
    ItemStack band = new(
      world.World.GetItem(new AssetLocation("iiex:band")),
      2
    );

    player.Interact(Cell(furnace, 3, 2, 1), band);
    Assert.False(furnace.IsBanded(2));

    player.Interact(Cell(furnace, 3, 2, 1), band, ctrl: true);
    Assert.True(furnace.IsBanded(2));
    Assert.Equal(2, Held(player, "iiex:band"));
  }

  // Fails when the crowbar leaves the part's bit set: the hearth keeps drawing the band on a course turned plain.
  [Fact]
  public void Crowbar_ClearsThePartsBand() {
    var (furnace, world, player, passes) = Standing();
    furnace.SetBanded(2, true);
    furnace.SetBanded(0, true);
    world.Accessor.SetBlock(
      world.World.GetBlock(new AssetLocation(BandedEast)).BlockId,
      passes[0]
    );
    world.Accessor.SetBlock(
      world.World.GetBlock(new AssetLocation(BandedWest)).BlockId,
      passes[1]
    );

    player.Interact(
      Cell(furnace, -2, 2, 1),
      CrowbarTool.In(world),
      seconds: 1f
    );

    Assert.False(furnace.IsBanded(2));
    Assert.True(furnace.IsBanded(0));
    Assert.Equal(1, Held(player, "iiex:band"));
    foreach (BlockPos at in passes)
      Assert.Equal(PlainPass, world.Accessor.GetBlock(at).Code.ToString());
  }

  // Fails when a banded course swaps no pass-through, or the crowbar leaves the banded one laid: the pass-through
  // shows its plain shape inside a banded course, or the banded shape inside a plain one.
  [Fact]
  public void Band_SwapsThePassthroughShape() {
    var (furnace, world, player, passes) = Standing();
    ItemStack band = new(
      world.World.GetItem(new AssetLocation("iiex:band")),
      1
    );

    player.Interact(Cell(furnace, 3, 2, 1), band);
    string[] banded =
    [
      .. passes.Select(p => world.Accessor.GetBlock(p).Code.ToString()),
    ];
    player.Interact(Cell(furnace, 3, 2, 1), CrowbarTool.In(world), seconds: 1f);
    string[] plain =
    [
      .. passes.Select(p => world.Accessor.GetBlock(p).Code.ToString()),
    ];

    Assert.Equal([BandedEast, BandedWest], banded);
    Assert.All(plain, c => Assert.Equal(PlainPass, c));
    JObject shapes = (JObject)
      CastPipeDefinitions
        .Definitions("iiex")
        .Single(d =>
          d.ToJson()["shapebytype"]!.ToString().Contains("passthroughbanded")
        )
        .ToJson()["shapebytype"]!;
    Assert.Equal(8, shapes.Properties().Count());
    foreach (JProperty shape in shapes.Properties())
      Assert.EndsWith(
        shape.Name.Contains("-ud-")
          ? "/passthroughbandedud"
          : "/passthroughbanded",
        (string)shape.Value["base"]!
      );
  }

  // Fails when a pass-through of the furnace takes the side facing the hearth part: each bands the face away from
  // the part, east at one end and west at the other (mutant: SideOf returns the first candidate whatever is open).
  [Fact]
  public void Band_PicksTheOuterFaceOfEachPassthrough() {
    var (furnace, world, player, passes) = Standing();
    ItemStack band = new(
      world.World.GetItem(new AssetLocation("iiex:band")),
      1
    );

    player.Interact(Cell(furnace, 3, 2, 1), band);

    Assert.EndsWith("-we-e", world.Accessor.GetBlock(passes[0]).Code.Path);
    Assert.EndsWith("-we-w", world.Accessor.GetBlock(passes[1]).Code.Path);
  }

  // Fails when a band mask draws the wrong course: a hearth banded at y0 alone also draws Band1 or Band2.
  [Fact]
  public void Hearth_DrawsBandPerCourse() {
    var (furnace, _, _) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    string[] drawn(int mask) =>
      [
        .. ColdBlastHearthLayout
          .DrawnElements(
            DefinitionStages.Last(BlockColdBlastHearth.Definitions),
            null,
            null,
            mask
          )
          .Where(e => e.StartsWith("Band")),
      ];

    Assert.Empty(drawn(0));
    Assert.Equal(["Band0/*"], drawn(1));
    Assert.Equal(["Band1/*"], drawn(2));
    Assert.Equal(["Band2/*"], drawn(4));
    string plain = furnace.MeshKey;
    furnace.SetBanded(0, true);
    Assert.Contains("Band0/*", furnace.DrawnElements());
    Assert.DoesNotContain("Band1/*", furnace.DrawnElements());
    Assert.NotEqual(plain, furnace.MeshKey);
  }

  // Fails when the uid is lost between the click and the fire of the slag that falls on a wooden floor (mutants:
  // FurnaceTapVerbs opens for nobody; FurnaceTapHole.DropToFloor passes nobody).
  [Fact]
  public void Slag_let_out_with_the_rabble_burns_in_the_clickers_name() {
    var (furnace, world, _) = Stand(
      DefinitionStages.Last(BlockColdBlastHearth.Definitions)
    );
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem("game:ingot-slag", 1500f);
    TestPlayer opener = world.Player("opener");
    opener.Hold(
      new ItemStack(
        world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.RabbleCode)
      )
    );
    BlockPos spout = furnace.SlagHole.SpoutPos()!;
    SpillRig.LayPlanks(world, spout);

    Assert.True(
      ((IFillerInteractionTarget)furnace.Block).OnFillerInteractStart(
        world.World,
        opener.Player,
        Sel(furnace),
        furnace.SlagHole.Pos
      )
    );
    ItemStack slag = MoltenMetal.CreateStack(
      world.World,
      "game:ingot-slag",
      1450f
    )!;
    slag.StackSize = 20;

    Assert.Equal(20, furnace.SlagHole.TryPourMetal(slag, 1450f));
    Assert.Equal("opener", SpillRig.FireStarter(world, spout));
  }
}
