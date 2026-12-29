using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;
using Xunit;
using static ExpandedLib.Shapes.Generators.Tests.FlushFixtures;

namespace ExpandedLib.Shapes.Generators.Tests;

internal static class CoreFixtures {
  public static readonly GenContext Ctx = Fx.Ctx(
    """{ "elements": [] }""",
    """{ "schema": 1 }"""
  );

  public static CoreHandoff Handoff(JToken? print, params Box3[] boxes) =>
    new("slot", Leaves(boxes), print);

  public static PartRecord SourceRecord(params string[] names) =>
    PartRecord.Read(
      $$"""
      { "schema": 1, "kinds": ["casting"],
        "features": { "slot": { "elements": [{{string.Join(
        ", ",
        names.Select(n => $"\"{n}\"")
      )}}], "origin": "cored" } } }
      """
    );

  public static GenOutput Core(JToken? print, params Box3[] boxes) =>
    Cores.Make(
      Ctx,
      "drysandcore-castthing",
      "cast-thing",
      Handoff(print, boxes),
      "spec"
    );

  public static CheckResult Fit(GenOutput core, params Box3[] boxes) =>
    new Corefit().Run(
      new CheckInput(
        core.Shape,
        Record: core.Record,
        Source: Drawn(boxes),
        SourceRecord: SourceRecord([.. boxes.Select(b => b.Name)]),
        Settings: Fx.Settings
      )
    );

  public static CheckResult FitWalled(
    GenOutput core,
    Box3[] walls,
    params Box3[] boxes
  ) =>
    new Corefit().Run(
      new CheckInput(
        core.Shape,
        Record: core.Record,
        Source: Drawn(boxes),
        SourceRecord: SourceRecord([.. boxes.Select(b => b.Name)]),
        Settings: Fx.Settings,
        Walls: Drawn(walls)
      )
    );

  public static IEnumerable<Element> Walk(IEnumerable<Element> es) =>
    es.SelectMany(e => e.Faces.Count > 0 ? [e] : Walk(e.Children));
}

public class CoresTests {
  private static Box3 Slot => Bx("Slot", "[2, 0, 0]", "[14, 2, 3]");

  [Fact]
  public void Core_passes_corefit_with_a_print_at_each_end() {
    GenOutput core = CoreFixtures.Core(null, Slot);

    CheckResult r = CoreFixtures.Fit(core, Slot);

    Assert.Equal(0, r.ExitCode);
    Assert.Equal(5, r.Enumerated);
    Assert.Equal(
      ["Print1", "Print2", "Slot"],
      CoreFixtures.Walk(core.Shape.Elements).Select(e => e.Name!).Order()
    );
    Element lo = core.Shape.Elements.First(e => e.Name == "Print1");
    Assert.Equal([0.0, 0, 0], lo.From);
    Assert.Equal([2.0, 2, 3], lo.To);
  }

  [Fact]
  public void Print_object_names_its_length_and_run() {
    GenOutput core = CoreFixtures.Core(
      JObject.Parse("""{ "length": 3, "run": "z" }"""),
      Slot
    );

    Assert.Equal("z", (string?)core.Record.Carried["core"]!["run"]);
    Element lo = core.Shape.Elements.First(e => e.Name == "Print1");
    Assert.Equal([2.0, 0, -3], lo.From);
    Assert.Equal([14.0, 2, 0], lo.To);
    Assert.Equal(0, CoreFixtures.Fit(core, Slot).ExitCode);
  }

  [Fact]
  public void A_number_is_the_print_length_on_the_longest_axis() {
    GenOutput core = CoreFixtures.Core(JToken.Parse("1.5"), Slot);

    Assert.Equal("x", (string?)core.Record.Carried["core"]!["run"]);
    Element hi = core.Shape.Elements.First(e => e.Name == "Print2");
    Assert.Equal([14.0, 0, 0], hi.From);
    Assert.Equal([15.5, 2, 3], hi.To);
  }

  [Fact]
  public void Core_cuts_elements_over_16_and_keeps_no_gap() {
    Box3 slot = Bx("Slot", "[0, 0, 0]", "[40, 2, 3]");

    GenOutput core = CoreFixtures.Core(null, slot);

    Assert.All(
      CoreFixtures.Walk(core.Shape.Elements),
      e =>
        Assert.All(
          Enumerable.Range(0, 3),
          a => Assert.True(e.To![a] - e.From![a] <= 16 + 1e-9)
        )
    );
    Assert.True(CoreFixtures.Walk(core.Shape.Elements).Count() > 3);
    Assert.Equal(0, CoreFixtures.Fit(core, slot).ExitCode);
  }

  [Fact]
  public void Core_is_sand_to_the_role_gate() {
    GenOutput core = CoreFixtures.Core(null, Slot);

    CheckResult r = new Role().Run(
      new CheckInput(core.Shape, Record: core.Record, Settings: Fx.Settings)
    );

    Assert.Equal(0, r.ExitCode);
    Assert.All(
      core.Shape.Elements.SelectMany(e => e.Faces),
      kv => Assert.Equal("#andesite", kv.Value.Texture)
    );
  }

  [Fact]
  public void Core_refuses_an_element_named_like_a_print() {
    Box3 odd = Bx("Print9", "[0, 0, 0]", "[4, 2, 3]");

    Assert.Throws<CastGenException>(() => CoreFixtures.Core(null, odd));
  }

  [Theory]
  [InlineData("\"long\"")]
  [InlineData("0")]
  [InlineData("""{ "length": 2, "run": "w" }""")]
  [InlineData("""{ "width": 2 }""")]
  public void Core_refuses_a_malformed_print(string print) =>
    Assert.Throws<CastGenException>(() =>
      CoreFixtures.Core(JToken.Parse(print), Slot)
    );

  private static GenOutput Walled(JToken? print, params Box3[] walls) =>
    Cores.Make(
      CoreFixtures.Ctx,
      "drysandcore-castthing",
      "cast-thing",
      CoreFixtures.Handoff(print, Slot),
      "spec",
      Leaves(walls)
    );

  private static Box3[] Shell =>
    [
      Bx("EndW", "[0, 0, 0]", "[2, 2, 3]"),
      Bx("EndE", "[14, 0, 0]", "[16, 2, 3]"),
      Bx("SideS", "[2, 0, -1]", "[14, 2, 0]"),
      Bx("SideN", "[2, 0, 3]", "[14, 2, 4]"),
      Bx("Floor", "[2, -1, 0]", "[14, 0, 3]"),
      Bx("RoofS", "[2, 2, 0]", "[14, 3, 1]"),
      Bx("RoofN", "[2, 2, 2]", "[14, 3, 3]"),
    ];

  [Fact]
  public void Walled_ends_get_no_print_and_the_opening_in_the_roof_gets_one_through_the_wall() {
    GenOutput core = Walled(null, Shell);

    Element print = Assert.Single(
      CoreFixtures.Walk(core.Shape.Elements),
      e => e.Name!.StartsWith("Print")
    );
    Assert.Equal([2.0, 2, 1], print.From);
    Assert.Equal([14.0, 5, 2], print.To);
    Assert.Equal(0, CoreFixtures.FitWalled(core, Shell, Slot).ExitCode);
  }

  [Fact]
  public void An_end_walled_in_part_gets_its_print_through_the_opening() {
    Box3 half = Bx("EndW", "[0, 0, 0]", "[2, 1, 3]");

    GenOutput core = Walled(null, half);

    Element low = core.Shape.Elements.First(e => e.Name == "Print1");
    Assert.Equal([-2.0, 1, 0], low.From);
    Assert.Equal([2.0, 2, 3], low.To);
    Element high = core.Shape.Elements.First(e => e.Name == "Print2");
    Assert.Equal([14.0, 0, 0], high.From);
    Assert.Equal([16.0, 2, 3], high.To);
  }

  [Fact]
  public void A_feature_walled_on_every_face_has_no_opening_and_is_refused() {
    Box3 sheath = Bx("Sheath", "[0, -1, -1]", "[16, 3, 4]");

    CastGenException e = Assert.Throws<CastGenException>(() =>
      Walled(null, sheath)
    );

    Assert.Contains("\"slot\"", e.Message);
  }

  [Fact]
  public void A_wall_beyond_the_high_end_plane_does_not_close_that_end() {
    GenOutput core = Walled(null, Bx("Lug", "[18, 0, 0]", "[20, 2, 3]"));

    Element high = core.Shape.Elements.First(e => e.Name == "Print2");
    Assert.Equal([14.0, 0, 0], high.From);
    Assert.Equal([16.0, 2, 3], high.To);
  }

  [Fact]
  public void A_wall_beyond_the_low_end_plane_does_not_close_that_end() {
    GenOutput core = Walled(null, Bx("Lug", "[-6, 0, 0]", "[-4, 2, 3]"));

    Element low = core.Shape.Elements.First(e => e.Name == "Print1");
    Assert.Equal([0.0, 0, 0], low.From);
    Assert.Equal([2.0, 2, 3], low.To);
  }

  private static Box3[] Pit =>
    [
      Bx("EndW", "[0, 0, 0]", "[2, 2, 3]"),
      Bx("EndE", "[14, 0, 0]", "[16, 2, 3]"),
      Bx("SideS", "[2, 0, -1]", "[14, 2, 0]"),
      Bx("SideN", "[2, 0, 3]", "[14, 2, 4]"),
      Bx("Floor", "[2, -1, 0]", "[14, 0, 3]"),
    ];

  [Fact]
  public void With_both_run_ends_closed_a_side_no_wall_stands_over_gets_a_print_of_the_whole_face() {
    GenOutput core = Walled(null, Pit);

    Element print = Assert.Single(
      CoreFixtures.Walk(core.Shape.Elements),
      e => e.Name!.StartsWith("Print")
    );
    Assert.Equal([2.0, 2, 0], print.From);
    Assert.Equal([14.0, 4, 3], print.To);
    Assert.Equal(0, CoreFixtures.FitWalled(core, Pit, Slot).ExitCode);
  }

  [Fact]
  public void With_a_run_end_open_a_side_no_wall_stands_over_gets_no_print() {
    GenOutput core = Walled(null, [.. Pit.Where(b => b.Name != "EndE")]);

    Element print = Assert.Single(
      CoreFixtures.Walk(core.Shape.Elements),
      e => e.Name!.StartsWith("Print")
    );
    Assert.Equal([14.0, 0, 0], print.From);
    Assert.Equal([16.0, 2, 3], print.To);
  }

  private static Box3[] Windowed =>
    [
      Bx("Body", "[0, 0, 1]", "[16, 10, 4]"),
      Bx("WinS", "[6, 4, 0]", "[10, 6, 1]"),
      Bx("WinN", "[6, 4, 4]", "[10, 6, 5]"),
    ];

  private static Box3[] Cage =>
    [
      Bx("EndW", "[-1, 0, 1]", "[0, 10, 4]"),
      Bx("EndE", "[16, 0, 1]", "[17, 10, 4]"),
      Bx("Floor", "[0, -1, 1]", "[16, 0, 4]"),
      Bx("Roof", "[0, 10, 1]", "[16, 11, 4]"),
      Bx("PlateSW", "[0, 0, 0]", "[6, 10, 1]"),
      Bx("PlateSE", "[10, 0, 0]", "[16, 10, 1]"),
      Bx("PlateSB", "[6, 0, 0]", "[10, 4, 1]"),
      Bx("PlateST", "[6, 6, 0]", "[10, 10, 1]"),
      Bx("PlateNW", "[0, 0, 4]", "[6, 10, 5]"),
      Bx("PlateNE", "[10, 0, 4]", "[16, 10, 5]"),
      Bx("PlateNB", "[6, 0, 4]", "[10, 4, 5]"),
      Bx("PlateNT", "[6, 6, 4]", "[10, 10, 5]"),
    ];

  private static GenOutput CoreIn(Box3[] feature, Box3[] walls) =>
    Cores.Make(
      CoreFixtures.Ctx,
      "drysandcore-castthing",
      "cast-thing",
      CoreFixtures.Handoff(null, feature),
      "spec",
      Leaves(walls)
    );

  [Fact]
  public void A_stepped_feature_gets_prints_only_where_its_elements_reach_the_face() {
    GenOutput core = CoreIn(Windowed, Cage);

    List<Element> prints =
    [
      .. CoreFixtures
        .Walk(core.Shape.Elements)
        .Where(e => e.Name!.StartsWith("Print"))
        .OrderBy(e => e.From![2]),
    ];
    Assert.Equal(2, prints.Count);
    Assert.Equal([6.0, 4, -2], prints[0].From);
    Assert.Equal([10.0, 6, 0], prints[0].To);
    Assert.Equal([6.0, 4, 5], prints[1].From);
    Assert.Equal([10.0, 6, 7], prints[1].To);
  }

  [Fact]
  public void An_end_closed_over_the_elements_that_reach_it_wants_no_print_from_the_gate() {
    GenOutput core = CoreIn(Windowed, Cage);

    CheckResult r = CoreFixtures.FitWalled(core, Cage, Windowed);

    Assert.Equal([], r.Lines.Where(l => !l.StartsWith("corefit:")));
    Assert.Equal(0, r.ExitCode);
  }

  [Fact]
  public void Flush_pairs_among_the_elements_are_resolved_in_the_core() {
    GenOutput core = CoreFixtures.Core(
      null,
      Bx("Lower", "[0, 0, 0]", "[16, 4, 3]"),
      Bx("Upper", "[4, 2, 0]", "[12, 6, 3]")
    );

    Assert.Equal(0, new Flushcheck().Run(new CheckInput(core.Shape)).ExitCode);
  }

  [Fact]
  public void An_opening_that_is_not_a_rectangle_gets_one_print_per_rectangle_and_none_over_a_wall() {
    Box3[] walls =
    [
      .. Pit,
      Bx("RoofS", "[2, 2, 0]", "[14, 3, 1]"),
      Bx("RoofNW", "[2, 2, 2]", "[8, 3, 3]"),
      Bx("RoofE", "[10, 2, 1]", "[14, 3, 2]"),
    ];

    GenOutput core = Walled(null, walls);

    List<Element> prints =
    [
      .. CoreFixtures
        .Walk(core.Shape.Elements)
        .Where(e => e.Name!.StartsWith("Print"))
        .OrderBy(e => e.From![2]),
    ];
    Assert.Equal(2, prints.Count);
    Assert.Equal([2.0, 2, 1], prints[0].From);
    Assert.Equal([10.0, 5, 2], prints[0].To);
    Assert.Equal([8.0, 2, 2], prints[1].From);
    Assert.Equal([14.0, 5, 3], prints[1].To);
  }
}
