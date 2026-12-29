using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>A brick broken out of a banded cold blast stack and laid back, the course banded again. Cells are named
/// in the frame of a north-turned hearth.</summary>
[Collection(ItemViewsCollection.Name)]
public class BlastCourseRelayTests(ITestOutputHelper output)
  : IClassFixture<BlastCourseRelayTests.Loaded> {
  public sealed class Loaded : IDisposable {
    public static TestWorld Current { get; private set; } = null!;

    public Loaded() => Current = Load();

    private static TestWorld Load() {
      TestWorld world = ItemViewsCollection.LoadIiex();
      foreach (
        Block block in world.World.Blocks.Where(b =>
          b?.Code?.Path.StartsWith("bandedbrick") == true
        )
      )
        block.OnLoadedNative(world.Api);
      return world;
    }

    public void Dispose() {
      Current.Dispose();
      ItemViewsCollection.Reseed();
    }
  }

  private static TestWorld World => Loaded.Current;

  private const string Red = "game:brickcourse-four-running-red";
  private const int Courses = 10;

  private static int _site;

  private sealed record Stack(BlockPos Hearth, int Angle) {
    public BlockPos At(int x, int y, int z) =>
      ExOrientation.GlobalPos(Hearth, x, y, z, Angle);
  }

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code))
    ?? throw new InvalidOperationException(code);

  private static void Set(string code, BlockPos at) =>
    World.Accessor.SetBlock(Get(code).BlockId, at);

  private static string CodeAt(BlockPos at) =>
    World.Accessor.GetBlock(at).Code.ToString();

  // The layout's brick and pass-through cells: (x, y, z, block number).
  private static List<(int X, int Y, int Z, int W)> Drawn(Block hearth) =>
    [
      .. ((JArray)hearth.Attributes["multiblockStructure"]["offsets"].Token)
        .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!, (int)o["w"]!))
        .Where(c => c.Item4 is >= 2 and <= 5),
    ];

  // The side a lined brick laid in the middle of a side of the bore turns its lining from.
  private static string? LinedSide(int x, int z, string turn) {
    int? side = (x, z) switch {
      (0, -2) => 0,
      (-2, 0) => 1,
      (0, 2) => 2,
      (2, 0) => 3,
      _ => null,
    };
    return side is { } s
      ? "nwse"[(s + ExOrientation.AngleFromSide(turn) / 90) % 4].ToString()
      : null;
  }

  private static Stack Stand(string turn) {
    Stack f = new(
      new BlockPos(
        8000 + System.Threading.Interlocked.Increment(ref _site) * 32,
        100,
        8000
      ),
      ExOrientation.AngleFromSide(turn)
    );
    Block hearth = Get($"iiex:furnace-coldblasthearth-{turn}");
    World.Accessor.SetBlock(hearth.BlockId, f.Hearth, new ItemStack(hearth));
    string pass =
      $"iiex:pipe-cast-passthrough-red-{(f.Angle % 180 == 0 ? "ns" : "we")}";
    foreach (
      (int x, int y, int z, int w) in Drawn(
        Get("iiex:furnace-coldblasthearth-n")
      )
    )
      Set(
        w == 5 ? pass
          : w == 2 && LinedSide(x, z, turn) is { } side
            ? $"iiex:bandedbrick-lined-red-{side}"
          : Red,
        f.At(x, y, z)
      );
    for (int y = 0; y < Courses; y++)
      Band(f, y);
    return f;
  }

  private static void Band(Stack f, int y) {
    BlockPos at = f.At(y is < 3 or > 5 ? 1 : 3, y, y < 3 ? 3 : 1);
    if (y > 5)
      at = f.At(2, y, 1);
    ItemBand.TryBand(
      World.World,
      new DummySlot(
        new ItemStack(World.World.GetItem(new AssetLocation("iiex:band")), 1)
      ),
      new BlockSelection { Position = at },
      true,
      true,
      out _
    );
  }

  private static Dictionary<(int X, int Y, int Z), string> Read(Stack f) =>
    Drawn(Get("iiex:furnace-coldblasthearth-n"))
      .ToDictionary(c => (c.X, c.Y, c.Z), c => CodeAt(f.At(c.X, c.Y, c.Z)));

  private List<string> Differ(
    string step,
    Dictionary<(int X, int Y, int Z), string> had,
    Stack f
  ) {
    List<string> differ =
    [
      .. Read(f)
        .Where(c => had[c.Key] != c.Value)
        .Select(c => $"{c.Key}: {had[c.Key]} -> {c.Value}"),
    ];
    output.WriteLine($"{step}: {differ.Count}");
    foreach (string line in differ)
      output.WriteLine("  " + line);
    return differ;
  }

  // Fails when a brick beside a gap keeps its corner or end bands after the gap is filled (mutant:
  // BlockBandedBrick.OnNeighbourBlockChange settles only when the changed cell is air).
  [Theory]
  // middle of a side
  [InlineData(0, 1, 3)]
  [InlineData(3, 4, 0)]
  [InlineData(2, 9, 0)]
  // beside a corner
  [InlineData(2, 1, 3)]
  [InlineData(3, 4, 2)]
  [InlineData(1, 9, 2)]
  // a corner
  [InlineData(3, 1, 3)]
  [InlineData(3, 4, 3)]
  // lined
  [InlineData(2, 4, 0)]
  [InlineData(2, 6, 0)]
  [InlineData(0, 7, 2)]
  public void A_brick_broken_and_laid_back_leaves_the_stack_as_it_was(
    int x,
    int y,
    int z
  ) {
    foreach (string turn in (string[])["n", "e", "s", "w"]) {
      Stack f = Stand(turn);
      Dictionary<(int X, int Y, int Z), string> had = Read(f);
      Assert.Contains(had.Values, c => c.StartsWith("iiex:bandedbrick-face"));
      BlockPos at = f.At(x, y, z);
      string laid =
        World.Accessor.GetBlock(at) is var was
        && was.Code.Path.StartsWith("bandedbrick-lined")
          ? $"iiex:bandedbrick-lined-red-{LinedSide(x, z, turn)}"
          : Red;
      TestPlayer player = World.Player();
      player.GameMode = EnumGameMode.Survival;

      World.Accessor.BreakBlock(at, player.Player);
      World.NotifyNeighbours(at);
      Differ($"{turn} broken", had, f);

      Block brick = Get(laid);
      World.Accessor.SetBlock(brick.BlockId, at, new ItemStack(brick));
      World.NotifyNeighbours(at);
      Assert.All(
        Differ($"{turn} laid", had, f),
        line => Assert.StartsWith($"({x}, {y}, {z}):", line)
      );

      Band(f, y);
      Assert.Empty(Differ($"{turn} banded", had, f));
    }
  }
}
