using System;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast anvil's declared view inputs: its block kind and the slot rotations of the face plate and the key.</summary>
[Collection(SharedIiex.Name)]
public class AnvilPartViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private double[] Rotation(string code) =>
    _world.World.GetItem(new AssetLocation(code)).Attributes!["itemViews"]![
      "guiRotation"
    ]!
      .AsArray()
      .Select(n => n.AsDouble())
      .ToArray();

  // Fails when the plate loses its declared slot rotation, which shows its top to the viewer.
  [Fact]
  public void The_face_plate_declares_its_slot_rotation() {
    Assert.Equal([149d, 54d, 0d], Rotation("iiex:anvilface-iron"));
  }

  // Fails when the key loses its declared slot rotation.
  [Fact]
  public void The_key_declares_its_slot_rotation() {
    Assert.Equal([45d, -30d, 0d], Rotation("iiex:anvilkey"));
  }

  // Fails when a cast anvil state stops declaring the multicell kind.
  [Theory]
  [InlineData("iiex:castanvil-bare")]
  [InlineData("iiex:castanvil-iron")]
  public void The_cast_anvil_declares_the_multicell_kind(string code) {
    Block block = _world.World.GetBlock(new AssetLocation(code));
    Assert.Equal(
      "multicell",
      block.Attributes?["itemViews"]?["kind"]?.AsString()
    );
  }
}
