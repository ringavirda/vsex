using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every lathe job that declares <c>cuts</c> is traced by its feed clip: the tool point stands on each cut at
/// the cut's radius, the tailstock tip seats at the job's length, and frame 0 is the idle pose.</summary>
public class LatheClipJobTests {
  // First cut frame; the wind-in runs from frame 0 to here.
  private const int CutStart = 20;

  // Voxels, for the point and the tailstock.
  private const double Tolerance = 0.01;

  // Degrees, for the handwheel rotations keyed to two decimals.
  private const double AngleTolerance = 0.05;

  // Handle degrees per voxel of Turret offsetX, HandleTop degrees per voxel of TurretTop offsetZ.
  private const double HandleDegrees = 42.857;
  private const double HandleTopDegrees = 90;

  // Block x of the point at Turret offsetX 0, and the point's distance from the spindle axis at TurretTop offsetZ 0.
  private const double PointX = 8.67;
  private const double PointR = 4.48;

  // Block x of the tailstock tip at StaticSpindle offsetX 0 with the barrel wound out, as 12.5 less the piece length.
  private const double SeatX = 12.5;

  private static readonly string[] Channels =
  [
    "OffsetX",
    "OffsetY",
    "OffsetZ",
    "RotationX",
    "RotationY",
    "RotationZ",
    "StretchX",
    "StretchY",
    "StretchZ",
  ];

  private static readonly string[] CutKeyed =
  [
    "Turret.OffsetX",
    "Handle.RotationZ",
    "TurretTop.OffsetZ",
    "HandleTop.RotationZ",
    "StaticSpindle.OffsetX",
    "HandleSpindle.RotationX",
  ];

  private sealed record Cut(double From, double To, double R);

  private sealed record CutJob(
    string Name,
    string Clip,
    double Length,
    List<Cut> Cuts
  );

  private static List<CutJob> CutJobs() =>
    MachiningJobFiles
      .Of("lathe")
      .Where(j => j.Work["cuts"] != null)
      .Select(j => new CutJob(
        $"{j.Input} -> {j.Output}",
        (string)j.Show["clip"]!,
        (double)j.Work["length"]!,
        j.Work["cuts"]!
          .Select(c => new Cut((double)c[0]!, (double)c[1]!, (double)c[2]!))
          .ToList()
      ))
      .ToList();

  private static Shape LoadShape() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "lathe.json"
        )
      )
    )!;

  // Null when the key does not name the channel.
  private static double? Value(
    AnimationKeyFrame key,
    string element,
    string channel
  ) {
    if (!key.Elements.TryGetValue(element, out AnimationKeyFrameElement? e))
      return null;
    return (double?)
      typeof(AnimationKeyFrameElement).GetField(channel)!.GetValue(e);
  }

  private static bool Near(double? a, double b, double tolerance) =>
    a is { } v && Math.Abs(v - b) <= tolerance;

  private static void Check(
    List<string> faults,
    string job,
    int frame,
    string what,
    bool ok,
    string detail
  ) {
    if (!ok)
      faults.Add($"{job} f{frame}: {what} ({detail})");
  }

  private static void CheckJob(
    CutJob job,
    Animation clip,
    Animation idle,
    List<string> faults
  ) {
    List<AnimationKeyFrame> keys = clip
      .KeyFrames.Where(k => k.Frame >= CutStart)
      .OrderBy(k => k.Frame)
      .ToList();
    if (keys.Count == 0 || keys[0].Frame != CutStart)
      faults.Add($"{job.Name}: {clip.Code} has no key at frame {CutStart}");

    AnimationKeyFrame first = clip.KeyFrames.Single(k => k.Frame == 0);
    AnimationKeyFrame rest = idle.KeyFrames.Single(k => k.Frame == 0);
    foreach ((string element, AnimationKeyFrameElement _) in rest.Elements)
      foreach (string channel in Channels) {
        double? want = Value(rest, element, channel);
        if (want == null)
          continue;
        double got = Value(first, element, channel) ?? 0;
        Check(
          faults,
          job.Name,
          0,
          $"{element} {channel} equals idle",
          Near(got, want.Value, Tolerance),
          $"{got:0.###} against {want.Value:0.###}"
        );
      }

    double tip = SeatX - job.Length;
    var points = new List<(int Frame, double X, double R)>();
    foreach (AnimationKeyFrame key in keys) {
      bool carries = true;
      foreach (string name in CutKeyed) {
        string[] part = name.Split('.');
        double? value = Value(key, part[0], part[1]);
        if (value == null) {
          Check(
            faults,
            job.Name,
            key.Frame,
            $"{name} is keyed",
            false,
            "missing"
          );
          carries = false;
        }
      }
      if (!carries)
        continue;

      double o = Value(key, "Turret", "OffsetX")!.Value;
      double tz = Value(key, "TurretTop", "OffsetZ")!.Value;
      double handle = Value(key, "Handle", "RotationZ")!.Value;
      double handleTop = Value(key, "HandleTop", "RotationZ")!.Value;
      double spindle = Value(key, "StaticSpindle", "OffsetX")!.Value;
      double wheel = Value(key, "HandleSpindle", "RotationX")!.Value;
      points.Add((key.Frame, PointX + o, PointR - tz));
      Check(
        faults,
        job.Name,
        key.Frame,
        "Handle rotationZ is 42.857 x o",
        Near(handle, HandleDegrees * o, AngleTolerance),
        $"{handle:0.###} against {HandleDegrees * o:0.###}"
      );
      Check(
        faults,
        job.Name,
        key.Frame,
        "HandleTop rotationZ is 90 x tz",
        Near(handleTop, HandleTopDegrees * tz, AngleTolerance),
        $"{handleTop:0.###} against {HandleTopDegrees * tz:0.###}"
      );
      Check(
        faults,
        job.Name,
        key.Frame,
        "StaticSpindle is 12.5 - length",
        Near(spindle, tip, Tolerance),
        $"{spindle:0.###} against {tip:0.###}"
      );
      Check(
        faults,
        job.Name,
        key.Frame,
        "HandleSpindle rotationX is 180 x StaticSpindle",
        Near(wheel, 180 * spindle, AngleTolerance),
        $"{wheel:0.###} against {180 * spindle:0.###}"
      );
    }
    if (points.Count == 0)
      return;

    Cut start = job.Cuts[0];
    Check(
      faults,
      job.Name,
      CutStart,
      "the key at the first cut frame is the first cut's start",
      Near(points[0].X, start.From, Tolerance)
        && Near(points[0].R, start.R, Tolerance),
      $"point {points[0].X:0.###}, {points[0].R:0.###} against {start.From:0.###}, {start.R:0.###}"
    );

    foreach (Cut cut in job.Cuts) {
      bool begins = points.Any(p =>
        Near(p.X, cut.From, Tolerance) && Near(p.R, cut.R, Tolerance)
      );
      bool ends = points.Any(p =>
        Near(p.X, cut.To, Tolerance) && Near(p.R, cut.R, Tolerance)
      );
      Check(
        faults,
        job.Name,
        0,
        $"a key puts the point at the cut's start x {cut.From}, r {cut.R}",
        begins,
        "none"
      );
      Check(
        faults,
        job.Name,
        0,
        $"a key puts the point at the cut's end x {cut.To}, r {cut.R}",
        ends,
        "none"
      );
    }

    for (int i = 1; i < points.Count; i++) {
      var (frame, x, r) = points[i];
      var (_, px, pr) = points[i - 1];
      if (Math.Abs(x - px) <= Tolerance)
        continue;
      bool onCut = job.Cuts.Any(c =>
        Near(r, c.R, Tolerance)
        && Near(pr, c.R, Tolerance)
        && Math.Min(c.From, c.To) - Tolerance <= Math.Min(x, px)
        && Math.Max(x, px) <= Math.Max(c.From, c.To) + Tolerance
      );
      bool level = Near(r, pr, Tolerance);
      Check(
        faults,
        job.Name,
        frame,
        "the point travels along a cut or level in air",
        onCut || level,
        $"x {px:0.###} to {x:0.###} at r {pr:0.###} to {r:0.###}"
      );
    }
  }

  // Fails while a clip's keys do not trace its job (mutant: Near returning true for the point radius check on
  // a cut key, or a TurretTop offsetZ on a back-out key moved off the level of its traverse).
  [Fact]
  public void Each_cut_job_s_feed_clip_traces_its_cuts() {
    Shape shape = LoadShape();
    Animation idle = shape.Animations.Single(a => a.Code == "idle");
    List<CutJob> jobs = CutJobs();
    Assert.NotEmpty(jobs);

    var faults = new List<string>();
    foreach (CutJob job in jobs) {
      Animation? clip = shape.Animations.SingleOrDefault(a =>
        a.Code == job.Clip
      );
      if (clip == null)
        faults.Add($"{job.Name}: the lathe shape has no clip {job.Clip}");
      else
        CheckJob(job, clip, idle, faults);
    }

    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }
}
