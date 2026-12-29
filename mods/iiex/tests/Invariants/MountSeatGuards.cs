using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A mounted piece lies on what holds it: for every clip of every job on it, the piece's underside meets the
/// top of the machine part its seat lies on, in every frame the clip poses that part.</summary>
[Collection(SharedIiex.Name)]
public class MountSeatGuards(SharedIiex shared) {
  private static readonly Assembly Iiex = typeof(IiexConfig).Assembly;

  // Voxels.
  private const float Meets = 0.05f;

  private static readonly Dictionary<string, string> MachineShapes = new() {
    ["iiex:drillpress"] = "forming/drillingpress",
    ["iiex:lathe"] = "forming/lathe",
    ["iiex:shaper"] = "forming/shaper",
  };

  private static Dictionary<string, string> PieceShapes() {
    var files = new Dictionary<string, string>(
      StringComparer.OrdinalIgnoreCase
    );
    foreach (
      ExItemDef def in DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExItemDef>()
    ) {
      if ((string?)def.ToJson()["shape"]?["base"] is not { } shape)
        continue;
      string path = Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        shape.Split(':')[^1] + ".json"
      );
      if (File.Exists(path))
        files[$"iiex:{def.Code}"] = path;
    }
    return files;
  }

  private static (float[] Lo, float[] Hi) Placed(
    MachineAnchor anchor,
    MachineMount mount,
    string pieceFile
  ) {
    (float[] lo, float[] hi) = DrawnFootprint.SolidBox(pieceFile);
    float[] matrix = MachineAnchors.Compose(
      anchor,
      new Vec3f(),
      null,
      0f,
      null,
      mount.Rotation
    );
    var corners = new List<float[]>();
    foreach (float x in new[] { lo[0], hi[0] })
      foreach (float y in new[] { lo[1], hi[1] })
        foreach (float z in new[] { lo[2], hi[2] })
          corners.Add([
            .. Mat4f
          .MulWithVec4(matrix, x / 16f, y / 16f, z / 16f, 1f)
          .Take(3)
          .Select(v => v * 16f),
      ]);
    return (
      [.. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i]))],
      [.. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i]))]
    );
  }

  /// <summary>Whether a piece's lift differs from its seat's by more than the seat test allows.</summary>
  /// <param name="seat">The seat's lift in the clip frame, voxels.</param>
  /// <param name="carried">The lift the piece's anchor carries, voxels.</param>
  /// <returns>True when the piece no longer lies on the seat.</returns>
  public static bool Lags(float seat, float carried) =>
    Math.Abs(seat - carried) > Meets;

  // Fails when the lift of a piece that its seat does not match goes unreported (mutant: Lags returns false).
  [Fact]
  [PlantedDefect(typeof(MountSeatGuards), nameof(Lags))]
  public void A_piece_that_stays_while_its_seat_lowers_is_reported() {
    Assert.True(Lags(-2.75f, 0f));
    Assert.False(Lags(-2.75f, -2.75f));
  }

  // Fails when a piece's seat moves in a job's clip and the piece's anchor does not follow it (mutant: the "parent" of
  // the blank anchor removed from jobmachines/drillpress.json), or follows a part the piece does not lie on.
  [Fact]
  public void A_mounted_piece_lies_on_its_seat_in_every_frame_of_every_clip() {
    Assert.NotNull(shared.World);
    Dictionary<string, string> pieces = PieceShapes();
    Premise.NotEmpty(pieces, "piece shapes");
    var findings = new List<string>();
    int seated = 0;
    int moved = 0;
    foreach (
      MachineKind kind in TestKinds.All.Where(k =>
        MachineShapes.ContainsKey(k.Code)
      )
    ) {
      string machineFile = Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        MachineShapes[kind.Code] + ".json"
      );
      var machine = JsonConvert.DeserializeObject<Shape>(
        File.ReadAllText(machineFile)
      )!;
      string[] groups =
      [
        .. JObject.Parse(File.ReadAllText(machineFile))["elements"]!.Select(e =>
          (string)e["name"]!
        ),
      ];
      foreach (MachineMount mount in kind.Mounts) {
        MachineAnchor? anchor = kind.Anchors.FirstOrDefault(a =>
          a.Name == mount.Anchor
        );
        if (anchor is null || !pieces.TryGetValue(mount.Item, out string? file))
          continue;
        (float[] lo, float[] hi) = Placed(anchor, mount, file);
        var seats = new List<string>();
        foreach (string group in groups) {
          (float[] gLo, float[] gHi) = DrawnFootprint.SubtreeBox(
            machineFile,
            group
          );
          if (
            gHi[1] - gLo[1] > 0f
            && Math.Abs(gHi[1] - lo[1]) <= Meets
            && gLo[0] < hi[0]
            && gHi[0] > lo[0]
            && gLo[2] < hi[2]
            && gHi[2] > lo[2]
          )
            seats.Add(group);
        }
        if (seats.Count == 0)
          continue;
        seated++;
        string[] clips =
        [
          .. TestCuts
            .Shipped.All.Where(j =>
              kind.StepOf(j.Step) is not null
              && j.Clip is not null
              && (
                string.Equals(
                  j.Input,
                  mount.Item,
                  StringComparison.OrdinalIgnoreCase
                )
                || string.Equals(
                  j.Output,
                  mount.Item,
                  StringComparison.OrdinalIgnoreCase
                )
              )
            )
            .Select(j => j.Clip!)
            .Distinct(),
        ];
        ShapeMotion motion = ShapeMotion.From(machine);
        var under = new Vector3(
          (lo[0] + hi[0]) / 2f,
          lo[1],
          (lo[2] + hi[2]) / 2f
        );
        float Lift(string clip, int frame, string element) =>
          Vector3
            .Transform(under, motion.Pose(MotionState.At(clip, frame), element))
            .Y - under.Y;
        foreach (string clip in clips) {
          int frames = machine
            .Animations.First(a => a.Code == clip)
            .QuantityFrames;
          for (int frame = 0; frame < frames; frame++) {
            foreach (string seat in seats) {
              float lowered = Lift(clip, frame, seat);
              if (Math.Abs(lowered) > 0f)
                moved++;
              float carried = anchor.Parent is { } parent
                ? Lift(clip, frame, parent)
                : 0f;
              if (Lags(lowered, carried)) {
                findings.Add(
                  $"{kind.Code} {mount.Item} in {clip} frame {frame}: seat {seat} is {lowered:0.##} voxels from rest, the piece {carried:0.##}"
                );
                break;
              }
            }
          }
        }
      }
    }
    Assert.True(seated >= 10, $"only {seated} seated mounts found");
    Assert.True(moved > 0, "no clip moves a seat");
    Assert.Empty(findings.Distinct());
  }
}
