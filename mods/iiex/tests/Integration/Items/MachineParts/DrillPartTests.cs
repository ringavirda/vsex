using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drilling machine's castings that are worked at the bench, and the routes that work them.</summary>
[Collection(ItemViewsCollection.Name)]
public class DrillPartTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string Domain = "iiex";

  private readonly WorkbenchViceTests vice = new(shared);

  // Casting, worked item, its steps (P plane, S slot, B bore) and the grid recipe of its route.
  private static readonly (
    string Cast,
    string Item,
    string Route,
    string Recipe
  )[] Worked =
  [
    (
      "iiex:cast-drillpress-column",
      "iiex:drillpress-column",
      "P",
      "iiex:drilling machine column (on the top)"
    ),
    (
      "iiex:cast-drillpress-table",
      "iiex:drillpress-table",
      "P",
      "iiex:drilling machine table (on the top)"
    ),
    (
      "iiex:cast-drillpress-head",
      "iiex:drillpress-head",
      "B",
      "iiex:drilling machine head (on the top)"
    ),
    (
      "iiex:cast-drillpress-headfittings",
      "iiex:drillpress-headfittings",
      "K",
      "iiex:drilling machine head fittings (on the top)"
    ),
    (
      "iiex:cast-drillpress-sleeve",
      "iiex:drillpress-sleeve",
      "SB",
      "iiex:drilling machine sleeve (at the vice)"
    ),
    (
      "iiex:cast-drillpress-headcone",
      "iiex:drillpress-headcone",
      "B",
      "iiex:drilling machine head cone (on the top)"
    ),
    (
      "iiex:cast-drillpress-basecone",
      "iiex:drillpress-basecone",
      "B",
      "iiex:drilling machine base cone (on the top)"
    ),
    (
      "iiex:cast-drillpress-brackets",
      "iiex:drillpress-brackets",
      "B",
      "iiex:drilling machine brackets (on the top)"
    ),
  ];

  public static TheoryData<string, string, string> WorkedRows() {
    var rows = new TheoryData<string, string, string>();
    foreach (var (cast, item, route, _) in Worked)
      rows.Add(cast, item, route);
    return rows;
  }

  private void Plane(WorkbenchViceTests.Placed p) {
    vice.Swing(p, "iiex:scraper-iron", null, 6);
    vice.Swing(p, "iiex:file-iron", null, 6);
  }

  private void Slot(WorkbenchViceTests.Placed p) {
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
    vice.Work(p, "iiex:file-iron", null, 30f);
  }

  private void Bore(WorkbenchViceTests.Placed p) {
    Slot(p);
    vice.Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  // A hold that works the head fittings kit: one chisel step, one file step, one gauge.
  private void Fittings(WorkbenchViceTests.Placed p) {
    vice.Work(p, "game:chisel-iron", "game:hammer-copper", 30f);
    vice.Work(p, "iiex:file-iron", null, 30f);
    vice.Work(p, "iiex:calipers-iron", null, 2.2f);
  }

  private Action<WorkbenchViceTests.Placed> Steps(string route) =>
    p => {
      foreach (char step in route)
        (
          step switch {
            'P' => Plane,
            'S' => Slot,
            'K' => Fittings,
            _ => (Action<WorkbenchViceTests.Placed>)Bore,
          }
        )(p);
    };

  // Fails when a casting has no route to its worked item, or its route returns no bit or takes other steps.
  [Theory]
  [MemberData(nameof(WorkedRows))]
  public void Every_worked_casting_works_to_its_item(
    string cast,
    string item,
    string route
  ) {
    List<string> cut = vice.Cut(cast, Steps(route));

    Assert.Contains(item, cut);
    Assert.Single(cut, "iiex:metalbit-castiron");
  }

  // Fails when a plane, a slot or a bore gains or loses a step, or takes another tool, or a route strikes with a hammer
  // on its own.
  [Fact]
  public void Bench_steps_follow_the_page() {
    string[] plane = ["iiex:scraper-*", "iiex:file-*"];
    string[] slot = ["game:chisel-*", "iiex:file-*"];
    string[] bore = ["game:chisel-*", "iiex:file-*", "iiex:calipers-*"];

    foreach (var (_, _, route, recipe) in Worked) {
      CraftSequence sequence = ViceRoutes.Sequence(recipe)!;
      string[] expected =
      [
        .. route.SelectMany(r =>
          r switch
          {
            'P' => plane,
            'S' => slot,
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

    foreach (ExItemDef def in DrillPartItemDefinitions.Definitions(Domain)) {
      string cast = Worked.Single(w => w.Item == $"{Domain}:{def.Code}").Cast;
      Assert.Equal(
        casting[cast.Split(':')[1]],
        (int)((JObject)def.ToJson())["attributes"]!["materialUnits"]!
      );
    }
    Assert.Equal(
      Worked.Length,
      DrillPartItemDefinitions.Definitions(Domain).Count()
    );
  }

  // Fails when a route is declared at another place than its blank's size gives: only the sleeve casting is held in the
  // vice.
  [Fact]
  public void Only_the_sleeve_is_worked_at_the_vice() {
    foreach (var (_, item, _, recipe) in Worked) {
      ResolvedJob route = ViceRoutes.Named(shared.World.World, recipe)!;
      Assert.Equal(
        item is "iiex:drillpress-sleeve"
          ? BenchDrawing.AtVice
          : BenchDrawing.AtTop,
        ViceRoutes.PlaceOf(route)
      );
    }
  }

  // Fails when the tie is worked: it stands as cast, with no route and no worked item.
  [Fact]
  public void The_tie_has_no_route() {
    Assert.DoesNotContain(
      ViceRoutes.All(shared.World.World),
      r => r.Job.Piece.Code == "iiex:cast-drillpress-tie"
    );
  }
}
