using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The blower's two hands: which one a placement puts down, where the mirrored one stands and has its ports,
/// and what it costs and gives back.</summary>
public class HandsTests : LoadedTest {
  private const string Drawn = "blower";
  private const string Mirror = "blowermirror";

  private Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code))!;

  // Fails when the hands are not found by the first part of the code: Hand answering null without a key.
  [Fact]
  public void The_held_blower_turns_to_four_stands_of_each_hand() {
    Block held = Get("bbm:blower-red-n");

    Assert.Equal(
      from hand in new[] { Drawn, Mirror }
      from side in new[] { "e", "n", "s", "w" }
      select $"bbm:{hand}-red-{side}",
      MegablockStands
        .Of(World.World, held, new BlockPos(100, 10, 100))
        .Select(s => s.Block.Code.ToString())
        .Order()
    );
  }

  // Fails when a placement nobody has mirrored puts down the mirrored hand: drawn and mirror swapped.
  [Fact]
  public void A_blower_nobody_mirrored_is_placed_as_the_drawn_one() {
    var (_, pos) = BuildingTests.Place(World);

    Assert.Equal("blower", World.GetBlock(pos).FirstCodePart());
  }

  // Fails when a cell, or a port's face, of the mirrored blocktype or its layout is not across the plane.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_mirrored_blower_stands_and_couples_across_from_the_drawn(
    string side
  ) {
    var drawn = new DriveTests.Rig(World, side, DriveTests.Main.None, false);
    Vec3i[] expected = [.. Local(drawn, side).Select(Across)];
    Vec3i shaft = Across(Local(drawn, drawn.ShaftCell, side));
    Vec3i air = Across(Local(drawn, drawn.AirCell, side));
    BlockFacing airFace = drawn.AirFace;
    World.Accessor.BreakBlock(drawn.Pos, drawn.Player.Player);
    World.Accessor.SetBlock(0, drawn.Shaft);

    var mirror = new DriveTests.Rig(
      World,
      side,
      DriveTests.Main.None,
      false,
      hand: Mirror
    );

    Assert.Equal(Sorted(expected), Sorted(Local(mirror, side)));
    Assert.Equal(shaft, Local(mirror, mirror.ShaftCell, side));
    Assert.Equal(air, Local(mirror, mirror.AirCell, side));
    Assert.Equal(airFace.Opposite, mirror.AirFace);
  }

  // Fails when the mirrored hand loses ExSideChoice, so a picked or broken one gives a stack of itself.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void A_built_mirrored_blower_gives_back_the_drawn_one_and_its_bill(
    string side
  ) {
    var rig = new DriveTests.Rig(
      World,
      side,
      DriveTests.Main.None,
      false,
      hand: Mirror
    );
    Block standing = World.GetBlock(rig.Pos);

    Assert.Equal(
      "bbm:blower-fire-n",
      standing.OnPickBlock(World.World, rig.Pos).Block.Code.ToString()
    );
    World.Accessor.BreakBlock(rig.Pos, rig.Player.Player);

    var paid = BuildingTests
      .Stages.SelectMany(s => s.Bill)
      .GroupBy(b => b.Item1)
      .ToDictionary(g => g.Key, g => g.Sum(b => b.Item2));
    paid["bbm:blower-fire-n"] = 1;
    Assert.Equal(paid.OrderBy(p => p.Key), BuildingTests.Dropped(World));
  }

  // Fails when a stage, sound, texture or page of one hand's blocktype is changed alone.
  [Fact]
  public void The_two_blocktypes_differ_only_in_their_hand() {
    JObject drawn = Type(Drawn);
    JObject mirror = Type(Mirror);
    Assert.Equal(Mirror, (string?)mirror["code"]);
    Assert.Null(mirror["creativeinventory"]);
    foreach (JObject type in new[] { drawn, mirror }) {
      type.Remove("code");
      type.Remove("creativeinventory");
      type.Remove("shape");
      type.Remove("shapebytype");
      ((JObject)type["attributes"]!).Remove("layout");
      ((JObject)type["attributes"]!).Remove("fillerOffsets");
    }

    Assert.Equal(drawn.ToString(), mirror.ToString());
  }

  // Fails when a language names the mirrored hand otherwise.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Both_hands_have_one_name(string language) {
    JObject lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("bbm"), "lang", language + ".json")
      )
    );

    Assert.NotNull(lang["block-blower-*"]);
    Assert.Equal(
      (string?)lang["block-blower-*"],
      (string?)lang["block-blowermirror-*"]
    );
  }

  private static JObject Type(string hand) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("bbm"), "blocktypes", hand + ".json")
      )
    );

  private static Vec3i Across(Vec3i cell) => new(-cell.X, cell.Y, cell.Z);

  private static IEnumerable<Vec3i> Local(DriveTests.Rig rig, string side) =>
    rig.Cells().Select(c => Local(rig, c, side));

  // The cell in the frame of the north blower.
  private static Vec3i Local(DriveTests.Rig rig, BlockPos cell, string side) =>
    ExOrientation.RotateOffset(
      new Vec3i(cell.X - rig.Pos.X, cell.Y - rig.Pos.Y, cell.Z - rig.Pos.Z),
      (360 - ExOrientation.AngleFromSide(side)) % 360
    );

  private static IEnumerable<string> Sorted(IEnumerable<Vec3i> cells) =>
    cells.Select(c => $"{c.X} {c.Y} {c.Z}").Order();
}
