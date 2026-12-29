using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the mirrored hand of a lathe holds its pieces: the shipped machine and job files on a test block
/// with <c>ExSideChoice</c>, beside the drawn lathe.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheMirrorSeatTests : IClassFixture<IiexWorld> {
  // Voxels.
  private const float Meets = 0.05f;

  // Voxels a finished neck may stand short of the carrier's screw.
  private const float Bite = 0.2f;

  // Voxels a corner of a many-sided piece may stand past the flats of its carrier.
  private const float Corner = 0.1f;

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;

  public LatheMirrorSeatTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
  }

  private enum Hand {
    Lathe,
    Drawn,
    Mirrored,
  }

  private sealed class SeatLathe(JobRegistry jobs) : BlockEntityLathe {
    protected override JobRegistry Jobs => jobs;
  }

  private static string Config(params string[] path) =>
    Path.Combine([RepoPaths.Assets("iiex"), "config", .. path]);

  private static List<JObject> JobFiles() =>
    [
      .. Directory
        .GetFiles(Config("jobs", "lathe"), "*.json")
        .Order(StringComparer.Ordinal)
        .Select(f => JObject.Parse(File.ReadAllText(f))),
    ];

  private static JobRegistry Load(IReadOnlyList<JObject> jobs) {
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [
          (
            "iiex:config/jobmachines/lathe.json",
            File.ReadAllText(Config("jobmachines", "lathe.json"))
          ),
        ],
        [
          .. jobs.Select(j =>
            ($"iiex:config/jobs/{(string)j["id"]!}.json", j.ToString())
          ),
        ],
        out int accepted,
        registry
      )
    );
    Assert.Equal(jobs.Count, accepted);
    return registry;
  }

  private SeatLathe Stood(Hand hand, JobRegistry jobs) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 1);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-lathe-n")
    )!;
    var lathe = new SeatLathe(jobs);
    _world.Place(pos, block, lathe);
    _world.Initialize(lathe);
    if (hand != Hand.Lathe)
      lathe.Block = TwoHanded(block, hand);
    return lathe;
  }

  private static Block TwoHanded(Block lathe, Hand hand) {
    Block block = TestBlocks.Configure(
      new Block(),
      "iiex:test-lathehands-n",
      lathe.BlockId,
      ("hand", hand == Hand.Mirrored ? "mirror" : "drawn")
    );
    block.Attributes = lathe.Attributes;
    block.Shape = lathe.Shape;
    var hands = new BlockBehaviorExSideChoice(block);
    hands.Initialize(
      new JsonObject(
        JToken.Parse(
          """{"key":"hand","drawn":"drawn","mirror":"mirror","face":"east"}"""
        )
      )
    );
    block.BlockBehaviors = [hands];
    block.CollectibleBehaviors = [hands];
    return block;
  }

  private void Mount(SeatLathe lathe, string code) {
    var at = new AssetLocation(code);
    lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack =
      _world.World.GetItem(at) is { } item
        ? new ItemStack(item)
        : new ItemStack(_world.World.GetBlock(at)!);
  }

  private string ShapeFile(string code) {
    AssetLocation shape = _world
      .World.GetItem(new AssetLocation(code))!
      .Shape.Base;
    string assets =
      shape.Domain == "game"
        ? Path.Combine(VsAssemblyResolver.InstallPath!, "assets", "survival")
        : RepoPaths.Assets("iiex");
    return Path.Combine(assets, "shapes", shape.Path + ".json");
  }

  private static float[] Matrix(SeatLathe lathe, float angle) {
    var draw = lathe.MountedDraw()!.Value;
    return MachineAnchors.Compose(
      draw.Anchor,
      new Vec3f(),
      draw.Spindle,
      angle,
      null,
      draw.Turn
    );
  }

  // The box of the corners of a box of the piece's mesh as the matrix places them, voxels.
  private static (float[] Lo, float[] Hi) Placed(
    float[] matrix,
    (float[] Min, float[] Max) box
  ) {
    var corners = new List<float[]>();
    foreach (float x in new[] { box.Min[0], box.Max[0] })
      foreach (float y in new[] { box.Min[1], box.Max[1] })
        foreach (float z in new[] { box.Min[2], box.Max[2] })
          corners.Add(Mat4f.MulWithVec4(matrix, x / 16f, y / 16f, z / 16f, 1f));
    return (
      [.. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]) * 16f)],
      [.. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]) * 16f)]
    );
  }

  private static float Determinant(float[] m) =>
    m[0] * (m[5] * m[10] - m[9] * m[6])
    - m[4] * (m[1] * m[10] - m[9] * m[2])
    + m[8] * (m[1] * m[6] - m[5] * m[2]);

  // Fails when the half turn is left out, the origin is not taken across, or a seat is scaled by -1 to mirror it.
  [Fact]
  public void Every_piece_lies_on_the_mirrored_lathe_as_the_drawn_one_reflected() {
    List<JObject> files = JobFiles();
    JobRegistry jobs = Load(files);
    SeatLathe drawn = Stood(Hand.Lathe, jobs);
    SeatLathe mirrored = Stood(Hand.Mirrored, jobs);
    string[] pieces =
    [
      .. files
        .SelectMany(f => f["inputs"]!.Concat(f["outputs"]!))
        .Select(s => (string)s["code"]!)
        .Distinct(),
    ];
    Assert.True(pieces.Length > files.Count, "too few lathe pieces");

    var findings = new List<string>();
    foreach (string piece in pieces) {
      Mount(drawn, piece);
      Mount(mirrored, piece);
      var box = DrawnFootprint.SolidBox(ShapeFile(piece));
      foreach (float angle in new[] { 0f, 0.7f }) {
        float[] across = Matrix(mirrored, angle);
        Assert.True(Determinant(across) > 0f, $"{piece} is reflected");
        var (lo, hi) = Placed(Matrix(drawn, angle), box);
        var (gotLo, gotHi) = Placed(across, box);
        float[] wantLo = [16f - hi[0], lo[1], lo[2]];
        float[] wantHi = [16f - lo[0], hi[1], hi[2]];
        if (
          wantLo
            .Zip(gotLo)
            .Concat(wantHi.Zip(gotHi))
            .Any(p => Math.Abs(p.First - p.Second) > Meets)
        )
          findings.Add(
            $"{piece} at {angle}: {string.Join(' ', gotLo)} to {string.Join(' ', gotHi)}, not {string.Join(' ', wantLo)} to {string.Join(' ', wantHi)}"
          );
      }
    }

    Assert.Empty(findings);
  }

  // Fails when the hand is not asked for, so the drawn state of a two-handed lathe is taken across too.
  [Fact]
  public void The_drawn_hand_of_a_two_handed_lathe_holds_its_piece_as_a_lathe_does() {
    JobRegistry jobs = Load(JobFiles());
    SeatLathe plain = Stood(Hand.Lathe, jobs);
    SeatLathe drawn = Stood(Hand.Drawn, jobs);
    Mount(plain, "iiex:rollingmill-screw");
    Mount(drawn, "iiex:rollingmill-screw");

    Assert.Equal(Matrix(plain, 0.7f), Matrix(drawn, 0.7f));
    Assert.Equal(
      plain.MountedDraw()!.Value.Spindle,
      drawn.MountedDraw()!.Value.Spindle
    );
  }

  // Fails when the spindle line stays on the drawn hand's side.
  [Fact]
  public void The_mirrored_lathe_turns_about_its_own_spindle_line() {
    SeatLathe mirrored = Stood(Hand.Mirrored, Load(JobFiles()));
    Mount(mirrored, "iiex:rollingmill-screw");

    var spindle = mirrored.MountedDraw()!.Value.Spindle!;

    Assert.Equal(16f, spindle.Through.X);
    Assert.Equal(18.5f, spindle.Through.Y);
    Assert.Equal(8f, spindle.Through.Z);
  }

  // Fails when the half turn is about Z instead of Y: the tail then stays in the slot at the drawn end.
  [Theory]
  [InlineData("iiex:rollingmill-screwblank", "carrier-s")]
  [InlineData("iiex:castrollerblank", "carrier-l")]
  public void The_carriers_tail_stands_in_a_slot_of_the_faceplate(
    string piece,
    string carrier
  ) {
    JobRegistry jobs = Load(JobFiles());
    var tail = DrawnFootprint.SubtreeBox(
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "lathe",
        carrier + ".json"
      ),
      "CarrierTail"
    );
    foreach (
      var (hand, shape, end) in new[]
      {
        (Hand.Lathe, "lathe", "S"),
        (Hand.Mirrored, "lathemirror", "N"),
      }
    ) {
      SeatLathe lathe = Stood(hand, jobs);
      Mount(lathe, piece);
      Assert.Equal($"iiex:lathe/{carrier}", lathe.MountedDraw()!.Value.Carrier);
      string machine = Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "forming",
        shape + ".json"
      );
      var over = DrawnFootprint.SubtreeBox(
        machine,
        "FacePlateStrip" + end + "1"
      );
      var under = DrawnFootprint.SubtreeBox(
        machine,
        "FacePlateStrip" + end + "2"
      );
      var bridge = DrawnFootprint.SubtreeBox(machine, "FacePlateBridge" + end);
      // The slot: between the two strips, inside the bridge that closes its outer end.
      float yLo = under.Max[1];
      float yHi = over.Min[1];
      float zLo = end == "N" ? bridge.Max[2] : over.Min[2];
      float zHi = end == "N" ? over.Max[2] : bridge.Min[2];
      var line = lathe.MountedDraw()!.Value.Spindle!.Through;

      foreach (float quarter in new[] { 0f, 1f, 2f, 3f }) {
        float angle = quarter * GameMath.PIHALF;
        float[] back = Mat4f.Create();
        Mat4f.Translate(back, back, 0f, line.Y / 16f, line.Z / 16f);
        Mat4f.RotateX(back, back, -angle);
        Mat4f.Translate(back, back, 0f, -line.Y / 16f, -line.Z / 16f);
        var (lo, hi) = Placed(
          Mat4f.Mul(Mat4f.Create(), back, Matrix(lathe, angle)),
          tail
        );

        Assert.InRange(lo[1], yLo - Meets, yHi);
        Assert.InRange(hi[1], yLo, yHi + Meets);
        Assert.InRange(lo[2], zLo - Meets, zHi);
        Assert.InRange(hi[2], zLo, zHi + Meets);
        Assert.True(
          lo[0] < over.Max[0] && hi[0] > over.Min[0],
          $"{hand}: the tail stops short of the faceplate"
        );
      }
    }
  }

  // Fails when a carrier stands on the body of its piece or in the cutter's way (mutants: the root of carrier-l moved
  // back to y 0, a roll clip's Turret keyed at 0 on frame 20, the tail of carrier-l at z 4.5 to 5).
  [Fact]
  public void Every_carrier_grips_the_neck_clear_of_the_body_and_the_cutter() {
    List<JObject> files = JobFiles();
    JobRegistry jobs = Load(files);
    var findings = new List<string>();
    int seen = 0;
    foreach (
      var (hand, machine) in new[]
      {
        (Hand.Lathe, "lathe"),
        (Hand.Mirrored, "lathemirror"),
      }
    ) {
      string drawn = Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "forming",
        machine + ".json"
      );
      List<ShapeExtents.DrawnElement> cutter =
      [
        .. ShapeExtents
          .Surfaces(drawn, 0.2f)
          .Where(e =>
            e.Path.EndsWith("/CutterRod")
            || e.Path.EndsWith("/CutterHead")
            || e.Path.EndsWith("/CutterNose")
          ),
      ];
      Assert.Equal(3, cutter.Count);
      Shape shape = JsonConvert.DeserializeObject<Shape>(
        File.ReadAllText(drawn)
      )!;
      SeatLathe lathe = Stood(hand, jobs);
      foreach (JObject file in files) {
        if (
          (string?)file["show"]!["carrier"] is not { } carrier
          || carrier.EndsWith("valvebody", StringComparison.Ordinal)
        )
          continue;
        Animation clip = shape.Animations.Single(a =>
          a.Code == (string)file["show"]!["clip"]!
        );
        // The screw's thread starts so near its carrier that the head and the rod reach over it.
        var tool = carrier.EndsWith("-l", StringComparison.Ordinal)
          ? cutter
          : cutter.Where(e => e.Path.EndsWith("Nose")).ToList();
        Assert.NotEmpty(tool);
        foreach (string end in new[] { "inputs", "outputs" }) {
          string piece = (string)file[end]![0]!["code"]!;
          Mount(lathe, piece);
          var draw = lathe.MountedDraw()!.Value;
          Assert.Equal(carrier, draw.Carrier);
          float[] matrix = Matrix(lathe, 0f);
          var line = draw.Spindle!.Through;
          (float X, float R) About(float[] p) =>
            (p[0], MathF.Sqrt(Sq(p[1] - line.Y) + Sq(p[2] - line.Z)));
          (float X, float R)[] solid =
          [
            .. ShapeExtents
              .Surfaces(ShapeFile(piece), 0.2f)
              .SelectMany(e => e.Points)
              .Select(p =>
                About([
                  .. Mat4f
                    .MulWithVec4(matrix, p[0] / 16f, p[1] / 16f, p[2] / 16f, 1f)
                    .Select(v => v * 16f),
                ])
              ),
          ];
          string held = Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            new AssetLocation(carrier).Path + ".json"
          );
          foreach (
            ShapeExtents.DrawnElement part in ShapeExtents
              .Surfaces(held, 0.1f)
              .Where(e => e.Leaf)
          ) {
            seen++;
            var swept = part
              .Points.Select(p =>
                About([
                  .. Mat4f
                    .MulWithVec4(matrix, p[0] / 16f, p[1] / 16f, p[2] / 16f, 1f)
                    .Select(v => v * 16f),
                ])
              )
              .ToList();
            float x0 = swept.Min(p => p.X);
            float x1 = swept.Max(p => p.X);
            float r0 = swept.Min(p => p.R);
            float r1 = swept.Max(p => p.R);
            string at = $"{hand} {piece} {part.Path}";
            float reach = solid
              .Where(p => p.X > x0 + Meets && p.X < x1 - Meets)
              .Select(p => p.R)
              .DefaultIfEmpty(0f)
              .Max();
            if (part.Path.EndsWith("CarrierScrew")) {
              if (reach < r0 - Bite)
                findings.Add($"{at}: neck {reach} short of the screw at {r0}");
            } else if (reach > r0 + Corner)
              findings.Add($"{at}: the piece reaches {reach} past {r0}");

            for (int frame = 0; frame < clip.QuantityFrames; frame++) {
              float along = Keyed(clip, "Turret", frame, e => e.OffsetX);
              float across = Keyed(clip, "TurretTop", frame, e => e.OffsetZ);
              if (
                tool.SelectMany(e => e.Points)
                  .Select(p => About([p[0] + along, p[1], p[2] + across]))
                  .Any(p => p.X > x0 && p.X < x1 && p.R > r0 && p.R < r1)
              ) {
                findings.Add($"{at}: the cutter runs into it at frame {frame}");
                break;
              }
            }
          }
        }
      }
    }

    Assert.Empty(findings);
    // Two hands, six jobs, blank and finished, nine boxes a carrier.
    Assert.Equal(2 * 6 * 2 * 9, seen);
  }

  private static float Sq(float v) => v * v;

  private static float Keyed(
    Animation clip,
    string element,
    int frame,
    System.Func<AnimationKeyFrameElement, double?> channel
  ) {
    (int Frame, float Value)[] keys =
    [
      .. clip
        .KeyFrames.Where(k =>
          k.Elements.TryGetValue(element, out var e) && channel(e) != null
        )
        .Select(k => (k.Frame, (float)channel(k.Elements[element])!.Value))
        .OrderBy(k => k.Frame),
    ];
    var from = keys.Last(k => k.Frame <= frame);
    var to = keys.FirstOrDefault(k => k.Frame > frame, from);
    return to.Frame == from.Frame
      ? from.Value
      : from.Value
        + (to.Value - from.Value)
          * (frame - from.Frame)
          / (to.Frame - from.Frame);
  }

  // Fails when the box is built from the drawn hand's seat.
  [Fact]
  public void The_pieces_selection_box_follows_it_across() {
    JobRegistry jobs = Load(JobFiles());
    SeatLathe drawn = Stood(Hand.Lathe, jobs);
    SeatLathe mirrored = Stood(Hand.Mirrored, jobs);
    Mount(drawn, "iiex:rollingmill-screw");
    Mount(mirrored, "iiex:rollingmill-screw");

    Cuboidf from = Assert.Single(drawn.ControlBoxesOf("chuck"));
    Cuboidf to = Assert.Single(mirrored.ControlBoxesOf("chuck"));

    Assert.Equal(16f - from.X2, to.X1, 3);
    Assert.Equal(16f - from.X1, to.X2, 3);
    Assert.Equal(from.Y1, to.Y1, 3);
    Assert.Equal(from.Y2, to.Y2, 3);
    Assert.Equal(from.Z1, to.Z1, 3);
    Assert.Equal(from.Z2, to.Z2, 3);
  }

  // Fails when a job's own boxes are left on the drawn hand's side.
  [Fact]
  public void A_box_a_job_declares_is_taken_across() {
    List<JObject> files = JobFiles();
    JObject bush = files.Single(f =>
      (string)f["id"]! == "iiex:lathe/bush-brass"
    );
    bush["show"]!["boxes"] = JObject.Parse("""{"blank":[[1,2,3,4,5,6]]}""");
    SeatLathe mirrored = Stood(Hand.Mirrored, Load(files));
    Mount(mirrored, "iiex:bushblank-brass");

    Cuboidf box = Assert.Single(mirrored.ControlBoxesOf("chuck"));

    Assert.Equal(
      [12f, 2f, 3f, 15f, 5f, 6f],
      [box.X1, box.Y1, box.Z1, box.X2, box.Y2, box.Z2]
    );
  }
}
