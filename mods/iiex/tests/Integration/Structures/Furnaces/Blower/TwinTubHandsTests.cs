using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.StrokeCounter;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The blower's two hands: which one a placement puts down, what a standing one gives back, and how its
/// counter reads.</summary>
public class TwinTubHandsTests {
  private const string Drawn = "twintubblower";
  private const string Mirror = "twintubblowermirror";

  private static readonly (double X, double Z)[] Quarters =
  [
    (0.2, 0.2),
    (0.8, 0.8),
    (0.2, 0.8),
    (0.8, 0.2),
  ];

  private static FacingWorld World() =>
    new(BlockTwinTubMPBlower.Definitions("iiex").ToArray());

  private static Block Held(FacingWorld w) =>
    w.Held<BlockTwinTubMPBlower>("orientation", "n");

  // A floor aim at (x, z) of the placing cell, or the same point aimed at through the wall across from the player.
  private static Action<BlockSelection> Aim(
    BlockFacing stand,
    bool wall,
    double x,
    double z
  ) =>
    selection => {
      if (!wall) {
        selection.HitPosition = new Vec3d(x, 1, z);
        return;
      }
      Vec3i normal = stand.Normali;
      selection.Face = stand;
      selection.DidOffset = true;
      selection.HitPosition = new Vec3d(
        normal.X != 0 ? Math.Max(normal.X, 0) : x,
        0.5,
        normal.Z != 0 ? Math.Max(normal.Z, 0) : z
      );
    };

  public static TheoryData<string, bool> Looks {
    get {
      var data = new TheoryData<string, bool>();
      foreach (string side in new[] { "north", "east", "south", "west" }) {
        data.Add(side, false);
        data.Add(side, true);
      }
      return data;
    }
  }

  // Fails when a point aimed at picks the mirrored hand.
  [Theory]
  [MemberData(nameof(Looks))]
  public void Every_point_aimed_at_places_the_drawn_hand(string side, bool wall) {
    BlockFacing stand = BlockFacing.FromCode(side);
    foreach ((double x, double z) in Quarters) {
      FacingWorld w = World();

      Block placed = w.Place(Held(w), stand, aim: Aim(stand, wall, x, z));

      Assert.Equal(Drawn, placed.Variant["type"]);
    }
  }

  // Fails when the node's own placement puts down another block than the preview shows.
  [Theory]
  [MemberData(nameof(Looks))]
  public void The_preview_and_the_placement_name_one_block(
    string side,
    bool wall
  ) {
    BlockFacing stand = BlockFacing.FromCode(side);
    foreach ((double x, double z) in Quarters.Append((0.5, 0.5))) {
      FacingWorld w = World();
      Action<BlockSelection> aim = Aim(stand, wall, x, z);

      Block? previewed = w.PlacedBlockOf(Held(w), stand, aim);
      Block placed = w.Place(Held(w), stand, aim: aim);

      Assert.Equal(previewed!.Code, placed.Code);
    }
  }

  // Fails when the mirrored hand loses ExSideChoice, so a picked or broken one gives a stack of itself.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void Either_hand_drops_and_picks_the_drawn_north_stack(string side) {
    var hands = new HashSet<string>();
    foreach (string hand in new[] { Drawn, Mirror }) {
      FacingWorld w = World();
      Block placed = w.World.World.GetBlock(
        new AssetLocation($"iiex:furnace-{hand}-{side[..1]}")
      );
      w.World.Place(FacingWorld.Pos, placed);
      hands.Add(placed.Variant["type"]);

      ItemStack picked = placed.OnPickBlock(w.World.World, FacingWorld.Pos);
      ItemStack[] dropped = placed.GetDrops(
        w.World.World,
        FacingWorld.Pos,
        w.World.Player().Player
      );

      Assert.Equal(
        "iiex:furnace-twintubblower-n",
        picked.Block.Code.ToString()
      );
      Assert.Equal(
        "iiex:furnace-twintubblower-n",
        Assert.Single(dropped).Block.Code.ToString()
      );
    }
    Assert.Equal([Drawn, Mirror], hands.Order());
  }

  private sealed class CounterHost : BlockEntity;

  private static BEBehaviorStrokeCounter Counted(string hand, int strokes) {
    var def = BlockTwinTubMPBlower
      .Definitions("iiex")
      .Select(DefinitionLayouts.Resolved)
      .Single(d => (string)d["variantgroups"]![0]!["states"]![0]! == hand);
    var world = new TestWorld();
    var block = TestBlocks.Configure(new Block(), "iiex:twintubfixture", 1);
    var be = new CounterHost { Pos = new BlockPos(0, 0, 0), Block = block };
    world.Place(be.Pos, block, be);
    world.Attach(be);
    var counter = new BEBehaviorStrokeCounter(be);
    be.Behaviors.Add(counter);
    counter.Initialize(
      world.Api,
      new JsonObject(
        def["entityBehaviors"]!.Single(b =>
          (string?)b["name"] == "iiex.BEBehaviorStrokeCounter"
        )["properties"]!
      )
    );
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(new ItemStack(world.RegisterItem("iiex:strokecounter")));
    counter.TryFit(player.ActiveSlot);
    counter.CountStrokes(strokes);
    return counter;
  }

  // The needles' element names and places in the shape, in voxels of the principal cell.
  private static List<(string Name, double X, double Z)> Needles(string hand) {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          hand + ".json"
        )
      )
    );
    JToken counter = shape["elements"]!.Single(e =>
      (string?)e["name"] == "Counter"
    );
    return
    [
      .. counter["children"]!
        .Where(c => ((string)c["name"]!).StartsWith("CounterNeedle"))
        .Select(c =>
          (
            (string)c["name"]!,
            (double)counter["from"]![0]! + (double)c["rotationOrigin"]![0]!,
            (double)counter["from"]![2]! + (double)c["rotationOrigin"]![2]!
          )
        ),
    ];
  }

  // Fails when the mirrored hand keeps the drawn needle order, its dial of thousands then on the right of the
  // player who reads it from the counter's side.
  [Theory]
  [InlineData(Drawn, 1)]
  [InlineData(Mirror, -1)]
  public void The_dials_read_thousands_to_units_from_the_counters_side(
    string hand,
    int eastward
  ) {
    BEBehaviorStrokeCounter counter = Counted(hand, 1234);
    float[] angles = counter.NeedleAngles();
    List<(string Name, double X, double Z)> needles = Needles(hand);
    Assert.All(needles, n => Assert.Equal(eastward, Math.Sign(n.X - 8)));

    // Looking west from the east side the left hand points south, and the other way about from the west.
    float[] leftToRight =
    [
      .. needles
        .OrderByDescending(n => n.Z * eastward)
        .Select(n =>
          angles[Array.IndexOf(counter.Declaration.Needles, n.Name)]
        ),
    ];

    Assert.Equal(4, leftToRight.Length);
    for (int i = 0; i < 4; i++)
      Assert.Equal(
        -(float)(1234 * 18.0 / Math.Pow(10, 3 - i) % 360.0),
        leftToRight[i],
        0.001f
      );
  }

  // Fails when a hand's needles turn anticlockwise seen from above: needleSign 1.
  [Theory]
  [InlineData(Drawn)]
  [InlineData(Mirror)]
  public void The_needles_go_clockwise_seen_from_above(string hand) {
    float[] angles = Counted(hand, 1).NeedleAngles();

    Assert.Equal(4, angles.Length);
    Assert.All(angles, a => Assert.True(a < 0, $"{hand}: {a}"));
  }
}

/// <summary>The bill of the blower's two hands.</summary>
[Collection(SharedIiex.Name)]
public class TwinTubHandsBillTests(SharedIiex shared) {
  private List<string> Bill(string type) {
    Block block = shared.World.World.GetBlock(
      new AssetLocation($"iiex:furnace-{type}-n")
    );
    var stages = (JArray)
      block
        .BlockEntityBehaviors.Single(b => b.Name == "ExRightClickConstructable")
        .properties.Token["stages"]!;
    return
    [
      .. stages.Select(
        (stage, i) =>
          i
          + " "
          + string.Join(
            ", ",
            ((stage["requireStacks"] as JArray) ?? []).Select(r =>
              $"{(string?)r["name"] ?? (string?)r["code"]} x{(int)r["quantity"]!}"
            )
          )
      ),
    ];
  }

  // Fails when a cost row misses the mirrored hand, which then pays the normal bill at the cheap level.
  [Fact]
  public void Both_hands_cost_the_same_at_every_recipe_level() {
    List<string> normal = Bill("twintubblower");
    Assert.Equal(normal, Bill("twintubblowermirror"));

    using var cheap = new CheapLevel(shared.World);

    Assert.NotEqual(normal, Bill("twintubblower"));
    Assert.Equal(Bill("twintubblower"), Bill("twintubblowermirror"));
  }
}
