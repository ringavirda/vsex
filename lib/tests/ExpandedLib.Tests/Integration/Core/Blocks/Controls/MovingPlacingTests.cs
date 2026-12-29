using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The collision of moving parts against construction stages, on a three-cell megablock whose "hub"
/// stands in the principal cell, "arm" in cell 1 and "boom", of stage "reach", in cell 2.</summary>
public class MovingPlacingTests : System.IDisposable {
  private static readonly BlockPos At = new(10, 5, 10);

  private const string Layout = """
    {
      "schema": 1,
      "moving": {
        "hub": { "element": "Hub", "source": "clip",
          "boxes": { "collision": [[4, 8, 4, 12, 12, 12]] } },
        "arm": { "element": "Arm", "source": "clip",
          "boxes": { "collision": [[20, 8, 4, 28, 12, 12]] } },
        "boom": { "element": "Boom", "source": "clip", "stage": "reach",
          "boxes": { "collision": [[36, 8, 4, 44, 12, 12]] } }
      },
      "stages": [
        { "name": "placed", "elements": ["Hub", "Arm"] },
        { "name": "reach", "elements": ["Boom"] }
      ],
      "cells": [
        { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 4, 16] }] },
        { "at": [1, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 4, 16] }] },
        { "at": [2, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 4, 16] }] }
      ]
    }
    """;

  private const string ShapeJson = """
    {
      "elements": [
        { "name": "Hub", "from": [4, 8, 4], "to": [12, 12, 12] },
        { "name": "Arm", "from": [20, 8, 4], "to": [28, 12, 12] },
        { "name": "Boom", "from": [36, 8, 4], "to": [44, 12, 12] }
      ]
    }
    """;

  private readonly TestWorld _world = new();
  private readonly Host _block = new();

  public MovingPlacingTests() {
    const string Name = "movingplacing";
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      at.ToString() == $"{Name}:layouts/{Name}.json"
        ? Layout
        : repository?.Invoke(at);
    TestBlocks.Configure(_block, Name + ":press", 6103, ("side", "n"));
    _block.Attributes = new JsonObject(
      new JObject { ["layout"] = $"{Name}:{Name}" }
    );
    _block.Shape = new CompositeShape {
      Base = new AssetLocation($"{Name}:block/{Name}"),
    };
    _block.BlockEntityBehaviors =
    [
      new BlockEntityBehaviorType
      {
        Name = "ExRightClickConstructable",
        properties = JsonObject.FromJson(
          """{"stages":[{"name":"placed"},{"name":"reach"}]}"""
        ),
      },
    ];
    var file = new AssetLocation($"{Name}:shapes/block/{Name}.json");
    _world
      .Api.Assets.TryGet(file, Arg.Any<bool>())
      .Returns(new Asset(Encoding.UTF8.GetBytes(ShapeJson), file, null));
    BlockLayouts.Check(_world.Api);
  }

  public void Dispose() => _world.Dispose();

  // Each box as the x of its two sides in voxels of its cell, with its top.
  private static (int, int, int)[] Spans(IEnumerable<Cuboidf> boxes) =>
    [
      .. boxes
        .Select(b => ((int)(b.X1 * 16), (int)(b.X2 * 16), (int)(b.Y2 * 16)))
        .OrderBy(s => s),
    ];

  private (int, int, int)[] Placing(int x, bool built) =>
    Spans(
      ControlBoxes.PlacingCollision(_block, At, At.AddCopy(x, 0, 0), built)!
    );

  private static readonly (int, int, int) Slab = (0, 16, 4);
  private static readonly (int, int, int) Part = (4, 12, 12);

  // Fails when placing leaves the moving parts out of the collision (mutant: no MovingIn in
  // PlacingCollision).
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void An_unstaged_part_counts_from_the_placement(int x) =>
    Assert.Equal([Slab, Part], Placing(x, false));

  // Fails when a part is counted before its stage (mutant: MovingBoxes.At does not skip by StageOf).
  [Fact]
  public void A_staged_part_counts_only_once_its_stage_is_built() {
    Assert.Equal([Slab], Placing(2, false));
    Assert.Equal([Slab, Part], Placing(2, true));
  }

  // Fails when a stage's moving parts do not arrive with it (mutant: no MovingIn in ArrivingCollision).
  [Fact]
  public void A_stage_brings_only_its_own_moving_part() {
    (BlockPos cell, Cuboidf[] boxes) = Assert.Single(
      ControlBoxes.ArrivingCollision(_block, At, 0, 1)
    );

    Assert.Equal(At.AddCopy(2, 0, 0), cell);
    Assert.Equal([Part], Spans(boxes));
  }

  private sealed class Host : Block, IFillerHost {
    public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);
  }
}
