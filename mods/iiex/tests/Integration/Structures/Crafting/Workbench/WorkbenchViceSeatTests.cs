using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A piece in the face vice stands where its route's pose puts it, from the seated blank to the finished
/// part, gripped at the middle of the jaw faces.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchViceSeatTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  // Pairs whose finished part is not the blank's size in the blank's frame under any turn: the feed screw's 16
  // against the rod's 9.5, the shaped chock against the cast one.
  private static readonly string[] FramesApart =
  [
    "iiex:turnedrod-iron -> iiex:feedscrew",
    "iiex:cast-rollingmill-chock -> iiex:shaped-rollingmill-chock",
  ];

  private const float JawsMiddle = 2.75f;

  private static ResolvedJob Boxed(JobShow show) =>
    new(
      new Job(
        "iiex:test-route",
        ViceRoutes.Machine,
        [new JobStack("item", "iiex:x")],
        [new JobStack("item", "iiex:y")],
        [],
        JobNeeds.None,
        show,
        null,
        []
      ),
      [],
      [],
      []
    );

  private IEnumerable<ResolvedJob> Routes() =>
    ViceRoutes
      .All(shared.World.World)
      .Where(r => ViceRoutes.PlaceOf(r) == BenchDrawing.AtVice);

  private static ItemStack BlankOf(ResolvedJob route) =>
    route.Piece.ResolvedItemStack!.Clone();

  private Cuboidf Posed(ItemStack stack, float[] pose) {
    (Vec3f min, Vec3f max) = BenchPiece.Bounds(shared.World.Api, stack)!.Value;
    Cuboidf box = BenchDrawing.PosedBox(min, max, pose);
    return new Cuboidf(
      box.X1 * 16f,
      box.Y1 * 16f,
      box.Z1 * 16f,
      box.X2 * 16f,
      box.Y2 * 16f,
      box.Z2 * 16f
    );
  }

  private static float Apart(Cuboidf a, Cuboidf b) =>
    new[]
    {
      a.X1 - b.X1,
      a.Y1 - b.Y1,
      a.Z1 - b.Z1,
      a.X2 - b.X2,
      a.Y2 - b.Y2,
      a.Z2 - b.Z2,
    }.Max(MathF.Abs);

  // Fails when a vice route declares no pose, or a pose grips its blank off the jaw faces' middle (the head frame
  // is gripped by its plate, as nothing of it stands between the faces at its bounds' middle).
  [Fact]
  public void Every_vice_route_poses_its_blank_at_the_middle_of_the_jaws() {
    BenchShapes.Install();
    var wrong = new List<string>();
    int rows = 0;
    foreach (ResolvedJob route in Routes()) {
      rows++;
      if (ViceRoutes.Hold(route, false, 0f) is not { } pose) {
        wrong.Add($"{ViceRouteNames.Of(route)}: no pose");
        continue;
      }
      Cuboidf box = Posed(BlankOf(route), pose);
      float middle = (box.X1 + box.X2) / 2f;
      if (
        MathF.Abs(middle - JawsMiddle) > 0.05f
        && !ViceRouteNames.Of(route).Contains("head frame")
      )
        wrong.Add($"{ViceRouteNames.Of(route)}: middle at x {middle:0.00}");
    }

    Assert.True(rows >= 20, $"only {rows} vice routes");
    Assert.Empty(wrong);
  }

  // Fails when a route's declared boxes are not the ones its piece takes (the blank's and the finished part's
  // swapped), or a route without any declares some.
  [Fact]
  public void A_route_declares_the_boxes_of_its_blank_and_of_its_part() {
    var route = Boxed(
      new JobShow(
        BlankBoxes:
        [
          [0, 0, 0, 4, 5, 6],
        ],
        OutputBoxes:
        [
          [1, 2, 3, 4, 5, 6],
          [7, 8, 9, 10, 11, 12],
        ]
      )
    );

    Assert.Equal(
      [new Cuboidf(0, 0, 0, 4, 5, 6)],
      ViceRoutes.Boxes(route, false)!
    );
    Assert.Equal(2, ViceRoutes.Boxes(route, true)!.Count);
    Assert.Equal(7f, ViceRoutes.Boxes(route, true)![1].X1);
    Assert.Null(ViceRoutes.Boxes(Boxed(JobShow.None), false));
    Assert.Null(ViceRoutes.Boxes(null, true));
  }

  // The tool a step names, in the kind the bench's tools are made of.
  private static string Tool(string code) =>
    code.Replace("hammer-*", "hammer-copper").Replace("*", "iron");

  private void SharpScrewplate() {
    if (
      shared.World.World.GetItem(new AssetLocation("iiex:screwplate-iron")) is { } item
    )
      item.Durability = 100;
  }

  private static void WorkStep(
    WorkbenchViceTests vice,
    WorkbenchViceTests.Placed p,
    CraftStep step
  ) =>
    vice.Work(
      p,
      Tool(step.Tool!),
      step.Offhand == null ? null : Tool(step.Offhand),
      step.Hits > 0 ? (4f * step.Hits) + 0.3f : step.Seconds + 0.3f
    );

  // The hits a tool of WorkbenchViceTests.Bench takes before it breaks.
  private const int ToolHits = 100;

  // Fails when a shipped vice job is not finished by its own steps, picked by its job id or by an older name a save
  // holds (mutant: a blank picked by an alias keeps the alias, so its order never takes it).
  [Fact]
  public void Every_vice_job_is_finished_under_each_name_it_answers_to() {
    BenchShapes.Install();
    SharpScrewplate();
    var vice = new WorkbenchViceTests(shared);
    var open = new List<string>();
    int rows = 0;
    foreach (Job job in JobRegistry.Shared.JobsOf(ViceRoutes.Machine)) {
      ResolvedJob route = JobRegistry.Shared.Resolved(job, shared.World.World);
      foreach (string name in (string[])[job.Id, .. job.Aliases]) {
        ItemStack blank = BlankOf(route);
        blank.Attributes.SetString(WorkProgress.RouteKey, name);
        WorkbenchViceTests.Placed p = vice.Bench(
          new BlockPos(2 + (4 * rows++), 1, 14)
        );
        vice.Seat(p, blank);
        foreach (CraftStep step in ViceRoutes.Sequence(route)!.Steps)
          for (int worn = 0; worn <= step.Hits; worn += ToolHits)
            WorkStep(vice, p, step);
        ItemStack? made =
          p.Bench.Inventory[BlockEntityWorkbench.OutputSlot].Itemstack
          ?? p.Bench.Inventory[BlockEntityWorkbench.ViceSlot].Itemstack;
        if (!route.Makes(made))
          open.Add($"{name}: left {made?.Collectible.Code}");
      }
    }

    Assert.Equal(2 * ViceJobFiles.Jobs().Length, rows);
    Assert.True(open.Count == 0, string.Join("; ", open));
  }

  // Fails when a finished part is drawn under another transform than its route's pose and output turn, or in
  // another box than its blank's (a dropped output turn lies it flat), or, chained, under a new transform.
  [Fact]
  public void Every_vice_route_draws_its_finished_part_where_its_blank_stood() {
    BenchShapes.Install();
    var vice = new WorkbenchViceTests(shared);
    SharpScrewplate();
    var wrong = new List<string>();
    var apart = new List<string>();
    int rows = 0;
    foreach (ResolvedJob route in Routes()) {
      ItemStack blank = BlankOf(route);
      ItemStack made = route.Output.ResolvedItemStack;
      string name = $"{blank.Collectible.Code} -> {made.Collectible.Code}";
      CraftSequence sequence = ViceRoutes.Sequence(ViceRouteNames.Of(route))!;
      WorkbenchViceTests.Placed p = vice.Bench(
        new BlockPos(2 + (4 * rows), 1, 2)
      );
      rows++;
      vice.Seat(
        p,
        blank,
        ViceRoutes.Offered(shared.World.World, blank).Count > 1
          ? ViceRouteNames.Of(route)
          : null
      );
      for (int i = 0; i < sequence.Steps.Length; i++) {
        if (i == sequence.Steps.Length - 1) {
          if (p.Bench.ViceDraw(0f) is not { } before) {
            wrong.Add($"{name}: nothing drawn before the last step");
            break;
          }
          if (!before.Matrix.SequenceEqual(ViceRoutes.Hold(route, false, 0f)!))
            wrong.Add($"{name}: blank off its pose");
        }
        WorkStep(vice, p, sequence.Steps[i]);
      }
      bool chained =
        !p.Bench.PieceInVice
        && p.Bench.ViceDraw(0f) is { } next
        && next.Drawn.Collectible.Code == made.Collectible.Code;
      if (!p.Bench.PieceInVice && !chained) {
        wrong.Add($"{name}: not finished");
        continue;
      }

      var tree = new TreeAttribute();
      p.Bench.ToTreeAttributes(tree);
      WorkbenchViceTests.Placed client = vice.Bench(
        new BlockPos(2 + (4 * rows), 1, 9)
      );
      client.Bench.FromTreeAttributes(tree, shared.World.World);
      if (client.Bench.ViceDraw(0f) is not { } after) {
        wrong.Add($"{name}: nothing drawn once finished");
        continue;
      }
      if (after.Drawn.Collectible.Code != made.Collectible.Code)
        wrong.Add($"{name}: draws {after.Drawn.Collectible.Code}");
      if (!after.Matrix.SequenceEqual(ViceRoutes.Hold(route, true, 0f)!))
        wrong.Add(
          chained
            ? $"{name}: moved when the chain took over"
            : $"{name}: finished part off its pose"
        );
      float off = Apart(
        Posed(blank, ViceRoutes.Hold(route, false, 0f)!),
        Posed(after.Drawn, after.Matrix)
      );
      if (off > 0.501f)
        apart.Add($"{name}: {off:0.00} voxels");
    }

    Assert.True(rows >= 20, $"only {rows} vice routes");
    Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    Assert.Equal(
      FramesApart.Order(),
      apart.Select(a => a[..a.LastIndexOf(':')]).Order()
    );
  }

  // Fails when ControlBoxesOf reads the Collectible of a vice stack that did not resolve (mutant: the Collectible
  // test dropped from the piece guard, which throws for the seated stack and for the finished part).
  [Fact]
  public void An_unresolved_stack_in_the_vice_gives_no_box() {
    var vice = new WorkbenchViceTests(shared);
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, BlankOf(Routes().First()));
    Assert.NotEmpty(p.Bench.ControlBoxesOf(BlockEntityWorkbench.PieceControl));

    p.Bench.Inventory[BlockEntityWorkbench.ViceSlot].Itemstack =
      new ItemStack();
    Assert.Empty(p.Bench.ControlBoxesOf(BlockEntityWorkbench.PieceControl));

    p.Bench.PieceInVice = true;
    p.Bench.Inventory[BlockEntityWorkbench.OutputSlot].Itemstack =
      new ItemStack();
    Assert.Empty(p.Bench.ControlBoxesOf(BlockEntityWorkbench.PieceControl));
  }
}
