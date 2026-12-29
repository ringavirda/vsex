using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's two hands as placed: the side each stands to, its drive port and what a standing one gives
/// back.</summary>
public class ShaperHandsTests {
  private const string Drawn = "shaper";
  private const string Mirror = "shapermirror";

  private static readonly string[] Sides = ["north", "east", "south", "west"];

  private static FacingWorld World() =>
    new(
      IiexFileDefs.Block("forming/shaper"),
      IiexFileDefs.Block("forming/shapermirror")
    );

  private static Block Held(FacingWorld w) => w.Held<BlockShaper>("side", "n");

  public static TheoryData<string> Looks => [.. Sides];

  // Fails when the hands are declared to mirror along another axis than the cover's (face north), the mirrored cover
  // then away from the player.
  [Theory]
  [MemberData(nameof(Looks))]
  public void Both_hands_stand_with_the_cover_toward_the_player(string side) {
    BlockFacing stand = BlockFacing.FromCode(side);
    FacingWorld w = World();
    Block drawn = w.Place(Held(w), stand);

    Assert.Equal(Drawn, drawn.Variant["type"]);
    Assert.Equal(stand, FacingWorld.MeshFacing(BlockFacing.WEST, drawn));

    List<MegablockStand> stands = MegablockStands.Of(
      w.World.World,
      Held(w),
      FacingWorld.Pos
    );
    Block mirrored = MegablockStands
      .Flipped(stands, stands.Single(s => s.Block == drawn), _ => true)
      .Block;
    FacingWorld second = World();
    Block held = Held(second);
    MegablockStands.Choose(
      second.World.World,
      second.World.Player().Player,
      held,
      second.World.World.GetBlock(mirrored.Code)
    );
    Block placed = second.Place(held, stand);

    Assert.Equal(Mirror, placed.Variant["type"]);
    Assert.Equal(stand, FacingWorld.MeshFacing(BlockFacing.EAST, placed));
  }

  // Fails when the mirrored hand's port faces east.
  [Theory]
  [MemberData(nameof(Looks))]
  public void The_port_turns_away_from_the_cover(string side) {
    foreach (
      (string hand, BlockFacing end) in new[]
      {
        (Drawn, BlockFacing.EAST),
        (Mirror, BlockFacing.WEST),
      }
    ) {
      FacingWorld w = World();
      Block placed = w.World.World.GetBlock(
        new AssetLocation($"iiex:forming-{hand}-{side[..1]}")
      );
      BlockFacing outward = ExpandedLib.Helpers.ExOrientation.RotateFacing(
        end,
        ((BlockFilledMegastructure)placed).StructureAngle
      );
      BlockFacing cell = ExpandedLib.Helpers.ExOrientation.RotateFacing(
        BlockFacing.NORTH,
        ((BlockFilledMegastructure)placed).StructureAngle
      );

      PreviewPort port = Assert.Single(
        CollectibleBehaviorMegablockPreview.Ports(
          w.World.World,
          placed,
          FacingWorld.Pos
        )
      );

      Assert.Equal(FacingWorld.Pos.AddCopy(cell), port.Cell);
      Assert.Equal(outward, port.Face);
    }
  }

  // Fails when the drawn type is renamed: a saved iiex:forming-lathe block would no longer load.
  [Fact]
  public void The_saved_codes_stand_for_each_side() {
    FacingWorld w = World();
    foreach (string side in Sides) {
      Block saved = w.World.World.GetBlock(
        new AssetLocation($"iiex:forming-shaper-{side[..1]}")
      );

      Assert.NotNull(saved);
      Assert.Equal(Drawn, saved.Variant["type"]);
      Assert.Equal(side[..1], saved.Variant["side"]);
    }
  }

  // Fails when the mirrored hand loses ExSideChoice, so a picked or broken one gives a stack of itself.
  [Theory]
  [MemberData(nameof(Looks))]
  public void Either_hand_picks_and_drops_the_drawn_north_stack(string side) {
    foreach (string hand in new[] { Drawn, Mirror }) {
      FacingWorld w = World();
      Block placed = w.World.World.GetBlock(
        new AssetLocation($"iiex:forming-{hand}-{side[..1]}")
      );
      w.World.Place(FacingWorld.Pos, placed);

      ItemStack picked = placed.OnPickBlock(w.World.World, FacingWorld.Pos);
      ItemStack[] dropped = placed.GetDrops(
        w.World.World,
        FacingWorld.Pos,
        w.World.Player().Player
      );

      Assert.Equal("iiex:forming-shaper-n", picked.Block.Code.ToString());
      Assert.Equal(
        "iiex:forming-shaper-n",
        Assert.Single(dropped).Block.Code.ToString()
      );
    }
  }
}

/// <summary>The bill of the shaper's two hands.</summary>
[Collection(SharedIiex.Name)]
public class ShaperHandsBillTests(SharedIiex shared) {
  private List<string> Bill(string type) {
    Block block = shared.World.World.GetBlock(
      new AssetLocation($"iiex:forming-{type}-n")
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
    List<string> normal = Bill("shaper");
    Assert.Equal(normal, Bill("shapermirror"));

    using var cheap = new CheapLevel(shared.World);

    Assert.NotEqual(normal, Bill("shaper"));
    Assert.Equal(Bill("shaper"), Bill("shapermirror"));
  }
}
