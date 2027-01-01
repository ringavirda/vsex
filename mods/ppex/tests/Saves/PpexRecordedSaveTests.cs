using System;
using System.Collections.Generic;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>
/// The block entities of ppex as servers running its published versions saved them, loaded and saved
/// again: the contents, metal, water, wear and progress of each are what was recorded.
/// </summary>
public class PpexRecordedSaveTests {
  private static readonly IReadOnlyDictionary<string, RecordedCell> Recorded =
    RecordedCells.Of("ppex");

  private static readonly Lazy<RecordedCells> Loaded = new();

  public static TheoryData<string> Cells => [.. Recorded.Keys];

  [Theory]
  [MemberData(nameof(Cells))]
  public void A_recorded_cell_holds_what_it_held(string from) =>
    Loaded.Value.Hold(Recorded[from]);
}
