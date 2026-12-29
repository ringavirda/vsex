using System.Collections.Generic;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using IronIndustryExpanded.BlockStructures.Storage.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Storage.BlockEntities;

/// <summary>
/// What is on a rack: an ordered list of runs, each a stack and the cells it fills. Capacity is in
/// cells, from <c>config/bayoccupancy/</c>.
/// </summary>
[BlockEntityRegister]
public class BlockEntityStorageRack : ExBlockEntity, ITexPositionSource {
  /// <summary>One stored stack and the cells it covers.</summary>
  /// <param name="Run">Where it lies in the row.</param>
  /// <param name="Stack">What lies there; laid and taken whole, never split or merged.</param>
  public readonly record struct Load(BayRun Run, ItemStack Stack);

  private readonly List<Load> _loads = [];

  /// <summary>What the rack holds, in the order it was laid.</summary>
  public IReadOnlyList<Load> Loads => _loads;

  private BlockStorageRack? Rack => Block as BlockStorageRack;

  /// <summary>Cells this rack's footprint gives it, or 0 before its block is known.</summary>
  public int Cells => Rack?.Cells ?? 0;

  /// <summary>Cells no load covers.</summary>
  public int FreeCells => BayLayout.FreeCells(Runs(), Cells);

  private List<BayRun> Runs() {
    var runs = new List<BayRun>(_loads.Count);
    foreach (Load load in _loads)
      runs.Add(load.Run);
    return runs;
  }

  #region Laying and taking

  /// <summary>How many cells a stack of <paramref name="stack"/> takes on this rack, or null when
  /// the catalogue does not list it.</summary>
  public int? CellsFor(ItemStack? stack) =>
    BayOccupancyRegistry.Shared.CellsFor(
      BlockStorageRack.StoreKey,
      stack?.Collectible?.Code?.ToString()
    );

  /// <summary>Lays the whole of <paramref name="from"/> on the lowest run that fits it; refused
  /// when the item is not catalogued or no gap is wide enough.</summary>
  /// <param name="commit">False on the client: it predicts nothing and redraws when the tree
  /// arrives.</param>
  public bool TryLay(ItemSlot from, bool commit = true) {
    if (from.Itemstack is not { } stack)
      return false;
    if (CellsFor(stack) is not { } length)
      return false;
    if (BayLayout.Fit(Runs(), Cells, length) is not { } start)
      return false;
    if (!commit)
      return true;

    _loads.Add(new Load(new BayRun(start, length), stack.Clone()));
    from.Itemstack = null;
    from.MarkDirty();
    Changed();
    return true;
  }

  /// <summary>Takes back whatever covers <paramref name="cell"/>, or null when that cell is empty;
  /// any cell of a run takes the whole run.</summary>
  public ItemStack? TryTake(int cell, bool commit = true) {
    if (BayLayout.IndexAt(Runs(), cell) is not { } index)
      return null;

    ItemStack stack = _loads[index].Stack;
    if (!commit)
      return stack;

    _loads.RemoveAt(index);
    Changed();
    return stack;
  }

  /// <summary>Everything on the rack, taken off it. What breaking the rack spawns.</summary>
  public IReadOnlyList<ItemStack> TakeAll() {
    var stacks = new List<ItemStack>(_loads.Count);
    foreach (Load load in _loads)
      stacks.Add(load.Stack);
    _loads.Clear();
    Changed();
    return stacks;
  }

  private void Changed() {
    MarkDirty(true);
    RebuildMeshes();
  }

  #endregion

  #region Render

  // Contents are meshed from each stored item's own art; the frame is the block's own mesh,
  // drawn via base.OnTesselation.

  private ICoreClientAPI? _capi;
  private CollectibleObject? _tesselating;
  private Shape? _tesselatingShape;
  private MeshData?[] _meshes = [];
  private float[][] _transforms = [];
  private int[] _bands = [];

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _capi = api as ICoreClientAPI;
    RebuildMeshes();
    if (_capi != null)
      RegisterGameTickListener(Cool, CoolIntervalMs);
  }

  private const int CoolIntervalMs = 1000;

  private int BandOf(ItemStack stack) =>
    HeatGlow.Band(stack.Collectible.GetTemperature(_capi!.World, stack));

  // A cooling stack sends no sync.
  private void Cool(float dt) {
    for (int i = 0; i < _bands.Length && i < _loads.Count; i++)
      if (BandOf(_loads[i].Stack) != _bands[i]) {
        RebuildMeshes();
        return;
      }
  }

  /// <summary>Builds one mesh per load, on the main thread; never from
  /// <see cref="OnTesselation"/>, which runs on a chunk worker.</summary>
  private void RebuildMeshes() {
    if (_capi == null)
      return;

    _meshes = new MeshData?[_loads.Count];
    _transforms = new float[_loads.Count][];
    _bands = new int[_loads.Count];
    for (int i = 0; i < _loads.Count; i++) {
      _bands[i] = BandOf(_loads[i].Stack);
      _meshes[i] = ItemMesh(_loads[i].Stack, _bands[i]);
      _transforms[i] = TransformFor(_loads[i].Run);
    }
    _capi.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  /// <summary>One stored stack drawn with block-atlas coordinates, required by the terrain mesh
  /// pool.</summary>
  private MeshData? ItemMesh(ItemStack stack, int band) {
    if (_capi == null)
      return null;

    if (stack.Class == EnumItemClass.Block)
      return _capi.TesselatorManager.GetDefaultBlockMesh(stack.Block).Clone();

    if (band > 0)
      return HeatTextures.MeshOf(
        _capi,
        _capi.Tesselator,
        stack.Item,
        HeatGlow.BandTemp(band)
      );

    _tesselating = stack.Collectible;
    _tesselatingShape =
      stack.Item?.Shape?.Base == null
        ? null
        : _capi.TesselatorManager.GetCachedShape(stack.Item.Shape.Base);
    _capi.Tesselator.TesselateItem(stack.Item, out MeshData mesh, this);
    return mesh;
  }

  /// <summary>Where a run sits, in the rack's own frame turned to the rack's facing, centred on
  /// the cells it covers, at rail height.</summary>
  private float[] TransformFor(BayRun run) =>
    new Matrixf()
      .Translate(0.5f, 0f, 0.5f)
      .RotateYDeg(Block?.Shape?.rotateY ?? 0f)
      .Translate(0f, RailHeight, -CentreOf(run))
      .Translate(-0.5f, 0f, -0.5f)
      .Values;

  /// <summary>Height the drawn rails carry a piece at, in blocks - the shelf runs at y 4..8 of the
  /// art.</summary>
  private const float RailHeight = 8f / 16f;

  /// <summary>How far down the row a run's middle lies, in cells from the principal; the caller
  /// negates it.</summary>
  public static float CentreOf(BayRun run) => run.Start + (run.Length - 1) / 2f;

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    for (int i = 0; i < _meshes.Length && i < _transforms.Length; i++)
      if (_meshes[i] is { } mesh)
        mesher.AddMeshData(mesh, _transforms[i]);

    // False, through base: the rack's own frame is the default block mesh and still has to be drawn.
    return base.OnTesselation(mesher, tesselator);
  }

  #region ITexPositionSource

  // Vanilla's display-container texture resolution order.

  /// <inheritdoc/>
  public Size2i AtlasSize => _capi!.BlockTextureAtlas.Size;

  /// <inheritdoc/>
  public TextureAtlasPosition this[string textureCode] {
    get {
      IDictionary<string, CompositeTexture>? textures = _tesselating
        is Item item
        ? item.Textures
        : (_tesselating as Block)?.Textures;

      AssetLocation? path = null;
      if (textures?.TryGetValue(textureCode, out CompositeTexture? tex) == true)
        path = tex.Baked.BakedName;
      if (path == null && textures?.TryGetValue("all", out tex) == true)
        path = tex.Baked.BakedName;
      if (path == null)
        _tesselatingShape?.Textures.TryGetValue(textureCode, out path);
      path ??= new AssetLocation(textureCode);

      return TexPos(path);
    }
  }

  private TextureAtlasPosition TexPos(AssetLocation path) {
    TextureAtlasPosition? pos = _capi!.BlockTextureAtlas[path];
    if (pos != null)
      return pos;

    // Inserting a texture is main-thread work.
    if (!_capi.BlockTextureAtlas.GetOrInsertTexture(path, out _, out pos, null)) {
      _capi.World.Logger.Warning(
        "[iiex] storage rack: {0} names texture {1}, which does not exist",
        _tesselating?.Code,
        path
      );
      return _capi.BlockTextureAtlas.UnknownTexturePosition;
    }
    return pos;
  }

  #endregion

  #endregion

  #region Serialization

  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "loads",
      tree => {
        tree.SetInt("loads", _loads.Count);
        for (int i = 0; i < _loads.Count; i++) {
          tree.SetInt($"load{i}Start", _loads[i].Run.Start);
          tree.SetInt($"load{i}Length", _loads[i].Run.Length);
          tree.SetItemstack($"load{i}Stack", _loads[i].Stack);
        }
      },
      (tree, worldForResolving) => {
        _loads.Clear();
        int count = tree.GetInt("loads");
        for (int i = 0; i < count; i++) {
          ItemStack? stack = tree.GetItemstack($"load{i}Stack");
          // An unresolved stack has no Collectible; every lookup on it silently answers nothing.
          stack?.ResolveBlockOrItem(worldForResolving);
          if (stack?.Collectible == null)
            continue;

          int length = tree.GetInt($"load{i}Length", 1);
          _loads.Add(
            new Load(new BayRun(tree.GetInt($"load{i}Start"), length), stack)
          );
        }
      }
    );

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    RebuildMeshes();
  }

  /// <summary>Maps every load's stack for cross-world id resolution.</summary>
  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    foreach (Load load in _loads)
      load.Stack.Collectible?.OnStoreCollectibleMappings(
        Api.World,
        new DummySlot(load.Stack),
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
    // False means the destination world has no such item; the load and its run are dropped,
    // freeing the cells.
    _loads.RemoveAll(load =>
      load.Stack.FixMapping(
        oldBlockIdMapping,
        oldItemIdMapping,
        worldForResolve
      ) == false
    );
    foreach (Load load in _loads)
      load.Stack.Collectible?.OnLoadCollectibleMappings(
        worldForResolve,
        new DummySlot(load.Stack),
        oldBlockIdMapping,
        oldItemIdMapping,
        resolveImports
      );
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);

    if (_loads.Count == 0) {
      dsc.AppendLine(Lang.Get("iiex:rack-empty", Cells));
      return;
    }

    foreach (Load load in _loads)
      dsc.AppendLine(
        Lang.Get(
          "iiex:rack-holds",
          load.Stack.StackSize,
          load.Stack.GetName(),
          load.Run.Length
        )
      );
    dsc.AppendLine(Lang.Get("iiex:rack-free", FreeCells, Cells));
  }

  #endregion
}
