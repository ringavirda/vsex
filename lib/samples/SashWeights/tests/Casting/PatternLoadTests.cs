using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace SashWeights.Tests;

/// <summary>
/// The sample's casting content after one game load: its station kind is registered by Industry's
/// loaders and its pattern parses and validates against it.
/// </summary>
public class PatternLoadTests {
  private static readonly string Sample = Path.Combine(
    RepoPaths.Mod("sashweights")
  );

  private static TestWorld Load() {
    var world = new TestWorld();
    world.LoadAsGame([Sample]);
    return world;
  }

  private static CollectibleObject Pattern(TestWorld world) =>
    world.Api.World.Collectibles.First(c =>
      c?.Code?.ToString() == "sashweights:pattern-sashweight"
    )!;

  [Fact]
  public void Boxflask_is_registered_with_its_moulds_and_sand() {
    using TestWorld world = Load();

    Assert.True(
      CastingWork.TryStation(
        "sashweights:boxflask",
        out CastingStationKind? kind
      )
    );
    Assert.Equal([MouldKind.Open], kind!.Moulds);
    Assert.Equal("sashweights:block/boxflask/sand-base", kind.SandBase);
    Assert.Equal("sashweights:block/boxflask/sand-half", kind.SandHalf);
  }

  [Fact]
  public void Pattern_has_one_four_piece_boxflask_spec() {
    using TestWorld world = Load();
    Assert.Empty(JobLoader.Load(world.Api).Errors);

    MoldSpec spec = Assert.Single(CastingWork.SpecsOf(Pattern(world)));
    Assert.Equal("sashweights:boxflask", spec.Station);
    Assert.Equal(4, spec.Pieces);
    Assert.Equal(60, spec.Capacity);
    Assert.Equal("sashweights:sashweight", spec.Output.Code.ToString());
    Assert.Equal(MouldKind.Open, spec.Mould);
  }

  [Fact]
  public void Every_pattern_validates_and_the_load_logs_no_invalid_pattern() {
    using TestWorld world = Load();

    Assert.Empty(CastingPatterns.Validate(world.Api.World.Collectibles));
    Assert.DoesNotContain(
      world.Log.Errors,
      line => line.Contains("invalid mold pattern")
    );
  }

  [Theory]
  [InlineData("pattern-sashweight", "boxflask")]
  [InlineData("pattern-eyeweight", "pitbox")]
  // Fails when the flask's job presses another pattern, or its mould cannot be built.
  public void Each_flask_has_the_one_job_of_its_pattern(
    string pattern,
    string flask
  ) {
    using TestWorld world = Load();
    Assert.Empty(JobLoader.Load(world.Api).Errors);
    JobMachine machine = JobRegistry.Shared.Machine($"sashweights:{flask}")!;

    Job job = Assert.Single(JobRegistry.Shared.JobsOf(machine.Key));
    Assert.Equal($"sashweights:{pattern}", job.Needs.Tool);
    Assert.True(
      CastingWork.TryMold(job, machine, out _, out _, out string? refused),
      refused
    );
  }
}
