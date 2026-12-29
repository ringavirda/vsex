using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Core;
using Xunit;
using static ExpandedLib.Shapes.Generators.Tests.FlushFixtures;

namespace ExpandedLib.Shapes.Generators.Tests;

public class PatternTests {
  private static readonly GenContext Ctx = Fx.Ctx(
    """{ "elements": [] }""",
    """{ "schema": 1 }"""
  );

  private static PatternResult Make(
    double? parting,
    IReadOnlyList<PatternPrint>? prints,
    params Box3[] boxes
  ) =>
    Patterns.Make(
      Ctx,
      "pattern-castthing",
      Leaves(boxes),
      prints ?? [],
      parting,
      "spec"
    );

  private static Box3 Base => Bx("Base", "[0, 2, 0]", "[8, 8, 8]");

  private static Box3 Lug => Bx("Lug", "[8, 3, 0]", "[12, 5, 8]");

  private static IEnumerable<string> Names(GenOutput o) =>
    Walk(o.Shape.Elements).Select(e => e.Name!);

  private static IEnumerable<Element> Walk(IEnumerable<Element> es) =>
    es.SelectMany(e => e.Faces.Count > 0 ? [e] : Walk(e.Children));

  private static CheckResult Draws(GenOutput o, double parting) =>
    new Draw().Run(new CheckInput(o.Shape, Parting: parting));

  private static CheckResult Roles(GenOutput o) =>
    new Role().Run(
      new CheckInput(o.Shape, Record: o.Record, Settings: Fx.Settings)
    );

  [Fact]
  public void Pattern_draws_with_a_loose_piece() {
    Assert.Equal(
      1,
      new Draw()
        .Run(new CheckInput(ItemShape(Leaves(Base, Lug)), Parting: 8))
        .ExitCode
    );

    PatternResult r = Make(8, null, Base, Lug);

    Assert.Equal(0, Draws(r.Pattern, 8).ExitCode);
    Assert.Equal(["Base"], Names(r.Pattern));
    GenOutput loose = Assert.Single(r.Loose);
    Assert.Equal("pattern-castthing-loose1", loose.Name);
    Assert.Equal(["Lug"], Names(loose));
  }

  [Fact]
  public void Touching_loose_leaves_make_one_piece_and_apart_ones_two() {
    PatternResult touching = Make(
      8,
      null,
      Base,
      Bx("LugA", "[8, 3, 0]", "[10, 5, 8]"),
      Bx("LugB", "[10, 3, 0]", "[12, 5, 8]")
    );
    PatternResult apart = Make(
      8,
      null,
      Base,
      Bx("LugA", "[8, 3, 0]", "[10, 5, 8]"),
      Bx("LugB", "[-4, 3, 0]", "[-2, 5, 8]")
    );

    Assert.Equal(["LugA", "LugB"], Names(Assert.Single(touching.Loose)));
    Assert.Equal(
      ["pattern-castthing-loose1", "pattern-castthing-loose2"],
      apart.Loose.Select(o => o.Name)
    );
  }

  [Fact]
  public void Columns_no_single_leaf_frees_are_refused() {
    Assert.Throws<CastGenException>(() =>
      Make(
        8,
        null,
        Base,
        Bx("LugA", "[8, 3, 0]", "[12, 4, 8]"),
        Bx("LugB", "[8, 5, 0]", "[12, 6, 8]")
      )
    );
  }

  [Fact]
  public void Every_face_takes_the_pattern_role() {
    PatternResult r = Make(
      8,
      [new PatternPrint("Print", [2, 8, 2], [6, 10, 6])],
      Base,
      Lug
    );

    Assert.NotEmpty(r.Loose);
    foreach (GenOutput o in r.Loose.Prepend(r.Pattern)) {
      CheckResult role = Roles(o);
      Assert.Equal(0, role.ExitCode);
      Assert.Equal(["pattern"], o.Kinds);
    }
    Assert.All(
      Walk(r.Pattern.Shape.Elements).SelectMany(e => e.Faces),
      f => Assert.Equal("#wood", f.Value.Texture)
    );
    Assert.Contains(
      new KeyValuePair<string, string>(
        "wood",
        Fx.Settings.EditablePath("wood")
      ),
      r.Pattern.Shape.Textures
    );
  }

  [Fact]
  public void A_closed_pattern_is_cut_at_the_parting_into_drag_and_cope() {
    PatternResult r = Make(
      8,
      [new PatternPrint("Print", [2, 14, 2], [6, 16, 6])],
      Bx("Base", "[0, 2, 0]", "[8, 14, 8]")
    );

    Assert.Equal(
      ["Drag", "Cope"],
      r.Pattern.Shape.Elements.Select(e => e.Name)
    );
    Element drag = r.Pattern.Shape.Elements[0],
      cope = r.Pattern.Shape.Elements[1];
    Assert.Equal(["Base"], drag.Children.Select(e => e.Name));
    Assert.Equal(["Base_cope", "Print"], cope.Children.Select(e => e.Name));
    Assert.Equal(8, drag.Children[0].To![1]);
    Assert.Equal(8, cope.Children[0].From![1]);
    Assert.Equal(0, Draws(r.Pattern, 8).ExitCode);
    Assert.Equal(0, Roles(r.Pattern).ExitCode);
  }

  [Fact]
  public void An_open_pattern_is_flat_and_drawn_up() {
    PatternResult r = Make(null, null, Base);

    Assert.Equal(["Base"], r.Pattern.Shape.Elements.Select(e => e.Name));
    Assert.Empty(r.Pattern.Shape.Elements[0].Children);
    Assert.Equal(0, Draws(r.Pattern, 8).ExitCode);
  }

  [Fact]
  public void A_moved_leaf_that_breaks_the_draw_is_replaced_by_its_unmoved_form_before_any_is_taken_off() {
    Box3 arm = Bx("Arm", "[8, 2, 0]", "[10, 8, 4]");
    Box3 sunk = Bx("Arm", "[8, 2, 0]", "[10, 7.875, 4]");

    PatternResult kept = Patterns.Make(
      Ctx,
      "pattern-castthing",
      Leaves(Base, sunk),
      [],
      null,
      "spec",
      null,
      Leaves(arm)
    );
    PatternResult taken = Make(null, null, Base, sunk);

    Assert.Empty(kept.Loose);
    Assert.Contains("Arm", Names(kept.Pattern));
    Assert.Single(taken.Loose);
  }

  [Fact]
  public void A_leaf_turned_about_the_parting_normal_is_cut_at_it() {
    List<Leaf> leaves = Leaves(Bx("Ring", "[0, 2, 0]", "[8, 14, 8]"));
    leaves[0].Element.RotationY = 45;
    leaves[0].Element.RotationOrigin = [4, 8, 4];

    PatternResult r = Patterns.Make(
      Ctx,
      "pattern-castring",
      leaves,
      [],
      8,
      "spec"
    );

    Assert.Contains("Ring_cope", Names(r.Pattern));
  }

  [Fact]
  public void A_leaf_turned_about_another_axis_across_the_parting_is_taken_off_not_cut() {
    List<Leaf> leaves = Leaves(Bx("Ring", "[0, 2, 0]", "[8, 14, 8]"));
    leaves[0].Element.RotationX = 45;
    leaves[0].Element.RotationOrigin = [4, 8, 4];

    PatternResult r = Patterns.Make(
      Ctx,
      "pattern-castring",
      leaves,
      [],
      8,
      "spec"
    );

    Assert.Empty(Names(r.Pattern));
    Assert.Single(r.Loose);
  }

  [Fact]
  public void An_element_over_sixteen_is_cut_into_parts() {
    PatternResult r = Make(null, null, Bx("Bed", "[0, 2, 0]", "[40, 4, 8]"));

    Assert.Equal(["Bed", "Bed_s2", "Bed_s3"], Names(r.Pattern));
    Assert.Equal(0, Draws(r.Pattern, 4).ExitCode);
    Assert.Equal(0, Roles(r.Pattern).ExitCode);
  }

  [Fact]
  public void The_input_hash_is_the_same_in_every_culture() {
    PatternPrint[] prints =
    [
      new PatternPrint("P", [1.5, 4, 1.5], [2.5, 5, 2.5]),
    ];
    CultureInfo was = CultureInfo.CurrentCulture;
    try {
      CultureInfo.CurrentCulture = new CultureInfo("en-US");
      string en = Make(2.5, prints, Base).Pattern.InputHash;
      CultureInfo.CurrentCulture = new CultureInfo("uk-UA");
      string uk = Make(2.5, prints, Base).Pattern.InputHash;
      Assert.Equal(en, uk);
    } finally {
      CultureInfo.CurrentCulture = was;
    }
  }

  [Fact]
  public void A_pattern_is_solid_over_the_cored_feature_between_its_walls() {
    Box3 floor = Bx("Floor", "[0, 4, 0]", "[8, 5, 8]");
    Box3 roof = Bx("Roof", "[0, 11, 0]", "[8, 12, 8]");

    PatternResult hollow = Make(8, null, floor, roof);
    PatternResult filled = Patterns.Make(
      Ctx,
      "pattern-castthing",
      Leaves(floor, roof),
      [],
      8,
      "spec",
      null,
      null,
      Leaves(Bx("Core", "[0, 5, 0]", "[8, 11, 8]"))
    );

    Assert.Equal(2, hollow.Loose.Count);
    Assert.Empty(filled.Loose);
    Assert.Equal(["Floor", "Core", "Roof", "Core_cope"], Names(filled.Pattern));
    Assert.Equal(0, Draws(filled.Pattern, 8).ExitCode);
  }

  [Theory]
  [InlineData(null, 2.0, false)]
  [InlineData(null, null, true)]
  [InlineData(8.0, 2.0, true)]
  public void An_open_pit_pattern_leaves_off_the_cores_top_print(
    double? parting,
    double? head,
    bool kept
  ) {
    PatternResult r = Patterns.Make(
      Ctx,
      "pattern-castthing",
      Leaves(Base),
      [
        new PatternPrint("Under", [2, 0, 2], [6, 2, 6]),
        new PatternPrint("Over", [0, 8, 0], [8, 10, 8]),
      ],
      parting,
      "spec",
      head
    );

    Assert.Contains("Under", Names(r.Pattern));
    Assert.Equal(kept, Names(r.Pattern).Contains("Over"));
  }

  private static int FlushPairs(GenOutput o) =>
    Flushcheck.Pairs(o.Shape, null, []).Found.Count;

  [Fact]
  public void A_pattern_half_has_no_flush_pair() {
    Box3 top = Bx("Top", "[4, 5, 0]", "[12, 8, 8]");

    PatternResult r = Make(8, null, Base, top);

    Assert.Equal(0, FlushPairs(r.Pattern));
    Assert.Equal(0, Draws(r.Pattern, 8).ExitCode);
  }

  [Fact]
  public void A_loose_piece_has_no_flush_pair() {
    Box3 one = Bx("LugA", "[8, 3, 0]", "[12, 5, 4]");
    Box3 two = Bx("LugB", "[8, 3, 2]", "[12, 5, 8]");

    PatternResult r = Make(8, null, Base, one, two);

    GenOutput loose = Assert.Single(r.Loose);
    Assert.Equal(0, FlushPairs(loose));
  }

  [Fact]
  public void A_filled_core_leaf_beside_a_wall_has_no_flush_pair() {
    Box3 wall = Bx("Wall", "[0, 2, 0]", "[8, 8, 3]");

    PatternResult r = Patterns.Make(
      Ctx,
      "pattern-castthing",
      Leaves(wall),
      [],
      8,
      "spec",
      null,
      null,
      Leaves(Bx("Core_fill", "[0, 2, 0]", "[8, 8, 6]"))
    );

    Assert.Equal(0, FlushPairs(r.Pattern));
  }
}
