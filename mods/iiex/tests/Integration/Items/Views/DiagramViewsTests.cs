using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The diagram, the charging box and the twin-tub blower's frame computed views, dumped for extools' <c>item-views</c> when
/// <c>EX_ITEM_VIEWS</c> names a folder.</summary>
[Collection(SharedIiex.Name)]
public class DiagramViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private static readonly string[] Items =
  [
    "iiex:diagram-molten-canal",
    "iiex:diagram-furnace-blast",
    "iiex:diagram-item-plate",
    "iiex:diagram-strokecounter",
    "iiex:chargingbox",
    "iiex:furnace-twintubblower-n",
  ];

  // Fails when the diagram or the blower frame is undefined, computes no views, or is not written to the dump folder.
  [Fact]
  public void The_diagram_and_the_blower_frame_compute_their_views() {
    foreach (string code in Items) {
      var location = new AssetLocation(code);
      CollectibleObject collectible = code.StartsWith(
        "iiex:furnace-",
        StringComparison.Ordinal
      )
        ? _world.World.GetBlock(location)
        : _world.World.GetItem(location);
      Assert.True(collectible.Id != 0, $"{code} is not defined");
      ItemViewSet? computed = ItemViews.Compute(_world.Api, collectible);
      Assert.True(computed != null, $"{code} computed no views");
      ItemViewSet views = computed! with {
        Gui = collectible.GuiTransform,
        TpHand = collectible.TpHandTransform,
        Ground = collectible.GroundTransform,
        IdleClip =
          computed.IdleClip
          ?? collectible.HeldRightTpIdleAnimation
          ?? collectible.HeldRightReadyAnimation,
      };
      string? path = ViewDump.Write(_world, "", code, collectible, views);
      Assert.True(
        path != null
          || Environment.GetEnvironmentVariable(ViewDump.DefaultVariable)
            is not { Length: > 0 },
        $"{code} was not written"
      );
    }
  }

  // Fails when a sheet's drawing is turned more than 45 degrees from upright in the inventory slot, in third person or
  // in first: its top is the shape's -z, and the sheet is read looking along the seraph's -x or from the eye.
  [Theory]
  [InlineData("iiex:diagram-molten-canal")]
  [InlineData("iiex:diagram-item-plate")]
  [InlineData("iiex:diagram-strokecounter")]
  public void The_drawing_reads_upright_in_every_view(string code) {
    var item = _world.World.GetItem(new AssetLocation(code));
    ViewGroup group = ViewGates.GroupOf(_world, item)!;
    Vec3d top = new(0, 0, -1);
    Mat4 slot = ViewMatrices.Slot(group.Gui, false);
    Vec3d onSlot = slot.Apply(top) - slot.Apply(new Vec3d());
    var tilts = new List<(string, double)>
    {
      (
        "the slot",
        Angle(new Vec3d(onSlot.X, onSlot.Y, 0), new Vec3d(0, -1, 0))
      ),
    };
    foreach (bool firstPerson in new[] { false, true }) {
      SeraphPose pose = SeraphPose.At(
        _world.Api,
        ViewGates.HeldClip(_world, group.Held, firstPerson)
      );
      Mat4 hand = firstPerson
        ? ViewMatrices.HandFp(group.Hand, pose)
        : ViewMatrices.Hand(group.Hand, pose);
      Vec3d sight = new(1, 0, 0);
      if (firstPerson) {
        sight =
          hand.Apply(new Vec3d(0.5, 0, 0.5))
          - new Vec3d(0, ViewMatrices.EyeHeight, 0);
      }
      Vec3d unit = sight / sight.Length();
      Vec3d onHand = hand.Apply(top) - hand.Apply(new Vec3d());
      Vec3d ahead = new(0, 1, 0);
      tilts.Add(
        (
          firstPerson ? "first person" : "third person",
          Angle(Flatten(onHand, unit), Flatten(ahead, unit))
        )
      );
    }
    string[] turned =
    [
      .. tilts
        .Where(t => t.Item2 > 45)
        .Select(t => $"{t.Item2:F1} degrees from upright in {t.Item1}"),
    ];
    Assert.True(
      turned.Length == 0,
      $"{code}'s drawing is {string.Join(", ", turned)}"
    );
  }

  // Fails when the hand's grip point, the shape point that lands on the hand, lies outside the lowest quarter of the
  // sheet's height in third person or in first: the sheet's top is the shape's -z, so its lower rim is the high z.
  [Theory]
  [InlineData("iiex:diagram-molten-canal")]
  [InlineData("iiex:diagram-item-plate")]
  [InlineData("iiex:diagram-strokecounter")]
  public void The_sheet_is_gripped_by_its_lower_rim_in_both_holds(string code) {
    var item = _world.World.GetItem(new AssetLocation(code));
    ViewGroup group = ViewGates.GroupOf(_world, item)!;
    double[] z = ViewGates.Corners(group.Box).Select(c => c.Z * 16).ToArray();
    double low = z.Min(),
      high = z.Max();
    var outside = new List<string>();
    foreach (bool firstPerson in new[] { false, true }) {
      SeraphPose pose = SeraphPose.At(
        _world.Api,
        ViewGates.HeldClip(_world, group.Held, firstPerson)
      );
      double grip = ViewGates.GripPoint(group.Hand, pose)[2];
      if (grip < high - 0.25 * (high - low) || grip > high) {
        outside.Add(
          $"{(firstPerson ? "first" : "third")} person at z {grip:F2} of {low:F2}..{high:F2}"
        );
      }
    }
    Assert.True(
      outside.Count == 0,
      $"{code} is not gripped by its lower rim: {string.Join(", ", outside)}"
    );
  }

  private static Vec3d Flatten(Vec3d v, Vec3d unit) =>
    v - unit * (v.X * unit.X + v.Y * unit.Y + v.Z * unit.Z);

  private static double Angle(Vec3d a, Vec3d b) =>
    Math.Acos(
      Math.Clamp(
        (a.X * b.X + a.Y * b.Y + a.Z * b.Z) / (a.Length() * b.Length()),
        -1,
        1
      )
    )
    * 180
    / Math.PI;
}
