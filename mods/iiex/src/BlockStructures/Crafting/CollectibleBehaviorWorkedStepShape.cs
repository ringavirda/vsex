using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Crafting;

/// <summary>
/// Draws a half-worked vice blank as the shape its route's completed steps name: in hand, on the ground, in a
/// container display and on a machine, wherever the item's model is asked for. A blank no step has worked, or whose
/// route names no shape so far, is drawn as its own shape.
/// </summary>
[CollectibleBehaviorRegister]
public class CollectibleBehaviorWorkedStepShape(CollectibleObject collObj)
  : CollectibleBehavior(collObj),
    IContainedMeshSource {
  private readonly Dictionary<string, MultiTextureMeshRef> _meshes = [];
  private readonly Dictionary<string, TongPose?> _poses = [];
  private IWorldAccessor? _world;
  private ICoreClientAPI? _capi;

  /// <summary>The shape a stack is drawn from.</summary>
  /// <param name="world">The world whose grid recipes name the stack's route.</param>
  /// <param name="stack">The blank; null for none.</param>
  /// <returns>The <see cref="CraftStep.Shape"/> of the latest step of the stack's route that its
  /// <see cref="WorkProgress.StepKey"/> says is complete and that names one; null for a stack no step
  /// has worked, one no route takes, or a route that names none so far. The route is the stack's
  /// <see cref="WorkProgress.RouteKey"/> when it carries one, else the first route that takes it.</returns>
  public static string? ShapeOf(IWorldAccessor world, ItemStack? stack) {
    int reached = WorkProgress.Step(stack?.Attributes);
    return reached <= 0
      ? null
      : ViceRoutes.Sequence(ViceRoutes.For(world, stack))?.ShapeBefore(reached);
  }

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    _world = api.World;
    _capi = api as ICoreClientAPI;
  }

  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    if (ShapeOf(capi.World, itemstack) is not { } shape) {
      TongViews.Hold(collObj, null);
      return;
    }
    if (!_meshes.TryGetValue(shape, out MultiTextureMeshRef? mesh)) {
      if (Tesselate(capi, shape, capi.ItemTextureAtlas) is not { } data)
        return;
      mesh = capi.Render.UploadMultiTextureMesh(data);
      _meshes[shape] = mesh;
      _poses[shape] = TongViews.PoseOf(data);
    }
    renderinfo.ModelRef = mesh;
    TongViews.Hold(collObj, _poses.GetValueOrDefault(shape));
  }

  public MeshData GenMesh(
    ItemSlot slot,
    ITextureAtlasAPI targetAtlas,
    BlockPos atBlockPos
  ) {
    string? shape = _world == null ? null : ShapeOf(_world, slot.Itemstack);
    shape ??= (collObj as Item)?.Shape?.Base?.ToString();
    return _capi == null || shape == null
      ? new MeshData()
      : Tesselate(_capi, shape, targetAtlas) ?? new MeshData();
  }

  public string GetMeshCacheKey(ItemSlot slot) =>
    $"{collObj.Code}|{(_world == null ? null : ShapeOf(_world, slot.Itemstack))}";

  public override void OnUnloaded(ICoreAPI api) {
    foreach (MultiTextureMeshRef mesh in _meshes.Values)
      mesh.Dispose();
    _meshes.Clear();
    _poses.Clear();
    base.OnUnloaded(api);
  }

  private static MeshData? Tesselate(
    ICoreClientAPI capi,
    string location,
    ITextureAtlasAPI atlas
  ) {
    Shape? shape = ExMeshCache.LoadShape(
      capi,
      new AssetLocation(location)
        .WithPathPrefixOnce("shapes/")
        .WithPathAppendixOnce(".json")
    );
    if (shape == null)
      return null;
    capi.Tesselator.TesselateShape(
      "worked step " + location,
      shape,
      out MeshData mesh,
      new StageTextures(atlas, shape)
    );
    return mesh;
  }

  // The shape's own textures on the atlas the mesh is for, inserting the ones the atlas does not hold yet.
  private sealed class StageTextures(ITextureAtlasAPI atlas, Shape shape)
    : ITexPositionSource {
    public Size2i AtlasSize => atlas.Size;

    public TextureAtlasPosition this[string textureCode] =>
      shape.Textures.TryGetValue(textureCode, out AssetLocation? path)
      && atlas.GetOrInsertTexture(path, out _, out TextureAtlasPosition? pos)
        ? pos
        : atlas.UnknownTexturePosition;
  }
}

/// <summary>Attaches <see cref="CollectibleBehaviorWorkedStepShape"/> to the blanks of the vice routes that name a
/// shape.</summary>
public static class WorkedStepShapes {
  /// <summary>Attaches the behaviour to each collectible a vice route takes whose sequence has a step with a shape,
  /// when it does not carry it. Run from <c>AssetsFinalize</c> on both sides, and again on a client once the level is
  /// loaded.</summary>
  /// <param name="api">The server or client API whose world holds the collectibles.</param>
  /// <returns>How many collectibles gained the behaviour.</returns>
  public static int Attach(ICoreAPI api) {
    int attached = 0;
    foreach (Job job in JobRegistry.Shared.JobsOf(ViceRoutes.Machine)) {
      JobStack piece = job.Piece;
      if (
        ViceRoutes.Sequence(job.Id) is not { } sequence
        || sequence.Steps.All(s => s.Shape == null)
      )
        continue;
      EnumItemClass type =
        piece.Type == "block" ? EnumItemClass.Block : EnumItemClass.Item;
      var code = new AssetLocation(piece.Code);
      foreach (
        CollectibleObject blank in api.World.Collectibles.Where(c =>
          c.Code != null
          && c.ItemClass == type
          && WildcardUtil.Match(code, c.Code, piece.AllowedVariants)
        )
      ) {
        if (
          blank.GetCollectibleBehavior<CollectibleBehaviorWorkedStepShape>(
            false
          ) != null
        )
          continue;
        var behavior = new CollectibleBehaviorWorkedStepShape(blank);
        behavior.Initialize(new JsonObject(new JObject()));
        behavior.OnLoaded(api);
        blank.CollectibleBehaviors = [.. blank.CollectibleBehaviors, behavior];
        attached++;
      }
    }
    return attached;
  }
}
