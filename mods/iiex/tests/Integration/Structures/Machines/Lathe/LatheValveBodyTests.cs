using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast valve body on the lathe: the loaded job's clip against the piece, and what a carrier mount and
/// the job's hidden elements leave out.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheValveBodyTests : IClassFixture<IiexWorld> {
  private const string Body = "iiex:castvalvebody-main";

  // What cuts the body, and the saddle's ways, which its flange corners graze.
  private static readonly string[] MayTouch =
  [
    "BoringBitLong",
    "SaddleGuideWSlab",
    "SaddleGuideE",
    "SaddleBridge",
    "SaddleCheekW",
    "SaddleCheekE",
  ];

  private readonly LatheStationTests _stations;

  public LatheValveBodyTests(IiexWorld shared) {
    _stations = new LatheStationTests(shared) { Registry = JobRegistry.Shared };
  }

  private static Shape Read(string path) =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes", path + ".json")
      )
    )!;

  private sealed record Box(string Path, Vector3 Size, Matrix4x4 Rest);

  // Every element with a volume, with the transform from its own corner to its rest place, in voxels.
  private static List<Box> Boxes(Shape shape) {
    var found = new List<Box>();
    Walk(shape.Elements, "", Matrix4x4.Identity);
    return found;

    void Walk(ShapeElement[]? elements, string above, Matrix4x4 parent) {
      foreach (ShapeElement e in elements ?? []) {
        string path = above + e.Name;
        Vector3 from = V(e.From);
        Vector3 origin = V(e.RotationOrigin);
        Matrix4x4 own =
          Matrix4x4.CreateTranslation(from - origin)
          * Matrix4x4.CreateRotationZ((float)e.RotationZ * GameMath.DEG2RAD)
          * Matrix4x4.CreateRotationY((float)e.RotationY * GameMath.DEG2RAD)
          * Matrix4x4.CreateRotationX((float)e.RotationX * GameMath.DEG2RAD)
          * Matrix4x4.CreateTranslation(origin)
          * parent;
        Vector3 size = V(e.To) - from;
        if (size.X > 0 && size.Y > 0 && size.Z > 0)
          found.Add(new Box(path, size, own));
        Walk(e.Children, path + "/", own);
      }
    }

    static Vector3 V(double[]? a) =>
      a is null ? Vector3.Zero : new((float)a[0], (float)a[1], (float)a[2]);
  }

  private static IEnumerable<Vector3> Samples(Box box, float step) {
    int X = (int)MathF.Ceiling(box.Size.X / step);
    int Y = (int)MathF.Ceiling(box.Size.Y / step);
    int Z = (int)MathF.Ceiling(box.Size.Z / step);
    for (int x = 0; x <= X; x++)
      for (int y = 0; y <= Y; y++)
        for (int z = 0; z <= Z; z++)
          yield return Vector3.Transform(
            box.Size * new Vector3((float)x / X, (float)y / Y, (float)z / Z),
            box.Rest
          );
  }

  // The body in its seat, in the block's voxels.
  private static List<Vector3> Seated(bool bonnet) {
    MachineAnchor seat = ToolJobBridge
      .Shipped("iiex:lathe")
      .Anchors.Single(a => a.Name == "valvebody");
    float[] m = MachineAnchors.Compose(seat, new Vec3f());
    return
    [
      .. Boxes(Read("item/castvalvebody-main"))
        .Where(b => bonnet || !b.Path.StartsWith("Bonnet"))
        .SelectMany(b => Samples(b, 0.1f))
        .Select(p =>
        {
          float[] at = Mat4f.MulWithVec4(
            m,
            p.X / 16f,
            p.Y / 16f,
            p.Z / 16f,
            1f
          );
          return new Vector3(at[0], at[1], at[2]) * 16f;
        }),
    ];
  }

  // Fails when the turret's way past the body loses its back-off (mutant: TurretTop's offsetZ -3.35 in feed-l16 set
  // to 0 in the hand's shape) or the cutter rod meets the body while it is shown (mutant: rodShown 0).
  [Theory]
  [InlineData("lathe")]
  [InlineData("lathemirror")]
  public void The_turret_clears_the_body_over_the_whole_feed(string hand) {
    Job job = JobRegistry
      .Shared.JobsOf("iiex:lathe")
      .Single(j => j.Piece.Code == Body);
    Vector3 through = ToolJobBridge.Shipped("iiex:lathe").Spindle!.Through;

    // The body turns, so it fills a solid of revolution about the spindle, held as cells of (x, radius).
    const float Cell = 0.1f;
    (int X, int R) At(Vector3 p) =>
      (
        (int)MathF.Round(p.X / Cell),
        (int)
          MathF.Round(
            new Vector2(p.Y - through.Y, p.Z - through.Z).Length() / Cell
          )
      );
    HashSet<(int, int)> swept = [.. Seated(false).Select(At)];
    int xLow = swept.Min(c => c.Item1) - 1;
    int xHigh = swept.Max(c => c.Item1) + 1;
    int rHigh = swept.Max(c => c.Item2) + 1;

    Shape shape = Read("forming/" + hand);
    ShapeMotion motion = ShapeMotion.From(Read("forming/" + hand));
    var turning = Boxes(shape)
      .Where(b => !b.Path.StartsWith("SpindleGroup"))
      .Where(b =>
        !b
          .Path.Split('/')
          .Any(n =>
            n is "BoringBar" or "PartingBlade" or "BladePacking" or "BladeShim"
          ) && !MayTouch.Contains(b.Path.Split('/')[^1])
      )
      .Select(b => (b.Path, Points: Samples(b, 0.2f).ToArray()))
      .ToArray();
    Assert.Contains(turning, b => b.Path.EndsWith("/SlideTable"));

    var met = new SortedSet<string>(StringComparer.Ordinal);
    int frames = motion.Frames(job.Show.Clip!);
    int rodShown = job.Show.Tooling.Single(s => s.Tool == "CutterRod").From;
    Assert.InRange(rodShown, 1, frames - 1);
    Assert.Contains(turning, b => b.Path.Split('/').Contains("CutterRod"));
    for (int frame = 0; frame < frames; frame++) {
      MotionState state = MotionState.At(job.Show.Clip!, frame);
      foreach ((string path, Vector3[] points) in turning) {
        if (frame < rodShown && path.Split('/').Contains("CutterRod"))
          continue;
        Matrix4x4 pose = motion.Pose(state, path);
        foreach (Vector3 rest in points) {
          Vector3 p = Vector3.Transform(rest, pose);
          if (hand == "lathemirror")
            p.X = 16f - p.X;
          (int x, int r) = At(p);
          if (x < xLow || x > xHigh || r > rHigh)
            continue;
          if (swept.Contains((x, r))) {
            met.Add($"{path} at frame {frame}");
            break;
          }
        }
      }
    }

    Assert.True(frames > 1);
    Assert.Empty(met);
  }

  private LatheStationTests.Stand Holding(string piece) {
    LatheStationTests.Stand s = _stations.Stood();
    _stations.Mount(s, piece);
    return s;
  }

  // Fails when the faceplate's dogs are drawn through the body's carrier (mutant: HiddenTools adds no dogs).
  [Fact]
  public void A_carrier_mount_leaves_the_dogs_out() {
    string[] hidden = Holding(Body).Lathe.HiddenElements();

    Assert.Contains("Clamp1", hidden);
    Assert.Contains("Clamp2", hidden);
  }

  // Fails when the dogs go with every mount at the spindle's end (mutant: Carried answers true).
  [Fact]
  public void A_bush_keeps_the_dogs() {
    string[] hidden = Holding("iiex:bush-brass").Lathe.HiddenElements();

    Assert.Contains("LiveCentre", hidden);
    Assert.DoesNotContain("Clamp1", hidden);
    Assert.DoesNotContain("Clamp2", hidden);
  }

  // Fails when the mounted box takes the elements the job hides (mutant: PieceBox reads the whole shape).
  [Fact]
  public void The_mounted_box_leaves_the_bonnet_out() {
    LatheStationTests.Stand s = Holding(Body);
    List<Vector3> without = Seated(false);

    Cuboidf box = ControlBoxes.BoxesOf(s.Block, s.Lathe, "chuck")[^1];

    Vector3 low = without.Aggregate(Vector3.Min);
    Vector3 high = without.Aggregate(Vector3.Max);
    Assert.NotEqual(high, Seated(true).Aggregate(Vector3.Max));
    float[] expected = [low.X, low.Y, low.Z, high.X, high.Y, high.Z];
    float[] found =
    [
      box.X1 * 16f,
      box.Y1 * 16f,
      box.Z1 * 16f,
      box.X2 * 16f,
      box.Y2 * 16f,
      box.Z2 * 16f,
    ];
    Assert.Equal(
      expected.Select(v => MathF.Round(v, 1)),
      found.Select(v => MathF.Round(v, 1))
    );
  }
}
