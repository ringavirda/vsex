using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The four flasks as job machine files.</summary>
public class CastingMachineFileTests {
  // Fails when a flask's machine file is refused (mutant: no sand item in floorflask.json) or a bare word no longer
  // reads as iiex's station.
  [Fact]
  public void The_four_machine_files_give_four_stations_a_bare_word_names() {
    JobRegistry registry = CastingStationSeeds.Load();

    Assert.Equal(4, CastingWork.StationsOf(registry).Count);
    foreach (
      string word in new[]
      {
        "smallflask",
        "floorflask",
        "pitflask",
        "longflask",
      }
    ) {
      Assert.True(
        CastingWork.TryStation(registry, word, out CastingStationKind? read),
        word
      );
      Assert.Equal("iiex:" + word, read.Code);
    }
  }
}
