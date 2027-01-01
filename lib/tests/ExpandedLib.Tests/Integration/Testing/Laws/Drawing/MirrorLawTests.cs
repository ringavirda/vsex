using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary><see cref="MirrorLaw"/> names a shape, boxes, a layout and poses that are not the drawn hand's
/// reflected.</summary>
public class MirrorLawTests {
  // Fails when Layout passes an unmirrored box or door, a reach or a differing key, or faults a true reflection.
  [Fact]
  [PlantedDefect(typeof(MirrorLaw), nameof(MirrorLaw.Layout))]
  public void A_layout_that_is_no_reflection_is_named() {
    var drawn = JObject.Parse(
      """
      { "stages": 1, "cells": [
        { "at": [0, 0, 2], "selection": [ { "box": [0, 0, 0, 16, 16, 4] } ] },
        { "at": [0, 0, 0], "reach": [] },
        { "at": [0, 1, 0], "doors": [ { "control": "hatch", "shut": [ [0, 0, 0, 16, 16, 4] ] } ] }
      ] }
      """
    );
    var reflection = (JObject)drawn.DeepClone();
    reflection["cells"]![0]!["at"]![2] = -2;
    reflection["cells"]![0]!["selection"]![0]!["box"] = new JArray(
      0,
      0,
      12,
      16,
      16,
      16
    );
    reflection["cells"]![2]!["doors"]![0]!["shut"]![0] = new JArray(
      0,
      0,
      12,
      16,
      16,
      16
    );
    Assert.EndsWith(
      "has a reach",
      Assert.Single(MirrorLaw.Layout(drawn, reflection, MirrorLaw.Z))
    );

    var copy = (JObject)drawn.DeepClone();
    copy["stages"] = 2;
    Assert.Collection(
      MirrorLaw.Layout(drawn, copy, MirrorLaw.Z),
      f =>
        Assert.Equal("the schema, controls, stages or moving parts differ", f),
      f => Assert.EndsWith("differs", f),
      f => Assert.EndsWith("has a reach", f),
      f => Assert.EndsWith("differs", f)
    );
  }

  // Fails when UnlikePoses passes a stretch that differs, or faults an equal one written another way.
  [Fact]
  [PlantedDefect(typeof(MirrorLaw), nameof(MirrorLaw.UnlikePoses))]
  public void A_pose_stretched_otherwise_on_the_other_hand_is_named() {
    var drawn = JObject.Parse(
      """
      { "Plate": { "offsetX": 1, "stretchX": 1, "stretchY": 1, "stretchZ": 0.75 } }
      """
    );
    var reflection = JObject.Parse(
      """
      { "Plate": { "offsetX": -1, "stretchX": 1.0, "stretchY": 1, "stretchZ": 0.75 } }
      """
    );
    Assert.Empty(MirrorLaw.UnlikePoses(drawn, reflection, "cycle 0"));

    reflection["Plate"]!["stretchZ"] = 0.5;
    Assert.Equal(
      "cycle 0 Plate: stretchZ differs",
      Assert.Single(MirrorLaw.UnlikePoses(drawn, reflection, "cycle 0"))
    );
  }

  // Fails when Shape passes an unmoved element, a face left on its side, an unmirrored keyframe, another clip or
  // another texture size, or faults a true reflection.
  [Fact]
  [PlantedDefect(typeof(MirrorLaw), nameof(MirrorLaw.Shape))]
  public void A_shape_that_is_no_reflection_is_named() {
    JObject drawn = Plate();
    JObject reflection = PlateMirrored();
    Assert.Empty(MirrorLaw.Shape(drawn, reflection, MirrorLaw.X));

    var unmoved = (JObject)reflection.DeepClone();
    unmoved["elements"]![0]!["from"] = new JArray(0, 0, 0);
    unmoved["elements"]![0]!["to"] = new JArray(4, 2, 16);
    Assert.Contains(
      "rest /Plate: the box differs",
      MirrorLaw.Shape(drawn, unmoved, MirrorLaw.X)
    );

    var unswapped = (JObject)reflection.DeepClone();
    unswapped["elements"]![0]!["faces"] = drawn["elements"]![0]![
      "faces"
    ]!.DeepClone();
    Assert.Equal(
      [
        "rest /Plate: the east face differs",
        "cycle 0 /Plate: the east face differs",
      ],
      MirrorLaw.Shape(drawn, unswapped, MirrorLaw.X)
    );

    var unposed = (JObject)reflection.DeepClone();
    unposed["animations"]![0]!["keyframes"]![0]!["elements"]!["Plate"]![
      "offsetX"
    ] = 1;
    Assert.Equal(
      [
        "cycle 0 /Plate: the box differs",
        "cycle 0 /Plate: the east face's corners or texels differ",
      ],
      MirrorLaw.Shape(drawn, unposed, MirrorLaw.X)
    );

    var otherwise = (JObject)reflection.DeepClone();
    otherwise["textureWidth"] = 32;
    otherwise["animations"]![0]!["quantityframes"] = 60;
    Assert.Equal(
      [
        "the document's keys beside elements and animations differ",
        "clip cycle differs",
      ],
      MirrorLaw.Shape(drawn, otherwise, MirrorLaw.X)
    );
  }

  // Fails when Boxes passes a shape that is only a copy or lacks a box, or faults a true reflection.
  [Fact]
  [PlantedDefect(typeof(MirrorLaw), nameof(MirrorLaw.Boxes))]
  public void Boxes_that_are_no_reflection_are_named() {
    JObject drawn = Plate();
    JObject reflection = PlateMirrored();
    Assert.Empty(MirrorLaw.Boxes(drawn, reflection, MirrorLaw.X));

    Assert.Single(MirrorLaw.Boxes(drawn, drawn, MirrorLaw.X));

    var twice = (JObject)reflection.DeepClone();
    ((JArray)twice["elements"]!).Add(twice["elements"]![0]!.DeepClone());
    Assert.Single(MirrorLaw.Boxes(drawn, twice, MirrorLaw.X));
  }

  // A plate at the west side of its cell with one face to the east, moved a voxel east by its clip.
  private static JObject Plate() =>
    JObject.Parse(
      """
      { "textureWidth": 16, "elements": [
        { "name": "Plate", "from": [0, 0, 0], "to": [4, 2, 16],
          "faces": { "east": { "texture": "#iron", "uv": [0, 0, 16, 2] } } }
      ], "animations": [
        { "code": "cycle", "quantityframes": 30, "keyframes": [
          { "frame": 0, "elements": { "Plate": { "offsetX": 1 } } }
        ] }
      ] }
      """
    );

  private static JObject PlateMirrored() =>
    JObject.Parse(
      """
      { "textureWidth": 16, "elements": [
        { "name": "Plate", "from": [12, 0, 0], "to": [16, 2, 16],
          "faces": { "west": { "texture": "#iron", "uv": [16, 0, 0, 2] } } }
      ], "animations": [
        { "code": "cycle", "quantityframes": 30, "keyframes": [
          { "frame": 0, "elements": { "Plate": { "offsetX": -1 } } }
        ] }
      ] }
      """
    );
}
