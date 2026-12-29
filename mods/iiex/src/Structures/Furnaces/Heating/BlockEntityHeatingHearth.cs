using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Heating;

/// <summary>
/// The reheat furnace's hearth: three rows of stock in the flame's path, one piece per row. The bed is two
/// cells deep so that a slab fits. A lit furnace soaks every piece lying here at its own pace
/// (<see cref="SoakTick"/>); an unlit one holds them and lets the engine's own cooling have them.
/// </summary>
[BlockEntityRegister]
public class BlockEntityHeatingHearth : BlockEntityFurnacePart, IGlowsWithHeat {
  private const int HeatTickMs = 1000;

  // One slot per row: each input takes one piece off the held stack, which carries its own gauge and temperature.
  private readonly ItemStack?[] _rows = new ItemStack?[
    HeatingHearthLayout.Rows
  ];

  /// <summary>The piece lying in <paramref name="row"/>, if any.</summary>
  public ItemStack? StockIn(HearthRows.Row row) => _rows[(int)row];

  /// <summary>How many rows carry a piece.</summary>
  public int LoadedRows {
    get {
      int n = 0;
      foreach (ItemStack? s in _rows)
        if (s != null)
          n++;
      return n;
    }
  }

  /// <summary>How many of the loaded rows are at or above rolling heat, and so ready to carry to the
  /// mill.</summary>
  public int RowsAtRollingHeat {
    get {
      if (Api is not { } api)
        return 0;
      int n = 0;
      foreach (ItemStack? s in _rows)
        if (
          s?.Collectible?.GetTemperature(api.World, s)
          >= IiexValues.RollingTempC
        )
          n++;
      return n;
    }
  }

  private bool CentreLoaded => _rows[(int)HearthRows.Row.Centre] != null;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    // A stack cools without a sync.
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(_ => Cool(), HeatTickMs);
  }

  #region Loading

  /// <summary>Lays one piece in <paramref name="row"/> from <paramref name="from"/>; refused if the row is occupied, unreachable past a loaded centre, not stock the hearth beds, or a cast slab in the centre row.</summary>
  public bool TryLoad(HearthRows.Row row, ItemSlot from) {
    if (!HearthRows.CanReach(row, CentreLoaded))
      return false;
    if (_rows[(int)row] != null || from.Empty)
      return false;
    if (
      HeatingHearthLayout.StockOf(from.Itemstack?.Collectible?.Code?.Path)
        is not { } stock
      || !HeatingHearthLayout.Draws(row, stock)
    )
      return false;

    _rows[(int)row] = from.TakeOut(1);
    Changed();
    return true;
  }

  /// <summary>Takes the piece out of <paramref name="row"/>, or null when there is none or it is out of
  /// reach.</summary>
  public ItemStack? TryTake(HearthRows.Row row) {
    if (_rows[(int)row] is not { } stack)
      return null;
    // A loaded centre blocks the flanks on the way out as well as in; centre unloads first.
    if (row != HearthRows.Row.Centre && CentreLoaded)
      return null;
    _rows[(int)row] = null;
    Changed();
    return stack;
  }

  private void Changed() {
    MarkDirty(true);
    if (Api?.Side != EnumAppSide.Client)
      return;
    TakeHeat(Api.World);
    Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  /// <summary>Drops every piece on the bed; each carries its own gauge, crop tally and heat.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Api?.Side == EnumAppSide.Server)
      for (int i = 0; i < _rows.Length; i++)
        if (_rows[i] is { } stack) {
          _rows[i] = null;
          Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 1.0, 0.5));
        }
    base.OnBlockBroken(byPlayer);
  }

  #endregion

  #region Soak

  /// <summary>Puts <paramref name="hours"/> game hours of a chamber at <paramref name="furnaceC"/> into every piece on the bed, each at its own pace.</summary>
  /// <returns>Whether any piece moved.</returns>
  public bool SoakTick(float furnaceC, float hours) {
    if (Api is not { Side: EnumAppSide.Server } api || hours <= 0f)
      return false;

    bool moved = false;
    foreach (ItemStack? stack in _rows) {
      if (stack?.Collectible is not { } collectible)
        continue;
      // The section paces the soak; a stack with no work piece is not millable stock.
      if (WorkPiece.FromStack(stack) is not { } piece)
        continue;

      // Target is clamped at the melting point; the asymptotic soak approach needs no extra margin.
      float melting = StockHeat.MeltingPoint(api.World, stack);
      float target = melting > 0f ? Math.Min(furnaceC, melting) : furnaceC;

      float was = collectible.GetTemperature(api.World, stack);
      float now = SoakBed.Toward(
        was,
        target,
        IiexValues.ReheatRateKPerHour
          * RollingPass.AreaOverVolume(piece.Width, piece.Thickness),
        hours
      );
      if (now <= was)
        continue;

      collectible.SetTemperature(api.World, stack, now, delayCooldown: false);
      moved = true;
    }

    if (moved)
      MarkDirty();
    return moved;
  }

  #endregion

  #region Render

  // Degrees C by row, null for an empty one; assigned whole on the main thread, read by the tesselation thread.
  private volatile float?[]? _rowTemps;

  // The bands last read from _rowTemps; the reading before it holds a falling band.
  private volatile HeatShape? _heat;

  // The client's last drawn or redrawn MeshKey; written off-thread by OnTesselation.
  private volatile string? _drawnKey;

  internal Shape? SourceShape { get; set; }

  private void TakeHeat(IWorldAccessor world) {
    _rowTemps =
    [
      .. _rows.Select(stack =>
        stack?.Collectible?.GetTemperature(world, stack)
      ),
    ];
    // A load restores before Api is set and there is no shape yet: the first use of Heat reads it.
    _heat = Api == null ? null : ReadHeat(_heat);
  }

  private HeatShape? ReadHeat(HeatShape? shown) =>
    Source is { } shape ? HeatShape.Read(shape, Block, this, shown) : null;

  private HeatShape? Heat => _heat ??= ReadHeat(null);

  private void Cool() {
    if (LoadedRows == 0)
      return;
    TakeHeat(Api.World);
    RedrawIfMoved();
  }

  private void RedrawIfMoved() {
    string key = MeshKey;
    if (key == _drawnKey)
      return;
    _drawnKey = key;
    Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  float? IGlowsWithHeat.HeatOf(string path) {
    float?[]? temps = _rowTemps;
    if (temps is null)
      return null;
    foreach (HearthRows.Row row in HearthRows.All)
      if (path == HearthRows.ElementGroup(row))
        return temps[(int)row];
    return null;
  }

  private HeatingHearthLayout.Stock?[] Forms =>
    [
      .. _rows.Select(stack =>
        HeatingHearthLayout.StockOf(stack?.Collectible?.Code?.Path)
      ),
    ];

  /// <summary>The key the bed's mesh is cached under: the form lying in each row and the heat it
  /// shows.</summary>
  internal string MeshKey => KeyOf(Forms, Heat);

  private static string KeyOf(
    HeatingHearthLayout.Stock?[] forms,
    HeatShape? heat
  ) => string.Join('|', forms) + "|g" + heat?.Key;

  private Shape? Source =>
    SourceShape ??= ExMeshCache.SharedShape(
      Api,
      ExMeshCache.ShapePathOf(Block)
    );

  /// <summary>The part of the hearth's shape this bed draws: the structure and one piece per loaded row,
  /// glowing with its heat.</summary>
  /// <param name="shape">The hearth's full shape; not modified.</param>
  internal Shape DrawnShape(Shape shape) => DrawnShape(shape, Forms, Heat);

  private static Shape DrawnShape(
    Shape shape,
    HeatingHearthLayout.Stock?[] forms,
    HeatShape? heat
  ) {
    // Prune the element tree directly: the engine's selectiveElements matching is per-segment prefix
    // based and keeps or drops the wrong subtree for these element names.
    Shape drawn = ExShapeElements.Pruned(
      shape,
      HeatingHearthLayout.ElementsFor(forms)
    );
    return heat?.Heated(drawn) ?? drawn;
  }

  // The shape has no animations; contents draw through a per-BE SelectiveElements set.
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);

    HeatShape? heat = Heat;
    HeatingHearthLayout.Stock?[] forms = Forms;
    string key = KeyOf(forms, heat);
    if (!BlockEntityStructureFiller.AsksForCell(mesher))
      _drawnKey = key;
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        key,
        () => BuildBedMesh(capi, tesselator, forms, heat)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);

    // True: this block entity draws its whole mesh; the default mesh must not also draw.
    return true;
  }

  private MeshData? BuildBedMesh(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    HeatingHearthLayout.Stock?[] forms,
    HeatShape? heat
  ) {
    if (Source is not { } shape)
      return null;

    tesselator.TesselateShape(
      "heating hearth",
      DrawnShape(shape, forms, heat),
      out MeshData mesh,
      HeatTextures.For(capi, Block, shape, tesselator)
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  #endregion

  #region Serialization

  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "rows",
      tree => {
        for (int i = 0; i < HeatingHearthLayout.Rows; i++)
          if (_rows[i] is { } stack)
            tree.SetItemstack("row" + i, stack);
          else
            tree.RemoveAttribute("row" + i);
      },
      (tree, worldForResolving) => {
        for (int i = 0; i < HeatingHearthLayout.Rows; i++)
          _rows[i] = tree.GetResolvedStack("row" + i, worldForResolving);
      }
    );

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    // Api is null on a load, before Initialize: the resolving world tells the side.
    if (worldForResolving.Side != EnumAppSide.Client)
      return;
    TakeHeat(worldForResolving);
    if (Api != null)
      RedrawIfMoved();
  }

  /// <summary>Maps every row's piece, so a pasted hearth resolves each stock item against the new world's ids.</summary>
  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    foreach (ItemStack? stack in _rows)
      stack?.Collectible?.OnStoreCollectibleMappings(
        Api.World,
        new DummySlot(stack),
        blockIdMapping,
        itemIdMapping
      );
  }

  public override void OnLoadCollectibleMappings(
    IWorldAccessor worldForResolve,
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping,
    int schematicSeed,
    bool resolveImports
  ) {
    base.OnLoadCollectibleMappings(
      worldForResolve,
      oldBlockIdMapping,
      oldItemIdMapping,
      schematicSeed,
      resolveImports
    );
    // A false return means the destination world lacks that item/block: the stack is cleared here via
    // an index loop.
    for (int i = 0; i < _rows.Length; i++) {
      if (
        _rows[i]
          ?.FixMapping(oldBlockIdMapping, oldItemIdMapping, worldForResolve)
        == false
      )
        _rows[i] = null;
      else
        _rows[i]
          ?.Collectible.OnLoadCollectibleMappings(
            worldForResolve,
            new DummySlot(_rows[i]),
            oldBlockIdMapping,
            oldItemIdMapping,
            resolveImports
          );
    }
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (Core is null) {
      dsc.AppendLine(Lang.Get(IiexLang.FurnacepartNofurnace));
      return;
    }
    dsc.AppendLine(
      Lang.Get(
        IiexLang.HeatinghearthLoaded,
        LoadedRows,
        HeatingHearthLayout.Rows
      )
    );
    if (CentreLoaded && LoadedRows < HeatingHearthLayout.Rows)
      dsc.AppendLine(Lang.Get(IiexLang.HearthCentreblocks));
  }

  #endregion
}
