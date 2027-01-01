using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Recipes.Grid.Furnaces;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's top part: the bill of its six stages, the 25 filler cells of its footprint, the door
/// control that wakes only at the last stage and the charging door it stands as in the furnace.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class CupolaTopTests {
  private sealed class StubBlockEntity : BlockEntity;

  private static ExBlockDef Def() =>
    BlockCupolaTop.Definitions("iiex").Single();

  private static JArray Stages() => DefinitionStages.Of(Def());

  private static Dictionary<string, int> Paid(JToken stage) =>
    ((JArray?)stage["requireStacks"] ?? []).ToDictionary(
      t => (string)t["code"]!,
      t => (int)t["quantity"]!
    );

  // Fails when the grid recipe outputs another block than the top, or stops paying the diagram, one plate and one bolt bundle.
  [Fact]
  public void CupolaTop_RecipeOutputs() {
    JToken recipe = FurnaceRecipeDefinitions
      .Definitions("iiex")
      .Select(d => d.ToJson())
      .SelectMany(j => j is JArray a ? a : [j])
      .Single(r => (string)r["name"]! == "Cupola Top");

    Assert.Equal(
      "iiex:furnace-cupolatop-n",
      (string)recipe["output"]!["code"]!
    );
    Assert.Equal(
      "iiex:diagram-furnace-cupola",
      (string)recipe["attributes"]!["diagram"]!
    );
    JToken ingredients = recipe["ingredients"]!;
    Assert.Equal("game:metalplate-*", (string)ingredients["P"]!["code"]!);
    Assert.Equal(1, (int)ingredients["P"]!["quantity"]!);
    Assert.Equal("iiex:bolt", (string)ingredients["B"]!["code"]!);
    Assert.Equal(1, (int)ingredients["B"]!["quantity"]!);
    Assert.Null(ingredients["H"]);
  }

  // Fails when a stage pays another count of bricks, mortar, plate, rod, bolts, chain, plank or pull hook than the
  // page's bill, or asks for refractory brick.
  [Fact]
  public void Stages_PayThePageBill() {
    JArray stages = Stages();
    string common = $"@({string.Join('|', PartBrick.Codes)})";

    Assert.Equal(6, stages.Count);
    Assert.Empty(Paid(stages[0]));
    Assert.Equal(
      new Dictionary<string, int> {
        [common] = 15,
        ["game:mortar"] = 2,
        ["iiex:bolt"] = 3,
      },
      Paid(stages[1])
    );
    Assert.Equal(
      new Dictionary<string, int> { [common] = 17, ["game:mortar"] = 3 },
      Paid(stages[2])
    );
    Assert.Equal(
      new Dictionary<string, int> { [common] = 9, ["game:mortar"] = 2 },
      Paid(stages[3])
    );
    Assert.Equal(
      new Dictionary<string, int> { [common] = 7, ["game:mortar"] = 1 },
      Paid(stages[4])
    );
    Assert.Equal(
      new Dictionary<string, int> {
        ["game:metalplate-iron"] = 2,
        ["game:rod-iron"] = 1,
        ["iiex:bolt"] = 2,
        ["iiex:chain-iron"] = 1,
        ["game:plank-*"] = 1,
        ["iiex:pullhook"] = 1,
        ["iiex:lever"] = 1,
      },
      Paid(stages[5])
    );
  }

  // Fails when the definition loses a row of the gone stages or the numbered list: a top saved by number then
  // clamps to the last stage, or loads without its hoops and cap.
  [Theory]
  [InlineData(0, "frame", 0, false)]
  [InlineData(4, "fourth-course", 0, false)]
  [InlineData(5, "fourth-course", 15, false)]
  [InlineData(6, "fourth-course", 15, true)]
  [InlineData(7, "charging-door", 15, true)]
  public void A_top_saved_by_number_loads_at_what_it_had_built(
    int saved,
    string stage,
    int hoops,
    bool cap
  ) {
    var world = new TestWorld();
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:cupolatop", 5004),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var properties = new JsonObject(
      DefinitionLayouts.Resolved(Def())["entityBehaviors"]!.Single(b =>
        (string?)b["name"] == nameof(ExRightClickConstructable)
      )["properties"]!
    );
    var behaviour = new ExRightClickConstructable(be) {
      properties = properties,
    };
    behaviour.Initialize(world.Api, properties);
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", saved);

    behaviour.FromTreeAttributes(tree, world.World);

    Assert.Equal(
      DefinitionStages.Index(BlockCupolaTop.Definitions, stage),
      behaviour.CurrentCompletedStage
    );
    Assert.Equal(hoops, tree.GetInt("hoops"));
    Assert.Equal(cap, tree.GetBool("cap"));
  }

  private static JObject Shape() =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "cupolatop.json"
        )
      )
    );

  private static IEnumerable<JToken> Flatten(JToken e) =>
    new[] { e }.Concat(((JArray?)e["children"] ?? []).SelectMany(Flatten));

  // Fails when a stage of the layout draws other groups than the table's, or a group of either is not the shape's.
  [Fact]
  public void Stages_DrawTheTablesGroups() {
    var layout = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "layouts",
          "furnace",
          "cupolatop.json"
        )
      )
    );
    string[] drawn =
    [
      .. ((JArray)Shape()["elements"]!).Select(e => (string)e["name"]!),
    ];

    Assert.Equal(
      CupolaTopLayout.StageGroups,
      ((JArray)layout["stages"]!)
        .Select(s => s["elements"]!.Select(e => (string)e!).ToArray())
        .ToArray()
    );
    Assert.All(
      CupolaTopLayout.StageGroups.SelectMany(g => g),
      g => Assert.Contains(g, drawn)
    );
  }

  // Fails when the bolt counts the stages bill are not the bolt heads the shape draws in those stages, or a stage bills a
  // bundle for every four heads.
  [Fact]
  public void Bolt_bundles_follow_the_drawn_heads() {
    JObject shape = Shape();
    int Bolts(params string[] groups) =>
      ((JArray)shape["elements"]!)
        .Where(e => groups.Contains((string)e["name"]!))
        .SelectMany(Flatten)
        .Count(e => Regex.IsMatch((string)e["name"]!, @"Bolt\w*\d$"));

    Assert.Equal(CupolaTopLayout.FrameBolts, Bolts("Stage0"));
    Assert.Equal(CupolaTopLayout.HoopBolts, Bolts("Y5Hoops", "Y6Hoops"));
    Assert.Equal(CupolaTopLayout.DoorBolts, Bolts("Stage7"));
    JArray stages = Stages();
    Assert.Equal(
      (CupolaTopLayout.HoopBolts + 7) / 8,
      Paid(stages[1])["iiex:bolt"]
    );
    Assert.Equal(
      (CupolaTopLayout.DoorBolts + 7) / 8,
      Paid(stages[5])["iiex:bolt"]
    );
  }

  // Fails when a control of the door is live below the last stage: the shutter would answer a
  // part still being built.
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
        Assert.Equal(DefinitionStages.Last(BlockCupolaTop.Definitions), r.Stage)
    );
    Assert.Equivalent(
      new[] { TunnelDoorVerbs.DoorControl, TunnelDoorVerbs.TallyControl },
      rows.Select(r => r.Id).ToArray()
    );
  }

  // Fails when the door cell is not one full cube for collision and selection (mutation: its collision cut in two).
  [Fact]
  public void Door_cell_is_one_full_body() {
    CellBoxes door = LayoutCells.Principal(Def())!;
    foreach (Cuboidf[] boxes in new[] { door.Collision!, door.Selection! }) {
      Cuboidf box = Assert.Single(boxes);
      Assert.Equal(
        [0f, 0f, 0f, 1f, 1f, 1f],
        [box.X1, box.Y1, box.Z1, box.X2, box.Y2, box.Z2]
      );
    }
    Assert.Empty(door.Controls ?? []);
  }

  // Fails when the shut leaf leaves the door cell or stops 0.5 above it, or the open leaf leaves the lever cell
  // (mutation: the open piece dropped from the lever cell, or a shut piece put there).
  [Fact]
  public void Door_leaves_stand_as_pinned() {
    DoorLeaf shut = Assert.Single(LayoutCells.Principal(Def())!.Doors!);
    DoorLeaf lever = Assert.Single(LayoutCells.Of(Def())[(0, 1, 0)].Doors!);

    Assert.Equal(TunnelDoorVerbs.DoorControl, shut.Control);
    Assert.Single(shut.Shut);
    Assert.True(shut.Shut[0].X1 >= 1f);
    Assert.Equal(1.5f, shut.Shut[0].Y2);
    Assert.Equal(TunnelDoorVerbs.DoorControl, lever.Control);
    Assert.Empty(lever.Shut);
    Cuboidf open = Assert.Single(lever.Open);
    Assert.Equal(
      [1f, -0.5f, 0f, 1.1875f, 0.5f, 1f],
      [open.X1, open.Y1, open.Z1, open.X2, open.Y2, open.Z2]
    );
  }

  // Fails when a cell of the drawing's ring, the door's lever cell or a chimney cell is missing from the footprint.
  [Fact]
  public void Footprint_IsTheDrawing() {
    var cells = BlockCupolaTop
      .Footprint.Select(c => (c.X, c.Y, c.Z))
      .ToHashSet();

    Assert.Equal(41, cells.Count);
    Assert.Contains((0, 1, 0), cells);
    Assert.Equal(9, cells.Count(c => c.Item2 == 3));
    Assert.Equal(9, cells.Count(c => c.Item2 == 4));
    Assert.DoesNotContain((-1, 0, 0), cells);
    Assert.DoesNotContain((-1, 2, 0), cells);
  }

  // Fails when the furnace's charging-door role does not land on the top part's principal at (1,5,0).
  [Fact]
  public void ChargeDoor_ResolvesToTheTop() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();

    Assert.NotNull(rig.Furnace.ChargeDoorEntity);
    Assert.Same(rig.Door, rig.Furnace.ChargeDoorEntity);
    Assert.IsType<BlockCupolaTop>(rig.Door!.Block);
    Assert.Equal(rig.Structure.Cell(1, 5, 0), rig.Door.Pos);
  }

  private static (BlockSelection Sel, IPlayer Player, DummySlot Slot) DoorClick(
    CupolaRig rig,
    ItemStack? held,
    bool ctrl = false
  ) {
    BlockEntityTunnelDoor door = rig.Door!;
    var slot = new DummySlot(held);
    var player = Substitute.For<IPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.Controls.CtrlKey = ctrl;
    player.Entity.Returns(entity);
    var inv = Substitute.For<IPlayerInventoryManager>();
    inv.ActiveHotbarSlot.Returns(slot);
    player.InventoryManager.Returns(inv);
    var sel = new BlockSelection {
      Position = door.Pos.Copy(),
      Face = BlockFacing.NORTH,
      SelectionBoxId = TunnelDoorVerbs.DoorControl,
    };
    return (sel, player, slot);
  }

  private static bool ClickDoor(
    CupolaRig rig,
    BlockSelection sel,
    IPlayer player
  ) =>
    ((IFillerInteractionTarget)rig.Door!.Block).OnFillerInteractStart(
      rig.World.World,
      player,
      sel,
      rig.Door.Pos.UpCopy()
    );

  // Fails when a loose stack in hand works the shutter instead of being refused (mutant: the held-stack branch of
  // TunnelDoorVerbs.Door removed).
  [Fact]
  public void A_loose_stack_in_hand_is_refused_and_leaves_the_shutter() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    BlockEntityTunnelDoor door = rig.Door!;
    TestWorld world = rig.World;
    var held = new ItemStack(world.RegisterItem("game:ingot-gold"), 8);
    var (sel, player, slot) = DoorClick(rig, held);
    Assert.True(door.IsOpen);

    Assert.True(ClickDoor(rig, sel, player));

    Assert.True(door.IsOpen);
    Assert.Same(held, slot.Itemstack);
    Assert.Equal(8, held.StackSize);
    Assert.Equal(0, door.TankCount);
  }

  // Fails when an empty hand stops working the shutter on the door box, either way (mutant: Toggle out of
  // TunnelDoorVerbs.Door).
  [Fact]
  public void An_empty_hand_lifts_and_drops_the_shutter() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    BlockEntityTunnelDoor door = rig.Door!;
    var (sel, player, _) = DoorClick(rig, null);
    bool was = door.IsOpen;

    Assert.True(ClickDoor(rig, sel, player));
    Assert.Equal(!was, door.IsOpen);
    Assert.True(ClickDoor(rig, sel, player));
    Assert.Equal(was, door.IsOpen);
  }

  // Fails when a full box in hand moves the shutter or is not tipped in (mutant: the box branch out of
  // TunnelDoorVerbs.Door).
  [Fact]
  public void A_full_box_in_hand_tips_in_and_leaves_the_shutter() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    BlockEntityTunnelDoor door = rig.Door!;
    TestWorld world = rig.World;
    world.RegisterItem("game:coke");
    world.RegisterItem("iiex:chargingbox");
    var box = new ItemStack(
      world.World.GetItem(new AssetLocation("iiex:chargingbox"))
    );
    ItemChargingBox.Fill(
      world.World,
      box,
      new DummySlot(
        new ItemStack(world.World.GetItem(new AssetLocation("game:coke")), 64)
      ),
      out _
    );
    var (sel, player, _) = DoorClick(rig, box);
    bool was = door.IsOpen;

    Assert.True(ClickDoor(rig, sel, player));

    Assert.Equal(was, door.IsOpen);
    Assert.True(door.TankCount > 0);
    Assert.Null(ItemChargingBox.LoadOf(world.World, box));
  }

  // Fails when a box clicked on the ring's brick tips in, works the shutter or goes unanswered, or when another
  // stack gets the box's line (mutants: the refusal out of TunnelDoorVerbs.Brick; its IsBox condition removed).
  [Theory]
  [InlineData("iiex:chargingbox", "iiex-tunneldoor-offdoor")]
  [InlineData("game:coke", null)]
  public void A_box_on_the_brick_is_refused_naming_the_shutter(
    string code,
    string? refusal
  ) {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    BlockEntityTunnelDoor door = rig.Door!;
    TestWorld world = rig.World;
    world.RegisterItem(code);
    var held = new ItemStack(world.World.GetItem(new AssetLocation(code)));
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(held);
    bool was = door.IsOpen;

    Assert.True(
      ClickDoor(
        rig,
        new BlockSelection {
          Position = door.Pos.Copy(),
          Face = BlockFacing.NORTH,
        },
        player.Player
      )
    );

    Assert.Equal(
      refusal == null ? [] : [refusal],
      player
        .ServerPlayer!.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => (string)c.GetArguments()[0]!)
    );
    Assert.Equal(was, door.IsOpen);
    Assert.Equal(0, door.TankCount);
    Assert.Same(held, player.ActiveSlot.Itemstack);
  }

  // Fails when a sneaked block on the top's own brick is left to the held item (mutant: TakesBlocks out of
  // BlockShaftTop's pipeline).
  [Fact]
  public void A_sneaked_block_on_the_own_cell_is_swallowed() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    BlockEntityTunnelDoor door = rig.Door!;
    TestWorld world = rig.World;
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(
      new ItemStack(
        TestBlocks.Configure(new Block(), "game:cobblestone-granite", 90)
      )
    );
    player.Entity.Controls.ShiftKey = true;

    Assert.True(
      door.Block.OnBlockInteractStart(
        world.World,
        player.Player,
        new BlockSelection {
          Position = door.Pos.Copy(),
          Face = BlockFacing.NORTH,
        }
      )
    );
  }

  // Fails when the door help with the shutter down still offers the tip line (mutant: the IsOpen filter out of
  // BlockShaftTop.Help).
  [Theory]
  [InlineData(true, "iiex:tunneldoor-help-tip Right")]
  [InlineData(false, "")]
  public void Door_help_follows_the_shutter(bool open, string expected) {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    BlockEntityTunnelDoor door = rig.Door!;
    if (door.IsOpen != open)
      door.Toggle();

    string[] codes =
    [
      .. door
        .Block.GetPlacedBlockInteractionHelp(
          rig.World.World,
          new BlockSelection
          {
            Position = door.Pos.Copy(),
            Face = BlockFacing.UP,
            SelectionBoxId = TunnelDoorVerbs.DoorControl,
          },
          Substitute.For<IPlayer>()
        )
        .Where(i => i.ActionLangCode.StartsWith("iiex:tunneldoor-help-t"))
        .Select(i => $"{i.ActionLangCode} {i.MouseButton}"),
    ];

    Assert.Equal(expected == "" ? [] : [expected], codes);
  }

  // Fails when the brick of the top swallows the gesture on a finished furnace (mutant: the gesture's Pass dropped
  // from TunnelDoorVerbs.Brick).
  [Fact]
  public void The_brick_of_the_top_leaves_the_gesture_of_an_empty_hand() {
    var click = new StructureClick(
      null!,
      null!,
      new BlockSelection { Position = new BlockPos(0, 0, 0) },
      new BlockPos(0, 1, 0),
      null,
      null,
      true,
      true
    );

    Assert.False(TunnelDoorVerbs.Brick(click).Handled);
    Assert.True(TunnelDoorVerbs.Brick(click with { Ctrl = false }).Handled);
  }
}
