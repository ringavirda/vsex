using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Structural;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast-iron stairs and the binder: their blocks, joins and splits, and the floor's split.</summary>
public class StructuralStairsAndBinderTests {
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

  private static JObject SplitFor(string recipe, string blockCode) =>
    Grids(recipe)
      .Single(g => (string)g["ingredients"]!["B"]!["code"]! == blockCode);

  #region Stairs

  [Theory]
  [InlineData("north")]
  [InlineData("west")]
  [InlineData("south")]
  [InlineData("east")]
  // Fails when the stairs' down side turns opaque again, so the ground under the open strip at the nose draws no top face, or the back side or the down side stops being solid (mutant: sideopaqueByType dropped from the definition).
  public void The_stairs_stand_solid_below_and_leave_the_ground_drawn(
    string facing
  ) {
    JObject block = Block("castiron-stairs");
    string code = $"castiron-stairs-fire-up-{facing}-free";
    List<string> opaque = OpaqueFaceCoverGuards.OpaqueSides(block, code);

    Assert.Equal([facing], opaque);
    Assert.True(
      (bool)block["sideSolidOpaqueAoByType"]![$"*-up-{facing}-*"]!["down"]!
    );
  }

  [Fact]
  // Fails when the cover or the horizontal orientation group is dropped, or a rail group returns: 9 bricks x 4 facings x 2 covers = 72 states.
  public void The_stairs_carry_seventy_two_states() {
    JArray groups = (JArray)Block("castiron-stairs")["variantgroups"]!;
    int Count(string code) =>
      groups.Single(g => (string?)g["code"] == code)["states"]!.Count();

    Assert.Equal(StructuralDefinitions.Bricks.Length, Count("brick"));
    Assert.Equal(1, Count("updown"));
    Assert.Contains(
      groups,
      g =>
        (string?)g["loadFromProperties"]
        == "game:abstract/horizontalorientation"
    );
    Assert.Equal(2, Count("cover"));
    Assert.DoesNotContain(groups, g => (string?)g["code"] == "rail");
    Assert.Equal(72, Count("brick") * Count("updown") * 4 * Count("cover"));
  }

  [Fact]
  // Fails when the fire stairs' join loses its bolt bundle, or takes other than two cast plates (mutant: the join takes iiex:castplate-chequer).
  public void The_fire_stairs_join_takes_two_plates_and_a_bolt_bundle() {
    JObject fire = Grids("castironstairs")
      .Single(g =>
        (string)g["output"]!["code"]!
        == "iiex:castiron-stairs-fire-up-north-free"
      );
    var ingredients = (JObject)fire["ingredients"]!;

    Assert.Equal("iiex:castplate-chequer", (string)ingredients["P"]!["code"]!);
    Assert.Equal(2, (int)ingredients["P"]!["quantity"]!);
    Assert.Equal("iiex:bolt", (string)ingredients["T"]!["code"]!);
    Assert.Equal(1, (int)ingredients["T"]!["quantity"]!);
    Assert.Equal(
      "game:brickstairs-fire-up-north-free",
      (string)ingredients["B"]!["code"]!
    );
    Assert.Equal("game:hammer-*", (string)ingredients["H"]!["code"]!);
  }

  [Fact]
  // Fails when the slag stairs' join takes vanilla's stair, or the coloured join loses its brick capture.
  public void Each_brick_kind_joins_its_own_stair() {
    Assert.Equal(
      [
        "game:brickstairs-four-*-up-north-free",
        "game:brickstairs-fire-up-north-free",
        "iiex:slag-brickstairs-up-north-free",
      ],
      Grids("castironstairs")
        .Select(g => (string)g["ingredients"]!["B"]!["code"]!)
    );
    Assert.Equal(
      "castiron-stairs-{brick}-up-north-free",
      ((string)Grids("castironstairs")[0]["output"]!["code"]!)[5..]
    );
  }

  [Theory]
  [InlineData("castiron-stairs", 8)]
  [InlineData("castiron-gratestairs", 4)]
  [InlineData("castiron-rakingrailing", 12)]
  // Fails when a standing raking railing draws below or above its declared reach, or a snowy stair loses its declared draw reach (attributes.drawReach), or the grating stairs' strings draw below the reach they declare, or the law draws fewer variants than 4 facings x 2 covers for the stairs, 4 facings for the grating stairs, 12 for the raking railing. The law places each block with an empty store, so a stair holding rails and newels is drawn by A_stair_holding_every_part_draws_them_inside_its_reach.
  public void Every_stair_state_draws_inside_its_cell_and_its_declared_reach(
    string code,
    int states
  ) {
    BlockLaws.Law draw = BlockLaws.Run(
      "iiex",
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExBlockDef>()
        .Where(d => d.Code == code),
      [typeof(BlockStructureFiller).Assembly, Iiex]
    )["draw"];

    Assert.True(draw.Findings.Count == 0, string.Join("\n", draw.Findings));
    Assert.True(
      draw.Cases >= states,
      $"the law drew {draw.Cases} stair states"
    );
  }

  #endregion

  #region Grating stairs

  [Fact]
  // Fails when a side of the grating stairs turns solid or opaque.
  public void The_grating_stairs_are_open_on_every_side() {
    JObject block = Block("castiron-gratestairs");

    Assert.False((bool)block["sidesolid"]!["all"]!);
    Assert.False((bool)block["sideopaque"]!["all"]!);
    Assert.Equal(0, (int)block["lightAbsorption"]!);
    foreach (string facing in new[] { "north", "west", "south", "east" })
      Assert.Empty(
        OpaqueFaceCoverGuards.OpaqueSides(
          block,
          $"castiron-gratestairs-{facing}"
        )
      );
  }

  [Fact]
  // Fails when a tread's collision leaves its drawn bars: the boxes are in the frame of a flight climbing south, the shape climbs north.
  public void The_grating_stairs_collision_is_their_two_drawn_treads() {
    JObject shape = JObject.Parse(
      System.IO.File.ReadAllText(
        MegablockFrames.ShapeFile("iiex:castiron/gratestairs")
      )
    );
    JArray boxes = (JArray)
      Block("castiron-gratestairs")["collisionSelectionBoxes"]!;

    Assert.Equal(2, boxes.Count);
    foreach ((string tread, int box) in new[] { ("Lower", 0), ("Upper", 1) }) {
      List<JToken> rims =
      [
        .. shape["elements"]!.Where(e =>
          ((string)e["name"]!).StartsWith(tread + "Rim")
        ),
      ];
      Assert.Equal(4, rims.Count);
      Assert.Equal(
        rims.Min(e => (double)e["from"]![1]!),
        16 * (double)boxes[box]["y1"]!
      );
      Assert.Equal(
        rims.Max(e => (double)e["to"]![1]!),
        16 * (double)boxes[box]["y2"]!
      );
      Assert.Equal(
        16 - rims.Max(e => (double)e["to"]![2]!),
        16 * (double)boxes[box]["z1"]!
      );
      Assert.Equal(
        16 - rims.Min(e => (double)e["from"]![2]!),
        16 * (double)boxes[box]["z2"]!
      );
    }
  }

  [Fact]
  // Fails when the join takes other than one grating, two buckstays and a bolt bundle (mutant: one buckstay), or the stair remelts as other than the castings it took (mutant: materialUnits of the grating alone).
  public void The_grating_stairs_join_takes_a_grating_two_buckstays_and_a_bolt_bundle() {
    JObject join = Grids("castirongratestairs").Single();
    var ingredients = (JObject)join["ingredients"]!;

    Assert.Equal("iiex:castiron-grating", (string)ingredients["G"]!["code"]!);
    Assert.Equal(1, (int)ingredients["G"]!["quantity"]!);
    Assert.Equal("iiex:castbuckstay", (string)ingredients["S"]!["code"]!);
    Assert.Equal(2, (int)ingredients["S"]!["quantity"]!);
    Assert.Equal("iiex:bolt", (string)ingredients["T"]!["code"]!);
    Assert.Equal(1, (int)ingredients["T"]!["quantity"]!);
    Assert.Equal("game:hammer-*", (string)ingredients["H"]!["code"]!);
    Assert.Equal(
      1020,
      (int)Block("castiron-gratestairs")["attributes"]!["materialUnits"]!
    );
    Assert.Equal(
      "iiex:castiron-gratestairs-north",
      (string)join["output"]!["code"]!
    );
    Assert.Equal(1, (int)join["output"]!["quantity"]!);
  }

  [Fact]
  // Fails when the grating stairs step with another sound than the floor grating.
  public void The_grating_stairs_step_with_the_gratings_sound() =>
    Assert.Equal(
      (string)Block("castiron-grating")["sounds"]!["walk"]!,
      (string)Block("castiron-gratestairs")["sounds"]!["walk"]!
    );

  #endregion

  #region Splits

  [Fact]
  // Fails when the fire floor's split loses its returnedStack, or gives other than the floor's two plates.
  public void The_fire_floor_split_gives_two_plates_and_returns_two_fire_bricks() {
    JObject split = SplitFor("castironfloorsplit", "iiex:castiron-floor-fire");

    Assert.Equal("iiex:castplate-chequer", (string)split["output"]!["code"]!);
    Assert.Equal(2, (int)split["output"]!["quantity"]!);
    JToken returned = split["ingredients"]!["B"]!["returnedStack"]!;
    Assert.Equal("game:burnedbrick-fire", (string)returned["code"]!);
    Assert.Equal(2, (int)returned["quantity"]!);
  }

  [Fact]
  // Fails when the slag stairs' split returns bricks, not the one slag stair, or loses its state, or gives other than two cast plates (mutant: the split gives iiex:castplate-chequer).
  public void Each_brick_state_has_a_stairs_split_returning_its_stair() {
    IReadOnlyList<JObject> grids = Grids("castironstairssplit");

    Assert.Equal(StructuralDefinitions.Bricks.Length, grids.Count);
    foreach (string brick in StructuralDefinitions.Bricks) {
      JToken returned = SplitFor(
        "castironstairssplit",
        $"iiex:castiron-stairs-{brick}-up-north-free"
      )["ingredients"]!["B"]!["returnedStack"]!;
      Assert.Equal(
        brick switch {
          "fire" => "game:brickstairs-fire-up-north-free",
          "slag" => "iiex:slag-brickstairs-up-north-free",
          _ => $"game:brickstairs-four-{brick}-up-north-free",
        },
        (string)returned["code"]!
      );
      Assert.Equal("block", (string)returned["type"]!);
      Assert.Equal(1, (int)returned["quantity"]!);
      JToken output = SplitFor(
        "castironstairssplit",
        $"iiex:castiron-stairs-{brick}-up-north-free"
      )["output"]!;
      Assert.Equal("iiex:castplate-chequer", (string)output["code"]!);
      Assert.Equal(2, (int)output["quantity"]!);
    }
  }

  [Fact]
  // Fails when a brick state has no floor split: slag's recipe dropped, or a block code missing from the nine.
  public void Each_brick_state_has_a_floor_split_returning_its_bricks() {
    Assert.Equal(
      StructuralDefinitions.Bricks.Length,
      Grids("castironfloorsplit").Count
    );
    foreach (string brick in StructuralDefinitions.Bricks) {
      JToken returned = SplitFor(
        "castironfloorsplit",
        $"iiex:castiron-floor-{brick}"
      )["ingredients"]!["B"]!["returnedStack"]!;
      Assert.Equal(brick == "slag" ? 4 : 2, (int)returned["quantity"]!);
    }
  }

  #endregion

  #region Binder

  [Fact]
  // Fails when the binder takes one rod, or the split gives back other than two.
  public void The_binder_takes_two_rods_and_its_split_gives_them_back() {
    JObject join = Grids("binder").Single();
    JObject split = Grids("bindersplit").Single();

    Assert.Equal("game:rod-*", (string)join["ingredients"]!["R"]!["code"]!);
    Assert.Equal(2, (int)join["ingredients"]!["R"]!["quantity"]!);
    Assert.Equal("iiex:binder-n", (string)join["output"]!["code"]!);
    Assert.Equal("game:rod-iron", (string)split["output"]!["code"]!);
    Assert.Equal(2, (int)split["output"]!["quantity"]!);
    Assert.Equal("game:hammer-*", (string)split["ingredients"]!["H"]!["code"]!);
  }

  [Fact]
  // Fails when the binder declares a solid face.
  public void The_binder_declares_no_solid_face() {
    JObject block = Block("binder");

    Assert.False((bool)block["sidesolid"]!["all"]!);
    Assert.False((bool)block["sideopaque"]!["all"]!);
    Assert.Equal(
      ["n", "e", "s", "w"],
      ((JArray)block["variantgroups"]!).Single(g =>
        (string)g["code"]! == "side"
      )["states"]!.Select(s => (string)s!)
    );
  }

  #endregion
}
