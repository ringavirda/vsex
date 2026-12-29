using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The metal a molten piece draws lies in a channel of its own or of the piece it joins: at every turn each point of a surface has
/// a channel's floor close under it and no brick through it, and a stream falls clear of the brick of its own piece
/// and of the start it pours into.</summary>
public class MetalInChannelGuards {
  // Sampling step over a surface, and how far under its lowest level a channel's floor may lie, in voxels.
  private const float Step = 0.5f;
  private const float FloorReach = 1f;
  private const float Tolerance = 0.01f;

  private static readonly BlockPos Origin = new(0, 0, 0);

  /// <summary>The boxes of a shape file, turned about the middle of its first cell and moved by an offset in
  /// voxels.</summary>
  private sealed class Brick {
    private readonly List<(float[] Inverse, float[] Size)> _boxes = [];
    private readonly float _turn;
    private readonly Vec3f _offset;

    internal Brick(
      string shape,
      float turn,
      Vec3f? offset = null,
      string? without = null
    ) {
      _turn = turn;
      _offset = offset ?? new Vec3f();
      foreach (
        JToken element in JObject.Parse(
          File.ReadAllText(MegablockFrames.ShapeFile(shape))
        )["elements"]!
      )
        if ((string?)element["name"] != without)
          Add(element, Mat4f.Create());
    }

    private void Add(JToken element, float[] parent) {
      float[] from = element["from"]!.ToObject<float[]>()!;
      float[] to = element["to"]!.ToObject<float[]>()!;
      float[] origin =
        element["rotationOrigin"]?.ToObject<float[]>() ?? [0f, 0f, 0f];
      float Angle(string axis) =>
        (element.Value<float?>(axis) ?? 0f) * GameMath.DEG2RAD;

      float[] at = Mat4f.CloneIt(parent);
      Mat4f.Translate(at, at, origin);
      Mat4f.RotateX(at, at, Angle("rotationX"));
      Mat4f.RotateY(at, at, Angle("rotationY"));
      Mat4f.RotateZ(at, at, Angle("rotationZ"));
      Mat4f.Translate(
        at,
        at,
        [from[0] - origin[0], from[1] - origin[1], from[2] - origin[2]]
      );
      float[] size = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
      if (size.All(s => s > 0f))
        _boxes.Add((Mat4f.Invert(Mat4f.Create(), at), size));
      foreach (JToken child in element["children"] ?? new JArray())
        Add(child, at);
    }

    /// <summary>The heights between which a box stands on the vertical line at a point, one span a box it
    /// meets.</summary>
    internal IEnumerable<(float Low, float High)> At(float x, float z) {
      (float sx, float sz) = Turned(x - _offset.X, z - _offset.Z, -_turn);
      foreach ((float[] m, float[] size) in _boxes) {
        float low = float.MinValue,
          high = float.MaxValue;
        for (int axis = 0; axis < 3; axis++) {
          float start = m[axis] * sx + m[8 + axis] * sz + m[12 + axis];
          float slope = m[4 + axis];
          if (Math.Abs(slope) < 1e-5f) {
            if (start < 0f || start > size[axis])
              high = float.MinValue;
            continue;
          }
          float a = -start / slope;
          float b = (size[axis] - start) / slope;
          low = Math.Max(low, Math.Min(a, b));
          high = Math.Min(high, Math.Max(a, b));
        }
        if (high > low)
          yield return (low + _offset.Y, high + _offset.Y);
      }
    }
  }

  private static (float X, float Z) Turned(float x, float z, float turn) {
    float c = MathF.Cos(turn);
    float s = MathF.Sin(turn);
    return (8f + c * (x - 8f) + s * (z - 8f), 8f - s * (x - 8f) + c * (z - 8f));
  }

  private static Cuboidf Turned(Cuboidf box, float turn) {
    (float x1, float z1) = Turned(box.X1, box.Z1, turn);
    (float x2, float z2) = Turned(box.X2, box.Z2, turn);
    return new Cuboidf(
      Math.Min(x1, x2),
      box.Y1,
      Math.Min(z1, z2),
      Math.Max(x1, x2),
      box.Y2,
      Math.Max(z1, z2)
    );
  }

  private static IEnumerable<(float X, float Z)> Points(Cuboidf box) {
    for (float x = box.X1 + Step / 2f; x < box.X2; x += Step)
      for (float z = box.Z1 + Step / 2f; z < box.Z2; z += Step)
        yield return (x, z);
  }

  private static bool Holds(Cuboidf box, (float X, float Z) at) =>
    at.X > box.X1 && at.X < box.X2 && at.Z > box.Z1 && at.Z < box.Z2;

  // The faults of a surface that stands between the levels low and full; what a stream carries needs no floor.
  private static IEnumerable<string> Faults(
    string name,
    Cuboidf surface,
    float low,
    float full,
    Brick[] bricks,
    Cuboidf? stream = null
  ) {
    foreach ((float X, float Z) at in Points(surface)) {
      var spans = bricks.SelectMany(b => b.At(at.X, at.Z)).ToList();
      if (spans.Any(s => s.Low < full - Tolerance && s.High > full + Tolerance))
        yield return $"{name}: metal in the brick at {at}";
      else if (
        (stream == null || !Holds(stream, at))
        && !spans.Any(s =>
          s.High >= low - FloorReach && s.High <= full + Tolerance
        )
      )
        yield return $"{name}: metal over no channel at {at}";
    }
  }

  private static List<Block> Pieces(params IEnumerable<ExBlockDef>[] defs) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    return
    [
      .. defs.SelectMany(d => d)
        .SelectMany(def =>
          DefinitionCodes.Expand(def).Select(v => world.DefineBlock(def, v))
        )
        .GroupBy(b => (b.Shape.Base.ToString(), b.Shape.rotateY))
        .Select(g => g.First()),
    ];
  }

  private static float TurnOf(Block block) =>
    block.Shape.rotateY * GameMath.DEG2RAD;

  private static Brick BrickOf(Block block, Vec3f? offset = null) =>
    new(block.Shape.Base.ToString(), TurnOf(block), offset);

  // The boxes a surface's renderer draws, in voxels and turned.
  private static IEnumerable<Cuboidf> Drawn(MoltenSurfaceRenderer renderer) {
    float[] rects = (float[])ReflectionHelpers.GetField(renderer, "_rects")!;
    for (int i = 0; i < rects.Length; i += 4)
      yield return new Cuboidf(
        16f * rects[i],
        0f,
        16f * rects[i + 1],
        16f * rects[i + 2],
        0f,
        16f * rects[i + 3]
      );
  }

  private static Cuboidf Column(MoltenSpout spout, float foot, float turn) =>
    StreamRenderer.StreamBox(spout.Lip, foot, spout.Width, spout.Depth, turn);

  // Fails when a canal piece's surface reaches out of its channel (mutant: start.json's basin box from x 3).
  [Fact]
  public void A_canal_pieces_metal_lies_in_its_channel() {
    List<Block> pieces = Pieces(
      BlockMoltenCanal.Definitions("iiex"),
      BlockMoltenCanalStart.Definitions("iiex"),
      BlockMoltenCanalTap.Definitions("iiex")
    );
    Assert.True(pieces.Count >= 4 * 4, $"{pieces.Count} pieces");
    var faults = new List<string>();
    foreach (BlockMoltenCanal piece in pieces.Cast<BlockMoltenCanal>()) {
      SurfaceRegion metal = piece.MetalSurface;
      MoltenRenderer renderer = BlockEntityMoltenCanal.BuildSurface(
        Substitute.For<ICoreClientAPI>(),
        Origin,
        [.. metal.Boxes],
        TurnOf(piece),
        metal.Fill!.From / 16f,
        metal.Fill.Rise
      );
      Brick brick = BrickOf(piece);
      foreach (Cuboidf box in Drawn(renderer))
        faults.AddRange(
          Faults(
            piece.Code.ToString(),
            box,
            metal.Fill.From,
            metal.Fill.From + metal.Fill.Rise,
            [brick]
          )
        );
    }

    Assert.True(faults.Count == 0, string.Join("\n", faults.Take(20)));
  }

  // Fails when the runner's sheet leaves its trough: under the floor, over the walls, past the lip, or with a gap where two
  // cells meet (mutants: step5's slope end 0; Between returning one cell's fill; step10's box to z 160).
  [Fact]
  public void The_slope_runners_metal_lies_in_its_trough_as_one_sheet() {
    List<Block> runners = Pieces(
      BlockMoltenCanalSlopeRunner.Definitions("iiex")
    );
    Assert.Equal(4, runners.Count);
    float?[][] fills =
    [
      [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f],
      [0.1f, 0.9f, 0.4f, 1f, 0.05f, 0.6f, 0.2f, 1f, 0.3f, 0.8f],
      [0.5f, null, 0.7f, 1f, null, null, 0.2f, 0.4f, 0.3f, 0.02f],
    ];
    var faults = new List<string>();
    foreach (
      BlockMoltenCanalSlopeRunner runner in runners.Cast<BlockMoltenCanalSlopeRunner>()
    ) {
      var capi = Substitute.For<ICoreClientAPI>();
      var be = new BlockEntityMoltenCanalSlopeRunner {
        Pos = Origin.Copy(),
        Block = runner,
      };
      float turn = TurnOf(runner);
      ReflectionHelpers.Invoke(be, "BuildSurfaces", capi, turn);
      var sheets = capi
        .Event.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "RegisterRenderer")
        .Select(c => (MoltenRenderer)c.GetArguments()[0]!)
        .ToList();
      Assert.Equal(BlockMoltenCanalSlopeRunner.Cells, sheets.Count);
      Brick brick = BrickOf(runner);
      foreach (float?[] fill in fills) {
        BlockEntityMoltenCanalSlopeRunner.JoinSheets(sheets, fill, fill[0]);
        for (int i = 0; i < sheets.Count; i++) {
          if (fill[i] == null)
            continue;
          foreach (Cuboidf box in Drawn(sheets[i]))
            foreach ((float x, float z) in Points(box))
              if (TroughFault(brick, sheets[i], x, z, turn) is { } fault)
                faults.Add($"{runner.Code} step {i + 1} at {x}, {z}: {fault}");
          if (i + 1 == sheets.Count || fill[i + 1] == null)
            continue;
          (float jx, float jz) = Turned(8f, 16f * (i + 1), turn);
          float gap =
            16f
            * (
              sheets[i].LevelAt(jx / 16f, jz / 16f)
              - sheets[i + 1].LevelAt(jx / 16f, jz / 16f)
            );
          if (Math.Abs(gap) > Tolerance)
            faults.Add($"{runner.Code} step {i + 1} meets the next {gap} off");
          if (sheets[i].EndFill != (fill[i] + fill[i + 1]) / 2f)
            faults.Add($"{runner.Code} step {i + 1} ends off the mean fill");
        }
      }
    }

    Assert.True(faults.Count == 0, string.Join("\n", faults.Take(20)));
  }

  // What is wrong with an inclined sheet over a point in voxels: no floor at most a voxel under it, or a wall beside it
  // that it stands over. The walls stand 1.5 voxels off the trough's middle.
  private static string? TroughFault(
    Brick brick,
    MoltenSurfaceRenderer sheet,
    float x,
    float z,
    float turn
  ) {
    float level = 16f * sheet.LevelAt(x / 16f, z / 16f);
    float floor = Top(x, z);
    if (level < floor - Tolerance)
      return $"{floor - level} under the floor";
    if (level > floor + FloorReach + Tolerance)
      return "over no channel";
    (_, float run) = Turned(x, z, -turn);
    foreach (float side in new[] { 6.5f, 9.5f }) {
      (float wx, float wz) = Turned(side, run, turn);
      if (level > Top(wx, wz) + Tolerance)
        return "over the wall";
    }
    return null;

    float Top(float px, float pz) =>
      brick.At(px, pz).Select(s => s.High).DefaultIfEmpty(-99f).Max();
  }

  // Fails when a stream falls through the brick of its piece or of the start under it, or its pool lies past the
  // trough and the stream (mutants: the runner's lip at z 150; the tap's hole at z 12).
  [Fact]
  public void A_stream_and_its_pool_stand_clear_of_the_brick() {
    List<Block> starts = Pieces(BlockMoltenCanalStart.Definitions("iiex"));
    Assert.Equal(4, starts.Count);
    var faults = new List<string>();
    foreach (
      Block source in Pieces(
        BlockMoltenCanalSlopeRunner.Definitions("iiex"),
        BlockMoltenCanalTap.Definitions("iiex")
      )
    ) {
      MoltenSpout spout = MoltenSpout.Of(source)!;
      float turn = TurnOf(source);
      Brick own = BrickOf(source);
      faults.AddRange(
        Faults(
          $"{source.Code} pool",
          Turned(spout.SurfaceBox!, turn),
          spout.Hole!.Y,
          spout.SurfaceY,
          [own],
          Column(spout, spout.Landing, turn)
        )
      );
      if (source is not BlockMoltenCanalSlopeRunner runner) {
        Fall(source.Code.ToString(), spout, spout.Landing, turn, [own]);
        continue;
      }
      BlockPos under = runner.StartPos(Origin);
      foreach (
        BlockMoltenCanalStart start in starts.Cast<BlockMoltenCanalStart>()
      )
        Fall(
          $"{source.Code} over {start.Code}",
          spout,
          start.MetalSurface.Fill!.From - 16f,
          turn,
          [
            own,
            BrickOf(
              start,
              new Vec3f(16f * under.X, 16f * under.Y, 16f * under.Z)
            ),
          ]
        );
    }

    Assert.True(faults.Count == 0, string.Join("\n", faults.Take(20)));

    void Fall(
      string name,
      MoltenSpout spout,
      float foot,
      float turn,
      Brick[] bricks
    ) {
      foreach ((float X, float Z) at in Points(Column(spout, foot, turn)))
        if (
          bricks
            .SelectMany(b => b.At(at.X, at.Z))
            .Any(s =>
              s.Low < spout.Lip.Y - Tolerance && s.High > foot + Tolerance
            )
        )
          faults.Add($"{name}: the stream falls through brick at {at}");
    }
  }

  // Fails when the launder's surface runs past its bed and the ladle's further than its stream does, or into their
  // walls (mutant: Groove's far edge 2 voxels on). The turns stand the support on the ladle's west, north and south.
  [Theory]
  [InlineData(0f)]
  [InlineData(-90f)]
  [InlineData(90f)]
  public void The_ladle_launders_metal_lies_in_its_groove(float degrees) {
    float turn = degrees * GameMath.DEG2RAD;
    MoltenSpout lip = new BlockEntityLadleSupport().LipSpoutAt(0f);
    (float x, float z) = Turned(8f + 32f, 8f, turn);
    List<string> faults =
    [
      .. Faults(
        $"ladle launder at {degrees}",
        Turned(BlockEntityLadleSupport.Groove, turn),
        BlockEntityLadleSupport.SurfaceY(0f),
        BlockEntityLadleSupport.SurfaceY(1f),
        [
          new Brick("iiex:molten/ladlesupport", turn, without: "End"),
          new Brick("iiex:molten/ladle", 0f, new Vec3f(x - 8f, -16f, z - 8f)),
        ],
        Column(lip, lip.Landing, turn)
      ),
    ];

    Assert.True(faults.Count == 0, string.Join("\n", faults.Take(20)));
  }
}
