using System.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Arms a fake client api so that tesselating an item asks its texture source for the code "side",
/// and reports the atlas path that lookup resolved to.</summary>
internal static class TextureSourceProbe {
  public static readonly AssetLocation Own = new("iiex:textures/item/own");
  public static readonly AssetLocation FromShape = new(
    "iiex:textures/item/shape"
  );

  public static void Arm(ICoreClientAPI capi) {
    capi.BlockTextureAtlas[Arg.Any<AssetLocation>()]
      .Returns(new TextureAtlasPosition());
    capi.TesselatorManager.GetCachedShape(Arg.Any<AssetLocation>())
      .Returns(new Shape { Textures = new() { ["side"] = FromShape } });
    capi.Tesselator.When(x =>
        x.TesselateItem(
          Arg.Any<Item>(),
          out Arg.Any<MeshData>(),
          Arg.Any<ITexPositionSource>()
        )
      )
      .Do(ci => {
        _ = ci.Arg<ITexPositionSource>()["side"];
        ci[1] = new MeshData(2, 2) { VerticesCount = 0 };
      });
  }

  /// <summary>Gives an item a shape whose "side" texture is <see cref="FromShape"/>, and its own "side"
  /// texture <see cref="Own"/> when <paramref name="ownTexture"/> is set.</summary>
  public static void Dress(Item item, bool ownTexture) {
    item.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:item/probe"),
    };
    item.Textures = new();
    if (ownTexture)
      item.Textures["side"] = new CompositeTexture(Own) {
        Baked = new BakedCompositeTexture { BakedName = Own },
      };
  }

  public static AssetLocation? Resolved(ICoreClientAPI capi) =>
    capi
      .BlockTextureAtlas.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "get_Item")
      .Select(c => (AssetLocation)c.GetArguments()[0]!)
      .LastOrDefault();
}
