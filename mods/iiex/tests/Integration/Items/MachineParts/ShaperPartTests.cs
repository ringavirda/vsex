using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's castings that are worked at the bench, and the routes that work them.</summary>
[Collection(ItemViewsCollection.Name)]
public class ShaperPartTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string Domain = "iiex";

  private const string SaddleRoute = "iiex:shaper saddle (at the vice)";

  private const string SlideRoute = "iiex:lathe cross slide (at the vice)";

  private readonly WorkbenchViceTests vice = new(shared);

  private static readonly (
    string Cast,
    string Item,
    string Route,
    string Recipe,
    string Place
  )[] Worked =
  [
    (
      "iiex:cast-shaper-ways",
      "iiex:shaper-ways",
      "P",
      "iiex:shaper ways (on the top)",
      BenchDrawing.AtTop
    ),
    (
      "iiex:castslide",
      "iiex:shaper-saddle",
      "P",
      SaddleRoute,
      BenchDrawing.AtVice
    ),
    (
      "iiex:cast-shaper-ram",
      "iiex:shaper-ram",
      "P",
      "iiex:shaper ram (on the top)",
      BenchDrawing.AtTop
    ),
    (
      "iiex:cast-shaper-toolhead",
      "iiex:shaper-toolhead",
      "T",
      "iiex:shaper toolhead (on the top)",
      BenchDrawing.AtTop
    ),
  ];

  public static TheoryData<string, string, string, string> WorkedRows() {
    var rows = new TheoryData<string, string, string, string>();
    foreach (var (cast, item, route, recipe, _) in Worked)
      rows.Add(cast, item, route, recipe);
    return rows;
  }

  private void Plane(WorkbenchViceTests.Placed p) {
    vice.Swing(p, "iiex:scraper-iron", null, 6);
    vice.Swing(p, "iiex:file-iron", null, 6);
  }

  private void Bore(WorkbenchViceTests.Placed p) {
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
    vice.Work(p, "iiex:file-iron", null, 30f);
    vice.Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  private void Toolhead(WorkbenchViceTests.Placed p) {
    Plane(p);
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
    vice.Swing(p, "iiex:file-iron", null, 4);
    vice.Work(p, "iiex:calipers-iron", null, 2.2f);
  }

  private Action<WorkbenchViceTests.Placed> Steps(string route) =>
    p => {
      foreach (char step in route)
        (
          step switch {
            'P' => (Action<WorkbenchViceTests.Placed>)Plane,
            'T' => Toolhead,
            _ => Bore,
          }
        )(p);
    };

  private ItemStack Blank(string code) =>
    new(shared.World.World.GetItem(new AssetLocation(code)));

  // Fails when a worked part's shape stands outside its casting's frame: the part is drawn where the casting was,
  // so any of its corners past the casting's by more than the allowance puts it off the bench top or the vice.
  [Fact]
  public void Every_worked_part_stands_in_its_castings_frame() {
    BenchShapes.Install();
    var wrong = new List<string>();
    foreach ((string cast, string item, _, _, _) in Worked) {
      (Vec3f lo, Vec3f hi) = BenchPiece
        .Bounds(shared.World.Api, Blank(cast))!
        .Value;
      (Vec3f min, Vec3f max) = BenchPiece
        .Bounds(shared.World.Api, Blank(item))!
        .Value;
      float[] past =
      [
        lo.X - min.X,
        lo.Y - min.Y,
        lo.Z - min.Z,
        max.X - hi.X,
        max.Y - hi.Y,
        max.Z - hi.Z,
      ];
      if (past.Max() > 0.02f / 16f)
        wrong.Add($"{item}: {past.Max() * 16f:0.00} voxels past {cast}");
    }

    Assert.Empty(wrong);
  }

  // Fails when a casting has no route to its worked item, or its route returns no bit or takes other steps.
  [Theory]
  [MemberData(nameof(WorkedRows))]
  public void Every_worked_casting_works_to_its_item(
    string cast,
    string item,
    string route,
    string recipe
  ) {
    List<string> cut = vice.Cut(
      cast,
      Steps(route),
      cast == "iiex:castslide" ? recipe : null
    );

    Assert.Contains(item, cut);
    Assert.Single(cut, "iiex:metalbit-castiron");
  }

  // Fails when a plane, a bore or the toolhead kit gains or loses a step or takes another tool: a plane is scraper then file, a
  // bore chisel with hammer, file, calipers, the toolhead kit a plane then a bore, and no route strikes with a hammer alone.
  [Fact]
  public void Bench_steps_follow_the_page() {
    string[] plane = ["iiex:scraper-*", "iiex:file-*"];
    string[] bore = ["game:chisel-*", "iiex:file-*", "iiex:calipers-*"];

    foreach (var (_, _, route, recipe, _) in Worked) {
      CraftSequence sequence = ViceRoutes.Sequence(recipe)!;
      string[] expected =
      [
        .. route.SelectMany(r =>
          r switch
          {
            'P' => plane,
            'T' => [.. plane, .. bore],
            _ => bore,
          }
        ),
      ];

      Assert.Equal(expected, sequence.Steps.Select(s => s.Tool));
      Assert.DoesNotContain(sequence.Steps, s => s.Tool == "game:hammer-*");
    }
  }

  // Fails when a worked item is worth other units than the casting it is worked from.
  [Fact]
  public void Worked_item_holds_its_casting_units() {
    Dictionary<string, int> casting = CastPartItemDefinitions
      .Definitions(Domain)
      .ToDictionary(
        d => d.Code,
        d => (int)((JObject)d.ToJson())["attributes"]!["materialUnits"]!
      );

    foreach (ExItemDef def in ShaperPartItemDefinitions.Definitions(Domain)) {
      string cast = Worked.Single(w => w.Item == $"{Domain}:{def.Code}").Cast;
      Assert.Equal(
        casting[cast.Split(':')[1]],
        (int)((JObject)def.ToJson())["attributes"]!["materialUnits"]!
      );
    }
    Assert.Equal(
      Worked.Length,
      ShaperPartItemDefinitions.Definitions(Domain).Count()
    );
  }

  // Fails when a route is declared at another place than its blank's size gives: only the saddle casting is held in
  // the vice.
  [Fact]
  public void Only_the_saddle_is_worked_at_the_vice() {
    foreach (var (_, _, _, recipe, place) in Worked) {
      ResolvedJob route = ViceRoutes.Named(shared.World.World, recipe)!;
      Assert.Equal(place, ViceRoutes.PlaceOf(route));
    }
  }

  // Fails when the shared slide casting offers one route, or the lathe's and the shaper's routes are not both
  // offered.
  [Fact]
  public void The_slide_casting_offers_both_routes() {
    IReadOnlyList<ResolvedJob> offered = ViceRoutes.Offered(
      shared.World.World,
      Blank("iiex:castslide")
    );

    Assert.Equal(
      [SlideRoute, SaddleRoute],
      offered.Select(ViceRouteNames.Of).Order()
    );
  }

  // Fails when a click seats a blank several routes take without a pick, so the first route is worked silently.
  [Fact]
  public void A_blank_with_two_routes_is_not_seated_without_a_pick() {
    WorkbenchViceTests.Placed p = vice.Bench();
    p.Bench.SetViceOpen(true);
    p.Player.Hold(vice.Stack("iiex:castslide"));

    Assert.False(p.Bench.Seat(p.Player.Player));
    Assert.False(p.Bench.ViceLoaded);
  }

  // Fails when a pick names a route the blank is not offered, or seats a blank on the other route than the one
  // named.
  [Fact]
  public void A_pick_seats_the_blank_on_the_named_route_only() {
    WorkbenchViceTests.Placed p = vice.Bench();
    p.Bench.SetViceOpen(true);
    p.Player.Hold(vice.Stack("iiex:castslide"));

    Assert.False(
      p.Bench.SeatPicked(p.Player.Player, "iiex:lathe saddle (on the top)")
    );
    Assert.False(p.Bench.ViceLoaded);

    Assert.True(p.Bench.SeatPicked(p.Player.Player, SaddleRoute));
    Assert.True(p.Bench.SeatedRoute()!.Job.Answers(SaddleRoute));
  }

  // Fails when a blank worked part way and taken out loses its route, or an unworked one keeps it.
  [Fact]
  public void The_pick_stays_on_a_half_worked_blank_and_goes_from_an_unworked_one() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack("iiex:castslide"), SaddleRoute);
    vice.Swing(p, "iiex:scraper-iron", null, 6);
    Assert.True(vice.ClickVice(p));
    ItemStack half = p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .First(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "castslide")
      .Itemstack;

    Assert.Equal(
      "iiex:workbench-vice/shaper-saddle",
      half.Attributes.GetString(WorkProgress.RouteKey)
    );
    Assert.Single(ViceRoutes.Offered(shared.World.World, half));

    WorkbenchViceTests.Placed q = vice.Bench();
    vice.Seat(q, vice.Stack("iiex:castslide"), SlideRoute);
    Assert.True(vice.ClickVice(q));
    ItemStack fresh = q
      .Player.Hotbar.Append(q.Player.ActiveSlot)
      .First(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "castslide")
      .Itemstack;

    Assert.Null(fresh.Attributes.GetString(WorkProgress.RouteKey));
  }

  // Fails when a saddle half worked, taken out and seated again goes on by the route of the lathe's cross slide.
  [Fact]
  public void A_half_worked_saddle_seated_again_stays_a_saddle() {
    WorkbenchViceTests.Placed p = vice.Bench();
    vice.Seat(p, vice.Stack("iiex:castslide"), SaddleRoute);
    vice.Work(p, "iiex:scraper-iron", null, 2.3f);
    Assert.True(vice.ClickVice(p));
    ItemStack half = p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .First(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "castslide")
      .Itemstack.Clone();
    foreach (ItemSlot slot in p.Player.Hotbar)
      slot.Itemstack = null;

    vice.Seat(p, half);
    Assert.True(p.Bench.SeatedRoute()!.Job.Answers(SaddleRoute));
    vice.Work(p, "iiex:file-iron", null, 2.3f);

    Assert.Equal(
      "iiex:shaper-saddle",
      p.Bench.Inventory[BlockEntityWorkbench.OutputSlot]
        .Itemstack?.Collectible.Code.ToString()
    );
  }

  // Fails when a pick of the lathe's route works to the shaper's part, or the reverse.
  [Fact]
  public void Each_pick_works_to_its_own_part() {
    List<string> saddle = vice.Cut("iiex:castslide", Steps("P"), SaddleRoute);
    List<string> slide = vice.Cut("iiex:castslide", Steps("PB"), SlideRoute);

    Assert.Contains("iiex:shaper-saddle", saddle);
    Assert.DoesNotContain("iiex:lathe-crossslide", saddle);
    Assert.Contains("iiex:lathe-crossslide", slide);
    Assert.DoesNotContain("iiex:shaper-saddle", slide);
  }

  // Fails when a vice order's blank, laid in its slot as listed, is worked by another route than the order's, or a
  // blank only one route takes is listed with a pick.
  [Fact]
  public void Every_vice_order_lays_a_blank_its_own_route_works() {
    WorkbenchViceTests.Placed p = vice.Bench();
    var wrong = new List<string>();
    int severals = 0;
    foreach (CraftOrder order in p.Bench.Orders(shared.World.World)) {
      if (ViceRoutes.Sequence(order.Recipe) == null)
        continue;
      CraftInput input = Assert.Single(order.Inputs);
      ItemStack laid = input.Ingredient.ResolvedItemStack!.Clone();
      p.Bench.Inventory[input.Slot].Itemstack = laid;
      if (!ViceRoutes.Names(p.Bench.SeatedRoute(), order.Recipe))
        wrong.Add($"{order.Recipe}: {p.Bench.SeatedRoute()?.Job.Id}");
      bool several =
        ViceRoutes
          .Offered(shared.World.World, new ItemStack(laid.Collectible))
          .Count > 1;
      if (several)
        severals++;
      if (several != (WorkProgress.Route(laid.Attributes) != null))
        wrong.Add(
          $"{order.Recipe}: pick {WorkProgress.Route(laid.Attributes)}"
        );
      p.Bench.Inventory[input.Slot].Itemstack = null;
    }

    Assert.Empty(wrong);
    Assert.Equal(4, severals);
  }
}
