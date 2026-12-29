using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.Lathe;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's castings that are worked at the bench, and the routes that work them.</summary>
[Collection(ItemViewsCollection.Name)]
public class LatheBenchTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string Domain = "iiex";

  private readonly WorkbenchViceTests vice = new(shared);

  private static readonly (string Cast, string Item, string Route)[] Worked =
  [
    ("iiex:castbedsection", "iiex:lathe-bedsection", "P"),
    ("iiex:cast-lathe-brackets", "iiex:lathe-brackets", "K"),
    ("iiex:castslide", "iiex:lathe-crossslide", "PB"),
    ("iiex:cast-lathe-saddle", "iiex:lathe-saddle", "PT"),
    ("iiex:cast-lathe-headstock", "iiex:lathe-headstock", "H"),
    ("iiex:cast-lathe-poppet", "iiex:lathe-poppet", "BP"),
    ("iiex:cast-lathe-faceplate", "iiex:lathe-faceplate", "B"),
  ];

  public static TheoryData<string, string, string> WorkedRows() {
    var rows = new TheoryData<string, string, string>();
    foreach (var (cast, item, route) in Worked)
      rows.Add(cast, item, route);
    return rows;
  }

  private void Plane(WorkbenchViceTests.Placed p) {
    vice.Swing(p, "iiex:scraper-iron", null, 6);
    vice.Swing(p, "iiex:file-iron", null, 6);
  }

  // A hold long enough to finish the chisel and file steps of every bore route.
  private void Bore(WorkbenchViceTests.Placed p) {
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
    vice.Work(p, "iiex:file-iron", null, 30f);
    vice.Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  // A hold that works every seat and the eye of the headstock kit: three chisel steps, three file steps, one gauge.
  private void Headstock(WorkbenchViceTests.Placed p) {
    for (int step = 0; step < 3; step++)
      vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
    for (int step = 0; step < 3; step++)
      vice.Work(p, "iiex:file-iron", null, 30f);
    vice.Work(p, "iiex:calipers-iron", null, 3.2f);
  }

  // A hold that works the eyes of both screw brackets: two chisel steps, two file steps, one gauge.
  private void Brackets(WorkbenchViceTests.Placed p) {
    for (int step = 0; step < 2; step++)
      vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
    for (int step = 0; step < 2; step++)
      vice.Work(p, "iiex:file-iron", null, 30f);
    vice.Work(p, "iiex:calipers-iron", null, 2.2f);
  }

  private void Thread(WorkbenchViceTests.Placed p) {
    vice.Work(p, "iiex:file-iron", null, 2.2f);
    vice.Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  private Action<WorkbenchViceTests.Placed> Steps(string route) =>
    p => {
      foreach (char step in route)
        (
          step switch {
            'P' => (Action<WorkbenchViceTests.Placed>)Plane,
            'B' => Bore,
            'H' => Headstock,
            'K' => Brackets,
            _ => Thread,
          }
        )(p);
    };

  private List<string> Cut(
    string cast,
    Action<WorkbenchViceTests.Placed> route
  ) =>
    vice.Cut(
      cast,
      route,
      cast == "iiex:castslide" ? "iiex:lathe cross slide (at the vice)" : null
    );

  // Fails when a casting has no route to its worked item, or its route returns no bit or takes other steps.
  [Theory]
  [MemberData(nameof(WorkedRows))]
  public void Every_worked_casting_works_to_its_item(
    string cast,
    string item,
    string route
  ) {
    List<string> cut = Cut(cast, Steps(route));

    Assert.Contains(item, cut);
    Assert.Single(cut, "iiex:metalbit-castiron");
  }

  // Fails when the bore stops before the calipers, so the eye is finished without being gauged.
  [Fact]
  public void A_bore_is_chiselled_filed_and_gauged() {
    List<string> gauged = Cut("iiex:cast-lathe-headstock", Steps("H"));
    List<string> ungauged = Cut(
      "iiex:cast-lathe-headstock",
      p => {
        for (int step = 0; step < 3; step++)
          vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
        for (int step = 0; step < 3; step++)
          vice.Work(p, "iiex:file-iron", null, 30f);
      }
    );

    Assert.Contains("iiex:lathe-headstock", gauged);
    Assert.DoesNotContain("iiex:lathe-headstock", ungauged);
  }

  // Fails when the poppet's route leaves out its plane or its bore.
  [Fact]
  public void The_poppet_is_bored_and_planed() {
    List<string> both = Cut("iiex:cast-lathe-poppet", Steps("BP"));
    List<string> boredOnly = Cut("iiex:cast-lathe-poppet", Steps("B"));

    Assert.Contains("iiex:lathe-poppet", both);
    Assert.DoesNotContain("iiex:lathe-poppet", boredOnly);
  }

  // Fails when the saddle's threads are chased before its faces are planed.
  [Fact]
  public void The_saddle_nuts_are_chased_after_the_plane() {
    List<string> right = Cut("iiex:cast-lathe-saddle", Steps("PT"));
    List<string> swapped = Cut("iiex:cast-lathe-saddle", Steps("TP"));

    Assert.Contains("iiex:lathe-saddle", right);
    Assert.DoesNotContain("iiex:lathe-saddle", swapped);
  }

  private const string MainShaft = "iiex:mpenergy-shaft-main-ns";

  // Fails when the raw cast shaft loses its three-step route to the main.
  [Fact]
  public void Bench_shaft_route_stands() {
    List<string> main = Cut(
      "iiex:castshaft",
      p => {
        vice.Swing(p, "iiex:file-iron", null, 4);
        vice.Work(p, "iiex:handdrill-iron", null, 4.2f);
        vice.Swing(p, "iiex:file-iron", null, 2);
      }
    );

    Assert.Contains(MainShaft, main);
  }

  // Fails when a casting that does its job as cast gets a worked item or a route, or the bracket's eye is planed.
  [Fact]
  public void Parts_used_as_cast_have_no_worked_item() {
    string[] codes =
    [
      .. LatheBenchItemDefinitions.Definitions(Domain).Select(d => d.Code),
    ];
    Assert.Equal(
      [.. Worked.Select(w => w.Item.Split(':')[1]).Order()],
      codes.Order()
    );

    foreach (string cast in new[] { "iiex:castsoleplate-half" })
      Assert.Null(
        ViceRoutes.For(
          shared.World.World,
          new ItemStack(shared.World.World.GetItem(new AssetLocation(cast)))
        )
      );

    CraftSequence bracket = ViceRoutes.Sequence(
      "iiex:lathe headstock (on the top)"
    )!;
    Assert.DoesNotContain(bracket.Steps, s => s.Tool == "iiex:scraper-*");
  }

  // Fails when the cross slide is not worked at the vice, or any other lathe casting is not worked on the top.
  [Fact]
  public void Only_the_cross_slide_is_worked_at_the_vice() {
    foreach (var (cast, _, _) in Worked) {
      ResolvedJob route = ViceRoutes.For(
        shared.World.World,
        new ItemStack(shared.World.World.GetItem(new AssetLocation(cast)))
      )!;
      Assert.Equal(
        cast == "iiex:castslide" ? BenchDrawing.AtVice : BenchDrawing.AtTop,
        ViceRoutes.PlaceOf(route)
      );
    }
  }

  // Fails when a worked item is worth other units than the casting it is worked from.
  [Fact]
  public void Worked_items_hold_their_castings_units() {
    Dictionary<string, int> casting = CastPartItemDefinitions
      .Definitions(Domain)
      .ToDictionary(
        d => d.Code,
        d => (int)((JObject)d.ToJson())["attributes"]!["materialUnits"]!
      );

    foreach (ExItemDef def in LatheBenchItemDefinitions.Definitions(Domain)) {
      string cast = Worked.Single(w => w.Item == $"{Domain}:{def.Code}").Cast;
      Assert.Equal(
        casting[cast.Split(':')[1]],
        (int)((JObject)def.ToJson())["attributes"]!["materialUnits"]!
      );
    }
  }
}
