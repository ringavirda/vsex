using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A hot charge pile draws glowing, and hot fuel as embers.</summary>
public class ChargePileGlowTests {
  private const string Coke = "game:coke";
  private const string Pig = "iiex:metalchunk-pigiron";

  // The cupola's lowest pile over one block of `code` at `temp` C.
  private static BlockEntityChargePile PileAt(string code, float temp) {
    var rig = new CupolaRig(charge: -1);
    rig.Furnace.ShaftColumns.Values.Single()
      .Push(code, rig.Furnace.ChargeUnitsPerBlock, temp, default);
    rig.Furnace.SyncChargeBlocks();
    BlockEntityChargePile pile = Enumerable
      .Range(0, rig.Furnace.ChimneyTopY)
      .Select(y => rig.PileAtLocal(0, y, 0))
      .First(p => p != null)!;
    pile.OnColumnChanged();
    return pile;
  }

  // Fails when the block light reads the live column instead of the glow the last redraw stored (mutant: GetLightHsv
  // reads pile.GlowLightLevel): the column is emptied after the refresh and the light still answers the stored value.
  [Fact]
  public void The_block_light_answers_the_stored_glow_and_not_the_live_column() {
    var rig = new CupolaRig(charge: -1);
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.Single();
    column.Push(Pig, rig.Furnace.ChargeUnitsPerBlock, 1400f, default);
    rig.Furnace.SyncChargeBlocks();
    BlockEntityChargePile pile = Enumerable
      .Range(0, rig.Furnace.ChimneyTopY)
      .Select(y => rig.PileAtLocal(0, y, 0))
      .First(p => p != null)!;
    pile.OnColumnChanged();
    byte stored = pile.LitGlow;
    column.Take(column.TotalUnits);
    var accessor = Substitute.For<IBlockAccessor>();
    accessor.GetBlockEntity(pile.Pos).Returns(pile);

    byte[] hsv = new BlockChargePile().GetLightHsv(accessor, pile.Pos);

    Assert.True(stored > 0);
    Assert.Equal(0, pile.GlowLightLevel);
    Assert.Equal(new byte[] { 8, 7, stored }, hsv);
  }

  // Fails when the stripes carry no heat (mutant: GlowingSlabsOf leaves Band at 0).
  [Theory]
  [InlineData(500f, 0)]
  [InlineData(1000f, 10)]
  [InlineData(1400f, 16)]
  public void A_pile_stripe_takes_the_band_of_its_heat(float temp, int band) {
    BlockEntityChargePile pile = PileAt(Coke, temp);

    Assert.Equal(band, pile.RenderSlabs.Single().Band);
  }

  // Fails when hot coke keeps its own texture (mutant: HeatOfSlab passes fuel false), metal takes the ember one (fuel
  // true for all), ore is baked as metal (metal true for all) or coke embers too soon (HeatGlow's EmberC 500).
  [Theory]
  [InlineData(Coke, 1000f, "heat~ember~coke", 237, true)]
  [InlineData(Coke, 700f, "heat~f4~coke", 87, false)]
  [InlineData(Pig, 1400f, "heat~16~coke", 255, false)]
  [InlineData(Pig, 300f, "coke", 0, false)]
  [InlineData("iiex:ironburden", 1400f, "heat~s16~coke", 255, false)]
  public void A_stripe_is_drawn_by_its_heat_and_coke_as_embers(
    string code,
    float temp,
    string texture,
    int glow,
    bool embers
  ) {
    BlockChargePile.ChargeBandSlab slab = PileAt(code, temp)
      .RenderSlabs.Single();
    var shape = new Shape {
      Elements =
      [
        new ShapeElement
        {
          FacesResolved = [new ShapeElementFace { Texture = "coke" }],
        },
      ],
    };

    ShapeElementFace face = BlockChargePile
      .HeatOfSlab(slab)
      .Heated(shape)
      .Elements[0]
      .FacesResolved[0];

    Assert.Equal(texture, face.Texture);
    Assert.Equal(glow, face.Glow);
    Assert.Equal(embers, BlockChargePile.DrawsAsEmbers(slab));
  }

  // Stands in for the client's assets and tesselator over a shape of one element of `element`, its faces in
  // `texture`, and returns the list each tesselated shape is added to.
  internal static List<Shape> Draws(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    string element,
    string texture
  ) {
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(_ => new Shape {
        Elements =
        [
          new ShapeElement
          {
            Name = element,
            FacesResolved = [new ShapeElementFace { Texture = texture }],
          },
        ],
      });
    capi.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    var drawn = new List<Shape>();
    tesselator
      .When(t =>
        t.TesselateShape(
          Arg.Any<string>(),
          Arg.Any<Shape>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>(),
          Arg.Any<Vec3f>(),
          Arg.Any<int>(),
          Arg.Any<byte>(),
          Arg.Any<byte>(),
          Arg.Any<int?>(),
          Arg.Any<string[]>()
        )
      )
      .Do(call => {
        drawn.Add(call.ArgAt<Shape>(1));
        call[2] = new MeshData(4, 6);
      });
    return drawn;
  }

  // Fails when the mesh is keyed without its heat (mutant: heat.Key out of OnTesselation's key) or built from the
  // cold shape (mutant: the Heated call out).
  [Fact]
  public void A_pile_is_tesselated_once_a_band_in_the_band_s_texture() {
    var rig = new CupolaRig(charge: -1);
    rig.Furnace.ShaftColumns.Values.Single()
      .Push(Coke, rig.Furnace.ChargeUnitsPerBlock, 700f, default);
    rig.Furnace.SyncChargeBlocks();
    BlockEntityChargePile pile = Enumerable
      .Range(0, rig.Furnace.ChimneyTopY)
      .Select(y => rig.PileAtLocal(0, y, 0))
      .First(p => p != null)!;
    pile.Block.Shape = new CompositeShape {
      Base = new AssetLocation("game:block/basic/cube"),
    };
    pile.Api = rig.World.ClientApi;
    var tesselator = Substitute.For<ITesselatorAPI>();
    List<Shape> drawn = Draws(
      rig.World.ClientApi,
      tesselator,
      BlockChargePile.CokeElement,
      "coke"
    );
    ReflectionHelpers.SetField(
      pile,
      "_renderSlabs",
      new BlockChargePile.ChargeBandSlab[]
      {
        new(Coke, default, 0f, 0.25f, 4),
        new(Coke, default, 0.25f, 0.5f, 6),
        new(Coke, default, 0.5f, 0.75f, 4),
      }
    );

    pile.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);

    Assert.Equal(
      ["heat~f4~coke", "heat~f6~coke"],
      drawn.Select(s => s.Elements[0].FacesResolved[0].Texture)
    );
  }

  // Fails when a broken pile leaves its light (mutant: the GlowRelight.Clear call of BlockEntityChargePile.OnBlockRemoved
  // removed).
  [Fact]
  public void A_broken_hot_pile_takes_its_light_out() {
    BlockEntityChargePile pile = PileAt(Pig, 1400f);
    byte lit = pile.LitGlow;
    Assert.True(lit > 0);
    IBlockAccessor accessor = pile.Api.World.BlockAccessor;
    accessor.ClearReceivedCalls();

    pile.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(accessor, lit, pile.Pos);
    Assert.Equal(0, pile.LitGlow);
  }
}
