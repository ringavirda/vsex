using System;
using System.Collections.Generic;
using ExpandedLib.Industry.Molten;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// The block entities of smex as servers running its published versions saved them, loaded and saved
/// again: the contents, metal, water, wear and progress of each are what was recorded.
/// </summary>
public class SmexRecordedSaveTests {
  private static readonly IReadOnlyDictionary<string, RecordedCell> Recorded =
    RecordedCells.Of("smex");

  private static readonly Lazy<RecordedCells> Loaded = new(() => {
    var cells = new RecordedCells();
    cells.World.RegisterNetwork("molten", sys => new MoltenNetwork(sys));
    return cells;
  });

  public static TheoryData<string> Cells => [.. Recorded.Keys];

  [Theory]
  [MemberData(nameof(Cells))]
  public void A_recorded_cell_holds_what_it_held(string from) =>
    Loaded.Value.Hold(Recorded[from]);
}
