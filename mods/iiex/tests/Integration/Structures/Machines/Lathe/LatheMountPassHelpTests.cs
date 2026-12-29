using System.Linq;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The help the handwheel and the chuck show for the set, the piece in hand and the mounted piece, and the
/// box of a mounted piece.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMountPassHelpTests(IiexWorld shared)
  : LatheMountPassKit(shared) {
  private TestPlayer Holding(string code, bool sneak = false) {
    TestPlayer player = _lathe.Player(_lathe.Stack(code));
    player.Sneaking = sneak;
    return player;
  }

  private TestPlayer Empty(bool sneak = false) {
    TestPlayer player = _lathe.Player();
    player.Sneaking = sneak;
    return player;
  }

  private string[] Lines(
    LatheStationTests.Stand s,
    TestPlayer player,
    string control
  ) =>
    [
      .. ((IFillerInteractionTarget)s.Block)
        .GetFillerInteractionHelp(
          _lathe.World.World,
          LatheStationTests.Aim(s, control),
          player.Player,
          s.Pos
        )
        .Select(h => h.ActionLangCode),
    ];

  // Fails when a set lathe with a piece in hand shows the wrong line at the handwheel or the chuck (mutant: the setpose
  // and mount conditions swapped; TailstockHelp aliased to TurretHelp).
  [Theory]
  [InlineData(false, Blank, "iiex:lathe-help-setpose", "")]
  [InlineData(
    true,
    Blank,
    "iiex:lathe-help-mount|iiex:lathe-help-home",
    "iiex:lathe-help-mount"
  )]
  [InlineData(true, Other, "iiex:lathe-help-setpose|iiex:lathe-help-home", "")]
  [InlineData(true, null, "iiex:lathe-help-home", "")]
  [InlineData(false, null, "", "")]
  public void The_help_follows_the_set_and_the_piece_in_hand(
    bool set,
    string? held,
    string tailstock,
    string chuck
  ) {
    LatheStationTests.Stand s = Stood();
    if (set)
      s.Lathe.SetPose(_lathe.Stack(Blank));
    TestPlayer player = held == null ? Empty() : Holding(held);

    Assert.Equal(
      tailstock == "" ? [] : tailstock.Split('|'),
      Lines(s, player, BlockLathe.TailstockControl)
    );
    Assert.Equal(
      chuck == "" ? [] : [chuck],
      Lines(s, player, BlockLathe.ChuckControl)
    );
  }

  // Fails when a mounted lathe shows a set line or lacks the feed and take-out lines (mutant: the Mounted test dropped
  // from the setpose line).
  [Fact]
  public void The_help_of_a_mounted_lathe_is_feed_and_take_out() {
    LatheStationTests.Stand s = Stood();
    _lathe.Mount(s);

    Assert.Equal(
      ["iiex:lathe-help-feed"],
      Lines(s, Holding(Other), BlockLathe.TailstockControl)
    );
    Assert.Equal(
      ["iiex:lathe-help-takework"],
      Lines(s, Empty(), BlockLathe.ChuckControl)
    );
    Assert.Equal(
      ["iiex:lathe-help-feed"],
      Lines(s, Empty(), BlockLathe.TurretControl)
    );
  }

  private const string RollerBlank = "iiex:castrollerblank";

  private static Cuboidf BoxOf(LatheStationTests.Stand s) =>
    Assert.Single(s.Lathe.ControlBoxesOf(BlockLathe.ChuckControl));

  // Fails when the lathe kind loses its piece control (mutant: "pieceControl" removed from lathe.json), or the box is
  // not the hull of the mounted piece's shape.
  [Fact]
  public void A_mounted_roller_blank_has_a_box_at_the_chuck() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      [.. TestCuts.Shipped.All.Where(j => j.Matches("turn", RollerBlank))]
    );
    _lathe.Mount(s, RollerBlank);

    Cuboidf box = BoxOf(s);

    Assert.True(box.XSize > 0f && box.YSize > 0f && box.ZSize > 0f);
    Assert.Empty(s.Lathe.ControlBoxesOf(BlockLathe.TailstockControl));
  }

  // Fails when the box is cached against the blank (mutant: the box keyed on the anchor alone), so a turned roll keeps
  // the blank's hull.
  [Fact]
  public void The_box_follows_the_piece_turned_to_a_roll() {
    LatheStationTests.Stand s = _lathe.Stood(
      true,
      [.. TestCuts.Shipped.All.Where(j => j.Matches("turn", RollerBlank))]
    );
    _lathe.Mount(s, RollerBlank);
    Cuboidf blank = BoxOf(s).Clone();

    _lathe.Mount(s, "iiex:roll-flat-top");

    Cuboidf roll = BoxOf(s);
    Assert.NotEqual(
      (blank.Y1, blank.Y2, blank.Z1, blank.Z2),
      (roll.Y1, roll.Y2, roll.Z1, roll.Z2)
    );
  }

  // Fails when a box outlives its piece (mutant: the work-slot test dropped from ControlBoxesOf; exlib, so held by the
  // lathe's own empty slot here).
  [Fact]
  public void An_empty_chuck_has_no_box() {
    LatheStationTests.Stand s = Stood();

    Assert.Empty(s.Lathe.ControlBoxesOf(BlockLathe.ChuckControl));
  }
}
