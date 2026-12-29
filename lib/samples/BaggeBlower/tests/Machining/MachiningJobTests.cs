using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The sample's machining job files after one game load, read against iiex's machines.</summary>
public class MachiningJobTests : LoadedTest {
  private static readonly string[] Machines =
  [
    "iiex:lathe",
    "iiex:shaper",
    "iiex:drillpress",
    "iiex:boringmachine",
  ];

  private static MachiningWork Work =>
    (MachiningWork)JobRegistry.Shared.Schema(MachiningWork.SchemaId)!;

  private static bool Own(string code) =>
    code.StartsWith("bbm:", StringComparison.Ordinal);

  private static string[] Own(IEnumerable<string> findings) =>
    [.. findings.Where(f => f.Contains("bbm:", StringComparison.Ordinal))];

  private static Job[] Jobs(string machine) =>
    [.. JobRegistry.Shared.JobsOf(machine).Where(j => Own(j.Piece.Code))];

  [Fact]
  public void The_ten_jobs_load_and_resolve() {
    TestWorld world = World;
    MachiningJob[] cuts =
    [
      .. Machines.SelectMany(Work.JobsOf).Where(j => Own(j.Input)),
    ];

    Assert.Equal(10, cuts.Length);
    Assert.Empty(MachiningJobs.Resolve(world.World.Collectibles, cuts));
    Assert.Empty(MachiningChecks.Offered());
    Assert.Empty(Own(MachiningChecks.CuttingsMass(world)));
    string[] wide = Own(MachiningChecks.Envelopes(world));
    Assert.True(wide.Length == 0, string.Join('\n', wide));
  }

  [Fact]
  public void The_boring_job_is_left_out_as_shipped() {
    using var world = new TestWorld();
    world.LoadAsShipped([RepoPaths.Mod("bbm")]);

    Assert.Empty(Jobs("iiex:boringmachine"));
    Assert.Equal(3, Jobs("iiex:lathe").Length);
  }

  [Fact]
  public void Every_piece_is_drawn_in_the_machine_that_takes_it() {
    TestWorld world = World;
    string[] unseated =
    [
      .. Machines.SelectMany(m =>
        Jobs(m)
          .Where(j =>
            Work.KindOf(m)!.Anchors is { Count: > 0 } anchors
            && !(
              anchors.Any(a => a.Name == j.Show.Seat)
              && anchors.Any(a => a.Name == (j.Show.OutputSeat ?? j.Show.Seat))
            )
          )
          .Select(j => $"{m}: {j.Piece.Code}")
      ),
    ];

    Assert.Empty(unseated);
    Assert.Empty(Own(MachiningChecks.Riding(world)));
  }

  // A machine puts the middle of a piece's own cell at the anchor.
  [Theory]
  [InlineData("cast-blower-throw")]
  [InlineData("cast-blower-rod")]
  [InlineData("cast-blower-crosshead")]
  [InlineData("cast-blower-guide")]
  [InlineData("cast-blower-piston")]
  [InlineData("cast-blower-crankwheel")]
  public void A_mounted_piece_is_drawn_about_the_middle_of_its_cell(
    string shape
  ) {
    (float[] min, float[] max) = ShapeExtents.Bounds(
      MachiningChecks.GameShapeFile("bbm:item/" + shape)
    );

    Assert.All(
      new[] { 0, 1, 2 },
      axis => Assert.InRange((min[axis] + max[axis]) / 2, 7.9f, 8.1f)
    );
  }
}
