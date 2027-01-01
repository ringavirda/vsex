using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The handbook list: every route of a collectible with each detail on a line of its own.</summary>
public sealed class ProcessTextListTests {
  private static readonly Dictionary<string, string> Names = new() {
    ["t:blank"] = "Blank",
    ["t:plate"] = "Plate",
    ["t:bar"] = "Bar",
    ["t:rod"] = "Rod",
    ["t:file"] = "File",
  };

  private static ProcessText Built(params ProcessEdge[] edges) {
    var text = new ProcessText();
    text.Register(new FakeTextSource("a", edges));
    using var world = new TestWorld();
    text.Build(world.World);
    return text;
  }

  private static ProcessEdge With(
    string input,
    string output,
    string? station = null,
    bool hand = false,
    params ProcessDetail[] details
  ) =>
    new(
      input,
      1,
      output,
      1,
      "fake",
      "exlib:processtext-craft",
      station,
      hand,
      details
    );

  // Fails when the list drops the details, or keeps their separator.
  [Fact]
  public void Lists_every_detail() {
    ProcessText text = Built(
      With(
        "t:blank",
        "t:plate",
        null,
        false,
        new ProcessDetail("exlib:processtext-steps", "3"),
        new ProcessDetail("exlib:processtext-with", "item:t:file")
      )
    );

    ProcessListEntry entry = Assert.Single(
      text.CreatedBy("t:plate", ProcessTextWords.Of(Names))
    );

    Assert.Equal("1x blank, worked", entry.Head);
    Assert.Equal(["in 3 steps", "with 1x file"], entry.Details);
  }

  // Fails when a folded hand route's details are left out, or come before the machine's.
  [Fact]
  public void A_hand_route_adds_its_details_after_the_machines() {
    ProcessText text = Built(
      With(
        "t:blank",
        "t:plate",
        "exlib:processtext-machine-lathe",
        false,
        new ProcessDetail("exlib:processtext-steps", "2")
      ),
      With(
        "t:blank",
        "t:plate",
        "exlib:processtext-machine-workbench",
        true,
        new ProcessDetail("exlib:processtext-steps", "5")
      )
    );

    ProcessListEntry entry = Assert.Single(
      text.CreatedBy("t:plate", ProcessTextWords.Of(Names))
    );

    Assert.Equal(["in 2 steps", "in 5 steps"], entry.Details);
    Assert.Equal(
      "1x blank, worked at the lathe or worked at the workbench",
      entry.Head
    );
  }

  // Fails when the list stops at the two routes a summary line names.
  [Fact]
  public void Every_route_is_listed() {
    ProcessText text = Built(
      With("t:blank", "t:plate"),
      With("t:blank", "t:bar"),
      With("t:blank", "t:rod")
    );

    IReadOnlyList<ProcessListEntry> entries = text.IngredientFor(
      "t:blank",
      ProcessTextWords.Of(Names)
    );

    Assert.Equal(
      ["worked, into 1x plate", "worked, into 1x bar", "worked, into 1x rod"],
      entries.Select(e => e.Head)
    );
  }

  // Fails when an entry names the collectible the list is of for its icon instead of the other end of the route.
  [Fact]
  public void An_entry_names_the_other_end_of_the_route() {
    ProcessText text = Built(With("t:blank", "t:plate"));
    ProcessWords words = ProcessTextWords.Of(Names);

    Assert.Equal(["t:blank"], text.CreatedBy("t:plate", words).Single().Codes);
    Assert.Equal(
      ["t:plate"],
      text.IngredientFor("t:blank", words).Single().Codes
    );
  }

  private static readonly Dictionary<string, string> Wheels = new() {
    ["t:brick-red"] = "Brick",
    ["t:brick-tan"] = "Brick",
    ["t:wheel-red"] = "Wheel",
    ["t:wheel-tan"] = "Wheel",
    ["t:wheelmirror-red"] = "Wheel",
    ["t:wheelmirror-tan"] = "Wheel",
    ["t:wheel-gray"] = "Wheel",
    ["t:wheel-black"] = "Wheel",
  };

  private static ProcessEdge Laid(
    string brick,
    string wheel,
    int made = 1,
    params ProcessDetail[] details
  ) =>
    new(
      "t:brick-" + brick,
      1,
      "t:" + wheel,
      made,
      "fake",
      "exlib:processtext-craft",
      null,
      false,
      details
    );

  // Fails when rows that print alike stay apart, when rows are joined by their head alone, or when the joined row
  // keeps the icons of its first route only.
  [Fact]
  public void Rows_that_print_alike_are_one_row() {
    ProcessText text = Built(
      Laid("red", "wheel-red"),
      Laid("red", "wheel-tan"),
      Laid("red", "wheelmirror-red"),
      Laid("red", "wheelmirror-tan"),
      Laid("red", "wheel-gray", 2),
      Laid(
        "red",
        "wheel-black",
        1,
        new ProcessDetail("exlib:processtext-steps", "3")
      )
    );

    IReadOnlyList<ProcessListEntry> rows = text.IngredientFor(
      "t:brick-red",
      ProcessTextWords.Of(Wheels)
    );

    Assert.Equal(3, rows.Count);
    Assert.Equal(
      ["t:wheel-red", "t:wheel-tan", "t:wheelmirror-red", "t:wheelmirror-tan"],
      rows[0].Codes
    );
    Assert.Empty(rows[0].Details);
    Assert.NotEqual(rows[0].Head, rows[1].Head);
    Assert.Equal(rows[0].Head, rows[2].Head);
    Assert.Single(rows[2].Details);
  }

  // Fails when the Used for line names a route once for every edge that prints it.
  [Fact]
  public void A_line_names_a_route_once() {
    ProcessWords words = ProcessTextWords.Of(Wheels);

    Assert.Equal(
      Built(Laid("red", "wheel-red")).UsedFor("t:brick-red", words),
      Built(Laid("red", "wheel-red"), Laid("red", "wheelmirror-red"))
        .UsedFor("t:brick-red", words)
    );
  }
}
