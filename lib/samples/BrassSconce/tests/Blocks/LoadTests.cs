using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace BrassSconce.Tests;

/// <summary>What one load of the game says of the sample's files.</summary>
public class LoadTests {
  // Fails when a file names a block, item, shape or texture that is not there, or a job breaks its schema.
  [Fact]
  public void The_files_load_with_no_complaint() {
    using var world = new TestWorld();
    world.LoadAsGame([
      RepoPaths.Mod("levershear"),
      RepoPaths.Mod("brasssconce"),
    ]);

    Assert.Empty(JobLoader.Load(world.Api).Errors);
    Assert.Empty(CastingPatterns.Validate(world.Api.World.Collectibles));
    Assert.Empty(world.Log.Errors.Where(e => e.Contains("brasssconce")));
    foreach (
      (string machine, string job) in new[]
      {
        ("brasssconce:boxflask", "brasssconce:boxflask/sconce"),
        ("levershear:shear", "brasssconce:shear/sconce"),
      }
    )
      Assert.Single(JobRegistry.Shared.JobsOf(machine), held => held.Id == job);
  }
}
