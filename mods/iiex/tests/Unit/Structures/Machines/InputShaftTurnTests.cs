using System;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shaper;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The input shaft each alpha machine draws turns once for one turn of the line it couples to: the degrees a
/// frame its clip keys it, times the frames the machine's own frame function plays for one turn of the line.</summary>
public class InputShaftTurnTests {
  private const float Probe = 0.1f;

  /// <summary>Frames a frame function plays for one turn of its input, read at a small angle.</summary>
  /// <param name="frame">The machine's frame function, from a signed angle in radians to a frame.</param>
  /// <param name="clipFrames">Frames in the clip the function wraps at.</param>
  private static float FramesPerTurn(Func<float, float> frame, int clipFrames) {
    float f = frame(Probe);
    if (f > clipFrames / 2f)
      f -= clipFrames;
    return MathF.Abs(f) * 2f * MathF.PI / Probe;
  }

  /// <summary>Degrees a frame the clip keys <paramref name="element"/> to turn.</summary>
  private static float DegreesPerFrame(
    string shape,
    string clip,
    string element
  ) {
    var json = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          shape + ".json"
        )
      )
    );
    JToken animation = json["animations"]!.Single(a =>
      (string?)a["code"] == clip
    );
    JToken[] keys = [.. animation["keyframes"]!];
    JToken first = keys[0]["elements"]![element]!;
    JToken last = keys[^1]["elements"]![element]!;
    float span = (float)keys[^1]["frame"]! - (float)keys[0]["frame"]!;
    float turned = new[] { "rotationX", "rotationY", "rotationZ" }
      .Select(axis =>
        MathF.Abs(((float?)last[axis] ?? 0f) - ((float?)first[axis] ?? 0f))
      )
      .Max();
    return turned / span;
  }

  // Fails when a machine's frame function plays the clip for more or fewer frames than a turn of its line (mutants: the
  // shaper's or the drill's CycleFramesPerTurn set to the clip's length; the lathe's FramesPerNodeTurn doubled).
  [Theory]
  [InlineData("lathe", "cycle", "Shaft2")]
  [InlineData("rollingmill", "cycle", "ShaftDown")]
  [InlineData("nailcutter", "drive", "Shaft")]
  [InlineData("boltcutter", "drive", "PortShaft")]
  [InlineData("riveter", "drive", "Shaft1")]
  [InlineData("drillingpress", "cycle", "Shaft2")]
  [InlineData("shaper", "cycle", "Shaft2")]
  public void The_input_shaft_turns_once_for_a_turn_of_the_line(
    string shape,
    string clip,
    string element
  ) {
    float framesPerTurn = shape switch {
      "lathe" => FramesPerTurn(
        a => LathePose.TrainFrame(a, 1f),
        (int)LathePose.CycleFrames
      ),
      "rollingmill" => FramesPerTurn(MillPose.CycleFrame, MillPose.CycleFrames),
      "nailcutter" or "boltcutter" or "riveter" => FramesPerTurn(
        a =>
          BenchDrive.Frame(a, 1f, BlockEntityFastenerBench.StrokeRadOf(shape)),
        (int)BenchDrive.ClipFrames
      ),
      "drillingpress" => FramesPerTurn(
        a =>
          HeldToolPose.CycleFrame(
            a,
            1,
            0f,
            EnumAxis.Z,
            BlockEntityDrillingPress.CycleFramesPerTurn,
            90
          ),
        90
      ),
      _ => FramesPerTurn(
        a =>
          HeldToolPose.CycleFrame(
            a,
            1,
            0f,
            EnumAxis.X,
            BlockEntityShaper.CycleFramesPerTurn,
            60
          ),
        60
      ),
    };

    Assert.Equal(
      360f,
      DegreesPerFrame(shape, clip, element) * framesPerTurn,
      0.5f
    );
  }

  // Fails when the shear's shaft is drawn at another angle than its line's (mutant: the first of TurningRatios 2), or its
  // clip turns the shaft too.
  [Theory]
  [InlineData("shear")]
  [InlineData("shearmirror")]
  public void The_shears_shaft_turns_once_for_a_turn_of_the_line(string hand) {
    var (world, shear, _) = ShearStationTests.Shear(hand: hand);
    using (world) {
      shear.DrawTrain(world.World, Probe, 1f);

      Assert.Equal(
        float.RadiansToDegrees(Probe),
        MathF.Abs(
          MathF.IEEERemainder(
            shear
              .DrawnMotion()
              .Offsets.Single(o => o.Element == "Shaft")
              .Degrees.Z,
            360f
          )
        ),
        0.01f
      );
    }
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          hand + ".json"
        )
      )
    );
    Assert.All(
      shape["animations"]!.SelectMany(a => a["keyframes"]!),
      key => Assert.Null(key["elements"]!["Shaft"])
    );
  }

  // Fails when the helve's cam ring is posed a different angle from the line's (mutant: PhaseAt doubles the angle).
  [Fact]
  public void The_cam_ring_turns_once_for_a_turn_of_the_line() =>
    Assert.Equal(Probe, BlockEntityBellyHelve.PhaseAt(Probe, 1), 0.001f);
}
