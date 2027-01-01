using System.Collections.Generic;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What of iiex shows in the hand: nothing that hides the view, and a casting as its machined form
/// does.</summary>
[Collection(SharedIiex.Name)]
public class HandLawTests(SharedIiex shared) {
  private static HandLaws? _read;

  private static readonly Dictionary<string, string> None = [];

  private static readonly Dictionary<string, string> Blocks = new() {
    ["iiex:molten-shankladle-*"] =
      "the ladle is carried by its shank with the metal in it",
  };

  private static readonly Dictionary<string, string> Kits = new() {
    ["iiex:chain-iron"] = "the links of one chain, a hank in the hand",
  };

  private static readonly Dictionary<string, string> Machined = new() {
    ["iiex:castanvil-rough"] = "the finished anvil is a block, carried as one",
  };

  private static readonly Dictionary<string, string> Families = new() {
    ["iiex:cast-ladle-standard"] = "a machine's standard",
    ["iiex:cast-ladlesupport-standard"] = "a machine's standard",
    ["iiex:cast-shaper-standard"] = "a machine's standard",
    ["iiex:*takeoff-standard"] = "a machine's standard",
    ["iiex:cast-rollingmill-bed"] = "a machine's bed",
    ["iiex:*drillpress-column"] = "a machine's column",
    ["iiex:cast-kilneye-frame"] = "a frame built into brickwork",
    ["iiex:cast-shaper-ways"] = "a machine's ways, hidden once planed",
    ["iiex:castlinegearblank-16"] = "hidden as its drilled blank is",
    ["iiex:castlinegearblank-21"] = "hidden as its drilled blank is",
    ["iiex:linegear-16-main"] = "hidden as its drilled blank is",
    ["iiex:linegear-21-main"] = "hidden as its drilled blank is",
  };

  private HandLaws Laws => _read ??= new HandLaws(shared.World, "iiex");

  // Fails when a machine, furnace part or other block of many cells shows in the hand.
  [Fact]
  public void No_block_of_many_cells_shows() =>
    Holds(Laws.VisibleBlocks(Blocks));

  // Fails when a casting, part or pattern over a limit of HandCover shows.
  [Fact]
  public void No_item_that_hides_the_view_shows() =>
    Holds(Laws.VisibleItems(None));

  // Fails when a casting, pattern or part drawn as several loose pieces shows.
  [Fact]
  public void No_kit_shows() => Holds(Laws.VisibleKits(Kits));

  // Fails when an item under both limits is hidden and no family names it, or HandCover's limits are raised.
  [Fact]
  public void Every_hidden_item_is_big_or_a_machine_frame() =>
    Holds(Laws.NeedlesslyHidden(Families));

  // Fails when a casting is hidden and its machined form shows, or the other way round.
  [Fact]
  public void A_casting_and_its_machined_form_are_shown_alike() =>
    Holds(Laws.UnlikeMachined(Machined));

  private static void Holds(IReadOnlyList<string> breaches) =>
    Assert.True(breaches.Count == 0, string.Join("; ", breaches));
}
