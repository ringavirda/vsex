using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A blank in the vice carries the route, step and progress of its work: the block info states them, the
/// blank takes them out and back in, and a route that ends in another route's blank goes on in the jaws.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchViceProgressTests(
  WorkbenchSequenceTests.BenchWorld shared
) : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string SpurBlank = "iiex:gearblankspur-drilled";
  private const string SpurCast = "iiex:castgearblankspur";
  private const string SpurRoute =
    "iiex:spur gear from the drilled blank (at the vice)";
  private const string DrilledRoute =
    "iiex:drilled spur gear blank (at the vice)";

  private readonly WorkbenchViceTests vice = new(shared);

  private static string Say(string key, object[] args) =>
    key + "|" + string.Join(",", args);

  private static string Info(BlockEntityWorkbench bench, bool own = true) {
    var dsc = new StringBuilder();
    bench.ViceInfo(dsc, Say, _ => own);
    return dsc.ToString();
  }

  private ItemStack TakenOut(WorkbenchViceTests.Placed p, string path) =>
    p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .First(s => !s.Empty && s.Itemstack.Collectible.Code.Path == path)
      .Itemstack;

  // Fails when the info leaves out the route, the step number, or the hits cut of the step's own line (mutant:
  // ViceInfo returns early).
  [Fact]
  public void Block_info_states_route_step_and_hits() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack(SpurBlank));
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 3.2f);
    int cut = (int)p.Bench.StepWithin;
    Assert.InRange(cut, 5, 7);

    string info = Info(p.Bench);

    Assert.Contains("iiex:workbench-info-route|", info);
    Assert.Contains("iiex:workbench-info-step|1,3,", info);
    Assert.Contains(
      $"iiex:craftstep-gearcut-1-progress|{cut * 24 / 86},24,{(int)System.MathF.Round(cut * 100f / 86f)}",
      info
    );
  }

  // Fails when a step without its own line is worded as the teeth's, or a timed step shows hits (mutant: the
  // timed branch of Line says the hits line).
  [Fact]
  public void Block_info_falls_back_to_the_generic_lines() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack(SpurBlank));
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 3.2f);
    Assert.Contains("iiex:workbench-info-hits|", Info(p.Bench, own: false));

    WorkbenchViceTests.Placed q = vice.Bench(new BlockPos(6, 1, 6));
    vice.Seat(q, vice.Stack("iiex:castshaft"));
    vice.Swing(q, "iiex:file-iron", null, 4);
    vice.Work(q, "iiex:handdrill-iron", null, 2f);
    Assert.Contains("iiex:workbench-info-timed|50", Info(q.Bench));
  }

  // Fails when a bench with no seated blank adds lines (mutant: the seated-route guard dropped).
  [Fact]
  public void Block_info_of_an_empty_vice_adds_nothing() {
    WorkbenchViceTests.Placed p = vice.Bench();

    Assert.Equal("", Info(p.Bench));
  }

  // Fails when a pulled blank does not carry its step progress, or a reseated one starts the step over (mutant:
  // Pull does not write viceWithin, or the run is not shortened by it).
  [Fact]
  public void A_blank_taken_out_and_put_back_resumes_its_hits() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack(SpurBlank));
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 3.2f);
    float cut = p.Bench.StepWithin;
    Assert.InRange(cut, 5f, 7f);

    Assert.True(vice.ClickVice(p));
    ItemStack blank = TakenOut(p, "gearblankspur-drilled");
    Assert.Equal(cut, blank.Attributes.GetFloat(WorkProgress.WithinKey));
    Assert.Equal(0, blank.Attributes.GetInt(WorkProgress.StepKey));

    WorkbenchViceTests.Placed other = vice.Bench(new BlockPos(6, 1, 6));
    vice.Seat(other, blank);
    Assert.Equal(cut, other.Bench.StepWithin);
    Assert.False(
      other
        .Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Attributes.HasAttribute(WorkProgress.WithinKey)
    );

    vice.Work(
      other,
      "game:chisel-iron",
      "game:hammer-copper",
      ((86 - cut) * 0.5f) + 0.3f
    );
    Assert.Equal(1, other.Bench.SequenceStep);
    Assert.Equal(0f, other.Bench.StepWithin);
  }

  // Fails when the blank in the jaws drops without its hits (mutant: OnBlockBroken does not call KeepWork).
  [Fact]
  public void A_broken_bench_drops_the_vice_blank_as_worked() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack(SpurBlank));
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 3.2f);
    float cut = p.Bench.StepWithin;
    Assert.InRange(cut, 5f, 7f);
    shared.World.Drops.Clear();

    p.Bench.OnBlockBroken();

    ItemStack blank = Assert.Single(
      shared.World.Drops,
      d => d.Collectible.Code.ToString() == SpurBlank
    );
    Assert.Equal(cut, blank.Attributes.GetFloat(WorkProgress.WithinKey));
  }

  // Fails when a gear route's tooth count is not the gear drawing's (mutant: a count changed in the config).
  [Theory]
  [InlineData("iiex:pinion from the drilled blank (at the vice)", 12)]
  [InlineData(SpurRoute, 24)]
  [InlineData("iiex:bevel gear from the turned blank (at the vice)", 24)]
  [InlineData("iiex:line gear 11 from the drilled blank (on the top)", 16)]
  [InlineData("iiex:line gear 16 from the drilled blank (on the top)", 24)]
  [InlineData("iiex:line gear 21 from the drilled blank (on the top)", 32)]
  public void Gear_routes_carry_their_teeth(string route, int teeth) {
    Assert.Equal(teeth, ViceRoutes.Sequence(route)!.Teeth);
  }

  // Fails when a blank saved before the shared attributes seats as unworked (mutant: WorkProgress.Within drops its
  // legacy fallback).
  [Fact]
  public void An_old_save_blank_resumes_its_hits() {
    WorkbenchViceTests.Placed p = vice.Bench();
    ItemStack blank = vice.Stack(SpurBlank);
    blank.Attributes.SetFloat(WorkProgress.LegacyWithinKey, 30f);
    blank.Attributes.SetString(WorkProgress.LegacyRouteKey, SpurRoute);

    vice.Seat(p, blank);

    Assert.Equal(30f, p.Bench.StepWithin);
  }

  // Fails when a bench saved with a part-worked blank, its route named as the old grid recipe was, loads without its
  // route or at the first step (mutant: JobRegistry files no aliases).
  [Fact]
  public void A_saved_bench_that_names_the_old_recipe_keeps_route_and_step() {
    ItemStack blank = vice.Stack(SpurBlank);
    blank.Attributes.SetString(WorkProgress.RouteKey, SpurRoute);
    blank.Attributes.SetInt(WorkProgress.StepKey, 1);
    blank.Attributes.SetFloat(WorkProgress.WithinKey, 30f);
    WorkbenchViceTests.Placed old = vice.Bench();
    vice.Seat(old, blank);
    var tree = new TreeAttribute();
    old.Bench.ToTreeAttributes(tree);
    BlockEntityWorkbench loaded = vice.Bench(new BlockPos(9, 1, 9)).Bench;

    loaded.FromTreeAttributes(tree, loaded.Api.World);

    Assert.Equal((1, 30f), (loaded.SequenceStep, loaded.StepWithin));
    Assert.Equal(
      SpurRoute,
      ViceRoutes.For(loaded.Api.World, blank)!.Job.Aliases[0]
    );
    Assert.StartsWith(
      "iiex:workbench-vice/",
      ViceRoutes.Key(ViceRoutes.For(loaded.Api.World, blank))
    );
  }

  // Fails when the same hold on a fresh blank finishes the step too, so the saved hits shorten nothing (mutant:
  // the shortened step ignores the saved hits).
  [Fact]
  public void A_fresh_blank_needs_the_whole_step() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack(SpurBlank));

    vice.Work(p, "game:chisel-iron", "game:hammer-copper", (80 * 0.5f) + 0.3f);

    Assert.Equal(0, p.Bench.SequenceStep);
    Assert.InRange(p.Bench.StepWithin, 78f, 82f);
  }

  // Fails when a timed step loses the seconds held when the blank is pulled and put back (mutant: the shortened
  // step keeps its full seconds).
  [Fact]
  public void A_timed_step_resumes_its_seconds() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack("iiex:castshaft"));
    vice.Swing(p, "iiex:file-iron", null, 4);
    vice.Work(p, "iiex:handdrill-iron", null, 2f);
    Assert.Equal(1, p.Bench.SequenceStep);
    float held = p.Bench.StepWithin;
    Assert.InRange(held, 1.5f, 2.5f);

    Assert.True(vice.ClickVice(p));
    ItemStack blank = TakenOut(p, "castshaft");
    Assert.Equal(1, blank.Attributes.GetInt(WorkProgress.StepKey));
    vice.Seat(p, blank);
    Assert.Equal(held, p.Bench.StepWithin);

    vice.Work(p, "iiex:handdrill-iron", null, 2.3f);

    Assert.Equal(2, p.Bench.SequenceStep);
  }

  // Fails when the tool put down in the middle of a hold loses the seconds held (mutant: an idle frame
  // records no progress).
  [Fact]
  public void A_timed_step_keeps_its_seconds_when_the_hands_change_mid_hold() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack("iiex:castshaft"));
    vice.Swing(p, "iiex:file-iron", null, 4);
    p.Player.Hold(vice.Stack("iiex:handdrill-iron"));
    Assert.True(p.Bench.BeginWork(p.Player.Player));
    p.Bench.Work(1f, p.Player.Player);
    p.Bench.Work(2f, p.Player.Player);
    float held = p.Bench.StepWithin;
    Assert.InRange(held, 1.5f, 2.5f);

    p.Player.Hold(vice.Stack("iiex:file-iron"));
    p.Bench.Work(3f, p.Player.Player);
    p.Bench.EndWork();

    Assert.Equal(held, p.Bench.StepWithin);
    p.Player.Hold(null);
    vice.Work(p, "iiex:handdrill-iron", null, 2.3f);
    Assert.Equal(2, p.Bench.SequenceStep);
  }

  // Fails when a second player touches the hold of the one at work (mutants: BeginWork, Work and EndWork each take any
  // player), or is refused with the step's tool in hand and no word (mutant: the busy line not sent).
  [Theory]
  [InlineData(null)]
  [InlineData("iiex:handdrill-iron")]
  public void A_second_player_does_not_touch_the_hold(string? held) {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack("iiex:castshaft"));
    vice.Swing(p, "iiex:file-iron", null, 4);
    var second = TestPlayer.Create(shared.World, "second", "Second");
    p.Player.Hold(vice.Stack("iiex:handdrill-iron"));
    second.Hold(held == null ? null : vice.Stack(held));
    Assert.True(p.Bench.BeginWork(p.Player.Player));
    Assert.True(p.Bench.Work(1f, p.Player.Player));
    float worked = p.Bench.StepWithin;

    Assert.False(p.Bench.BeginWork(second.Player));
    Assert.Equal(
      held == null ? 0 : 1,
      second
        .Player.ReceivedCalls()
        .Count(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        )
    );
    Assert.False(p.Bench.Work(2f, second.Player));
    p.Bench.EndWork(second.Player);

    Assert.Equal(worked, p.Bench.StepWithin);
    Assert.True(p.Bench.Work(1.5f, p.Player.Player));
    Assert.Equal(worked + 0.5f, p.Bench.StepWithin, 3);
    Assert.Equal(1, p.Bench.SequenceStep);
    p.Bench.EndWork(p.Player.Player);
    Assert.Equal(held != null, p.Bench.BeginWork(second.Player));
  }

  // Fails when a player who left in the middle of a hold shuts the bench to the others (mutant: the last frame's age is
  // not asked).
  [Fact]
  public void A_hold_nobody_keeps_up_leaves_the_bench_free() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack("iiex:castshaft"));
    vice.Swing(p, "iiex:file-iron", null, 4);
    var second = TestPlayer.Create(shared.World, "second", "Second");
    p.Player.Hold(vice.Stack("iiex:handdrill-iron"));
    second.Hold(vice.Stack("iiex:handdrill-iron"));
    Assert.True(p.Bench.BeginWork(p.Player.Player));
    Assert.False(p.Bench.BeginWork(second.Player));

    shared.World.AdvanceBlockEntityTime(
      (int)BlockEntityWorkbench.HoldGapMs + 1000
    );

    Assert.True(p.Bench.BeginWork(second.Player));
    Assert.False(p.Bench.Work(1f, p.Player.Player));
  }

  // Fails when the eyed blank is left in the output and the next route waits for a take-out (mutant: Continue
  // returns false).
  [Fact]
  public void The_eyed_spur_blank_goes_on_to_its_teeth_in_the_jaws() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack(SpurCast));
    vice.Swing(p, "game:chisel-iron", "game:hammer-copper", 17);
    vice.Swing(p, "iiex:file-iron", null, 6);
    vice.Work(p, "iiex:calipers-iron", null, 1.2f);

    Assert.False(p.Bench.PieceInVice);
    Assert.Equal(
      SpurBlank,
      p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Collectible.Code.ToString()
    );
    Assert.True(p.Bench.Inventory[BlockEntityWorkbench.OutputSlot].Empty);
    Assert.True(p.Bench.SeatedRoute()!.Job.Answers(SpurRoute));
    Assert.Equal(0, p.Bench.SequenceStep);
    Assert.False(p.Bench.Inventory[BlockEntityWorkbench.BitsSlot].Empty);

    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 43.5f);
    Assert.Equal(1, p.Bench.SequenceStep);

    vice.Work(p, "iiex:file-iron", null, 17.5f);
    vice.Work(p, "iiex:calipers-iron", null, 1.2f);
    Assert.True(p.Bench.PieceInVice);
    Assert.Equal(
      "iiex:spurgear",
      p.Bench.Inventory[BlockEntityWorkbench.OutputSlot]
        .Itemstack.Collectible.Code.ToString()
    );
  }

  // Fails when a pull in the chained state leaves the bits behind (mutant: Pull gives only the vice slot).
  [Fact]
  public void Pulling_the_chained_blank_gives_the_bits_too() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack(SpurCast));
    vice.Swing(p, "game:chisel-iron", "game:hammer-copper", 17);
    vice.Swing(p, "iiex:file-iron", null, 6);
    vice.Work(p, "iiex:calipers-iron", null, 1.2f);

    Assert.True(vice.ClickVice(p));

    Assert.True(p.Bench.Inventory[BlockEntityWorkbench.BitsSlot].Empty);
    Assert.False(p.Bench.ViceLoaded);
    Assert.NotNull(TakenOut(p, "gearblankspur-drilled"));
    Assert.NotNull(TakenOut(p, "metalbit-castiron"));
  }

  // Fails when a route gains or loses a successor: the chains are the ones named here, each worked in one place
  // and each the only route taking its intermediate.
  [Fact]
  public void Every_chain_of_vice_routes_is_the_listed_one() {
    IWorldAccessor world = shared.World.World;
    var chains = new List<string>();
    foreach (ResolvedJob route in ViceRoutes.All(world)) {
      var made = new ItemStack(route.Output.ResolvedItemStack!.Collectible);
      foreach (ResolvedJob next in ViceRoutes.Offered(world, made))
        chains.Add(
          $"{ViceRouteNames.Of(route)} -> {ViceRouteNames.Of(next)} ({ViceRoutes.PlaceOf(route)}/{ViceRoutes.PlaceOf(next)}, routes {ViceRoutes.Offered(world, made).Count})"
        );
    }

    Assert.Equal(
      [
        "iiex:bored bevel gear blank (at the vice) -> iiex:turned bevel gear blank (at the vice) (vice/vice, routes 1)",
        "iiex:drilled line gear 11 blank (on the top) -> iiex:line gear 11 from the drilled blank (on the top) (top/top, routes 1)",
        "iiex:drilled line gear 16 blank (on the top) -> iiex:line gear 16 from the drilled blank (on the top) (top/top, routes 1)",
        "iiex:drilled line gear 21 blank (on the top) -> iiex:line gear 21 from the drilled blank (on the top) (top/top, routes 1)",
        "iiex:drilled pinion blank (at the vice) -> iiex:pinion from the drilled blank (at the vice) (vice/vice, routes 1)",
        "iiex:drilled spur gear blank (at the vice) -> iiex:spur gear from the drilled blank (at the vice) (vice/vice, routes 1)",
        "iiex:large flywheel boss eye (on the top) -> iiex:bored large flywheel boss (on the top) (top/top, routes 1)",
        "iiex:rolling mill standard, scraped (on the top) -> iiex:rolling mill standard (on the top) (top/top, routes 1)",
        "iiex:turned bevel gear blank (at the vice) -> iiex:bevel gear from the turned blank (at the vice) (vice/vice, routes 1)",
        "iiex:turned rod (at the vice) -> iiex:feed screw (at the vice) (vice/vice, routes 1)",
      ],
      chains.Order(System.StringComparer.Ordinal)
    );
  }
}
