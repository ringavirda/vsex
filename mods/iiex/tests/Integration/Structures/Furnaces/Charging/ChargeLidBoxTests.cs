using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The charge lid's collision and selection by state: shut it closes the hopper's opening, open it
/// leaves the opening clear, and every box lies inside the lid's cell.</summary>
public class ChargeLidBoxTests {
  private static readonly BlockPos Pos = new(0, 0, 0);

  // Over the middle of the hopper's opening, above the plate's underside.
  private static readonly Cuboidf Opening = new(
    0.4f,
    0.01f,
    0.4f,
    0.6f,
    0.1f,
    0.6f
  );

  private sealed class Scene {
    public readonly TestWorld World = new();
    public readonly Block Block;
    public readonly BlockEntityChargeDoor Lid;

    public Scene(string side = "north") {
      Block = TestBlocks.Configure(
        new BlockChargeDoor(),
        "iiex:furnace-chargelid-" + side,
        83,
        ("type", "chargelid"),
        ("side", side)
      );
      ExBlockDef def = BlockChargeDoor
        .Definitions("iiex")
        .Single(d =>
          (string)d.ToJson()["variantgroups"]![0]!["states"]![0]! == "chargelid"
        );
      Block.Attributes = new JsonObject(
        (JObject)DefinitionLayouts.Resolved(def)["attributes"]!
      );
      Lid = new BlockEntityChargeDoor { Pos = Pos, Block = Block };
      World.Place(Pos, Block, Lid);
      World.Attach(Lid);
    }

    public Cuboidf[] Collision() =>
      Block.GetCollisionBoxes(World.Accessor, Pos);

    public Cuboidf[] Selection() =>
      Block.GetSelectionBoxes(World.Accessor, Pos);
  }

  private static bool Reaches(Cuboidf[] boxes, Cuboidf probe) =>
    boxes.Any(b => b.Intersects(probe, 0, 0, 0));

  // Fails when the shut lid's boxes stop closing the opening (mutant: the open boxes when shut).
  // Fails when the lid reads the door's state line.
  [Fact]
  public void The_lid_reads_its_own_state_line() {
    var scene = new Scene();
    TestLang.Service.ClearReceivedCalls();

    scene.Lid.GetBlockInfo(null!, new System.Text.StringBuilder());

    TestLang
      .Service.Received()
      .Get("iiex:chargelid-state", Arg.Any<object[]>());
    TestLang
      .Service.DidNotReceive()
      .Get("iiex:chargedoor-state", Arg.Any<object[]>());
  }

  [Fact]
  public void A_shut_lid_closes_the_opening_in_collision() {
    var scene = new Scene();

    Assert.True(Reaches(scene.Collision(), Opening));
  }

  // Fails when the open lid keeps the shut boxes (mutant: the shut boxes kept when open).
  [Fact]
  public void An_open_lid_leaves_the_opening_clear_in_collision() {
    var scene = new Scene();
    scene.Lid.ToggleMain();

    Assert.False(Reaches(scene.Collision(), Opening));
  }

  // Fails when the open leaf drops out of collision altogether, leaving its stub at the hinge walkable.
  [Fact]
  public void An_open_lid_keeps_its_leaf_behind_the_hinge() {
    var scene = new Scene();
    scene.Lid.ToggleMain();

    Assert.True(
      Reaches(
        scene.Collision(),
        new Cuboidf(0.4f, 0.1f, 0.0f, 0.6f, 0.2f, 0.02f)
      )
    );
  }

  // Fails when the shut boxes turn with the facing wrongly: the east lid's plate is on the west side of its cell.
  [Fact]
  public void A_turned_lid_closes_the_opening_too() {
    var scene = new Scene("east");

    Assert.True(Reaches(scene.Collision(), Opening));
    scene.Lid.ToggleMain();
    Assert.False(Reaches(scene.Collision(), Opening));
  }

  // Fails when a box is left unclipped and reaches out of the cell (mutant: Principal built from unclipped boxes).
  [Fact]
  public void Every_box_lies_inside_the_cell_shut_and_open() {
    var scene = new Scene();
    foreach (bool open in new[] { false, true }) {
      if (open)
        scene.Lid.ToggleMain();
      foreach (Cuboidf b in scene.Collision()) {
        Assert.InRange(b.X1, 0f, 1f);
        Assert.InRange(b.X2, 0f, 1f);
        Assert.InRange(b.Y1, 0f, 1f);
        Assert.InRange(b.Y2, 0f, 1f);
        Assert.InRange(b.Z1, 0f, 1f);
        Assert.InRange(b.Z2, 0f, 1f);
      }
    }
  }

  // Fails when a box wholly behind the hinge is kept instead of dropped.
  [Fact]
  public void The_open_leaf_loses_its_boxes_wholly_outside_the_cell() {
    var scene = new Scene();
    scene.Lid.ToggleMain();

    Assert.Equal(9, scene.Collision().Length);
  }

  // Fails when the shut lid's selection leaves the opening open (mutant: the open boxes when shut).
  [Fact]
  public void A_shut_lid_closes_the_opening_in_selection() {
    var scene = new Scene();

    Assert.True(Reaches(scene.Selection(), Opening));
  }

  // Fails when the open lid keeps selecting across the opening (mutant: the shut boxes kept when open).
  [Fact]
  public void An_open_lid_leaves_the_opening_clear_in_selection() {
    var scene = new Scene();
    scene.Lid.ToggleMain();

    Assert.False(Reaches(scene.Selection(), Opening));
  }
}
