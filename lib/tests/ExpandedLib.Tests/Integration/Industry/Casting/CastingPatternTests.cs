using System;
using System.Collections.Generic;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>Pattern recognition and load-time validation, and a station declared from C#. Shares the process-wide
/// <see cref="JobRegistry.Shared"/>.</summary>
[Collection("WorldState")]
public class CastingPatternTests : IDisposable {
  private const string CastsNothing =
    "the mold attribute casts nothing, write a casting job, see Extending-Processes (A pattern for a station)";

  public void Dispose() => JobRegistry.Shared.Clear();

  // Fails when IsPattern reads the first code part instead of the jobs.
  [Fact]
  public void A_collectible_of_another_domain_a_job_names_is_a_pattern() {
    JobRegistry registry = CastingTestData.Registry(
      CastingTestData.TestFlaskFile.Replace("testflask", "test:testflask")
    );
    FillingShapes.Declare(
      "test:casting/castpiece",
      """
      { "elements": [ { "name": "Metal", "from": [0, 0, 0], "to": [0, 0, 0], "children": [
        { "name": "Piece1", "from": [0, 0, 0], "to": [1, 1, 1] } ] } ] }
      """
    );
    CastingTestJobs.Press(
      "othermod:castpiece-x",
      JToken.Parse(
        """
        { "units": 100, "output": { "type": "item", "code": "game:ingot-iron" },
          "stations": [{ "size": "test:testflask", "shape": "test:casting/castpiece", "pieces": 1 }] }
        """
      ),
      registry
    );

    Assert.True(
      CastingPatterns.IsPattern(
        CastingTestData.Collectible("othermod:castpiece-x", null)
      )
    );
    Assert.False(
      CastingPatterns.IsPattern(
        CastingTestData.Collectible("iiex:pattern-plain", null)
      )
    );
    FillingShapes.ResetForWorld();
  }

  // Fails when a block passes for a pattern, or the load stops refusing it by name.
  [Fact]
  public void A_block_with_a_mold_attribute_is_refused_by_name() {
    var block = new Block {
      Code = new AssetLocation("a:blockpattern"),
      Attributes = CastingTestData
        .Collectible("a:x", CastingTestData.Mold("testflask"))
        .Attributes,
    };

    Assert.False(CastingPatterns.IsPattern(block));
    Assert.Equal(
      "a:blockpattern: a pattern must be an item, not a block",
      Assert.Single(CastingPatterns.Validate([block]))
    );
  }

  // Fails when the check skips an item a casting job names.
  [Fact]
  public void A_mold_attribute_is_reported_whether_or_not_a_job_names_the_item() {
    CastingTestJobs.Press(
      "a:named",
      CastingTestData.Mold("test:testflask").Token,
      CastingTestData.Registry(
        CastingTestData.TestFlaskFile.Replace("testflask", "test:testflask")
      )
    );
    var named = CastingTestData.Collectible(
      "a:named",
      CastingTestData.Mold("test:testflask")
    );
    var unnamed = CastingTestData.Collectible(
      "a:unnamed",
      CastingTestData.Mold("nowhere")
    );

    Assert.True(CastingPatterns.IsPattern(named));
    Assert.Equal(
      [$"a:named: {CastsNothing}", $"a:unnamed: {CastsNothing}"],
      CastingPatterns.Validate([
        named,
        CastingTestData.Collectible("a:clean", null),
        null,
        unnamed,
      ])
    );
    FillingShapes.ResetForWorld();
  }

  // Fails when a C# contribution is not re-applied by the load that follows a clear.
  [Fact]
  public void A_C_sharp_contributor_adds_a_station_on_every_load() {
    JobRegistry.ResetForWorld();
    JobRegistry.Contributors.Register(_ =>
      CastingTestData.Declare(
        JobRegistry.Shared,
        CastingTestData.TestFlaskFile.Replace("testflask", "csflask")
      )
    );
    var world = new TestWorld();
    var assets = Substitute.For<IAssetManager>();
    assets
      .GetMany(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>())
      .Returns(new List<IAsset>());
    ((ICoreAPI)world.Api).Assets.Returns(assets);

    JobLoader.Load(world.Api);
    Assert.True(CastingWork.TryStation("csflask", out _));

    JobRegistry.Shared.Clear();
    JobLoader.Load(world.Api);
    Assert.True(CastingWork.TryStation("csflask", out _));
    JobRegistry.ResetForWorld();
  }
}
