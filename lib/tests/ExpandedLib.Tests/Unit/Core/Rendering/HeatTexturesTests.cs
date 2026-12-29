using System.Collections.Generic;
using ExpandedLib.Rendering;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The texture source a heated shape is tesselated with.</summary>
public class HeatTexturesTests {
  private readonly int[] _cold =
  [
    unchecked((int)0xFF000000) | (101 << 16) | (91 << 8) | 86,
    unchecked((int)0xFF202020),
  ];

  private readonly List<int[]> _made = [];
  private AssetLocation? _inserted;
  private bool _room = true;

  private ICoreClientAPI Client(TextureAtlasPosition hot) {
    var capi = Substitute.For<ICoreClientAPI>();
    var bitmap = Substitute.For<IBitmap>();
    bitmap.Pixels.Returns(_cold);
    bitmap.Width.Returns(2);
    bitmap.Height.Returns(1);
    capi.BlockTextureAtlas.LoadCompositeBitmap(
        Arg.Any<AssetLocationAndSource>()
      )
      .Returns(bitmap);
    capi.BlockTextureAtlas.GetOrInsertTexture(
        Arg.Any<AssetLocation>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<CreateTextureDelegate>(),
        Arg.Any<float>()
      )
      .Returns(call => {
        _inserted = call.Arg<AssetLocation>();
        _made.Add(call.Arg<CreateTextureDelegate>()().Pixels);
        call[2] = hot;
        return _room;
      });
    return capi;
  }

  // Fails under: the atlas given the cold pixels, or another band's.
  [Fact]
  public void The_atlas_is_given_the_shaded_pixels() {
    ICoreClientAPI capi = Client(new TextureAtlasPosition());

    HeatTextures.TextureAt(capi, new AssetLocation("game:iron"), 4);

    int[] made = Assert.Single(_made);
    Assert.Equal(HeatTextures.ShadeMetal(_cold, 4), made);
    Assert.NotEqual(_cold, made);
    Assert.Equal("exlib:heat-metal/game/iron-4", _inserted!.ToString());
  }

  // Fails under: a surface baked as metal, or kept under the metal's key.
  [Fact]
  public void A_surface_is_given_the_multiplied_pixels() {
    ICoreClientAPI capi = Client(new TextureAtlasPosition());

    HeatTextures.TextureAt(
      capi,
      new AssetLocation("game:iron"),
      4,
      surface: true
    );

    int[] made = Assert.Single(_made);
    Assert.Equal(HeatTextures.Shade(_cold, 4), made);
    Assert.NotEqual(HeatTextures.ShadeMetal(_cold, 4), made);
    Assert.Equal("exlib:heat/game/iron-4", _inserted!.ToString());
  }

  // Fails under: an item's textures not read, an unmarked code of a source with no fallback left unknown or heated,
  // or a marked code that cannot be heated passed on with its mark.
  [Fact]
  public void A_collectible_s_source_heats_marked_codes_and_takes_the_rest_cold() {
    var hot = new TextureAtlasPosition();
    var unknown = new TextureAtlasPosition();
    var fallback = new TextureAtlasPosition();
    ICoreClientAPI capi = Client(hot);
    capi.BlockTextureAtlas.UnknownTexturePosition.Returns(unknown);
    var item = new Item {
      Textures = new Dictionary<string, CompositeTexture> {
        ["iron"] = new(new AssetLocation("game:iron")),
      },
    };
    ITexPositionSource alone = HeatTextures.ForCollectible(
      capi,
      item,
      null,
      null
    );

    Assert.Same(hot, alone["heat~4~iron"]);
    Assert.Equal("exlib:heat-metal/game/iron-4", _inserted!.ToString());
    Assert.Same(hot, alone["heat~s4~iron"]);
    Assert.Equal("exlib:heat/game/iron-4", _inserted!.ToString());
    Assert.Same(hot, alone["iron"]);
    Assert.Equal("exlib:heat/game/iron-0", _inserted!.ToString());
    Assert.Same(unknown, alone["heat~4~none"]);
    var plain = Substitute.For<ITexPositionSource>();
    plain["none"].Returns(fallback);
    Assert.Same(
      fallback,
      HeatTextures.ForCollectible(capi, item, null, plain)["heat~4~none"]
    );
  }

  // Fails under: a marked code passed to the block's source, the shape's texture or the block's "all" not read,
  // an unmarked code heated, or a full atlas answered with nothing.
  [Fact]
  public void A_marked_code_takes_its_texture_heated_and_the_rest_stay() {
    var hot = new TextureAtlasPosition();
    ICoreClientAPI capi = Client(hot);
    var tesselator = Substitute.For<ITesselatorAPI>();
    var plain = Substitute.For<ITexPositionSource>();
    var block = new Block {
      Textures = new Dictionary<string, CompositeTexture> {
        ["iron"] = new(new AssetLocation("game:iron")),
      },
    };
    tesselator.GetTextureSource(block).Returns(plain);
    var shape = new Shape {
      Textures = new() { ["bath"] = new AssetLocation("game:bath") },
    };
    var cold = new TextureAtlasPosition();
    plain["iron"].Returns(cold);

    ITexPositionSource source = HeatTextures.For(
      capi,
      block,
      shape,
      tesselator
    );

    Assert.Same(cold, source["iron"]);
    Assert.Null(_inserted);
    Assert.Same(hot, source["heat~4~iron"]);
    Assert.Equal("exlib:heat-metal/game/iron-4", _inserted!.ToString());
    Assert.Same(hot, source["heat~14~bath"]);
    Assert.Equal("exlib:heat-metal/game/bath-14", _inserted!.ToString());
    block.Textures.Remove("iron");
    block.Textures["all"] = new(new AssetLocation("game:every"));
    Assert.Same(hot, source["heat~1~iron"]);
    Assert.Equal("exlib:heat-metal/game/every-1", _inserted!.ToString());
    _room = false;
    plain["iron"].Returns(cold);
    Assert.Same(cold, source["heat~4~iron"]);
  }

  // Fails under: the ember mark answered with the fuel's own texture, or the fuel's texture kept where the game has
  // the ember.
  [Fact]
  public void An_ember_code_takes_the_game_s_ember_texture() {
    ICoreClientAPI capi = Client(new TextureAtlasPosition());
    var embers = new TextureAtlasPosition();
    capi.BlockTextureAtlas.Positions.Returns([embers]);
    var ember = new Block {
      Textures = new Dictionary<string, CompositeTexture> {
        ["all"] = new(new AssetLocation("game:ember")) {
          Baked = new BakedCompositeTexture { TextureSubId = 0 },
        },
      },
    };
    capi.World.GetBlock(new AssetLocation("game", "ember")).Returns(ember);
    var plain = Substitute.For<ITexPositionSource>();

    ITexPositionSource source = HeatTextures.ForCollectible(
      capi,
      new Block(),
      null,
      plain
    );

    Assert.Same(embers, source["heat~ember~coke"]);
  }

  // Fails under: a fuel under the embers' heat shaded as a surface, which leaves coal darker than it lies cold, or its
  // green and blue rising with its red, or the first band's share left out, which leaves it near black.
  [Fact]
  public void Coal_reddens_band_by_band_up_to_the_embers() {
    int[] coal = [unchecked((int)0xFF141312)];
    int[] ember = [unchecked((int)0xFF710B00)];
    int red = 0x14;
    for (int band = 1; !HeatGlow.Embers(band); band++) {
      int pixel = HeatTextures.ShadeFuel(coal, ember, band)[0];
      int now = (pixel >> 16) & 0xFF;
      Assert.InRange(now, red + 1, 0x71);
      Assert.InRange((pixel >> 8) & 0xFF, 0x0B, 0x13);
      Assert.InRange(pixel & 0xFF, 0x00, 0x12);
      Assert.Equal(0xFF, pixel >>> 24);
      Assert.True(
        band > 1 || now >= 2 * 0x14,
        $"the first band's red is {now}"
      );
      red = now;
    }
    Assert.Equal(coal, HeatTextures.ShadeFuel(coal, ember, 0));
  }

  // Fails under: the fuel mark answered as a surface's, the ember's pixels not loaded, or no fall back to the surface
  // where the game has no ember.
  [Fact]
  public void A_fuel_code_takes_its_texture_turned_toward_the_embers() {
    var hot = new TextureAtlasPosition();
    ICoreClientAPI capi = Client(hot);
    var bitmap = Substitute.For<IBitmap>();
    int[] embers = [unchecked((int)0xFF710B00), unchecked((int)0xFFFF2000)];
    bitmap.Pixels.Returns(embers);
    capi.BlockTextureAtlas.LoadCompositeBitmap(
        Arg.Is<AssetLocationAndSource>(at => at.Path == "ember")
      )
      .Returns(bitmap);
    var block = new Block {
      Textures = new Dictionary<string, CompositeTexture> {
        ["coal"] = new(new AssetLocation("game:coal")),
      },
    };
    ITexPositionSource source = HeatTextures.ForCollectible(
      capi,
      block,
      null,
      null
    );

    capi.World.GetBlock(new AssetLocation("game", "ember"))
      .Returns((Block?)null);
    Assert.Same(hot, source["heat~f4~coal"]);
    Assert.Equal("exlib:heat/game/coal-4", _inserted!.ToString());

    var ember = new Block {
      Textures = new Dictionary<string, CompositeTexture> {
        ["all"] = new(new AssetLocation("game:ember")),
      },
    };
    capi.World.GetBlock(new AssetLocation("game", "ember")).Returns(ember);
    Assert.Same(hot, source["heat~f4~coal"]);
    Assert.Equal("exlib:heat-fuel/game/coal-4", _inserted!.ToString());
    Assert.Equal(HeatTextures.ShadeFuel(_cold, embers, 4), _made[^1]);
  }

  // Fails under: the item's textures asked cold, the band's glow not written, or a cold item taken the hot way.
  [Fact]
  public void An_item_s_mesh_takes_its_heated_textures_and_glow() {
    var hot = new TextureAtlasPosition();
    ICoreClientAPI capi = Client(hot);
    var tesselator = Substitute.For<ITesselatorAPI>();
    ITexPositionSource? textures = null;
    tesselator
      .When(t =>
        t.TesselateItem(
          Arg.Any<Item>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(call => {
        textures = call.ArgAt<ITexPositionSource>(2);
        var made = new MeshData(4, 6, false, true, true, true) {
          VerticesCount = 1,
        };
        made.Flags[0] = 200;
        call[1] = made;
      });
    var item = new Item {
      Code = new AssetLocation("test", "bar"),
      Textures = new Dictionary<string, CompositeTexture> {
        ["iron"] = new(new AssetLocation("game:iron")),
      },
    };

    Assert.Equal(
      200,
      HeatTextures.MeshOf(capi, tesselator, item, 500f)!.Flags[0]
    );
    MeshData mesh = HeatTextures.MeshOf(capi, tesselator, item, 710f)!;

    Assert.Same(hot, textures!["iron"]);
    Assert.Equal("exlib:heat-metal/game/iron-4", _inserted!.ToString());
    Assert.Equal(87, mesh.Flags[0]);
  }
}
