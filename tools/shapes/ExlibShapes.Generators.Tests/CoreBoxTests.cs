using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Core;
using Newtonsoft.Json.Linq;
using Xunit;
using static ExpandedLib.Shapes.Generators.Tests.FlushFixtures;

namespace ExpandedLib.Shapes.Generators.Tests;

public class CoreBoxTests {
  private static GenOutput Box(GenOutput core) =>
    CoreBoxes.Make(
      CoreFixtures.Ctx,
      "corebox-castthing",
      "drysandcore-castthing",
      core,
      "spec"
    );

  private static CheckResult Fit(GenOutput box, GenOutput core) =>
    new Corefit().Run(
      new CheckInput(
        box.Shape,
        Record: box.Record,
        Settings: Fx.Settings,
        Cores: [core.Shape]
      )
    );

  private static GenOutput Core(string to, JToken? print = null) =>
    CoreFixtures.Core(print, Bx("Slot", "[2, 0, 0]", to));

  [Fact]
  public void CoreBox_walls_are_one() {
    GenOutput core = Core("[10, 2, 3]");
    GenOutput box = Box(core);

    CheckResult r = Fit(box, core);

    Assert.Equal([], r.Lines.Where(l => !l.StartsWith("corefit:")));
    Assert.Equal(0, r.ExitCode);
    Assert.Equal(2 + 2 + 1 + 20, r.Enumerated);
    Assert.Equal(["Tray1", "Tray2"], box.Shape.Elements.Select(e => e.Name!));
  }

  [Fact]
  public void CoreBox_pocket_equals_the_core_on_a_long_core() {
    GenOutput core = Core("[44, 4, 9]");
    GenOutput box = Box(core);

    Assert.Equal(0, Fit(box, core).ExitCode);
  }

  [Fact]
  public void CoreBox_pieces_stay_within_16() {
    GenOutput core = Core("[44, 4, 9]");
    GenOutput box = Box(core);

    List<Element> leaves = [.. CoreFixtures.Walk(box.Shape.Elements)];

    Assert.All(
      leaves,
      e =>
        Assert.All(
          Enumerable.Range(0, 3),
          a => Assert.True(e.To![a] - e.From![a] <= 16 + 1e-9)
        )
    );
    Assert.Contains(leaves, e => e.Name!.Contains("_s2"));
  }

  [Fact]
  public void CoreBox_boards_run_along_the_long_side() {
    GenOutput core = Core("[10, 2, 3]");

    CheckResult r = Fit(Box(core), core);

    Assert.DoesNotContain(r.Lines, l => l.StartsWith("grain"));
    Assert.Equal(0, r.ExitCode);
  }

  [Fact]
  public void CoreBox_boards_turn_when_the_pocket_is_square() {
    GenOutput core = CoreFixtures.Core(
      JObject.Parse("""{ "length": 1, "run": "y" }"""),
      Bx("Slot", "[0, 0, 0]", "[4, 2, 2]")
    );
    GenOutput box = Box(core);

    CheckResult r = Fit(box, core);

    Assert.Equal(0, r.ExitCode);
    Element floor = CoreFixtures
      .Walk(box.Shape.Elements)
      .First(e => e.Name == "Tray1Floor");
    Assert.Equal(90, floor.Faces.First(f => f.Key == "up").Value.Rotation);
  }

  [Fact]
  public void CoreBox_is_wood_and_carries_its_slot() {
    GenOutput core = Core("[10, 2, 3]");
    GenOutput box = Box(core);

    CheckResult roles = new Role().Run(
      new CheckInput(box.Shape, Record: box.Record, Settings: Fx.Settings)
    );

    Assert.Equal(0, roles.ExitCode);
    Assert.Equal(
      "drysandcore-castthing",
      (string?)box.Record.Carried["corebox"]!["core"]
    );
    Assert.Equal(
      ["Tray1", "Tray2"],
      box.Record.Carried["corebox"]!["trays"]!.Select(t => (string?)t)
    );
  }

  private static GenOutput Ribbed() =>
    CoreFixtures.Core(
      null,
      Bx("Base", "[0, 0, 0]", "[16, 2, 6]"),
      Bx("Rib", "[4, 2, 0]", "[8, 4, 6]"),
      Bx("Step", "[10, 2, 0]", "[12, 3, 6]")
    );

  private static Element Part(GenOutput box, string name) =>
    CoreFixtures.Walk(box.Shape.Elements).Single(e => e.Name == name);

  [Fact]
  public void CoreBox_a_straight_core_has_no_fills_and_the_five_leaves_a_tray() {
    GenOutput core = Core("[10, 2, 3]");
    GenOutput box = Box(core);

    List<Element> leaves = [.. CoreFixtures.Walk(box.Shape.Elements)];

    Assert.Equal(10, leaves.Count);
    Assert.DoesNotContain(leaves, e => e.Name!.Contains("Fill"));
  }

  [Fact]
  public void CoreBox_fills_the_high_tray_where_the_core_does_not_reach_and_closes_like_a_book() {
    GenOutput core = Ribbed();
    GenOutput box = Box(core);

    Assert.Equal(0, Fit(box, core).ExitCode);
    List<string> names =
    [
      .. CoreFixtures
        .Walk(box.Shape.Elements)
        .Select(e => e.Name!)
        .Where(n => n.Contains("Fill")),
    ];
    Assert.Equal(
      ["Tray2Fill1", "Tray2Fill2", "Tray2Fill3", "Tray2Fill4"],
      names.Order()
    );
    Element first = Part(box, "Tray2Fill1");
    Assert.Equal([39.0, 1, 1], first.From);
    Assert.Equal([43.0, 3, 7], first.To);
    Element step = Part(box, "Tray2Fill3");
    Assert.Equal([31.0, 1, 1], step.From);
    Assert.Equal([33.0, 2, 7], step.To);
    Assert.Equal("corebox", box.Record.Elements["Tray2Fill1"].Role);
  }

  [Theory]
  [InlineData("[0, 0, 0]", "[8, 1, 6]", "[8, 0, 0]", "[16, 4, 6]")]
  [InlineData("[0, 3, 0]", "[8, 4, 6]", "[8, 0, 0]", "[16, 4, 6]")]
  public void CoreBox_a_stretch_that_does_not_reach_the_parting_plane_is_refused(
    string from,
    string to,
    string tallFrom,
    string tallTo
  ) {
    GenOutput core = CoreFixtures.Core(
      null,
      Bx("Stub", from, to),
      Bx("Tall", tallFrom, tallTo)
    );

    CastGenException e = Assert.Throws<CastGenException>(() => Box(core));

    Assert.Contains("drysandcore-castthing", e.Message);
  }

  [Fact]
  public void CoreBox_a_stretch_with_a_gap_in_its_depth_is_refused() {
    GenOutput core = CoreFixtures.Core(
      null,
      Bx("Low", "[0, 0, 0]", "[8, 1, 6]"),
      Bx("High", "[0, 3, 0]", "[8, 4, 6]"),
      Bx("Tall", "[8, 0, 0]", "[16, 4, 6]")
    );

    Assert.Throws<CastGenException>(() => Box(core));
  }

  private static Box3[] Cage =>
    [
      Bx("EndW", "[-1, 0, 1]", "[0, 10, 4]"),
      Bx("EndE", "[16, 0, 1]", "[17, 10, 4]"),
      Bx("Floor", "[0, -1, 1]", "[16, 0, 4]"),
      Bx("Roof", "[0, 10, 1]", "[16, 11, 4]"),
    ];

  private static GenOutput CoreIn(params Box3[] feature) =>
    Cores.Make(
      CoreFixtures.Ctx,
      "drysandcore-castthing",
      "cast-thing",
      CoreFixtures.Handoff(null, feature),
      "spec",
      Leaves(Cage)
    );

  [Fact]
  public void CoreBox_rams_a_core_printed_through_a_window_in_each_wall() {
    GenOutput core = CoreIn(
      Bx("Body", "[0, 0, 1]", "[16, 10, 4]"),
      Bx("WinS", "[6, 4, 0]", "[10, 6, 1]"),
      Bx("WinN", "[6, 4, 4]", "[10, 6, 5]")
    );

    GenOutput box = Box(core);

    Assert.Equal(
      [],
      Fit(box, core).Lines.Where(l => !l.StartsWith("corefit:"))
    );
    Assert.Equal(0, Fit(box, core).ExitCode);
  }

  [Fact]
  public void CoreBox_a_window_cut_off_from_the_body_is_refused() {
    GenOutput core = CoreIn(
      Bx("Body", "[0, 0, 1]", "[16, 10, 4]"),
      Bx("WinS", "[6, 4, 0.5]", "[10, 6, 0.75]"),
      Bx("WinN", "[6, 4, 4.25]", "[10, 6, 4.5]")
    );

    CastGenException e = Assert.Throws<CastGenException>(() => Box(core));

    Assert.Contains("cannot be rammed", e.Message);
    Assert.Contains("x 6 to 10", e.Message);
  }

  [Fact]
  public void CoreBox_gate_reads_a_turned_core_leaf_by_its_world_bounds() {
    string text =
      "{ \"elements\": [ "
      + Fx.Cube("Body", "[0, 0, 0]", "[24, 6, 3]")
      + ", "
      + Fx.Cube(
        "Slope",
        "[8, 1, 0]",
        "[16, 3, 3]",
        "\"rotationOrigin\": [12, 2, 1.5], \"rotationZ\": 20,"
      )
      + " ] }";
    GenOutput core = Cores.Make(
      CoreFixtures.Ctx,
      "drysandcore-castthing",
      "cast-thing",
      new CoreHandoff(
        "slot",
        [
          .. Select
            .Groups(Reader.Read(text), ["Body", "Slope"])
            .Select(l => l with { Stage = "cast", Role = "cast" }),
        ],
        null
      ),
      "spec"
    );

    CheckResult r = Fit(Box(core), core);

    Assert.Equal([], r.Lines.Where(l => !l.StartsWith("corefit:")));
    Assert.Equal(0, r.ExitCode);
  }

  [Fact]
  public void CoreBox_gate_takes_a_fill_edge_within_its_tolerance() {
    GenOutput core = Ribbed();
    GenOutput box = Box(core);
    Part(box, "Tray2Fill3").To![0] -= 0.0004;

    Assert.Equal(0, Fit(box, core).ExitCode);
  }

  [Fact]
  public void CoreBox_gate_names_a_fill_that_is_missing() {
    GenOutput core = Ribbed();
    GenOutput box = Box(core);
    box.Shape.Elements[1].Children.RemoveAll(e => e.Name == "Tray2Fill1");

    CheckResult r = Fit(box, core);

    Assert.Equal(1, r.ExitCode);
    Assert.Contains(
      r.Lines,
      l =>
        l.StartsWith(
          "pocket: Tray2 is 2 deep over x 0 to 4",
          StringComparison.Ordinal
        )
    );
  }

  [Fact]
  public void CoreBox_gate_names_a_fill_that_is_too_tall() {
    GenOutput core = Ribbed();
    GenOutput box = Box(core);
    Part(box, "Tray2Fill3").To![1] += 0.5;

    CheckResult r = Fit(box, core);

    Assert.Equal(1, r.ExitCode);
    Assert.Contains(
      r.Lines,
      l =>
        l.StartsWith(
          "pocket: Tray2 is 0.5 deep over x 10 to 12",
          StringComparison.Ordinal
        )
    );
  }
}
