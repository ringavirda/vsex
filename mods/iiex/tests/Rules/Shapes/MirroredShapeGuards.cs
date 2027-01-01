using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The other hand's shape and layout of each drawing in <see cref="Pairs"/> are the drawing reflected
/// across a plane of the principal cell, x = 8 or z = 8: every element's corners and every face's texels, at rest
/// and at each keyframe of each clip, every cell and box of the layout, a moving part's included, and everything a
/// reflection leaves alone as it stands. The drawings in <see cref="ShapesAlone"/> have no layout, and the casing
/// kinds in <see cref="Twins"/> need no second file, being each other's reflection in x = 8 as drawn.</summary>
[GuardOf(typeof(MirrorLaw), nameof(MirrorLaw.Shape))]
[GuardOf(typeof(MirrorLaw), nameof(MirrorLaw.Layout))]
[GuardOf(typeof(MirrorLaw), nameof(MirrorLaw.Boxes))]
public class MirroredShapeGuards {
  private const int X = MirrorLaw.X;
  private const int Z = MirrorLaw.Z;

  /// <summary>Each drawing, the file of its other hand and the axis the mirror plane is normal to.</summary>
  public static TheoryData<string, string, int> Pairs =>
    new()
    {
      { "mpenergy/breastwheel", "mpenergy/breastwheel-mirror", Z },
      { "mpenergy/breastwheellarge", "mpenergy/breastwheellarge-mirror", Z },
      { "furnace/twintubblower", "furnace/twintubblowermirror", X },
      { "forming/lathe", "forming/lathemirror", X },
      { "forming/shaper", "forming/shapermirror", X },
      { "forming/nailcutter", "forming/nailcuttermirror", X },
      { "forming/shear", "forming/shearmirror", X },
      { "furnace/puddlinghearth", "furnace/puddlinghearthmirror", X },
      { "furnace/puddlingfirebox", "furnace/puddlingfireboxmirror", X },
      { "furnace/puddlingroof", "furnace/puddlingroofmirror", X },
    };

  /// <summary>As <see cref="Pairs"/>, for drawings that are shapes only.</summary>
  public static TheoryData<string, string, int> ShapesAlone =>
    new()
    {
      { "furnace/casingoff", "furnace/casingoffmirror", X },
      { "furnace/casingventoff", "furnace/casingventoffmirror", X },
      { "furnace/casingtopoff", "furnace/casingtopoffmirror", X },
      { "furnace/casingendtop", "furnace/casingendtopmirror", X },
      { "furnace/casingrodonly", "furnace/casingrodonlymirror", X },
    };

  /// <summary>The shape each casing kind is drawn with and the one whose boxes are its reflection in x = 8, which
  /// is the same file for a kind that is its own.</summary>
  public static TheoryData<string, string> Twins =>
    new()
    {
      { "casing", "casing" },
      { "casingvent", "casingvent" },
      { "casingtop", "casingtop" },
      { "casingtopnorod", "casingtopnorod" },
      { "casingend", "casingend" },
      { "casingcornere", "casingcornerw" },
      { "casingcornertope", "casingcornertopw" },
    };

  private static (JObject Drawn, JObject Mirror) Read(
    string folder,
    string name,
    string opposite
  ) {
    string at = Path.Combine(RepoPaths.Assets("iiex"), folder);
    return (
      JObject.Parse(File.ReadAllText(Path.Combine(at, name + ".json"))),
      JObject.Parse(File.ReadAllText(Path.Combine(at, opposite + ".json")))
    );
  }

  [Theory]
  [MemberData(nameof(Pairs))]
  [MemberData(nameof(ShapesAlone))]
  public void The_mirrored_shape_is_the_drawing_reflected(
    string name,
    string opposite,
    int axis
  ) {
    var (drawn, mirror) = Read("shapes", name, opposite);
    var faults = MirrorLaw.Shape(drawn, mirror, axis);
    Assert.True(faults.Count == 0, Report(faults));
  }

  [Theory]
  [MemberData(nameof(Pairs))]
  public void The_mirrored_layout_is_the_drawing_reflected(
    string name,
    string opposite,
    int axis
  ) {
    var (drawn, mirror) = Read("layouts", name, opposite);
    var faults = MirrorLaw.Layout(drawn, mirror, axis);
    Assert.True(faults.Count == 0, Report(faults));
  }

  [Theory]
  [MemberData(nameof(Twins))]
  public void The_twin_casing_is_the_drawing_reflected_in_its_boxes(
    string name,
    string opposite
  ) {
    var (drawn, twin) = Read("shapes/furnace", name, opposite);
    var faults = MirrorLaw.Boxes(drawn, twin, X);
    Assert.True(faults.Count == 0, Report(faults));
  }

  private static string Report(List<string> faults) =>
    $"{faults.Count} faults:\n" + string.Join("\n", faults.Take(20));
}
