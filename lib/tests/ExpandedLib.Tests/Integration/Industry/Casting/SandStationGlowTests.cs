using System;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>The sand station's block light: its cell glows from the liquid metal in the cavity.</summary>
[Collection("WorldState")]
public class SandStationGlowTests : IDisposable {
  public void Dispose() => JobRegistry.Shared.Clear();

  private static SandStationScene Poured(float temperature) {
    SandStationScene scene = SandStationScene.Build();
    scene.World.World.Side.Returns(EnumAppSide.Server);
    scene.Molten.SetCapacity(100);
    scene.Molten.PushMetalRaw(
      100,
      SandStationScene.Metal,
      temperature,
      scene.World.World
    );
    return scene;
  }

  private static byte LightAt(SandStationScene scene) =>
    scene.Entity.Block.GetLightHsv(scene.World.Accessor, scene.Entity.Pos)[2];

  // Fails when the station's tick does not publish the glow, or BlockSandStation.GetLightHsv does not read it.
  [Fact]
  public void Liquid_metal_in_the_cavity_lights_the_block_in_its_step() {
    SandStationScene scene = Poured(1300f);
    Assert.Equal(0, LightAt(scene));

    ReflectionHelpers.Invoke(scene.Entity, "OnServerTick", 1f);

    Assert.True(HeatGlow.Light(1300f) > 0);
    Assert.Equal(HeatGlow.Light(1300f), LightAt(scene));
  }

  // Fails when the published glow is left out of the station's tree.
  [Fact]
  public void The_published_glow_is_saved_with_the_station() {
    SandStationScene scene = Poured(1300f);
    ReflectionHelpers.Invoke(scene.Entity, "OnServerTick", 1f);
    var tree = new TreeAttribute();
    scene.Entity.ToTreeAttributes(tree);

    SandStationScene loaded = SandStationScene.Build();
    loaded.Entity.FromTreeAttributes(tree, loaded.World.World);

    Assert.Equal(HeatGlow.Light(1300f), LightAt(loaded));
  }
}
