using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Storage;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Shear;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Machines.Stock;

/// <summary>
/// A piece of rolling stock, drawn at the gauge it has been worked to, shortened by the share of its strokes a
/// fastener bench has worked, and not drawn in the hand while the local player feeds a bench. Meshes are cached by
/// geometry (<see cref="StockMesh.CacheKey"/>) and strokes done.
/// </summary>
[ItemRegister]
public class ItemStockPiece : Item, IContainedMeshSource, IStoredSize {
  private readonly Dictionary<string, MultiTextureMeshRef> _meshes = [];
  private readonly Dictionary<string, TongPose?> _poses = [];

  /// <summary>Degrees Celsius stock melts at; held here as a declared melting point prints a smelting line.</summary>
  public const float MeltingPointC = 1500f;

  /// <summary>The heat a fire takes the piece to at most, and twice the heat it can be worked at.</summary>
  public override float GetMeltingPoint(
    IWorldAccessor world,
    ISlotProvider cookingSlotsProvider,
    ItemSlot inputSlot
  ) => MeltingPointC;

  /// <summary>The name of a piece the mill has rolled, <c>Rolled bar (Wrought iron)</c>, whatever its code; an unrolled
  /// piece keeps its item's own name.</summary>
  public override string GetHeldItemName(ItemStack itemStack) =>
    WorkPiece.FromStack(itemStack) is { Family: not null }
      ? Lang.Get("iiex:item-rolledbar", Lang.Get("material-iron"))
      : base.GetHeldItemName(itemStack);

  /// <summary>A bloom joins a pile only at its base gauge; one the mill has begun to roll matches no recipe, nor does
  /// a piece a fastener bench has part worked.</summary>
  public override bool MatchesForCrafting(
    ItemStack inputStack,
    IRecipeBase recipe,
    IRecipeIngredient ingredient
  ) =>
    base.MatchesForCrafting(inputStack, recipe, ingredient)
    && (
      api is null
      || BlockEntityFastenerBench.PartWorkedBench(inputStack) is null
    )
    && (
      WorkPiece.FromStack(inputStack) is not { Form.Name: "bloom" } piece
      || StockMesh.IsBaseState(piece)
    );

  /// <summary>A piece the grid joins comes out at the mean heat of the pieces used, one each; cold pieces leave no
  /// temperature on it.</summary>
  public override void OnCreatedByCrafting(
    ItemSlot[] allInputSlots,
    ItemSlot outputSlot,
    IRecipeBase byRecipe
  ) {
    base.OnCreatedByCrafting(allInputSlots, outputSlot, byRecipe);
    if (outputSlot.Itemstack is not { } output)
      return;
    StockHeat.Set(
      api.World,
      output,
      StockHeat.Mean(
        api.World,
        allInputSlots.Select(s => (s.Itemstack, s.Empty ? 0 : 1))
      )
    );
  }

  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);

    TongPose? pose = null;
    if (Drawable(itemstack) is { } piece) {
      int done = StrokesDone(itemstack);
      // Cached on geometry and strokes alone, never on anything else belonging to the stack.
      string key = $"{StockMesh.CacheKey(piece)}|{done}";
      if (!_meshes.TryGetValue(key, out MultiTextureMeshRef? mesh)) {
        if (MeshFor(capi, piece) is { } data) {
          MeshData drawn = Worked(data, done);
          _meshes[key] = mesh = capi.Render.UploadMultiTextureMesh(drawn);
          _poses[key] = TongViews.PoseOf(drawn);
        }
      }
      if (mesh != null) {
        renderinfo.ModelRef = mesh;
        pose = _poses.GetValueOrDefault(key);
      }
    }
    TongViews.Hold(this, pose);
    HeldFeed.Blank(target, Environment.TickCount64, renderinfo);
  }

  // The piece to draw from its own mesh; null when it is exactly its base shape.
  private WorkPiece? Drawable(ItemStack stack) =>
    WorkPiece.FromStack(stack) is { } piece
    && (!StockMesh.IsPlainMesh(piece) || LengthKept(StrokesDone(stack)) < 1f)
      ? piece
      : null;

  private static int StrokesDone(ItemStack stack) =>
    stack.Attributes?.GetInt(BlockEntityFastenerBench.StrokesDoneKey) ?? 0;

  private float LengthKept(int done) =>
    ItemBenchStock.LengthKept(
      done,
      BenchDieItemDefinitions.StrokesOf(Code.Path)
    );

  private MeshData Worked(MeshData mesh, int done) =>
    LengthKept(done) is < 1f and var kept
      ? ItemBenchStock.Shortened(mesh, kept)
      : mesh;

  /// <summary>The mesh for a worked piece, in block units with the base shape's x and z centred on 0.5: the drawn stage
  /// when the route has one, else the composed mesh. Its textures are on the item atlas, for a held, dropped or
  /// rendered piece.</summary>
  /// <param name="capi">The client.</param>
  /// <param name="piece">The piece to draw.</param>
  /// <returns>A fresh mesh the caller owns and uploads, or null when the item or shape cannot be tesselated.</returns>
  public MeshData? MeshFor(ICoreClientAPI capi, WorkPiece piece) =>
    Mesh(capi, piece, false);

  /// <summary>The mesh <see cref="MeshFor"/> gives, with its textures on the block atlas, for a block entity to add to
  /// its chunk's terrain pool; main thread.</summary>
  /// <param name="capi">The client.</param>
  /// <param name="piece">The piece to draw.</param>
  /// <param name="tempC">Its temperature, in C; under 550 draws it cold.</param>
  /// <returns>A fresh mesh the caller owns, or null when the item or shape cannot be tesselated.</returns>
  public MeshData? ChunkMeshFor(
    ICoreClientAPI capi,
    WorkPiece piece,
    float tempC = 0f
  ) => Mesh(capi, piece, true, tempC);

  /// <summary>The piece at its own gauge on the block atlas, for vanilla's ground storage and the other displays that
  /// hold a stack.</summary>
  public MeshData GenMesh(
    ItemSlot slot,
    ITextureAtlasAPI targetAtlas,
    BlockPos atBlockPos
  ) {
    if (api is not ICoreClientAPI capi)
      return new MeshData();
    MeshData? mesh = Drawable(slot.Itemstack) is { } piece
      ? ChunkMeshFor(capi, piece)
      : ExChunkMesh.OfItem(capi, capi.Tesselator, this);
    return mesh == null
      ? new MeshData()
      : Worked(mesh, StrokesDone(slot.Itemstack));
  }

  /// <inheritdoc/>
  public string GetMeshCacheKey(ItemSlot slot) =>
    WorkPiece.FromStack(slot.Itemstack) is { } piece
      ? $"{Code}|{StockMesh.CacheKey(piece)}|{StrokesDone(slot.Itemstack)}"
      : Code.ToString();

  /// <inheritdoc/>
  public double PosedLength(ItemStack stack) =>
    WorkPiece.FromStack(stack) is { } piece
      ? Math.Max(piece.Length, piece.Width)
      : 0;

  private MeshData? Mesh(
    ICoreClientAPI capi,
    WorkPiece piece,
    bool forChunk,
    float tempC = 0f
  ) {
    ProcessRoute? route = ProcessRouteRegistry.Shared.Route(piece.Form.Name);
    MeshData? mesh = StockMesh.ElementFor(route, piece) is { } element
      ? Drawn(capi, route!.Shape!, element, forChunk, tempC)
      : Compose(capi, piece, forChunk, tempC);
    if (mesh == null || piece.Cropped <= 0)
      return mesh;

    float kept = StockMesh.LengthKept(piece, CropsOf(piece));
    return kept < 1f ? ItemBenchStock.Shortened(mesh, kept) : mesh;
  }

  /// <summary>The products the shear's job for <paramref name="piece"/> yields, 0 when it has none.</summary>
  private int CropsOf(WorkPiece piece) =>
    StrokeJobs
      .For(
        JobRegistry.Shared,
        Structures.Machines.Shear.BlockEntityShear.MachineKey,
        null,
        Code.ToString(),
        piece.Thickness,
        piece.Family
      )
      ?.Count
    ?? 0;

  /// <summary>Tesselates one element of the family's shape file with its children - the stage as it was drawn.</summary>
  private MeshData? Drawn(
    ICoreClientAPI capi,
    string shape,
    string element,
    bool forChunk,
    float tempC
  ) {
    Shape? loaded = ExMeshCache.LoadShape(
      capi,
      new AssetLocation(shape)
        .WithPathPrefixOnce("shapes/")
        .WithPathAppendixOnce(".json")
    );
    if (loaded == null)
      return null;

    var heat = HeatShape.At(tempC);
    bool hot = forChunk && heat.Key.Length > 0;
    // The shape holds the whole family; only this stage's element and its children are kept.
    capi.Tesselator.TesselateShape(
      "stock stage " + element,
      hot ? heat.Heated(loaded) : loaded,
      out MeshData? mesh,
      hot ? HeatTextures.ForCollectible(capi, this, loaded, null)
        : forChunk ? ExChunkMesh.Textures(capi, this, loaded)
        : capi.Tesselator.GetTextureSource(this),
      null,
      0,
      0,
      0,
      null,
      [StockMesh.SubtreeSelector(element)]
    );
    return mesh;
  }

  /// <summary>Tesselates the base shape and scales it to the piece's own section and length.</summary>
  private MeshData? Compose(
    ICoreClientAPI capi,
    WorkPiece piece,
    bool forChunk,
    float tempC
  ) {
    MeshData? baseMesh;
    if (forChunk)
      baseMesh = HeatTextures.MeshOf(capi, capi.Tesselator, this, tempC);
    else
      capi.Tesselator.TesselateItem(this, out baseMesh);
    if (baseMesh == null)
      return null;

    // Cloned before scaling: the tesselator's mesh may be shared.
    MeshData mesh = baseMesh.Clone();
    Vec3f scale = StockMesh.ScaleOf(piece);
    mesh.Scale(
      new Vec3f(StockMesh.CentreX / 16f, 0f, 0.5f),
      scale.X,
      scale.Y,
      scale.Z
    );
    return mesh;
  }

  public override void OnUnloaded(ICoreAPI api) {
    foreach (MultiTextureMeshRef mesh in _meshes.Values)
      mesh.Dispose();
    _meshes.Clear();
    _poses.Clear();
    base.OnUnloaded(api);
  }
}
