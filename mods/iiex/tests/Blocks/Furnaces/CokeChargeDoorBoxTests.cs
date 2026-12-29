using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The coke oven drawing door's collision and selection by state: shut it closes the opening in
/// the wall, open it leaves the opening clear and keeps the frame around it.</summary>
public class CokeChargeDoorBoxTests {
  private static readonly BlockPos Pos = new(0, 0, 0);

  // Through the middle of the opening: x 4.8..9.6, y 6.4..9.6, z 16.5..18.4 px.
  private static readonly Cuboidf Opening = new(
    0.3f,
    0.4f,
    1.03f,
    0.6f,
    0.6f,
    1.15f
  );

  // Just inside each corner of the opening, x 3..13, y 4..15, z 16..18.85 px.
  private static readonly Cuboidf[] OpeningCorners =
  [
    new(0.19f, 0.26f, 1.01f, 0.2f, 0.27f, 1.17f),
    new(0.8f, 0.26f, 1.01f, 0.81f, 0.27f, 1.17f),
    new(0.19f, 0.92f, 1.01f, 0.2f, 0.93f, 1.17f),
    new(0.8f, 0.92f, 1.01f, 0.81f, 0.93f, 1.17f),
  ];

  // The frame's west jamb beside the opening: x 0.5..2.5, y 6.4..9.6, z 16.5..18.4 px.
  private static readonly Cuboidf Jamb = new(
    0.03f,
    0.4f,
    1.03f,
    0.16f,
    0.6f,
    1.15f
  );

  // The brick shoulder inside the cell, west of the opening.
  private static readonly Cuboidf Shoulder = new(
    0.02f,
    0.5f,
    0.6f,
    0.1f,
    0.7f,
    0.9f
  );

  private sealed class Scene {
    public readonly TestWorld World = new();
    public readonly Block Block;
    public readonly BlockEntityChargeDoor Door;

    public Scene(string side = "north") {
      Block = TestBlocks.Configure(
        new BlockChargeDoor(),
        "iiex:furnace-cokechargedoor-" + side,
        83,
        ("type", "cokechargedoor"),
        ("side", side)
      );
      ExBlockDef def = BlockChargeDoor
        .Definitions("iiex")
        .Single(d =>
          (string)d.ToJson()["variantgroups"]![0]!["states"]![0]!
          == "cokechargedoor"
        );
      Block.Attributes = new JsonObject(
        (JObject)DefinitionLayouts.Resolved(def)["attributes"]!
      );
      Door = new BlockEntityChargeDoor { Pos = Pos, Block = Block };
      World.Place(Pos, Block, Door);
      World.Attach(Door);
    }

    public Cuboidf[] Collision() =>
      Block.GetCollisionBoxes(World.Accessor, Pos);

    public Cuboidf[] Selection() =>
      Block.GetSelectionBoxes(World.Accessor, Pos);
  }

  private static bool Reaches(Cuboidf[] boxes, Cuboidf probe) =>
    boxes.Any(b => b.Intersects(probe, 0, 0, 0));

  // Fails when the shut door stops closing the opening (mutant: the open boxes when shut).
  [Fact]
  public void A_shut_door_closes_the_opening_in_collision() {
    var scene = new Scene();

    Assert.True(Reaches(scene.Collision(), Opening));
  }

  // Fails when the open door keeps the shut boxes (mutant: the shut boxes kept when open), or its frame
  // narrows the clearing (mutant: the open frame's jambs to x 5 and 11).
  [Fact]
  public void An_open_door_leaves_the_opening_clear_in_collision() {
    var scene = new Scene();
    scene.Door.ToggleMain();

    Assert.False(Reaches(scene.Collision(), Opening));
    foreach (Cuboidf corner in OpeningCorners)
      Assert.False(Reaches(scene.Collision(), corner));
  }

  // Fails when a click on the brick above the door works it (mutant: the filler toggles again).
  [Fact]
  public void The_brick_above_the_door_refuses_the_click_and_the_door_cells_work_it() {
    var scene = new Scene();
    TestPlayer player = TestPlayer.Create(scene.World);
    var target = (IFillerInteractionTarget)scene.Block;
    var sel = new BlockSelection { Position = Pos.Copy() };

    Assert.False(
      target.OnFillerInteractStart(
        scene.World.World,
        player.Player,
        sel,
        Pos.UpCopy()
      )
    );
    Assert.False(scene.Door.MainOpen);
    Assert.True(
      target.OnFillerInteractStart(
        scene.World.World,
        player.Player,
        sel,
        Pos.EastCopy()
      )
    );
    Assert.True(scene.Door.MainOpen);
  }

  // Fails when the open door drops its frame with the leaf (mutant: no open boxes).
  [Fact]
  public void An_open_door_keeps_the_frame_around_the_opening() {
    var scene = new Scene();
    scene.Door.ToggleMain();

    Assert.True(Reaches(scene.Collision(), Jamb));
  }

  // Fails when the wall behind the leaf is left out of the cell in either state.
  [Fact]
  public void The_wall_stands_shut_and_open() {
    var scene = new Scene();

    Assert.True(Reaches(scene.Collision(), Shoulder));
    scene.Door.ToggleMain();
    Assert.True(Reaches(scene.Collision(), Shoulder));
  }

  // Fails when the shut boxes turn with the facing wrongly: the east door's plate is on the east side.
  [Fact]
  public void A_turned_door_closes_and_clears_the_opening_too() {
    var scene = new Scene("east");
    Cuboidf turned = ExOrientation.RotateBoxes(
      [Opening],
      ExOrientation.AngleFromSide("east")
    )[0];

    Assert.True(Reaches(scene.Collision(), turned));
    scene.Door.ToggleMain();
    Assert.False(Reaches(scene.Collision(), turned));
  }

  // Fails when the shut door's selection leaves the opening open (mutant: the open boxes when shut).
  [Fact]
  public void A_shut_door_closes_the_opening_in_selection() {
    var scene = new Scene();

    Assert.True(Reaches(scene.Selection(), Opening));
  }

  // Fails when the open door keeps selecting across the opening (mutant: the shut boxes kept when open).
  [Fact]
  public void An_open_door_leaves_the_opening_clear_in_selection() {
    var scene = new Scene();
    scene.Door.ToggleMain();

    Assert.False(Reaches(scene.Selection(), Opening));
  }
}
