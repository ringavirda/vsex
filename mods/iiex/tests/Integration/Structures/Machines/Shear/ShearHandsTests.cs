using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's two hands: the cells stock is offered at, the drawn turn of the shaft, the bill and what a
/// standing one gives back.</summary>
public class ShearHandsTests {
  private const string Drawn = "shear";
  private const string Mirror = "shearmirror";

  // Fails when the mirrored hand takes stock at the drawn hand's cells (mutant: NestOffset or FarEndOffset left at the
  // drawn hand's sign), or its job is not found.
  [Theory]
  [InlineData(Drawn, -1)]
  [InlineData(Drawn, -2)]
  [InlineData(Mirror, 1)]
  [InlineData(Mirror, 2)]
  public void Either_hand_cuts_stock_offered_at_the_nest_and_the_far_end(
    string hand,
    int x
  ) {
    var (world, shear, pos) = ShearStationTests.Shear(
      ShearStationTests.Registry(),
      hand: hand
    );
    using (world) {
      shear.TryFitBlades(ShearStationTests.Blades(world, 1), out _);
      ShearStationTests.Turning(world, pos);
      var block = (BlockShear)world.GetBlock(pos);
      TestPlayer player = world.Player();
      player.Hold(ShearStationTests.Stock(world));
      bool Offer(int at) =>
        ((IFillerInteractionTarget)block).OnFillerInteractStart(
          world.World,
          player.Player,
          new BlockSelection { Position = pos },
          pos.AddCopy(at, 0, 0)
        );

      Offer(-x);
      Assert.False(shear.IsStroking);
      Offer(x);
      Assert.True(shear.IsStroking);
      Assert.Equal(pos.AddCopy(Math.Sign(x), 0, 0), block.NestCell(pos));

      for (int tick = 0; tick < 240 && shear.IsStroking; tick++)
        ShearStationTests.Roll(shear, 0.25f);
      Assert.False(shear.IsStroking);
      Assert.Contains(
        world.Drops,
        d => d.Collectible.Code.ToString() == "iiex:squarebar"
      );
    }
  }

  private static JObject Cycle(string hand) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          hand + ".json"
        )
      )
    )["animations"]!
      .OfType<JObject>()
      .Single(a => (string?)a["code"] == "cycle");

  // Degrees about the drawing's z axis the clip has `element` turned at the keyframe `frame`, or at the first one after
  // it that turns the element.
  private static float Turned(string hand, string element, int frame) =>
    Cycle(hand)["keyframes"]!
      .Where(k => (int)k["frame"]! >= frame)
      .Select(k => (float?)k["elements"]?[element]?["rotationZ"])
      .First(z => z != null && (frame == 0 || z != 0f))
    ?? 0f;

  // Fails when the mirrored hand's crank keeps the drawn hand's sign, its shaft then drawn against the line's (mutant:
  // DrawSign without IsMirrored).
  [Theory]
  [InlineData("ns", 0.4f)]
  [InlineData("ns", -0.4f)]
  [InlineData("we", 0.4f)]
  [InlineData("we", -0.4f)]
  public void Either_hands_shaft_is_drawn_turning_the_same_way(
    string orientation,
    float angle
  ) {
    float ShownTurn(string hand) {
      var (world, shear, _) = ShearStationTests.Shear(
        orientation: orientation,
        hand: hand
      );
      using (world) {
        shear.DrawCrank(world.World, angle);
        float frame = ShearCrank.Frame(
          (float)ReflectionHelpers.GetField(shear, "_drawCrank")!
        );
        if (frame > ShearCrank.Frames / 2f)
          frame -= ShearCrank.Frames;
        return MathF.Sign(Turned(hand, "Shaft", 1)) * frame;
      }
    }

    float drawn = ShownTurn(Drawn);

    Assert.True(MathF.Abs(drawn) > 1f);
    Assert.Equal(drawn, ShownTurn(Mirror), 0.001f);
  }

  // Fails when the mirrored clip closes the blade the other way or at another frame than the crank counts as the close.
  [Fact]
  public void Either_hands_blade_is_lowest_at_the_close() {
    float close = Turned(Drawn, "CutterMass", ShearCrank.CloseFrame);

    Assert.True(close > 10f);
    Assert.Equal(
      -close,
      Turned(Mirror, "CutterMass", ShearCrank.CloseFrame),
      0.001f
    );
  }

  // Fails when a stage of the mirrored hand asks for another part or count, or draws other elements.
  [Fact]
  public void Both_hands_are_paid_the_same() {
    JArray[] bills =
    [
      .. BlockShear.Definitions("iiex").Select(DefinitionStages.Of),
    ];

    Assert.Equal(2, bills.Length);
    Assert.Equal(3, bills[0].Count);
    Assert.Equal(bills[0].ToString(), bills[1].ToString());
  }

  // Fails when the mirrored hand loses ExSideChoice, so a picked or broken one gives a stack of itself.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void Either_hand_picks_and_drops_the_drawn_north_stack(string side) {
    foreach (string hand in new[] { Drawn, Mirror }) {
      var w = new FacingWorld(BlockShear.Definitions("iiex").ToArray());
      Block placed = w.World.World.GetBlock(
        new AssetLocation($"iiex:forming-{hand}-{side}")
      );
      w.World.Place(FacingWorld.Pos, placed);

      ItemStack picked = placed.OnPickBlock(w.World.World, FacingWorld.Pos);
      ItemStack[] dropped = placed.GetDrops(
        w.World.World,
        FacingWorld.Pos,
        w.World.Player().Player
      );

      Assert.Equal("iiex:forming-shear-n", picked.Block.Code.ToString());
      Assert.Equal(
        "iiex:forming-shear-n",
        Assert.Single(dropped).Block.Code.ToString()
      );
    }
  }
}
