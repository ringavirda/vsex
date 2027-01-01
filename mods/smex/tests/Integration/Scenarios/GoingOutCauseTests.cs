using System.Linq;
using ExpandedLib.Testing;
using NSubstitute;
using SteelmakingExpanded.BlockStructures.BlastFurnace;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>The countdown on the door names what is putting the fire out.</summary>
public class GoingOutCauseTests {
  private const string Prefix = "smex:bf-info-out-";

  private static string[] Countdown(BlastFurnaceRig rig) =>
    [
      .. rig.Info()
        .Split('\n')
        .Select(l => l.Trim())
        .Where(l => l.StartsWith(Prefix)),
    ];

  private static BlastFurnaceRig Melting(int burden = 400) =>
    new BlastFurnaceRig(burden)
      .FeedBlast()
      .SetState(BlastFurnaceState.Melting)
      .SetTemp(SmexValues.BfBoostedMaxTemp);

  // Each fails when its cause is not told apart from the others.
  [Fact]
  public void A_lit_furnace_low_on_burden_says_so() =>
    Assert.Equal(
      [Prefix + "burden"],
      Countdown(Melting(burden: SmexValues.BurdenRequiredToRun - 40).Tick(2))
    );

  [Fact]
  public void A_lit_furnace_without_blast_says_so() =>
    Assert.Equal([Prefix + "noblast"], Countdown(Melting().CutBlast().Tick(2)));

  [Fact]
  public void A_lit_furnace_with_steam_at_a_tuyere_says_so() =>
    Assert.Equal(
      [Prefix + "wronggas"],
      Countdown(Melting().FeedTuyere(0, "Steam").Tick(2))
    );

  // Fails also when the seconds left are those of the longer grace.
  [Fact]
  public void An_open_door_counts_down_its_own_shorter_grace() {
    const string key = Prefix + "dooropen";
    TestLang
      .Service.Get(key, Arg.Any<object[]>())
      .Returns(ci => key + " " + ci.ArgAt<object[]>(1)[0]);

    Assert.Equal(
      [key + " " + ((int)SmexValues.BfDoorOpenGraceSeconds - 2)],
      Countdown(Melting().OpenDoor().Tick(2))
    );
  }

  [Fact]
  public void A_running_furnace_shows_no_countdown() =>
    Assert.Empty(Countdown(Melting().Tick(2)));

  // Fails when the cause of a fire being lit is not read, or its line stands only beside a full charge.
  [Fact]
  public void A_hearth_that_can_not_start_says_why() {
    Assert.Equal(
      [Prefix + "burden"],
      Countdown(new BlastFurnaceRig(burden: 100).FeedBlast().Tick(2))
    );
    Assert.Equal(
      [Prefix + "noblast"],
      Countdown(new BlastFurnaceRig().LeaveOnePileUnlit().Tick(2))
    );
    Assert.Equal(
      [Prefix + "wronggas"],
      Countdown(
        new BlastFurnaceRig().LeaveOnePileUnlit().FeedTuyere(0, "Steam").Tick(2)
      )
    );
    Assert.Equal(
      [Prefix + "exhaust"],
      Countdown(
        new BlastFurnaceRig()
          .LeaveOnePileUnlit()
          .WithBlockedExhaust()
          .FeedBlast()
          .Tick(8)
      )
    );
    Assert.Equal(
      [Prefix + "spread"],
      Countdown(new BlastFurnaceRig().WithAPileApart().FeedBlast().Tick(2))
    );
    Assert.StartsWith(
      Prefix + "dooropen",
      Assert.Single(
        Countdown(new BlastFurnaceRig().FeedBlast().OpenDoor().Tick(2))
      )
    );
  }

  // Fails when the cause is not sent, and when a save made before it shows a line of its own.
  [Fact]
  public void The_cause_is_synced_and_an_old_save_shows_none() {
    var rig = Melting().CutBlast().Tick(2);
    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);
    rig.FeedBlast().Tick(1);
    Assert.Empty(Countdown(rig));

    rig.Furnace.FromTreeAttributes(tree, rig.World.World);
    Assert.Equal([Prefix + "noblast"], Countdown(rig));

    tree.RemoveAttribute("goingOutCause");
    rig.Furnace.FromTreeAttributes(tree, rig.World.World);
    Assert.Empty(Countdown(rig));
  }
}
