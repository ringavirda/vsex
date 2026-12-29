using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;

/// <summary>
/// The standalone firebox block's entity: a furnace part that hosts a <see cref="BEBehaviorFuelBed"/> fuel
/// bed and draws it.
/// </summary>
[BlockEntityRegister]
public class BlockEntityFirebox : BlockEntityFurnacePart, IGlowsWithHeat {
  /// <summary>The fuel bed. Null only if the blocktype forgot to declare the behaviour.</summary>
  public BEBehaviorFuelBed? Bed => GetBehavior<BEBehaviorFuelBed>();

  /// <summary>Horizontal scan reach to the core (cells); the reheat and puddling furnaces' fireboxes stand five cells from it.</summary>
  public const int CoreScanHorizontal = 8;

  /// <inheritdoc/>
  protected override int AnchorScanHorizontal => CoreScanHorizontal;

  #region Charging

  /// <summary>Whether this cell's bed burns <paramref name="stack"/> and, under a furnace, that furnace takes it.</summary>
  public bool Accepts(ItemStack? stack) =>
    Burns(stack)
    && (
      Core is not BlockEntityFireboxFurnace furnace
      || furnace.AcceptsFireboxFuel(stack)
    );

  /// <summary>Whether <paramref name="stack"/> burns hot enough for this cell's bed; false without one.</summary>
  public bool Burns(ItemStack? stack) => Bed?.Burns(stack) == true;

  /// <summary>Tells <paramref name="player"/> why this cell turned down a stack that burns hot enough to be fuel.</summary>
  public void RefuseFuel(IServerPlayer? player) =>
    (Core as BlockEntityFireboxFurnace)?.RefuseFireboxFuel(player);

  /// <summary>Charges this bed and every other firebox cell of the owning furnace from <paramref name="stack"/>.</summary>
  /// <param name="stack">The fuel offered; not shrunk.</param>
  /// <param name="fill">True takes as much as the cells hold; false lays one course, <see cref="BEBehaviorFuelBed.UnitsPerLayer"/> units.</param>
  /// <returns>The total units taken.</returns>
  public int Charge(ItemStack? stack, bool fill = true) {
    if (stack == null || Bed is not { } here)
      return 0;

    int remaining = fill ? stack.StackSize : here.UnitsPerLayer;
    int taken = here.TryAdd(stack, remaining);
    remaining -= taken;

    if (Core is not { } core)
      return taken;

    foreach (BlockPos cell in core.FireboxCells) {
      if (remaining <= 0)
        break;
      if (
        cell.Equals(Pos)
        || Api.World.BlockAccessor.GetBlockEntity(cell)
          is not BlockEntityFirebox other
        || other.Bed is not { } bed
      )
        continue;
      int more = bed.TryAdd(stack, remaining);
      remaining -= more;
      taken += more;
    }
    return taken;
  }

  #endregion

  #region Render

  // The tesselation thread reads only these fields, never the behaviour or Core.
  private int _renderLayers;
  private string _renderTexture = BlockFirebox.FuelTexture;
  private volatile HeatShape? _renderHeat;

  float? IGlowsWithHeat.HeatOf(string path) =>
    Bed?.Lit == true && path.StartsWith("Coke/", StringComparison.Ordinal)
      ? (Core as BlockEntityFireboxFurnace)?.InternalTemperature
      : null;

  protected virtual void Snapshot() {
    _renderLayers = Bed?.LayerCount ?? 0;
    _renderTexture = BlockFirebox.TextureKeyOf(Bed?.FuelCode);
    if (
      Api is ICoreClientAPI
      && ExMeshCache.SharedShape(Api, ExMeshCache.ShapePathOf(Block))
        is { } shape
    )
      _renderHeat = HeatShape.Read(
        ExShapeElements.Pruned(shape, RenderElements(_renderLayers)),
        Block,
        this,
        _renderHeat
      );
  }

  /// <summary>The key this block's mesh is cached under, from the last snapshot.</summary>
  internal string MeshKey =>
    RenderKey(_renderLayers, _renderTexture) + "|g" + _renderHeat?.Key;

  /// <summary>Everything about this block's state that changes its mesh, as a cache key.</summary>
  protected virtual string RenderKey(int layers, string texture) =>
    $"{layers}|{texture}";

  /// <summary>The element paths to draw for a bed of <paramref name="layers"/> courses, at this bed's
  /// own element name and prefix.</summary>
  protected virtual List<string> RenderElements(int layers) =>
    BlockFirebox.ElementsFor(Bed, layers);

  /// <summary>Draws the rim and bars, plus one <c>CokeL</c> course per standing layer, repointed to the charged fuel.</summary>
  /// <returns>True in every case, including failure.</returns>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return true;

    // Read once into locals; the fields can be replaced by the main thread mid-draw.
    int layers = _renderLayers;
    string texture = _renderTexture;
    HeatShape? heat = _renderHeat;

    // Cached across every firebox in the world: without it, this re-parses the shape JSON on every chunk
    // re-tesselation.
    MeshData? mesh = ExMeshCache.GetOrCreate(
      capi,
      Block,
      RenderKey(layers, texture) + "|g" + heat?.Key,
      () => {
        Shape? shape = ExMeshCache.LoadShape(
          capi,
          ExMeshCache.ShapePathOf(Block)
        );
        if (shape == null)
          return null;

        Shape drawn = ExShapeElements.Pruned(shape, RenderElements(layers));
        if (texture != BlockFirebox.FuelTexture)
          drawn = ExShapeElements.Retextured(
            drawn,
            BlockFirebox.FuelTexture,
            texture
          );

        if (texture.Contains(':'))
          drawn.Textures = new Dictionary<string, AssetLocation>(
            drawn.Textures ?? new Dictionary<string, AssetLocation>()
          ) {
            [texture] = new AssetLocation(texture),
          };

        tesselator.TesselateShape(
          "firebox",
          heat?.Heated(drawn) ?? drawn,
          out MeshData built,
          HeatTextures.ForCollectible(
            capi,
            Block,
            drawn,
            BlockFirebox.TexturesFor(capi, Block, texture)
          ),
          new Vec3f(0, Block.Shape.rotateY, 0)
        );
        return built;
      }
    );
    if (mesh == null)
      return true;
    mesher.AddMeshData(mesh);
    return true;
  }

  #endregion

  #region Lifecycle

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    Snapshot();
    _drawnKey = MeshKey;
    // The chamber cools and heats without a sync of this cell.
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(_ => FollowHeat(), HeatTickMs);
  }

  private const int HeatTickMs = 1000;

  private void FollowHeat() {
    if (Bed?.Lit == true)
      Redraw();
  }

  private void Redraw() {
    Snapshot();
    if (MeshKey == _drawnKey)
      return;
    _drawnKey = MeshKey;
    Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  private string? _drawnKey;

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    // Api is null at chunk load; this branch covers only the live sync.
    if (Api?.Side != EnumAppSide.Client)
      return;
    Redraw();
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (Bed is { } bed)
      dsc.AppendLine(FuelBedText.InfoLine(bed));
    (Core as BlockEntityFireboxFurnace)?.AppendFuelHours(dsc);
    if (Core is { } core && (core.State != FurnaceState.Idle || Bed?.Units > 0))
      dsc.AppendLine(
        Lang.Get(
          core.State != FurnaceState.Idle
            ? "iiex:firebox-fire-burning"
            : "iiex:firebox-fire-unlit"
        )
      );
    if (Core is BlockEntityFireboxFurnace { IgniteRefusal: { } refusal })
      dsc.AppendLine(Lang.Get(IgniteRefusals.Info(refusal)));
    if (Core is null)
      dsc.AppendLine(Lang.Get("iiex:furnacepart-nofurnace"));
  }

  #endregion
}
