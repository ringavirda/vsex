using System;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The roll set's fittings against the feed side the mill works with, through the server tick, the saved tree
/// and the client that draws it.</summary>
public class RollingMillSidesTests {
  public static TheoryData<string, int, int, string> Cases() {
    var data = new TheoryData<string, int, int, string>();
    foreach (string family in new[] { "flat", "grooved", "flatwide" })
      foreach (string orientation in new[] { "we", "ns" })
        foreach (int junctions in new[] { 0, 1 })
          foreach (int sense in new[] { 1, -1 })
            data.Add(orientation, junctions, sense, family);
    return data;
  }

  public static TheoryData<string> Families() =>
    new() { "flat", "grooved", "flatwide" };

  // Whether the deck the mill feeds from is the one at local +z.
  private static bool FeedsFromFar(BlockEntityRollingMill mill) {
    int angle = ((BlockRollingMill)mill.Block).StructureAngle;
    BlockPos z = ExOrientation.GlobalPos(mill.Pos, 0, 0, 1, angle);
    BlockPos deck = mill.InputDeck;
    return (z.X - mill.Pos.X) * (deck.X - mill.Pos.X)
        + (z.Z - mill.Pos.Z) * (deck.Z - mill.Pos.Z)
      > 0;
  }

  private static string[] Prompted(
    string family,
    BlockEntityRollingMill mill
  ) => RollingMillLayout.ElementsFor(family, FeedsFromFar(mill));

  private static BlockEntityRollingMill Reload(
    BlockEntityRollingMill mill,
    string orientation,
    out TestWorld world,
    Action<TreeAttribute>? edit = null
  ) {
    var tree = new TreeAttribute();
    mill.ToTreeAttributes(tree);
    edit?.Invoke(tree);
    var (fresh, copy, _, _) = RollingMillSenseTests.Stand(
      orientation,
      0,
      1,
      true
    );
    world = fresh;
    copy.FromTreeAttributes(tree, fresh.World);
    return copy;
  }

  private static (
    TestWorld World,
    BlockEntityRollingMill Mill,
    MpSenseRig Line
  ) Running(string orientation, int junctions, int sense, string family) {
    var (world, mill, line, _) = RollingMillSenseTests.Stand(
      orientation,
      junctions,
      sense,
      true
    );
    Assert.True(
      mill.TryFitRollSet(RollingMillGapTests.RollSet(world, family), out _)
    );
    line.Tick(40);
    Tick(mill);
    return (world, mill, line);
  }

  private static void Tick(BlockEntityRollingMill mill) =>
    mill.GetBehavior<BEBehaviorProductionMachine>()!.DriveProductionTick(0.25f);

  private static void Finish(BlockEntityRollingMill mill) {
    for (int i = 0; i < 200 && mill.IsRolling; i++)
      mill.AdvancePass(10f, 1f);
    Assert.False(mill.IsRolling);
  }

  // Fails when the fittings stay on one side whatever the line does, or the side is not the input deck's.
  [Theory]
  [MemberData(nameof(Cases))]
  public void A_fresh_client_draws_the_fittings_of_the_deck_the_line_feeds_from(
    string orientation,
    int junctions,
    int sense,
    string family
  ) {
    var (world, mill, _) = Running(orientation, junctions, sense, family);
    using (world) {
      BlockEntityRollingMill client = Reload(mill, orientation, out var w);
      using (w) {
        Assert.Equal(Prompted(family, mill), client.DrawnElements());
        Assert.Equal(FeedsFromFar(mill), client.FittingsOnFarSide);
      }
    }
  }

  // Fails when the side switches while a piece is in the rolls (mutant: no IsRolling guard on the switch).
  [Theory]
  [MemberData(nameof(Families))]
  public void The_fittings_stay_while_a_piece_is_in_the_rolls_and_turn_once_it_is_out(
    string family
  ) {
    var (world, mill, line) = Running("we", 0, 1, family);
    using (world) {
      string[] before = mill.DrawnElements();
      BlockPos deck = mill.InputDeck;
      Assert.True(mill.BeginPass(0.25f, 3f, 2000f, 1100f, 3.7f));

      line.Reverse();
      line.Tick(120);
      Tick(mill);
      Assert.NotEqual(deck, mill.InputDeck);
      Assert.Equal(before, mill.DrawnElements());
      BlockEntityRollingMill mid = Reload(mill, "we", out var w1);
      using (w1)
        Assert.Equal(before, mid.DrawnElements());

      Finish(mill);
      Tick(mill);

      Assert.NotEqual(before, mill.DrawnElements());
      Assert.Equal(Prompted(family, mill), mill.DrawnElements());
      BlockEntityRollingMill after = Reload(mill, "we", out var w2);
      using (w2)
        Assert.Equal(Prompted(family, mill), after.DrawnElements());
    }
  }

  // Fails when a stop turns the fittings (mutant: the side follows the drawn speed, which reads 0 at rest).
  [Theory]
  [MemberData(nameof(Families))]
  public void A_stopped_line_keeps_the_fittings_it_had(string family) {
    var (world, mill, line) = Running("ns", 1, -1, family);
    using (world) {
      string[] before = mill.DrawnElements();
      bool far = FeedsFromFar(mill);

      line.Stop(brakeNm: 100_000f);
      line.Tick(40);
      Tick(mill);

      Assert.Equal(0f, line.NodeSpeed());
      Assert.Equal(before, mill.DrawnElements());
      BlockEntityRollingMill client = Reload(mill, "ns", out var w);
      using (w) {
        Assert.Equal(before, client.DrawnElements());
        Assert.Equal(far, client.FittingsOnFarSide);
      }
    }
  }

  // Fails when a save from before the field loads with the near side whatever its drive gave.
  [Theory]
  [MemberData(nameof(Families))]
  public void A_save_without_the_field_loads_the_side_its_drive_gives(
    string family
  ) {
    var (world, mill, line) = Running("we", 0, 1, family);
    using (world) {
      line.Reverse();
      line.Tick(120);
      Tick(mill);

      BlockEntityRollingMill old = Reload(
        mill,
        "we",
        out var w,
        tree => tree.RemoveAttribute("rmFitFar")
      );
      using (w) {
        Assert.Equal(Prompted(family, mill), old.DrawnElements());
        Assert.Equal(FeedsFromFar(old), old.FittingsOnFarSide);
      }
    }
  }

  private static string[] Composed(BlockEntityRollingMill mill) =>
    (string[])
      typeof(BlockEntityRollingMill)
        .GetMethod(
          "Compose",
          System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.NonPublic
        )!
        .Invoke(mill, [null])!;

  // Fails when the client keeps drawing the other side (mutant: no refresh when only the side changed), or composes
  // the fittings of the side it left.
  [Theory]
  [MemberData(nameof(Families))]
  public void The_client_redraws_when_the_side_changes(string family) {
    var (world, mill, twin) = MotionMills.MotionTwin();
    using var scope = world;
    Assert.True(
      mill.TryFitRollSet(RollingMillGapTests.RollSet(world, family), out _)
    );
    Assert.True(twin.Sync());
    var client = (BlockEntityRollingMill)twin.Twin;

    foreach (bool far in new[] { true, false, true }) {
      ReflectionHelpers.SetField(mill, "_driveReversed", far);
      mill.SyncDrive();
      Assert.True(twin.Sync());

      string[] composed = Composed(client);
      string[] shown = twin.DrawMotion().Shown!.Elements!;
      string[] sets = RollingMillLayout.ElementsFor(family, far);
      string[] other = RollingMillLayout.ElementsFor(family, !far);
      Assert.All(
        sets.Where(e => !other.Contains(e)),
        e => Assert.Contains(e, composed)
      );
      Assert.All(
        sets.Where(e => !other.Contains(e)),
        e => Assert.Contains(e, shown)
      );
      Assert.DoesNotContain(
        composed,
        e => other.Contains(e) && !sets.Contains(e)
      );
    }
  }
}
