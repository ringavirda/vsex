using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the pressed-piece pruning of a casting cell's filling shape against the shipped drawings.</summary>
public class CastingFillingPruneTests {
  private static string ShapePath(string name) =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes", "casting", $"{name}.json");

  private static Shape Load(string name) =>
    JsonConvert.DeserializeObject<Shape>(File.ReadAllText(ShapePath(name)))!;

  private static ShapeElement Group(string name, params ShapeElement[] kids) =>
    new() { Name = name, Children = kids };

  private static string[] PathsAt(string name, int pressed) =>
    [
      .. ExShapeElements.AllPaths(
        SandStationLogic.PrunedToPressed(Load(name), pressed)
      ),
    ];

  /// <summary>Every station's parsed <c>mold</c> spec of every pattern type, with the type.</summary>
  private static IEnumerable<(string Type, MoldSpec Spec)> AllMolds() {
    foreach (string type in PatternItemDefinitions.PatternTypes) {
      Assert.True(
        CastingJobSeeds.TryAll(
          type,
          out IReadOnlyList<MoldSpec> specs,
          out string? error
        ),
        $"{type}: {error}"
      );
      foreach (MoldSpec spec in specs)
        yield return (type, spec);
    }
  }

  [Fact]
  // Holds that a casting filling with top-level Piece groups, and the cope filling the cell prunes with it, has exactly
  // Piece1..Piece<n>, n its mold entry's pieces; a filling without Piece groups passes.
  public void A_filling_draws_exactly_the_pieces_its_mold_presses() {
    var wrong = new List<string>();
    var checkedFillings = 0;

    void Check(string shape, string type, MoldSpec spec) {
      string[] drawn =
      [
        .. Load(shape)
          .Elements.Select(e => e.Name!)
          .Where(n => Regex.IsMatch(n, @"^Piece\d+$")),
      ];
      string[] want =
      [
        .. Enumerable.Range(1, spec.Pieces).Select(k => $"Piece{k}"),
      ];

      if (
        drawn.Length > 0
        && !drawn.OrderBy(n => n).SequenceEqual(want.OrderBy(n => n))
      )
        wrong.Add(
          $"{shape} ({type} at {spec.Station}) draws [{string.Join(", ", drawn)}], mold presses {spec.Pieces}"
        );
    }

    foreach ((string type, MoldSpec spec) in AllMolds()) {
      const string prefix = "iiex:casting/";
      if (!spec.Shape.StartsWith(prefix))
        continue;
      checkedFillings++;

      string drag = spec.Shape[prefix.Length..];
      Check(drag, type, spec);

      string cope = CastingCellLogic.CopeFillingShape(spec.Shape)[
        prefix.Length..
      ];
      if (cope != drag && File.Exists(ShapePath(cope)))
        Check(cope, type, spec);
    }

    Assert.True(checkedFillings > 0, "no mold names a casting filling");
    Assert.True(
      wrong.Count == 0,
      "filling and mold disagree on the pieces:\n  "
        + string.Join("\n  ", wrong)
    );
  }

  // The closed moulds of several pieces whose cope is drawn whole at every pressed count.
  private static readonly string[] CopesDrawnWhole =
  [
    "castbellyhelvecamring",
    "castbellyhelvestandard",
    "castflywheellargebearer",
    "castladlestandard",
  ];

  // Each shipped filling a mold entry lays: the drag's or open flask's and the cope's, on the left and the right.
  private static IEnumerable<(
    string Shape,
    string Type,
    MoldSpec Spec,
    bool Cope
  )> ShippedFillings() {
    const string prefix = "iiex:casting/";
    foreach ((string type, MoldSpec spec) in AllMolds()) {
      if (!spec.Shape.StartsWith(prefix))
        continue;
      string drag = spec.Shape[prefix.Length..];
      string cope = CastingCellLogic.CopeFillingShape(spec.Shape)[
        prefix.Length..
      ];
      foreach (FeedSide side in new[] { FeedSide.Left, FeedSide.Right }) {
        string hand = side == FeedSide.Right ? "-right" : "";
        if (File.Exists(ShapePath(drag + hand)))
          yield return (drag + hand, type, spec.ForSide(side), false);
        if (
          spec.Mould == MouldKind.Closed
          && cope != drag
          && File.Exists(ShapePath(cope + hand))
        )
          yield return (cope + hand, type, spec.ForSide(side), true);
      }
    }
  }

  private static bool Draws(ShapeElement e) =>
    Enumerable.Range(0, 3).All(i => e.To![i] > e.From![i])
    || (e.Children ?? []).Any(Draws);

  // Fails when a filling of several pieces has no Piece group for one of them, or a group without a drawn Bedded or
  // without a drawn uncut state beside it.
  [Fact]
  public void Every_filling_of_several_pieces_draws_each_piece_cut_and_uncut() {
    var wrong = new List<string>();
    var whole = new HashSet<string>();
    var pieces = 0;
    foreach (
      (string shape, string type, MoldSpec spec, bool cope) in ShippedFillings()
    ) {
      if (spec.Pieces < 2)
        continue;
      ShapeElement[] elements = Load(shape).Elements;
      if (
        cope
        && CopesDrawnWhole.Contains(type)
        && !elements.Any(e => Regex.IsMatch(e.Name!, @"^Piece\d+$"))
      ) {
        whole.Add(type);
        continue;
      }
      foreach (int k in Enumerable.Range(1, spec.Pieces)) {
        pieces++;
        ShapeElement[] states =
        [
          .. elements
            .Where(e => e.Name == $"Piece{k}")
            .SelectMany(e => e.Children ?? []),
        ];
        if (!states.Any(c => c.Name == "Bedded" && Draws(c)))
          wrong.Add($"{shape} ({type}): Piece{k} draws no Bedded");
        if (!states.Any(c => c.Name != "Bedded" && Draws(c)))
          wrong.Add($"{shape} ({type}): Piece{k} draws no uncut sand");
      }
    }

    Assert.True(pieces > 0, "no filling of several pieces");
    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    Assert.Equal(CopesDrawnWhole, whole.Order());
  }

  // Fails when a filling draws a tap its mold entry pours at under another name or inside a group.
  [Fact]
  public void Every_filling_draws_the_taps_of_its_mold_at_the_top_level() {
    var wrong = new List<string>();
    var taps = 0;
    foreach (
      (string shape, string type, MoldSpec spec, bool cope) in ShippedFillings()
    ) {
      if (cope != (spec.Mould == MouldKind.Closed))
        continue;
      string[] names = [.. Load(shape).Elements.Select(e => e.Name!)];
      int cups = spec.Feeds.Count(f => f.Kind == MoldFeedKind.Tap);
      taps += cups;
      if (
        cups > 0
        && !names.Any(n => n.StartsWith("Tap") && !n.StartsWith("Tap2"))
      )
        wrong.Add($"{shape} ({type}) draws no Tap");
      if (cups > 1 && !names.Any(n => n.StartsWith("Tap2")))
        wrong.Add($"{shape} ({type}) draws no Tap2");
    }

    Assert.True(taps > 0, "no mold entry lists a tap");
    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }

  // Fails when the metal of a full pour reaches the rim of a cut, so the square of its surface shows over a round mouth
  // (mutant: Freeboard 0), or when it falls to the floor of the cut.
  [Fact]
  public void The_metal_of_a_full_pour_of_every_pattern_stands_below_the_rim() {
    var wrong = new List<string>();
    foreach ((string type, MoldSpec spec) in AllMolds()) {
      int pressed = spec.Pieces;
      int amount = (pressed * spec.UnitsPerPiece) + spec.Share;
      int[] fills = SandStationLogic.PieceFills(
        amount,
        spec.UnitsPerPiece,
        SandStationLogic.FillBatches(spec.Fill, spec.Pieces, pressed)
      );
      Cuboidf cavity = spec.Cavity[0];

      float full = MoldFeedRun.PieceLevel(spec, spec.UnitsPerPiece);
      if (full >= cavity.Y2 || full <= cavity.Y1)
        wrong.Add($"{type} at {spec.Station}: a full piece stands at {full}");
      float head = MoldFeedRun.Level(spec, pressed, amount, fills);
      if (head >= MoldFeedRun.Top(spec))
        wrong.Add($"{type} at {spec.Station}: the full head stands at {head}");
      float?[] levels = MoldFeedRun.Levels(spec, pressed, amount, 0);
      for (int i = 0; i < levels.Length; i++)
        if (levels[i] is { } at && at >= spec.Feeds[i].Boxes.Max(b => b.Y2))
          wrong.Add($"{type} at {spec.Station}: feed {i} stands at {at}");
    }

    Assert.True(
      wrong.Count == 0,
      "metal reaches the rim:\n  " + string.Join("\n  ", wrong)
    );
  }

  [Fact]
  public void Pressed_pieces_keep_their_bedded_sand_and_the_rest_stay_level() {
    string[] paths = PathsAt("longflask-filling-castbillets", 3);

    foreach (int k in new[] { 1, 2, 3 }) {
      Assert.Contains($"Piece{k}/Bedded", paths);
      Assert.DoesNotContain($"Piece{k}/Level", paths);
    }
    foreach (int k in Enumerable.Range(4, 5)) {
      Assert.Contains($"Piece{k}/Level", paths);
      Assert.DoesNotContain($"Piece{k}/Bedded", paths);
    }
  }

  [Fact]
  public void A_split_level_keeps_every_child_for_an_unpressed_piece() {
    Shape full = Load("floorflask-filling-castcasingplates");
    string[] drawn =
    [
      .. ExShapeElements
        .AllPaths(full)
        .Where(p => p.StartsWith("Piece2/Level/")),
    ];
    Assert.True(drawn.Length >= 2, "the drawing splits Piece2's Level");

    string[] kept = PathsAt("floorflask-filling-castcasingplates", 1);

    foreach (string child in drawn)
      Assert.Contains(child, kept);
  }

  [Fact]
  public void The_runner_the_drop_and_the_outer_sand_stay_at_every_count() {
    Shape full = Load("longflask-filling-castbillets");
    string[] outside =
    [
      .. full.Elements.Select(e => e.Name!).Where(n => !n.StartsWith("Piece")),
    ];
    Assert.NotEmpty(outside);

    foreach (int pressed in new[] { 0, 1, 8 }) {
      string[] kept = PathsAt("longflask-filling-castbillets", pressed);
      foreach (string name in outside)
        Assert.Contains(name, kept);
    }
  }

  [Fact]
  public void A_filling_of_one_piece_is_drawn_unpruned() {
    Shape one = Load("floorflask-filling-castgrating");

    Assert.Same(one, SandStationLogic.PrunedToPressed(one, 1));
  }

  [Fact]
  public void A_pit_core_goes_with_its_bedded_piece() {
    var shape = new Shape {
      Elements =
      [
        Group(
          "Piece1",
          Group("Bedded", new ShapeElement { Name = "Core1" }),
          Group("Level", new ShapeElement { Name = "Sand1" })
        ),
        Group(
          "Piece2",
          Group("Bedded", new ShapeElement { Name = "Core2" }),
          Group("Level", new ShapeElement { Name = "Sand1" })
        ),
      ],
    };

    string[] paths =
    [
      .. ExShapeElements.AllPaths(SandStationLogic.PrunedToPressed(shape, 1)),
    ];

    Assert.Contains("Piece1/Bedded/Core1", paths);
    Assert.DoesNotContain("Piece2/Bedded/Core2", paths);
    Assert.Contains("Piece2/Level/Sand1", paths);
    Assert.DoesNotContain("Piece1/Level/Sand1", paths);
  }

  [Fact]
  public void The_roller_blanks_press_west_then_east() {
    string[] one = PathsAt("pitflask-filling-rollerblanks", 1);
    Assert.Contains("Piece1/Bedded", one);
    Assert.DoesNotContain("Piece1/Level", one);
    Assert.Contains("Piece2/Level", one);
    Assert.DoesNotContain("Piece2/Bedded", one);

    string[] two = PathsAt("pitflask-filling-rollerblanks", 2);
    Assert.Contains("Piece1/Bedded", two);
    Assert.Contains("Piece2/Bedded", two);
    Assert.DoesNotContain("Piece1/Level", two);
    Assert.DoesNotContain("Piece2/Level", two);
  }

  [Fact]
  public void The_mesh_cache_key_differs_per_pressed_count() {
    Assert.NotEqual(
      SandStationLogic.FillingMeshKey("iiex:casting/x", 1),
      SandStationLogic.FillingMeshKey("iiex:casting/x", 2)
    );
  }

  [Fact]
  // Fails when the flask's shape loses the cope group or either clip, or a clip stops ending on Hold.
  public void The_long_flask_shape_carries_the_cope_and_its_two_clips_ending_on_hold() {
    Shape flask = Load("sandcastinglongflask");

    Assert.Contains(
      CastingCellLogic.CopeGroup,
      flask.Elements.Select(e => e.Name)
    );
    foreach (
      string clip in new[]
      {
        CastingCellLogic.CopeOpenClip,
        CastingCellLogic.CopeClosedClip,
      }
    ) {
      Animation a = Assert.Single(flask.Animations, x => x.Code == clip);
      Assert.Equal(EnumEntityAnimationEndHandling.Hold, a.OnAnimationEnd);
    }
  }
}
