using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;

/// <summary>The puddling chimney top's casting kit. Carried in the hand it draws as the four plates and the bracket
/// stacked; in the slot, on the ground and in the mould it draws as cast.</summary>
[ItemRegister]
public class ItemCastChimneyTop : Item {
  /// <summary>The item code, without a domain.</summary>
  public const string Code = "cast-puddlingchimneytop";

  /// <summary>Whether the kit draws as the carried stack for <paramref name="target"/>: the third-person main and off
  /// hand, which first person also draws through.</summary>
  public static bool DrawsStacked(EnumItemRenderTarget target) =>
    target is EnumItemRenderTarget.HandTp or EnumItemRenderTarget.HandTpOff;

  private MultiTextureMeshRef? _stacked;

  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    if (!DrawsStacked(target))
      return;
    _stacked ??= BuildStacked(capi);
    if (_stacked != null)
      renderinfo.ModelRef = _stacked;
  }

  private MultiTextureMeshRef? BuildStacked(ICoreClientAPI capi) {
    Shape? shape = ExMeshCache.LoadShape(
      capi,
      new AssetLocation($"iiex:shapes/item/{Code}-held.json")
    );
    if (shape == null)
      return null;
    capi.Tesselator.TesselateShape(this, shape, out MeshData mesh);
    return capi.Render.UploadMultiTextureMesh(mesh);
  }

  public override void OnUnloaded(ICoreAPI api) {
    _stacked?.Dispose();
    _stacked = null;
    base.OnUnloaded(api);
  }
}
