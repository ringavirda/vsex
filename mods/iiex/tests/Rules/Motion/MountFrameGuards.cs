using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A machine draws the piece a job yields in the frame of the piece it took: where each mounted pair sits,
/// the two pieces' drawn boxes share a centre and the odd axis of their sizes.</summary>
[Collection(SharedIiex.Name)]
public class MountFrameGuards(SharedIiex shared) {
  private static readonly Assembly Iiex = typeof(IiexConfig).Assembly;

  // Voxels. The centres of a blank and its finished piece differ by their own proportions, never by a frame.
  private const float CentreTolerance = 0.5f;

  private static Dictionary<string, string> ShapeFiles() {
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

  private static (Vector3 Centre, int Odd)? Placed(
    MachineKind kind,
    MachineKindStep step,
    string item,
    Dictionary<string, string> files
  ) {
    MachineMount? mount = kind.Mounts.FirstOrDefault(m =>
      string.Equals(m.Item, item, StringComparison.OrdinalIgnoreCase)
    );
    string? name = mount?.Anchor ?? step.Anchor;
    MachineAnchor? anchor = kind.Anchors.FirstOrDefault(a => a.Name == name);
    if (anchor is null || !files.TryGetValue(item, out string? path))
      return null;
    (float[] lo, float[] hi) = DrawnFootprint.SolidBox(path);
    float[] matrix = MachineAnchors.Compose(
      anchor,
      new Vec3f(),
      null,
      0f,
      null,
      mount?.Rotation ?? Vector3.Zero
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
    float[] min =
    [
      .. Enumerable.Range(0, 3).Select(i => corners.Min(c => c[i])),
    ];
    float[] max =
    [
      .. Enumerable.Range(0, 3).Select(i => corners.Max(c => c[i])),
    ];
    float[] size = [.. Enumerable.Range(0, 3).Select(i => max[i] - min[i])];
    int odd = Enumerable
      .Range(0, 3)
      .MaxBy(i => System.Math.Abs(size[i] - (size.Sum() - size[i]) / 2f));
    return (
      new Vector3(
        (min[0] + max[0]) / 2f,
        (min[1] + max[1]) / 2f,
        (min[2] + max[2]) / 2f
      ),
      odd
    );
  }

  /// <summary>What is wrong with a job's output mounted against its input.</summary>
  /// <param name="kind">The machine kind's code the lines name.</param>
  /// <param name="job">The job as <c>input -&gt; output</c>.</param>
  /// <param name="input">The input's centre in voxels and the index of its odd axis.</param>
  /// <param name="output">The output's centre and odd axis.</param>
  /// <returns>One line for centres apart by more than half a voxel and one for different odd axes; empty when the
  /// pair shares its frame.</returns>
  public static IReadOnlyList<string> FrameFaults(
    string kind,
    string job,
    (Vector3 Centre, int Odd) input,
    (Vector3 Centre, int Odd) output
  ) {
    var faults = new List<string>();
    float off = (input.Centre - output.Centre).Length();
    if (off > CentreTolerance)
      faults.Add($"{kind} {job}: centres {off:0.##} voxels apart");
    if (input.Odd != output.Odd)
      faults.Add($"{kind} {job}: odd axis {input.Odd} then {output.Odd}");
    return faults;
  }

  // Fails when a pair whose centres drift or whose odd axis turns passes as one frame (mutant: FrameFaults returns an
  // empty list).
  [Fact]
  [PlantedDefect(typeof(MountFrameGuards), nameof(FrameFaults))]
  public void A_pair_off_its_frame_is_named() {
    Assert.Empty(
      FrameFaults(
        "k",
        "a -> b",
        (new Vector3(1, 2, 3), 0),
        (new Vector3(1, 2, 3.4f), 0)
      )
    );
    Assert.Equal(
      ["k a -> b: centres 2 voxels apart", "k a -> b: odd axis 0 then 2"],
      FrameFaults(
        "k",
        "a -> b",
        (new Vector3(1, 2, 3), 0),
        (new Vector3(1, 2, 5), 2)
      )
    );
  }

  // Fails when an item's mount turns it off its input's frame (mutant: the "outputTurn" removed from the pinion's
  // shaper job, the shaped chock's anchor rotation zeroed).
  [Fact]
  public void Every_job_output_mounts_in_its_inputs_frame() {
    Assert.NotNull(shared.World);
    Dictionary<string, string> files = ShapeFiles();
    var findings = new List<string>();
    int checkedPairs = 0;
    foreach (
      MachineKind kind in Premise.NotEmpty(
        TestKinds.All.Where(k =>
          k.Code.StartsWith("iiex:", StringComparison.Ordinal)
        ),
        "iiex machine kinds"
      )
    )
      foreach (MachiningJob job in TestCuts.Shipped.All) {
        if (kind.StepOf(job.Step) is not { } step)
          continue;
        if (
          Placed(kind, step, job.Input, files) is not { } input
          || Placed(kind, step, job.Output, files) is not { } output
        )
          continue;
        checkedPairs++;
        findings.AddRange(
          FrameFaults(kind.Code, $"{job.Input} -> {job.Output}", input, output)
        );
      }
    Assert.True(checkedPairs >= 20, $"only {checkedPairs} mounted pairs found");
    Assert.Empty(findings);
  }
}
