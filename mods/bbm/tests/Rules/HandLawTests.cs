using System.Collections.Generic;
using ExpandedLib.Testing;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>What of the blower shows in the hand: nothing that hides the view, and a casting as its machined form
/// does.</summary>
public class HandLawTests : LoadedTest {
  private static readonly Dictionary<string, string> None = [];

  private static readonly Dictionary<string, string> Families = new() {
    ["bbm:cast-blower-crosssole"] = "a machine's sole",
    ["bbm:cast-blower-deck"] = "a machine's deck",
    ["bbm:cast-blower-framehalf"] = "a machine's frame",
    ["bbm:cast-blower-soleplate"] = "a machine's sole",
  };

  private HandLaws Laws => new(World, "bbm");

  // Fails when the blower block shows in the hand.
  [Fact]
  public void No_block_of_many_cells_shows() => Holds(Laws.VisibleBlocks(None));

  // Fails when a casting, part or pattern over a limit of HandCover shows.
  [Fact]
  public void No_item_that_hides_the_view_shows() =>
    Holds(Laws.VisibleItems(None));

  // Fails when a casting, pattern or part drawn as several loose pieces shows.
  [Fact]
  public void No_kit_shows() => Holds(Laws.VisibleKits(None));

  // Fails when an item under both limits is hidden and no family names it.
  [Fact]
  public void Every_hidden_item_is_big_or_a_machine_frame() =>
    Holds(Laws.NeedlesslyHidden(Families));

  // Fails when a casting is hidden and its machined form shows, or the other way round.
  [Fact]
  public void A_casting_and_its_machined_form_are_shown_alike() =>
    Holds(Laws.UnlikeMachined(None));

  private static void Holds(IReadOnlyList<string> breaches) =>
    Assert.True(breaches.Count == 0, string.Join("; ", breaches));
}
