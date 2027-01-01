using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Setups;

/// <summary>Records each cell it is told has changed.</summary>
internal sealed class SetupEarBlock : Block {
  public List<BlockPos> Heard { get; } = [];

  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) => Heard.Add(neibpos.Copy());
}

/// <summary>The <c>fill</c> step's <c>update</c> key in the harness.</summary>
[Collection("Setups")]
public class SetupFillTests : IDisposable {
  public void Dispose() => SetupPlacers.Clear();

  private const string Slab = "setupfixture:slab";

  private static readonly string Fixture = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Data",
    "Setups",
    "SetupFixture"
  );

  private static SetupFile Inline(string steps) =>
    SetupFile.Parse(
      "{\"setup\": \"t\", \"description\": \"d\", \"mods\": [\"setupfixture\"], "
        + "\"plot\": [2, 4, 2], \"steps\": "
        + steps
        + ", \"seconds\": 10, \"record\": {}}",
      "t.json"
    );

  private static List<BlockPos> Heard(string keys) {
    var ear = new SetupEarBlock {
      BlockId = 900,
      Code = new AssetLocation("setupfixture:ear"),
    };
    using SetupScene scene = SetupScene.Build(
      Inline(
        "[{\"place\": {\"code\": \"setupfixture:ear\", \"at\": [0, 0, 0]}}, "
          + $"{{\"fill\": {{\"code\": \"{Slab}\", \"from\": [1, 0, 0], \"to\": [1, 0, 0]{keys}}}}}]"
      ),
      [Fixture],
      world => world.Register(ear)
    );
    return ear.Heard;
  }

  // Fails when the harness does not tell the neighbours of a fill with update.
  [Fact]
  public void A_fill_with_update_tells_the_neighbours_of_what_it_set() {
    Assert.Equal([new BlockPos(1, 0, 0)], Heard(", \"update\": true"));
  }

  // Fails when the harness tells a neighbour of a fill that does not ask for it.
  [Theory]
  [InlineData("")]
  [InlineData(", \"update\": false")]
  public void A_fill_without_update_tells_no_neighbour(string keys) {
    Assert.Empty(Heard(keys));
  }

  // Fails when update takes anything but true or false.
  [Fact]
  public void An_update_that_is_no_boolean_is_refused() {
    InvalidOperationException refused =
      Assert.Throws<InvalidOperationException>(() =>
        Inline(
          $"[{{\"fill\": {{\"code\": \"{Slab}\", \"from\": [0, 0, 0], \"to\": [0, 0, 0], \"update\": 1}}}}]"
        )
      );

    Assert.Contains("update", refused.Message);
  }
}
