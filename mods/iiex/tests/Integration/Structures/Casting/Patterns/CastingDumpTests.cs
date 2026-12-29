using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every shipped casting job against the bill.</summary>
[Collection(ItemViewsCollection.Name)]
public class CastingDumpTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  // Fails when a job takes another metal than the one the bill asks for its casting (mutant: a brass job in cast iron).
  [Fact]
  public void Every_job_takes_the_metal_the_bill_shows() {
    using var world = new TestWorld();
    world.LoadAsGame([RepoPaths.Mod("iiex")]);

    var wrong = CastingDump
      .Jobs(world, "iiex")
      .Select(j =>
        (
          j.Job.Id,
          Takes: "iiex:hearthmetal-" + j.Job.Piece.Code,
          Bill: CastingBillSource.MoltenOf(
            world.Api.World,
            j.Spec.Output.Code.ToString()
          )
        )
      )
      .Where(j => j.Takes != j.Bill);

    Assert.Empty(wrong);
  }
}
