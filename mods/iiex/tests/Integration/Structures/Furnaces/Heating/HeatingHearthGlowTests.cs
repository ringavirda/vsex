using System;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The stock on a reheat furnace's hearth, drawn by each row's temperature.</summary>
public class HeatingHearthGlowTests {
  private static readonly BlockPos Pos = new(0, 16, 0);

  private readonly TestWorld _world = new();
  private readonly BlockEntityHeatingHearth _bed = new();
  private readonly Shape _shape = JsonConvert.DeserializeObject<Shape>(
    File.ReadAllText(
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "furnace",
        "heatinghearth.json"
      )
    )
  )!;

  public HeatingHearthGlowTests() {
    Block block = TestBlocks.Configure(
      new BlockHeatingHearth(),
      "iiex:furnace-heatinghearth-n",
      900,
      ("type", "heatinghearth"),
      ("side", "north")
    );
    JToken glow = BlockHeatingHearth.Definitions("iiex").Single().ToJson()[
      "attributes"
    ]!["heatGlow"]!;
    block.Attributes = new JsonObject(new JObject { ["heatGlow"] = glow });
    block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:furnace/heatinghearth"),
    };
    _bed.Pos = Pos.Copy();
    _bed.Block = block;
    _world.Place(Pos, block, _bed);
    _bed.Initialize(_world.Api);
    _bed.SourceShape = _shape;
  }

  private ItemStack Bloom(float temp) {
    var stack = new ItemStack(
      _world.RegisterItem("iiex:caststock-bloom", 1500f)
    );
    stack.Collectible.SetTemperature(_world.World, stack, temp);
    return stack;
  }

  private void Lay(HearthRows.Row row, float temp) =>
    Assert.True(_bed.TryLoad(row, new DummySlot(Bloom(temp))));

  private void Reheat(HearthRows.Row row, float temp) {
    ItemStack stack = _bed.StockIn(row)!;
    stack.Collectible.SetTemperature(_world.World, stack, temp);
    _bed.MarkDirty();
  }

  private ClientTwin Stand() {
    ClientTwin twin = ClientTwin.Stand(_world, _bed)[0];
    ((BlockEntityHeatingHearth)twin.Twin).SourceShape = _shape;
    return twin;
  }

  private static BlockEntityHeatingHearth Of(ClientTwin twin) =>
    (BlockEntityHeatingHearth)twin.Twin;

  // The glows of the faces drawn for the piece lying in a row.
  private static int[] Glows(
    BlockEntityHeatingHearth bed,
    Shape shape,
    HearthRows.Row row
  ) {
    string[] path = HearthRows.ElementGroup(row).Split('/');
    ShapeElement group = bed.DrawnShape(shape)
      .Elements.Single(el => el.Name == path[0])
      .Children.Single(el => el.Name == path[1]);
    return [.. Faces(group).Select(face => face.Glow).Distinct()];
  }

  private static System.Collections.Generic.IEnumerable<ShapeElementFace> Faces(
    ShapeElement el
  ) =>
    (el.FacesResolved ?? [])
      .Where(face => face is { Enabled: true })
      .Concat((el.Children ?? []).SelectMany(Faces));

  private sealed class AllAt(float temperature) : IGlowsWithHeat {
    public float? HeatOf(string path) => temperature;
  }

  // Fails under: the piles' ore baked as metal, or the stock as a surface.
  [Fact]
  public void The_piles_ore_is_baked_as_a_surface_and_the_stock_as_metal() {
    Shape drawn = HeatShape
      .Read(_shape, _bed.Block, new AllAt(900f))
      .Heated(_shape);
    string[] codes =
    [
      .. drawn
        .Elements.Where(el => el.Name == "Fillings")
        .SelectMany(el => el.Children)
        .SelectMany(Faces)
        .Select(face => face.Texture.TrimStart('#'))
        .Distinct()
        .Order(StringComparer.Ordinal),
    ];

    Assert.Equal(
      ["heat~8~burned", "heat~8~iron5", "heat~8~steel1", "heat~s8~hematite"],
      codes
    );
  }

  // Fails under: the bands left out of the bed's mesh key.
  [Fact]
  public void A_bloom_at_20_and_at_1200_has_two_keys_and_two_glows() {
    Lay(HearthRows.Row.Left, 20f);
    BlockEntityHeatingHearth cold = Of(Stand());
    string coldKey = cold.MeshKey;
    int[] coldGlows = Glows(cold, _shape, HearthRows.Row.Left);

    Reheat(HearthRows.Row.Left, 1200f);
    BlockEntityHeatingHearth hot = Of(Stand());

    Assert.NotEqual(coldKey, hot.MeshKey);
    Assert.Equal([0], coldGlows);
    Assert.Equal([255], Glows(hot, _shape, HearthRows.Row.Left));
  }

  // Fails under: every row answered with the hottest piece's temperature.
  [Fact]
  public void A_hot_row_and_a_cold_one_glow_apart() {
    Lay(HearthRows.Row.Left, 900f);
    Lay(HearthRows.Row.Right, 20f);

    BlockEntityHeatingHearth twin = Of(Stand());

    Assert.Equal([187], Glows(twin, _shape, HearthRows.Row.Left));
    Assert.Equal([0], Glows(twin, _shape, HearthRows.Row.Right));
  }

  // Fails under: the client's redraw on a sync made unconditional, or taken out.
  [Fact]
  public void A_soak_redraws_when_a_piece_crosses_a_band_and_not_within_one() {
    Lay(HearthRows.Row.Left, 710f);
    ClientTwin twin = Stand();
    Of(twin)
      .OnTesselation(
        Substitute.For<ITerrainMeshPool>(),
        Substitute.For<ITesselatorAPI>()
      );
    twin.Sync();
    _world.TakeRedrawMark(Pos);

    Reheat(HearthRows.Row.Left, 740f);
    Assert.True(twin.Sync());
    Assert.False(_world.TakeRedrawMark(Pos));

    Reheat(HearthRows.Row.Left, 900f);
    Assert.True(twin.Sync());
    Assert.True(_world.TakeRedrawMark(Pos));
  }

  // Fails under: the reading before not handed on, so each soak about a band's edge redraws the chunk.
  [Fact]
  public void A_piece_cooled_and_soaked_about_an_edge_is_not_redrawn() {
    Lay(HearthRows.Row.Left, 1065f);
    ClientTwin twin = Stand();
    twin.Sync();
    _world.TakeRedrawMark(Pos);

    foreach (float temp in new[] { 1013f, 1065f, 1013f }) {
      Reheat(HearthRows.Row.Left, temp);
      Assert.True(twin.Sync());
      Assert.False(_world.TakeRedrawMark(Pos));
    }

    Reheat(HearthRows.Row.Left, 980f);
    Assert.True(twin.Sync());
    Assert.True(_world.TakeRedrawMark(Pos));
  }

  // Fails under: the bed parsing a shape of its own.
  [Fact]
  public void The_bed_draws_from_the_shared_shape() {
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<JsonSerializerSettings>())
      .Returns(_ => new Shape { Elements = [] });
    _world
      .Api.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    _bed.SourceShape = null;

    _ = _bed.MeshKey;

    Assert.NotNull(_bed.SourceShape);
    Assert.Same(
      ExMeshCache.SharedShape(_world.Api, ExMeshCache.ShapePathOf(_bed.Block)),
      _bed.SourceShape
    );
  }

  // Fails under: no client tick registered, or the tick not reading the stacks again.
  [Fact]
  public void A_piece_cooling_with_no_sync_is_redrawn_by_the_tick() {
    Lay(HearthRows.Row.Left, 900f);
    ClientTwin twin = Stand();
    string hot = Of(twin).MeshKey;
    twin.Frames(1f, 2);
    _world.TakeRedrawMark(Pos);
    ItemStack stack = Of(twin).StockIn(HearthRows.Row.Left)!;
    stack.Collectible.SetTemperature(_world.ClientApi.World, stack, 20f);

    twin.Frames(1f, 2);

    Assert.True(_world.TakeRedrawMark(Pos));
    Assert.NotEqual(hot, Of(twin).MeshKey);
    Assert.Equal([0], Glows(Of(twin), _shape, HearthRows.Row.Left));
  }

  // Fails under: the tick run on an empty bed.
  [Fact]
  public void The_tick_leaves_an_empty_bed_alone() {
    ClientTwin twin = Stand();
    _world.TakeRedrawMark(Pos);

    twin.Frames(1f, 2);

    Assert.False(_world.TakeRedrawMark(Pos));
  }

  // Fails under: a piece laid on the client not read until the next sync or tick.
  [Fact]
  public void A_piece_laid_on_the_client_glows_at_once() {
    BlockEntityHeatingHearth twin = Of(Stand());

    Assert.True(twin.TryLoad(HearthRows.Row.Left, new DummySlot(Bloom(900f))));

    Assert.Equal([187], Glows(twin, _shape, HearthRows.Row.Left));
  }

  // Fails under: the bed tesselated with the block's own textures, so a marked code finds none.
  [Theory]
  [InlineData(20f)]
  [InlineData(900f)]
  public void A_bed_hot_or_cold_is_tesselated_with_the_heated_textures(
    float temp
  ) {
    Lay(HearthRows.Row.Left, temp);
    BlockEntityHeatingHearth twin = Of(Stand());
    var tesselator = Substitute.For<ITesselatorAPI>();

    twin.OnTesselation(Substitute.For<ITerrainMeshPool>(), tesselator);

    Assert.Equal(
      1,
      tesselator
        .ReceivedCalls()
        .Count(call =>
          call.GetArguments().Any(arg => arg is ITexPositionSource)
        )
    );
  }

  // Fails under: the server taking the rows' heat on a restore.
  [Fact]
  public void A_server_restore_takes_no_heat() {
    Lay(HearthRows.Row.Left, 900f);
    var tree = new TreeAttribute();
    _bed.ToTreeAttributes(tree);

    _bed.FromTreeAttributes(tree, _world.World);

    Assert.Null(
      ((IGlowsWithHeat)_bed).HeatOf(
        HearthRows.ElementGroup(HearthRows.Row.Left)
      )
    );
  }
}
