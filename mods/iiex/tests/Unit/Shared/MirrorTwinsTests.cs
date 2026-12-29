using System;
using System.Collections.Generic;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A mirrored puddling part's findings read against its drawn twin's rows.</summary>
public class MirrorTwinsTests {
  // Fails when the x range is left as it is, or its ends keep their order.
  [Theory]
  [InlineData("bounds -1..2.16 0..3 -2..1.19", "bounds -1.16..2 0..3 -2..1.19")]
  [InlineData("bounds -1..1 0..3.83 -2..1.26", "bounds 0..2 0..3.83 -2..1.26")]
  public void A_mirrored_line_is_its_twins_with_x_reflected(
    string mirrored,
    string drawn
  ) =>
    Assert.Equal(
      $"iiex:furnace-puddlingfirebox-n formed draws 588, {drawn}",
      MirrorTwins.Of(
        $"iiex:furnace-puddlingfireboxmirror-n formed draws 588, {mirrored}"
      )
    );

  // Fails when the cell's x is left as it is, or its y or z is turned round too.
  [Theory]
  [InlineData("(-1, 2, -2)", "(1, 2, -2)")]
  [InlineData("(0, 1, 0)", "(0, 1, 0)")]
  public void A_mirrored_cell_is_its_twins_with_x_negated(
    string mirrored,
    string drawn
  ) =>
    Assert.Equal(
      $"iiex:furnace-puddlinghearth-n offers help in its cell at {drawn}",
      MirrorTwins.Of(
        $"iiex:furnace-puddlinghearthmirror-n offers help in its cell at {mirrored}"
      )
    );

  // Fails when a line of a drawn part, or of another machine's mirror, is changed.
  [Theory]
  [InlineData("iiex:furnace-puddlinghearth-n formed, bounds 0..2 0..3 -2..1")]
  [InlineData("iiex:forming-lathemirror-n formed, bounds 0..2 0..3 -2..1")]
  public void Another_line_stays(string line) =>
    Assert.Equal(line, MirrorTwins.Of(line));

  // Fails when a finding of the mirrored part alone is given the drawn name, whose code is listed.
  [Fact]
  public void A_finding_the_twin_lacks_fails_a_list_that_has_the_twins_code() {
    const string Drawn = "iiex:furnace-puddlinghearth-n has a stray box";
    const string Same = "iiex:furnace-puddlinghearthmirror-n has a stray box";
    const string Own = "iiex:furnace-puddlinghearthmirror-n drops nothing";
    var known = new Dictionary<string, string> {
      ["iiex:furnace-puddlinghearth-n"] = "planted",
    };

    FindingLists.Assert(
      MirrorTwins.Shared([Drawn, Same]),
      new Dictionary<string, string>(),
      known,
      BlockLaws.CodeOf
    );
    var error = Assert.Throws<InvalidOperationException>(() =>
      FindingLists.Assert(
        MirrorTwins.Shared([Drawn, Same, Own]),
        new Dictionary<string, string>(),
        known,
        BlockLaws.CodeOf
      )
    );

    Assert.Contains("1 finding(s) on neither list: " + Own, error.Message);
  }
}
