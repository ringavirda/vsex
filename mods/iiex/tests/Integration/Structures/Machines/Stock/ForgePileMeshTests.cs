using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.Patches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A pile of stock in the forge drawn from the loaded game's own shapes: no two pieces share a space.</summary>
[Collection(IiexWorldCollection.Name)]
public class ForgePileMeshTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const float Slack = 1e-3f;

  private const string Ball = "iiex:puddled-ironball";

  private readonly TestWorld _world = shared.World;

  private ItemStack Pile(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    var stack = new ItemStack(item);
    stack.StackSize = ForgePile.For(stack);
    return stack;
  }

  private static (float[] Min, float[] Max) Box(MeshData mesh) {
    float[] min = [float.MaxValue, float.MaxValue, float.MaxValue];
    float[] max = [float.MinValue, float.MinValue, float.MinValue];
    for (int v = 0; v < mesh.VerticesCount; v++)
      for (int axis = 0; axis < 3; axis++) {
        min[axis] = Math.Min(min[axis], mesh.xyz[v * 3 + axis]);
        max[axis] = Math.Max(max[axis], mesh.xyz[v * 3 + axis]);
      }
    return (min, max);
  }

  private static bool Overlap(MeshData a, MeshData b) {
    (float[] minA, float[] maxA) = Box(a);
    (float[] minB, float[] maxB) = Box(b);
    for (int axis = 0; axis < 3; axis++)
      if (minA[axis] >= maxB[axis] - Slack || minB[axis] >= maxA[axis] - Slack)
        return false;
    return true;
  }

  private IEnumerable<string> Codes() =>
    StockFormRegistry
      .Shared.All.Keys.Select(name => $"iiex:stock-{name}")
      .Concat([
        "game:rod-iron",
        "game:ironbloom",
        "iiex:merchantbarhalf",
        "iiex:squarebarhalf",
        Ball,
      ])
      .Where(code => _world.World.GetItem(new AssetLocation(code)) != null);

  // Fails when a piece drawn along z is laid unturned: the pile's cells are spaced for a length along x, so the
  // pieces run into their neighbours.
  [Fact]
  public void No_two_pieces_of_a_pile_share_a_space() {
    bool tesselates = _world.ClientTesselates;
    try {
      _world.ClientTesselates = true;
      ICoreClientAPI capi = _world.ClientApi;
      var piled = new List<string>();
      foreach (string code in Codes()) {
        ItemStack stack = Pile(code);
        // Balls touch along x; their own test bounds it.
        if (stack.StackSize < 2 || code == Ball)
          continue;

        List<MeshData>? pieces = ForgeStagePatch.LaidPieces(
          capi,
          stack,
          new BlockPos(0, 0, 0)
        );

        Assert.NotNull(pieces);
        Assert.Equal(stack.StackSize, pieces.Count);
        for (int i = 0; i < pieces.Count; i++)
          for (int j = i + 1; j < pieces.Count; j++)
            Assert.False(
              Overlap(pieces[i], pieces[j]),
              $"{code}: pieces {i} and {j} overlap"
            );
        piled.Add(code);
      }
      Assert.Contains("iiex:stock-bloom", piled);
    } finally {
      _world.ClientTesselates = tesselates;
    }
  }

  // Fails when the balls are stacked or leave the floor (mutant: the ball's size 6.5 long), or when the rows lose
  // their gap (mutant: Gap gives no z).
  [Fact]
  public void Four_balls_lie_flat_in_two_rows_on_the_floor() {
    bool tesselates = _world.ClientTesselates;
    try {
      _world.ClientTesselates = true;
      ItemStack stack = Pile(Ball);
      Assert.Equal(4, stack.StackSize);

      List<MeshData> pieces = ForgeStagePatch.LaidPieces(
        _world.ClientApi,
        stack,
        new BlockPos(0, 0, 0)
      )!;

      Assert.Equal(4, pieces.Count);
      var boxes = pieces.Select(Box).ToList();
      // The forge's floor is x and z 3 to 13; the hand's pose may carry a piece a quarter voxel past it.
      const float Low = 2.75f / 16f;
      const float High = 13.25f / 16f;
      foreach ((float[] min, float[] max) in boxes) {
        Assert.Equal(0f, min[1], 4);
        foreach (int axis in new[] { 0, 2 }) {
          Assert.True(min[axis] >= Low, $"{min[axis] * 16}");
          Assert.True(max[axis] <= High, $"{max[axis] * 16}");
        }
      }
      for (int i = 0; i < 4; i++)
        for (int j = i + 1; j < 4; j++)
          if (Overlap(pieces[i], pieces[j])) {
            float along =
              Math.Min(boxes[i].Max[0], boxes[j].Max[0])
              - Math.Max(boxes[i].Min[0], boxes[j].Min[0]);
            Assert.True(along < 1f / 16f, $"{i} and {j}: {along * 16}");
          }
      // Pieces 0 and 2 are the two rows of one column.
      Assert.True(boxes[2].Min[2] - boxes[0].Max[2] > 0.75f / 16f);
    } finally {
      _world.ClientTesselates = tesselates;
    }
  }

  // Fails when a piece's seat depends on how many lie with it (mutant: ForgeStagePatch lays a lone piece at the
  // centre, so the first of a pile moves when the second goes in).
  [Fact]
  public void The_first_piece_keeps_its_seat_at_one_two_and_one() {
    bool tesselates = _world.ClientTesselates;
    try {
      _world.ClientTesselates = true;
      ICoreClientAPI capi = _world.ClientApi;
      int checkedCodes = 0;
      foreach (string code in Codes()) {
        ItemStack stack = Pile(code);
        if (ForgePile.For(stack) < 2)
          continue;
        var seats = new List<float[]>();
        foreach (int count in new[] { 1, 2, 1 }) {
          stack.StackSize = count;
          List<MeshData>? pieces = ForgeStagePatch.LaidPieces(
            capi,
            stack,
            new BlockPos(0, 0, 0)
          );
          Assert.NotNull(pieces);
          (float[] min, float[] max) = Box(pieces[0]);
          seats.Add([.. min, .. max]);
        }

        Assert.Equal(seats[0], seats[1]);
        Assert.Equal(seats[0], seats[2]);
        checkedCodes++;
      }
      Assert.True(checkedCodes >= 4);
    } finally {
      _world.ClientTesselates = tesselates;
    }
  }
}
