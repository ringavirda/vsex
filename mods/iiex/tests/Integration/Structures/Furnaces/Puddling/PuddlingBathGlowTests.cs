using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;
using static IronIndustryExpanded.Tests.PuddlingTapTests;
using CoreHeatTextures = ExpandedLib.Rendering.HeatTextures;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling bath, liquid and set, drawn and lit by its temperature.</summary>
public class PuddlingBathGlowTests {
  private static Rig Bath(float temp) {
    Rig rig = Stood();
    Assert.True(rig.Bed.TryFettle());
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(rig.Bed.TryChargePig(row));
    Assert.True(rig.Bed.MeltDown(1f));
    Heat(rig, temp);
    return rig;
  }

  private static ShapeElementFace[] BathFaces(Shape drawn) =>
    Faces(drawn, PuddlingHearthLayout.BathElement);

  private static ShapeElementFace[] Faces(Shape drawn, params string[] parts) =>
    [
      .. ExShapeElements
        .Pruned(drawn, parts)
        .Elements.SelectMany(group => group.Children)
        .SelectMany(el => el.FacesResolved)
        .Where(face => face is { Enabled: true }),
    ];

  // Fails under: Bath taken off the declaration, or the set bath left in the liquid's texture.
  [Fact]
  public void A_set_bath_at_710_draws_set_iron_dull_red() {
    Rig rig = Bath(710f);
    rig.Bed.FreezeBath();
    Shape source = HearthShape();

    ShapeElementFace[] faces = BathFaces(rig.Furnace.DrawnShape(source));

    Assert.NotEmpty(faces);
    Assert.All(faces, face => Assert.Equal(87, face.Glow));
    Assert.All(faces, face => Assert.Equal("heat~s4~bathset", face.Texture));
    Assert.Equal(
      "game:block/metal/sheet-plain/iron5",
      source.Textures["bathset"].ToString()
    );
    int iron = unchecked((int)0xFF000000) | (101 << 16) | (91 << 8) | 86;
    int hot = CoreHeatTextures.Shade([iron], 4)[0];
    Assert.True(((hot >> 16) & 0xFF) >= 1.5 * ((hot >> 8) & 0xFF));
  }

  // Fails under: Bath or Boil taken off the declaration.
  [Theory]
  [InlineData(0.9f, PuddlingHearthLayout.BathElement)]
  [InlineData(0.5f, PuddlingHearthLayout.BoilElement)]
  public void A_worked_bath_glows_at_its_own_heat(float carbon, string part) {
    Rig rig = Bath(1476f);
    ReflectionHelpers.SetField(rig.Bed, "_carbon", carbon);

    ShapeElementFace[] faces = Faces(
      rig.Furnace.DrawnShape(HearthShape()),
      part
    );

    Assert.False(rig.Bed.ShowsSkin);
    Assert.NotEmpty(faces);
    Assert.All(faces, face => Assert.Equal(255, face.Glow));
    Assert.All(faces, face => Assert.StartsWith("heat~s", face.Texture));
  }

  private static ShapeElementFace[] SkinFaces(Rig rig, float carbon) {
    ReflectionHelpers.SetField(rig.Bed, "_carbon", carbon);
    ReflectionHelpers.SetField(
      rig.Bed,
      "_stirAge",
      IiexValues.PuddlingStirHoldHours * 0.6f
    );
    return Faces(
      rig.Furnace.DrawnShape(HearthShape()),
      carbon > PuddlingHearthLayout.BoilRisingCarbon
        ? PuddlingHearthLayout.SkinLowElements
        : PuddlingHearthLayout.SkinElements
    );
  }

  // The baths are the settled chambers of the least stack and of a full one.
  // Fails under: Skin taken off the declaration, the skin at the bath's own heat, or 500 or 400 C under it.
  [Theory]
  [InlineData(1426f, 0.9f)]
  [InlineData(1426f, 0.5f)]
  [InlineData(1470.8f, 0.9f)]
  [InlineData(1470.8f, 0.5f)]
  public void The_skin_of_a_settling_bath_glows_orange(
    float bathC,
    float carbon
  ) {
    int band = HeatGlow.Band(1000f);

    ShapeElementFace[] faces = SkinFaces(Bath(bathC), carbon);

    Assert.NotEmpty(faces);
    Assert.All(
      faces,
      face => Assert.Equal(HeatGlow.Vertex(HeatGlow.BandTemp(band)), face.Glow)
    );
    Assert.All(
      faces,
      face => Assert.Equal($"heat~s{band}~andesite", face.Texture)
    );
  }

  // Fails under: the skin at the bath's own heat.
  [Theory]
  [InlineData(20f)]
  [InlineData(950f)]
  public void The_skin_over_a_cold_bath_does_not_glow(float temp) {
    ShapeElementFace[] faces = SkinFaces(Bath(temp), 0.5f);

    Assert.NotEmpty(faces);
    Assert.All(faces, face => Assert.Equal(0, face.Glow));
    Assert.All(
      faces,
      face => Assert.Equal("andesite", face.Texture.TrimStart('#'))
    );
  }

  // Fails under: the key without the bands.
  [Fact]
  public void The_bath_rekeys_across_a_band_and_not_within_one() {
    string At(float temp) => Bath(temp).Furnace.MeshKey;

    Assert.NotEqual(At(710f), At(1300f));
    Assert.Equal(At(705f), At(745f));
  }

  // Fails under: IsFrozen left out of the hearth's mesh key.
  [Fact]
  public void A_set_bath_keys_apart_from_a_liquid_one() {
    Rig rig = Bath(710f);
    string liquid = rig.Furnace.MeshKey;

    rig.Bed.FreezeBath();

    Assert.NotEqual(liquid, rig.Furnace.MeshKey);
  }

  // Fails under: the set bath giving no light through the open door.
  [Fact]
  public void A_set_bath_lights_an_open_door_as_a_liquid_one_does() {
    Rig rig = Bath(1100f);
    ReflectionHelpers.SetProperty(rig.Furnace, "MainDoorOpen", true);
    byte liquid = rig.Furnace.GlowLightLevel;
    Assert.True(liquid > 0);

    rig.Bed.FreezeBath();

    Assert.Equal(liquid, rig.Furnace.GlowLightLevel);
  }

  // Fails under: no relight in CoolingTick.
  [Fact]
  public void An_idle_set_bath_cools_its_light_out_through_an_open_door() {
    Rig rig = Bath(1400f);
    rig.Furnace.ToggleMain();
    Assert.Equal(24, rig.Furnace.LitGlow);

    rig.Furnace.GetBehavior<BEBehaviorProductionMachine>()
      .StartProductionTick();

    for (int i = 0; i < 2000 && rig.Furnace.InternalTemperature > 21f; i++) {
      rig.World.AdvanceHours(0.05);
      rig.World.FireBlockEntityTicks(1f);
    }
    rig.World.AdvanceHours(GlowHold.Hours + 0.01);
    rig.World.FireBlockEntityTicks(1f);

    Assert.True(rig.Bed.IsFrozen);
    Assert.InRange(rig.Furnace.InternalTemperature, 0f, 21f);
    Assert.Equal(0, rig.Furnace.LitGlow);
  }

  // Fails under: the hearth tesselated with the block's own textures, or parsing a shape of its own.
  [Theory]
  [InlineData(20f)]
  [InlineData(900f)]
  public void The_hearth_hot_or_cold_is_tesselated_from_the_shared_shape(
    float temp
  ) {
    Rig rig = Bath(temp);
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(_ => HearthShape());
    var capi = rig.World.ClientApi;
    capi.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    rig.Furnace.Api = capi;
    rig.Furnace.SourceShape = null;
    var tesselator = Substitute.For<ITesselatorAPI>();

    rig.Furnace.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);

    Assert.Contains(
      tesselator.ReceivedCalls(),
      call =>
        call.GetArguments() is [string name, ..]
        && name == "puddling hearth"
        && call.GetArguments().Any(arg => arg is ITexPositionSource)
    );
    Assert.Same(
      ExMeshCache.SharedShape(capi, ExMeshCache.ShapePathOf(rig.Furnace.Block)),
      rig.Furnace.SourceShape
    );
  }

  // Fails under: the mesh built from the live bed instead of the one its heat was read over.
  [Fact]
  public void A_bed_that_moves_on_during_a_redraw_is_built_as_it_was_read() {
    Rig rig = Bath(900f);
    var capi = rig.World.ClientApi;
    var cache = new Dictionary<string, object>();
    // The mesh cache is asked between the reading and the build.
    capi.ObjectCache.Returns(_ => {
      ReflectionHelpers.SetField(rig.Bed, "_carbon", 0.5f);
      return cache;
    });
    rig.Furnace.Api = capi;
    var tesselator = Substitute.For<ITesselatorAPI>();

    rig.Furnace.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);

    Assert.Equal(BathPhase.Boil, rig.Bed.Phase);
    Shape drawn = tesselator
      .ReceivedCalls()
      .SelectMany(call => call.GetArguments())
      .OfType<Shape>()
      .Single();
    ShapeElementFace[] faces = BathFaces(drawn);
    Assert.NotEmpty(faces);
    Assert.All(faces, face => Assert.True(face.Glow > 0));
  }

  // Fails under: a face of the shape left in the lava texture.
  [Fact]
  public void The_hearth_shape_names_no_lava() {
    string text = File.ReadAllText(
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "furnace",
        "puddlinghearth.json"
      )
    );

    Assert.DoesNotContain("lava", text);
  }
}
