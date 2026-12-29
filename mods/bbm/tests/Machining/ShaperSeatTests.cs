using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests;
using Vintagestory.API.Common;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The sample's pieces in the shaper's seats, against the cutter at the start of each job's clip.</summary>
public class ShaperSeatTests : LoadedTest {
  // Fails when a piece's seat or clip leaves it beside, under or deep in the cutter's way (mutant: the seat "joints" in
  // plane-blower-rod).
  [Fact]
  public void The_cutter_starts_a_bite_deep_in_every_piece() {
    TestWorld world = World;
    var work = (MachiningWork)
      JobRegistry.Shared.Schema(MachiningWork.SchemaId)!;
    Job[] jobs =
    [
      .. JobRegistry
        .Shared.JobsOf("iiex:shaper")
        .Where(j => j.Piece.Code.StartsWith("bbm:")),
    ];

    Assert.Equal(5, jobs.Length);
    Assert.All(
      jobs,
      job => {
        Item piece = world.World.GetItem(new AssetLocation(job.Piece.Code))!;
        float[] bites = ShaperBite.Depths(
          job,
          work.KindOf("iiex:shaper")!
            .Anchors.Single(a => a.Name == job.Show.Seat),
          MachiningChecks.GameShapeFile(piece.Shape.Base.ToString())
        );
        Assert.True(bites.Length > 0, $"{job.Id}: no metal under the stroke");
        Assert.InRange(bites.Max(), ShaperBite.Least, ShaperBite.Most);
      }
    );
  }
}
