using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Structural;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The wall box and the casing plates: the floor flask rows that pour them, the wall box block and the recipes that join and split it.</summary>
public class StructuralWallBoxAndCasingTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static IReadOnlyList<JObject> Grids(string code) =>
    [
      .. (
        (JArray)
          DefinitionGoldens
            .Collect("iiex", Iiex)
            .OfType<ExRecipeDef>()
            .Single(d => d.Code == code)
            .ToJson()
      ).Cast<JObject>(),
    ];

  private static JObject Block(string code) =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Single(d => d.Code == code)
        .ToJson();

  private static MoldSpec FloorFlaskMold(string type) {
    Assert.True(
      CastingJobSeeds.TryFor(
        type,
        "floorflask",
        out MoldSpec? spec,
        out string? error
      ),
      error
    );
    return spec!;
  }

  #region Castings

  [Fact]
  // Fails when the wall box row's outputQuantity is 1, or the pattern is pressed once: the pour then shakes out one casting.
  public void A_floor_flask_pressed_with_the_wall_box_pattern_yields_four_castings() {
    MoldSpec spec = FloorFlaskMold("castwallbox");
    var rig = CastingCellScenes.RammedFullFloorFlask();
    for (int press = 0; press < spec.Pieces; press++)
      rig.Interact(
        rig.PatternStack(
          "castwallbox",
          size: "floorflask",
          capacity: spec.Capacity,
          outputQuantity: spec.Output.Quantity,
          outputCode: "iiex:castwallbox"
        )
      );
    rig.PourUntilFull(1500f).CoolToHardened();

    rig.InteractEmptyHanded();

    ItemStack boxes = Assert.Single(rig.Harvested);
    Assert.Equal("iiex:castwallbox", boxes.Collectible.Code.ToString());
    Assert.Equal(4, boxes.StackSize);
  }

  [Fact]
  // Fails when the wall box row's capacity is not four boxes, or its cavity boxes leave the filling's four pockets.
  public void The_wall_box_row_holds_four_boxes_in_the_fillings_pockets() {
    MoldSpec spec = FloorFlaskMold("castwallbox");

    Assert.Equal(4, spec.Pieces);
    Assert.Equal(4 * StructuralCastItemDefinitions.WallBoxUnits, spec.Capacity);
    Assert.Equal(
      [
        (4f, 14f, -12.5f, -2.5f),
        (4f, 14f, -0.5f, 9.5f),
        (18f, 28f, -12.5f, -2.5f),
        (18f, 28f, -0.5f, 9.5f),
      ],
      spec.Cavity.Select(c => (c.X1, c.X2, c.Z1, c.Z2))
    );
  }

  [Fact]
  // Fails when the grate bar row pours fewer than four bars, takes the wrong units, or sets a pocket outside the filling's sand.
  public void The_grate_bar_row_holds_four_bars_in_the_fillings_sand() {
    MoldSpec spec = FloorFlaskMold("castgratebars");

    Assert.Equal(4, spec.Pieces);
    Assert.Equal("iiex:castgratebar", spec.Output.Code.ToString());
    Assert.Equal(
      4 * StructuralCastItemDefinitions.GrateBarUnits,
      spec.Capacity
    );
    Assert.Equal(4, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  [Fact]
  // Fails when the buckstay row pours fewer than six lengths, takes the wrong units, or sets a pocket outside the filling's sand.
  public void The_buckstay_row_holds_six_lengths_in_the_fillings_sand() {
    MoldSpec spec = FloorFlaskMold("castbuckstay");

    Assert.Equal(6, spec.Pieces);
    Assert.Equal("iiex:castbuckstay", spec.Output.Code.ToString());
    Assert.Equal(
      6 * StructuralCastItemDefinitions.BuckstayUnits,
      spec.Capacity
    );
    Assert.Equal(6, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  [Fact]
  // Fails when the end plate row pours three plates, takes other than 280 units a plate, or sets a pocket outside the filling's sand.
  public void The_end_plate_row_holds_two_plates_in_the_fillings_sand() {
    MoldSpec spec = FloorFlaskMold("castendplates");

    Assert.Equal(2, spec.Pieces);
    Assert.Equal("iiex:castendplate", spec.Output.Code.ToString());
    Assert.Equal(560, spec.Capacity);
    Assert.Equal(2, spec.Cavity.Length);
    Assert.All(
      spec.Cavity,
      c => {
        Assert.InRange(c.X1, 2f, 30f);
        Assert.InRange(c.X2, 2f, 30f);
        Assert.InRange(c.Z1, -14f, 14f);
        Assert.InRange(c.Z2, -14f, 14f);
      }
    );
  }

  [Theory]
  [InlineData("castroundflanges", "castflange-round", 110, 0)]
  // Fails when a flange row pours a count other than the filling's Piece groups, pays runner metal as a share, or sets a ring outside its piece's level sand (mutant: the round row's units 100, or its share 170).
  public void A_flange_row_pours_its_drawn_rings_and_no_share(
    string type,
    string output,
    int units,
    int share
  ) {
    MoldSpec spec = FloorFlaskMold(type);
    JArray pieces = (JArray)
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "casting",
            $"floorflask-filling-{type}.json"
          )
        )
      )["elements"]!;
    var levels = pieces
      .Where(e => ((string)e["name"]!).StartsWith("Piece"))
      .Select(e =>
        e["children"]!.Single(c => (string)c["name"]! == "Level")[
          "children"
        ]!.Single()
      )
      .ToList();

    Assert.Equal($"iiex:{output}", spec.Output.Code.ToString());
    Assert.Equal(4, levels.Count);
    Assert.Equal(levels.Count, spec.Pieces);
    Assert.Equal(levels.Count * units, spec.Capacity);
    Assert.Equal(share, spec.Share);
    Assert.Equal(levels.Count, spec.Cavity.Length);
    for (int k = 0; k < levels.Count; k++) {
      var from = levels[k]["from"]!;
      var to = levels[k]["to"]!;
      Assert.InRange(spec.Cavity[k].X1, (float)from[0]!, (float)to[0]!);
      Assert.InRange(spec.Cavity[k].X2, (float)from[0]!, (float)to[0]!);
      Assert.InRange(spec.Cavity[k].Z1, (float)from[2]!, (float)to[2]!);
      Assert.InRange(spec.Cavity[k].Z2, (float)from[2]!, (float)to[2]!);
    }
  }

  [Fact]
  // Fails when the casing row's capacity takes the chequer plate's units, not 320 a plate.
  public void The_casing_row_capacity_is_two_plates_of_320() {
    MoldSpec spec = FloorFlaskMold("castcasingplates");

    Assert.Equal(2, spec.Pieces);
    Assert.Equal(2 * 320, spec.Capacity);
    Assert.Equal(2, spec.Cavity.Length);
    Assert.Equal("iiex:castplate-casing", spec.Output.Code.ToString());
    Assert.Equal("iiex:floorflask", spec.Station);
  }

  #endregion

  #region Blocks

  [Theory]
  [InlineData("castiron-wallbox")]
  // Fails when a faced block loses a brick or a side group: 9 bricks x 4 sides = 36 states, spun by ExOrientable.
  public void A_faced_block_has_nine_bricks_and_four_sides(string code) {
    JObject block = Block(code);
    JArray groups = (JArray)block["variantgroups"]!;

    Assert.Equal(
      StructuralDefinitions.Bricks,
      groups.Single(g => (string)g["code"]! == "brick")["states"]!.Select(s =>
        (string)s!
      )
    );
    Assert.Equal(
      ["n", "e", "s", "w"],
      groups.Single(g => (string)g["code"]! == "side")["states"]!.Select(s =>
        (string)s!
      )
    );
    Assert.Contains(
      block["behaviors"]!,
      b => (string)b["name"]! == "ExOrientable"
    );
  }

  private static readonly string[] Faces =
  [
    "north",
    "east",
    "south",
    "west",
    "up",
    "down",
  ];

  private static bool Declared(JToken? sides, string face) =>
    (bool?)sides?[face] ?? (bool)sides!["all"]!;

  [Fact]
  // Fails when the wall box leaves any one face open to the neighbour, such as sidesolid {all: true, north: false}.
  public void The_wall_box_is_solid_on_every_face() {
    JToken? sides = Block("castiron-wallbox")["sidesolid"];

    Assert.All(Faces, face => Assert.True(Declared(sides, face), face));
  }

  [Theory]
  [InlineData("n", "south")]
  [InlineData("e", "west")]
  [InlineData("s", "north")]
  [InlineData("w", "east")]
  // Fails when the wall box's opening is opaque, or opens any face but the one turned to the player.
  public void The_wall_box_is_opaque_on_all_but_its_open_face(
    string side,
    string open
  ) {
    JToken? sides = Block("castiron-wallbox")["sideopaqueByType"]![$"*-{side}"];

    Assert.All(
      Faces,
      face => Assert.Equal(face != open, Declared(sides, face))
    );
  }

  [Theory]
  [InlineData("castiron-wallbox")]
  // Fails when a faced block's drawn face, at the north of its shape, is spun to the side the player looked toward
  // (the shape's turn offset 0, not 180): it must come to the player's own side, opposite the token.
  public void A_faced_block_draws_its_face_toward_the_player_who_placed_it(
    string code
  ) {
    JToken turns = Block(code)["shape"]!["rotateYByType"]!;
    var drawnNorthFaces = new Dictionary<int, string> {
      [0] = "n",
      [90] = "w",
      [180] = "s",
      [270] = "e",
    };
    var opposite = new Dictionary<string, string> {
      ["n"] = "s",
      ["e"] = "w",
      ["s"] = "n",
      ["w"] = "e",
    };

    foreach (string looked in new[] { "n", "e", "s", "w" })
      Assert.Equal(
        opposite[looked],
        drawnNorthFaces[(int)turns[$"*-{looked}"]!]
      );
  }

  #endregion

  #region Joins

  [Fact]
  // Fails when a grid recipe takes a casing plate into a block of the structural set (mutation: the wall box join takes
  // iiex:castplate-casing): the plates are fitted on furnace brick in the world.
  public void No_structural_block_is_joined_from_casing_plates() {
    foreach (
      ExRecipeDef recipe in DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExRecipeDef>()
        .Where(d => d.Code.StartsWith("castiron"))
    )
      Assert.DoesNotContain(
        "castplate-casing",
        recipe.ToJson().ToString(),
        System.StringComparison.Ordinal
      );
  }

  [Fact]
  // Fails when the chisel is dropped from the wall box join.
  public void The_wall_box_join_takes_the_chisel_beside_the_hammer() {
    IReadOnlyList<JObject> grids = Grids("castironwallbox");

    Assert.Equal(4, grids.Count);
    foreach (JObject grid in grids) {
      var ingredients = (JObject)grid["ingredients"]!;
      Assert.Equal("game:chisel-*", (string)ingredients["C"]!["code"]!);
      Assert.True((bool)ingredients["C"]!["isTool"]!);
      Assert.Equal("game:hammer-*", (string)ingredients["H"]!["code"]!);
      Assert.Equal("iiex:castwallbox", (string)ingredients["W"]!["code"]!);
    }
    Assert.Equal(
      [
        "castiron-wallbox-{brick}-n",
        "castiron-wallbox-fire-n",
        "castiron-wallbox-fire-n",
        "castiron-wallbox-slag-n",
      ],
      grids.Select(g => ((string)g["output"]!["code"]!)[5..])
    );
  }

  #endregion

  #region Splits

  private static JObject SplitFor(string recipe, string brick) =>
    Grids(recipe)
      .Single(g =>
        (string)g["ingredients"]!["B"]!["code"]!
        == $"iiex:castiron-wallbox-{brick}-n"
      );

  [Theory]
  [InlineData("castironwallboxsplit")]
  // Fails when a brick state has no split: slag's recipe dropped, or a block code missing from the nine.
  public void Each_brick_state_has_its_split_returning_the_bricks_its_join_took(
    string recipe
  ) {
    IReadOnlyList<JObject> grids = Grids(recipe);

    Assert.Equal(StructuralDefinitions.Bricks.Length, grids.Count);
    foreach (string brick in StructuralDefinitions.Bricks) {
      JToken returned = SplitFor(recipe, brick)["ingredients"]!["B"]![
        "returnedStack"
      ]!;
      Assert.Equal(
        brick switch {
          "slag" => "iiex:slagbrick",
          _ => $"game:burnedbrick-{brick}",
        },
        (string)returned["code"]!
      );
      Assert.Equal(brick == "slag" ? 4 : 2, (int)returned["quantity"]!);
    }
  }

  [Fact]
  // Fails when the wall box split gives other than the one casting.
  public void The_wall_box_split_gives_the_casting() {
    foreach (JObject grid in Grids("castironwallboxsplit")) {
      Assert.Equal("iiex:castwallbox", (string)grid["output"]!["code"]!);
      Assert.Equal(1, (int)grid["output"]!["quantity"]!);
    }
  }

  #endregion

  #region Icon

  // Fails when a side's icon turns its brick back to the slot (mutation: the guiRotation of *-n is -20, 0, 0).
  [Theory]
  [InlineData("castiron-wallbox")]
  public void The_icon_of_every_side_shows_the_iron_face(string code) {
    const double slotTurn = -45.3;
    JObject block = Block(code);
    JToken shape = block["shape"]!["rotateYByType"]!;
    JToken? turns = block["attributes"]!["itemViewsByType"];

    foreach (string side in new[] { "n", "e", "s", "w" }) {
      double drawn = (double)shape[$"*-{side}"]!;
      double gui = (double?)turns?[$"*-{side}"]?["guiRotation"]![1] ?? slotTurn;

      // The iron is drawn on the shape's north, which an unturned slot shows.
      Assert.True(
        System.Math.Cos((drawn + gui) * System.Math.PI / 180) > 0.5,
        $"{code}-{side} shows its back: {drawn} + {gui}"
      );
    }
  }

  #endregion
}
