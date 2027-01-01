using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The two hands of a two-handed block: which one a placement puts down and what either gives
/// back.</summary>
public class ExSideChoiceTests {
  private static readonly BlockPos Cell = ExOrientableRig.Pos;

  // A click on the top of the ground under the placing cell, at (x, z) of the cell.
  private static BlockSelection Ground(double x, double z) =>
    new() {
      Position = Cell.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(x, 1, z),
      DidOffset = true,
    };

  // A click on <face> of the block the placing cell is across from, as the game offsets it.
  private static BlockSelection Across(BlockFacing face, double x, double z) =>
    new() {
      Position = Cell.Copy(),
      Face = face,
      HitPosition = new Vec3d(x, 0.5, z),
      DidOffset = true,
    };

  private static string Placed(
    ExOrientableRig rig,
    string look,
    BlockSelection selection,
    Block? held = null
  ) {
    rig.World.Place(Cell, rig.World.Accessor.GetBlock(0));
    Assert.True(rig.Place(look, selection, held));
    return rig.PlacedCode!;
  }

  // Fails when a hit point picks the hand again.
  [Theory]
  [InlineData("north", "press-n")]
  [InlineData("east", "press-e")]
  [InlineData("south", "press-s")]
  [InlineData("west", "press-w")]
  public void A_placement_takes_the_drawn_hand_at_every_hit_point(
    string look,
    string expected
  ) {
    var rig = ExOrientableRig.TwoHanded();

    foreach (double x in new[] { 0.0, 0.2, 0.5, 0.8, 1.0 })
      foreach (double z in new[] { 0.0, 0.2, 0.5, 0.8, 1.0 })
        Assert.Equal("exlib:two-" + expected, Placed(rig, look, Ground(x, z)));
  }

  // Fails when the preview chooses a hand the placement does not.
  [Fact]
  public void The_preview_and_the_placement_name_one_code() {
    var seen = new HashSet<string>();
    double[] grid = [0.0, 0.3, 0.5, 0.7, 1.0];
    foreach (string face in new[] { "up", "north", "east", "south", "west" })
      foreach (string look in new[] { "north", "east", "south", "west" })
        foreach (double u in grid)
          foreach (double v in grid) {
            BlockFacing f = BlockFacing.FromCode(face);
            var rig = ExOrientableRig.TwoHanded(() =>
              new BlockFilledMegastructure {
                Attributes = new JsonObject(
                  Newtonsoft.Json.Linq.JToken.Parse("""{"fillerOffsets":[]}""")
                ),
              }
            );
            BlockPos against = Cell.AddCopy(f.Opposite);
            rig.Occupy(against);
            var hit = new Vec3d(
              f.Axis == EnumAxis.X ? (f.Normali.X > 0 ? 1 : 0) : u,
              f.Axis == EnumAxis.Y ? 1 : 0.5,
              f.Axis == EnumAxis.Z ? (f.Normali.Z > 0 ? 1 : 0) : v
            );

            ShapeAim aim = rig.Aim(
              look,
              new BlockSelection {
                Position = against,
                Face = f,
                HitPosition = hit,
              }
            )!.Value;
            BlockSelection placing = Across(f, hit.X, hit.Z);

            Assert.True(rig.Place(look, placing));
            Assert.Equal(aim.Placed.Code.ToString(), rig.PlacedCode);
            seen.Add(rig.PlacedCode!);
          }

    Assert.Equal(4, seen.Count);
  }

  // Fails when CanonicalStack keeps the hand of the block that stands.
  [Fact]
  public void Drop_and_pick_of_either_hand_are_the_drawn_north_stack() {
    var rig = ExOrientableRig.TwoHanded();
    IPlayer player = rig.World.Player().Player;

    foreach (Block state in rig.States) {
      rig.World.Place(Cell, state);
      float drops = 1f;

      Assert.Equal(
        "exlib:two-press-n",
        state.OnPickBlock(rig.World.World, Cell).Collectible.Code.ToString()
      );
      Assert.Equal(
        "exlib:two-press-n",
        Assert
          .Single(state.GetDrops(rig.World.World, Cell, player, drops))
          .Collectible.Code.ToString()
      );
    }
    Assert.Equal(8, rig.States.Count);
  }

  // Fails when StandingOf compares the codes of the two hands: with the held one taken as is, the second case
  // differs; with the aimed one taken as is, the first does.
  [Theory]
  [InlineData("press-n", "pressmirror-n")]
  [InlineData("pressmirror-n", "press-n")]
  public void A_held_hand_aimed_at_the_other_hand_standing_is_refused_as_taken(
    string held,
    string standing
  ) {
    var rig = ExOrientableRig.TwoHanded(() =>
      new BlockFilledMegastructure {
        Attributes = new JsonObject(
          Newtonsoft.Json.Linq.JToken.Parse("""{"fillerOffsets":[]}""")
        ),
      }
    );
    Block Named(string tail) =>
      rig.States.Single(b => b.Code.Path == "two-" + tail);
    rig.World.Place(Cell, Named(standing));

    ShapeAim aim = rig.Aim(
      "north",
      new BlockSelection {
        Position = Cell.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      Named(held)
    )!.Value;

    Assert.True(aim.Refused);
    Assert.Equal(ExlibLang.MegablockRefusedTaken, aim.Reason);
  }

  // Fails when a block without ExSideChoice is given another hand, turn or pick than the one held.
  [Theory]
  [InlineData("press-n", 0.2)]
  [InlineData("press-n", 0.8)]
  [InlineData("pressmirror-n", 0.2)]
  public void A_block_without_the_behaviour_places_the_held_hand_wherever_aimed(
    string held,
    double x
  ) {
    var rig = ExOrientableRig.TwoHanded(choice: false);
    Block block = rig.States.Single(b => b.Code.Path == "two-" + held);
    string type = held[..held.LastIndexOf('-')];

    Assert.Equal(
      $"exlib:two-{type}-e",
      Placed(rig, "east", Ground(x, 0.5), block)
    );
    Assert.Equal(
      $"exlib:two-{type}-n",
      block.OnPickBlock(rig.World.World, Cell).Collectible.Code.ToString()
    );
  }

  // Fails when the held mirrored hand is placed as it is.
  [Fact]
  public void A_held_mirrored_hand_is_placed_as_the_drawn_one() {
    var rig = ExOrientableRig.TwoHanded();
    Block mirror = rig.States.Single(b => b.Code.Path == "two-pressmirror-n");

    Assert.Equal(
      "exlib:two-press-n",
      Placed(rig, "north", Ground(0.5, 0.2), mirror)
    );
  }

  // Fails when the missing hand is logged at each placement or not at all.
  [Theory]
  [InlineData(false, "type")]
  [InlineData(true, "hand")]
  public void A_missing_mirrored_hand_logs_once_and_places_the_drawn_one(
    bool mirrored,
    string key
  ) {
    var rig = ExOrientableRig.TwoHanded(mirrored: mirrored, key: key);
    rig.World.Log.Expect(EnumLogType.Error, "declares ExSideChoice");

    Assert.Equal("exlib:two-press-n", Placed(rig, "north", Ground(0.5, 0.8)));
    Assert.Equal("exlib:two-press-n", Placed(rig, "north", Ground(0.5, 0.8)));

    Assert.Contains("ExSideChoice", Assert.Single(rig.LoggedErrors));
  }

  // Fails when a declaration without a key is not read against the first part of the code.
  [Fact]
  public void Without_a_key_the_hands_are_two_block_types() {
    var world = new TestWorld();
    var choices = new List<BlockBehaviorExSideChoice>();
    foreach (string code in new[] { "press", "pressmirror" }) {
      Block block = TestBlocks.Configure(
        new Block(),
        $"exlib:{code}-red-n",
        choices.Count + 1,
        ("brick", "red"),
        ("side", "n")
      );
      var hands = new BlockBehaviorExSideChoice(block);
      hands.Initialize(
        new JsonObject(
          JToken.Parse("""{"drawn":"press","mirror":"pressmirror"}""")
        )
      );
      world.Register(block);
      choices.Add(hands);
    }

    Assert.Equal([false, true], choices.Select(c => c.IsMirrored));
    Assert.All(
      choices,
      c =>
        Assert.Equal(
          "exlib:press-red-n",
          c.DrawnHand(world.World).Code.ToString()
        )
    );
    Assert.Equal(
      "exlib:pressmirror-red-n",
      choices[0]
        .Hand(world.World, choices[0].block, "pressmirror")!
        .Code.ToString()
    );
  }

  // Fails when a vertical or unknown face is taken as it is.
  [Theory]
  [InlineData("up")]
  [InlineData("sideways")]
  [InlineData("")]
  public void A_face_that_is_not_horizontal_reads_as_north(string face) {
    var rig = ExOrientableRig.TwoHanded(face: face);

    Assert.Equal(
      BlockFacing.NORTH,
      rig.Held.GetBehavior<BlockBehaviorExSideChoice>().Face
    );
  }
}
