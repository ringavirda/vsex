using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The vice routes' cutting steps hold the hits the route-times rule gives: S is the hand time of
/// a route's removed metal at a man's reciprocating power, or 2.5 s a tooth on a gear's tooth-cutting route, and
/// a step takes its share of S over its tool's stroke, at least one hit. A shaft eye is two steps: a drill step
/// of half its seconds in whole strokes, then a file step of the rest.</summary>
[Collection(SharedIiex.Name)]
public class RouteTimeTests(SharedIiex shared) {
  private const string Machine = "iiex:workbench-vice";

  private const double CastIronKg = 0.7027;
  private const double WroughtIronKg = 0.7622;

  // A cutting step's share of the route's energy; null for a step that keeps its seconds.
  private sealed record Cut(
    double? Share,
    CutMotion Motion = CutMotion.Reciprocating,
    bool Eye = false
  );

  /// <summary>One route. <c>Units</c> is the removed metal of one piece's drawings, 0 with no cutting energy;
  /// <c>Teeth</c> the gear's tooth count when the route cuts them, 0 when its time is the removed metal's hand time;
  /// <c>Pieces</c> the like pieces a kit works in a row.</summary>
  private sealed record Route(
    string Recipe,
    double Units,
    string Metal,
    Cut[] Cuts,
    int Teeth = 0,
    int Pieces = 1
  );

  private const double SecondsPerTooth = 2.5;

  private const double ShaperSecondsPerTooth = 2 * Math.PI / 5;

  private static Cut[] Shares(params double[] shares) =>
    [.. shares.Select(s => new Cut(s))];

  private static Cut Eye(double share) => new(share, Eye: true);

  private static Cut[] Kept(int count) =>
    [.. Enumerable.Repeat(new Cut(null), count)];

  private static readonly Route[] Table =
  [
    new("iiex:bush (at the vice)", 193.9, "wroughtiron", Shares(2, 2)),
    new(
      "iiex:turned rod (at the vice)",
      25.0,
      "wroughtiron",
      Shares(1.0 / 3, 2.0 / 3)
    ),
    new("iiex:pit wheel (on the top)", 0, "castiron", Kept(1)),
    new("iiex:ring shroud (on the top)", 72.9, "castiron", Shares(3, 2)),
    new("iiex:large ring shroud (on the top)", 74.2, "castiron", Shares(3, 2)),
    new("iiex:shuttle (on the top)", 24.4, "castiron", Shares(3, 2)),
    new("iiex:large shuttle (on the top)", 21.1, "castiron", Shares(3, 2)),
    new("iiex:belly helve (on the top)", 95.5, "castiron", Shares(3, 3, 2)),
    new("iiex:belly helve standard (on the top)", 5.0, "castiron", Shares(1)),
    new(
      "iiex:belly helve cam ring (at the vice)",
      19.3,
      "castiron",
      Shares(4.39 / 14.05, 9.66 / 14.05)
    ),
    new("iiex:belly helve prop stand (at the vice)", 0, "castiron", []),
    new("iiex:handwheel (at the vice)", 2.0, "castiron", Shares(3, 2)),
    new("iiex:flywheel boss (at the vice)", 13.1, "castiron", Shares(3, 2)),
    new(
      "iiex:large flywheel boss (on the top)",
      28.8,
      "castiron",
      Shares(3, 2)
    ),
    // The large boss's eye by hand, its 28.8 less the keyway's 8.6, until the boring machine.
    new(
      "iiex:large flywheel boss eye (on the top)",
      20.2,
      "castiron",
      [Eye(20.2)]
    ),
    // Bored less finished: the keyway of each bored piece.
    new(
      "iiex:bored flywheel boss (at the vice)",
      3.9,
      "castiron",
      Shares(3, 2)
    ),
    new(
      "iiex:bored large flywheel boss (on the top)",
      8.6,
      "castiron",
      Shares(3, 2)
    ),
    new("iiex:belly helve anvil (on the top)", 65.0, "castiron", Shares(3, 2)),
    new("iiex:rolling mill standard (on the top)", 0, "castiron", Kept(2)),
    new(
      "iiex:rolling mill pinion stand (on the top)",
      132.4,
      "castiron",
      Shares(3, 2)
    ),
    new(
      "iiex:rolling mill nut plate (at the vice)",
      4.2,
      "wroughtiron",
      Shares(3, 2)
    ),
    new(
      "iiex:rolling mill screw box (at the vice)",
      44.3,
      "wroughtiron",
      Shares(3, 2)
    ),
    new("iiex:rolling mill safety cap (at the vice)", 0, "castiron", []),
    // The gear blanks' machine steps by hand: the pinion's eye 73 and teeth 119, the spur blank 1214 less its
    // drilled 1086 and that less the gear's 810, the bevel blank 860 less its turned 710 and that less the gear's 480.
    new("iiex:drilled pinion blank (at the vice)", 73, "castiron", [Eye(73)]),
    new(
      "iiex:pinion from the drilled blank (at the vice)",
      119,
      "castiron",
      Shares(151.5, 25.5),
      12
    ),
    new(
      "iiex:drilled spur gear blank (at the vice)",
      130,
      "castiron",
      Shares(3, 2)
    ),
    new(
      "iiex:spur gear from the drilled blank (at the vice)",
      276,
      "castiron",
      Shares(316.0 / 442, 126.0 / 442),
      24
    ),
    new("iiex:bored bevel gear blank (at the vice)", 96, "castiron", [Eye(96)]),
    new(
      "iiex:turned bevel gear blank (at the vice)",
      55,
      "castiron",
      Shares(1, 2)
    ),
    new(
      "iiex:bevel gear from the turned blank (at the vice)",
      230,
      "castiron",
      Shares(74.4, 99.2),
      24
    ),
    new(
      "iiex:planed cast anvil (on the top)",
      120.6,
      "castiron",
      Shares(1.5, 2)
    ),
    // The main eye and its keyway take 270 u of the 21 wheel's 3654 blank less 2450 wheel.
    new(
      "iiex:drilled line gear 21 blank (on the top)",
      270,
      "castiron",
      [Eye(270)]
    ),
    new(
      "iiex:drilled line gear 11 blank (on the top)",
      425,
      "castiron",
      [Eye(425)]
    ),
    new(
      "iiex:drilled line gear 16 blank (on the top)",
      507,
      "castiron",
      [Eye(507)]
    ),
    new("iiex:pulley, size 1 (at the vice)", 159, "castiron", [Eye(1)]),
    new("iiex:pulley, size 2 (on the top)", 23, "castiron", [Eye(1)]),
    new("iiex:lathe bed section (on the top)", 100.0, "castiron", Shares(2, 2)),
    new(
      "iiex:lathe brackets (on the top)",
      5.3,
      "castiron",
      Shares(3, 3, 2, 2),
      Pieces: 2
    ),
    // The drive bracket's 3.2 units; the two standards' blank and finished drawings have the same volume.
    new(
      "iiex:lathe headstock (on the top)",
      3.2,
      "castiron",
      [.. Kept(2), new(3), .. Kept(2), new(2)]
    ),
  ];

  // Routes whose steps keep their seconds, each with the reason its removed metal is not measurable.
  private static readonly Dictionary<string, string> Unmeasured = new() {
    ["iiex:cast main shaft (at the vice)"] =
      "the lips and key holes of the cast shaft, drilled and filed square, have no drawing of removed metal",
    ["iiex:take-off standard (on the top)"] =
      "the take-off standard and its casting have no drawing",
    ["iiex:rolling mill standard, scraped (on the top)"] =
      "the scraped standard has no drawing of its own",
    ["iiex:rolling mill chock, scraped (at the vice)"] =
      "the finished drawing adds more than a quarter of what it removes",
    ["iiex:feed screw (at the vice)"] =
      "the finished drawing is larger than the blank",
    ["iiex:lathe cross slide (at the vice)"] =
      "the finished drawing is larger than the blank",
    ["iiex:lathe saddle (on the top)"] =
      "the finished drawing adds more than a quarter of what it removes",
    ["iiex:lathe poppet (on the top)"] =
      "the finished drawing adds more than a quarter of what it removes",
    ["iiex:lathe faceplate (on the top)"] =
      "blank and finished drawings have the same volume",
    ["iiex:bored pulley, size 1 (at the vice)"] =
      "its file hits are set by hand, with no removed metal measured against the keyway",
    ["iiex:bored pulley, size 2 (on the top)"] =
      "its file hits are set by hand, with no removed metal measured against the keyway",
    ["iiex:shaper ways (on the top)"] =
      "blank and finished drawings have the same volume",
    ["iiex:shaper ram (on the top)"] =
      "blank and finished drawings have the same volume",
    ["iiex:shaper saddle (at the vice)"] =
      "the page gives a scraper then a file, with no removed figure",
    ["iiex:shaper toolhead (on the top)"] =
      "the page gives a scraper then a file, with no removed figure",
    ["iiex:line gear 16 from the drilled blank (on the top)"] =
      "its seconds are 2.5 for each of its 24 teeth, set by ruling",
    ["iiex:line gear 11 from the drilled blank (on the top)"] =
      "its seconds are 2.5 for each of its 16 teeth, set by ruling",
    ["iiex:line gear 21 from the drilled blank (on the top)"] =
      "its seconds are 2.5 for each of its 32 teeth, set by ruling",
    ["iiex:drilling machine column (on the top)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:drilling machine table (on the top)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:drilling machine head (on the top)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:drilling machine head fittings (on the top)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:drilling machine sleeve (at the vice)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:drilling machine head cone (on the top)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:drilling machine base cone (on the top)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:drilling machine brackets (on the top)"] =
      "its seconds are set by hand, with no removed metal measured against a drawing",
    ["iiex:riveted pipe cap (at the vice)"] =
      "its seconds are set by hand, with no removed metal measured against the plate",
  };

  private static bool IsCutting(CraftStep step) =>
    step.Tool is { } tool
    && (
      tool.StartsWith("game:chisel", StringComparison.Ordinal)
      || tool.StartsWith("iiex:file", StringComparison.Ordinal)
      || tool.StartsWith("iiex:scraper", StringComparison.Ordinal)
    );

  private static bool IsDrill(CraftStep step) =>
    step.Tool?.StartsWith("iiex:handdrill", StringComparison.Ordinal) == true;

  // S of the route: 2.5 s a tooth on a tooth-cutting route, else the hand time of its energy, each step's energy
  // counted at the reciprocating power.
  private static double HandTime(Route route) {
    if (route.Teeth > 0)
      return route.Teeth * SecondsPerTooth;
    CuttingMaterialRegistry materials = CuttingMaterialRegistry.Shared;
    Assert.True(materials.TryGet(route.Metal, out CuttingMaterial? metal));
    double kg =
      route.Units * (route.Metal == "castiron" ? CastIronKg : WroughtIronKg);
    double total = route.Cuts.Sum(c => c.Share ?? 0d);
    double energy = route.Cuts.Sum(c =>
      kg
      * (c.Share ?? 0d)
      / total
      * metal!.EnergyFor(c.Motion)
      * materials.HandPower(CutMotion.Reciprocating)
      / materials.HandPower(c.Motion)
    );
    return MachineCut.HandSeconds(
      energy,
      materials.HandPower(CutMotion.Reciprocating)
    );
  }

  // Fails when a cutting step of a measured route holds other hits than its share of the route's seconds over
  // its tool's stroke, a hole step is not one hit, or a gauge or assembly step stops holding seconds.
  [Fact]
  public void Hand_routes_hold_the_ruled_hits() {
    _ = shared.World;
    var wrong = new List<string>();
    foreach (Route route in Table) {
      CraftSequence? sequence = CraftSequenceRegistry.Shared.Sequence(
        Machine,
        route.Recipe
      );
      Assert.True(sequence != null, route.Recipe);
      double seconds = route.Units > 0 ? HandTime(route) : 0d;
      double total = route.Cuts.Sum(c => c.Share ?? 0d) / route.Pieces;
      int cut = 0;
      int fileAfterEye = 0;
      foreach (CraftStep step in sequence!.Steps) {
        int expected;
        if (fileAfterEye > 0) {
          if (!IsCutting(step))
            wrong.Add(
              $"{route.Recipe}: a drilled eye is not followed by a file step"
            );
          expected = fileAfterEye;
          fileAfterEye = 0;
        } else if (IsDrill(step)) {
          expected = 1;
          if (cut < route.Cuts.Length && route.Cuts[cut].Eye) {
            double eyeSeconds =
              route.Cuts[cut++].Share!.Value / total * seconds;
            float drillStroke = CraftSequenceRegistry
              .Shared.ToolDefault(step.Tool)!
              .Stroke;
            expected = Math.Max(
              1,
              (int)Math.Floor(eyeSeconds / 2 / drillStroke + 0.5)
            );
            float fileStroke = CraftSequenceRegistry
              .Shared.ToolDefault("iiex:file-*")!
              .Stroke;
            fileAfterEye = Math.Max(
              1,
              (int)
                Math.Floor(
                  (eyeSeconds - expected * drillStroke) / fileStroke + 0.5
                )
            );
          }
        } else if (IsCutting(step)) {
          Cut c = route.Cuts[cut++];
          if (c.Share is not { } share)
            expected = 0;
          else {
            float stroke = CraftSequenceRegistry
              .Shared.ToolDefault(step.Tool)!
              .Stroke;
            expected = Math.Max(
              1,
              (int)Math.Floor(share / total * seconds / stroke + 0.5)
            );
          }
        } else
          expected = 0;
        if (step.Hits != expected)
          wrong.Add(
            $"{route.Recipe} step {Array.IndexOf(sequence.Steps, step) + 1} ({step.Tool}): {step.Hits} hits, the rule {expected}"
          );
        if (expected == 0 && step.Seconds <= 0f)
          wrong.Add($"{route.Recipe}: a kept step holds no seconds");
      }
      Assert.Equal(route.Cuts.Length, cut);
    }
    Assert.Empty(wrong);
  }

  // Fails when a gear's vice route takes no longer than the shaper cutting its teeth at the rated 5 rad/s (2 pi / 5 s
  // a tooth), or when no gear is compared.
  [Fact]
  public void A_gears_vice_route_takes_longer_than_the_shaper_at_its_rated_speed() {
    _ = shared.World;
    CraftSequenceRegistry sequences = CraftSequenceRegistry.Shared;
    int compared = 0;
    foreach (Route route in Table.Where(r => r.Teeth > 0)) {
      string input = JobRegistry.Shared.Find(route.Recipe)!.Inputs[0].Code;
      if (
        TestCuts.Shipped.All.SingleOrDefault(j =>
          j.Step == "slot" && j.Input == input
        )
        is not { } job
      )
        continue;
      double vice = sequences
        .Sequence(Machine, route.Recipe)!
        .Steps.Where(IsCutting)
        .Sum(s => s.Hits * sequences.ToolDefault(s.Tool)!.Stroke);
      double shaper = route.Teeth * ShaperSecondsPerTooth;

      Assert.True(
        vice > shaper,
        $"{route.Recipe}: {vice:0.#} s at the vice, {shaper:0.#} s at the shaper ({job.Input})"
      );
      compared++;
    }
    Assert.True(compared >= 2, $"{compared} gears compared");
  }

  // Fails when a job of the vice is in neither the table nor the unmeasured list, or a name is
  // listed that no job has.
  [Fact]
  public void Every_vice_route_is_timed_or_named_unmeasured() {
    _ = shared.World;
    string[] named =
    [
      .. JobRegistry
        .Shared.Jobs.Where(j => j.Machine == Machine)
        .Select(j => j.Aliases.FirstOrDefault() ?? j.Id),
    ];
    string[] known = [.. Table.Select(r => r.Recipe), .. Unmeasured.Keys];

    Assert.Empty(named.Except(known));
    Assert.Empty(known.Except(named));
    Assert.Equal(known.Length, known.Distinct().Count());
    Assert.All(Unmeasured.Values, reason => Assert.NotEmpty(reason));
  }
}
