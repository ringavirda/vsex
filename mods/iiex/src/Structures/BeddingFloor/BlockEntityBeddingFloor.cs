using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Materials;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.BeddingFloor;

/// <summary>What laying from a slot did.</summary>
public enum LayResult {
  /// <summary>Items moved from the slot onto the bed.</summary>
  Laid,

  /// <summary>The slot holds nothing the bed takes.</summary>
  NotBedding,

  /// <summary>The bed is cut and takes nothing until it is dug out.</summary>
  Cut,

  /// <summary>The bed holds its full capacity.</summary>
  Full,

  /// <summary>The material is of the other kind: flux on a kiln bed, kiln fuel on a burden bed, or anything on a
  /// lump bed but lumps.</summary>
  Kind,
}

/// <summary>
/// The bedding floor's block entity: the <see cref="BeddingBed"/> it holds, laid and taken back by
/// hand, dug with a shovel, drawn as courses and collided at the bed's height.
/// </summary>
[BlockEntityRegister]
public class BlockEntityBeddingFloor : ExBlockEntity, ICellCollision {
  private const string AtlasLayerPrefix = "l";

  private readonly BeddingBed _bed = new();

  // Read by the tesselation and physics threads; replaced whole on every change, never mutated.
  private Drawing _drawing = new(new BeddingBed(), []);
  private IReadOnlyDictionary<(int Cx, int Cz), Cuboidf[]> _collision =
    new Dictionary<(int, int), Cuboidf[]>();

  // The bed's mesh and the key it was built for; touched by the tesselation thread only.
  private MeshData? _bedMesh;
  private string? _bedMeshKey;

  /// <summary>How many times the bed's mesh has been rebuilt; it changes with the bed, the textures and the
  /// position, not with each tesselation.</summary>
  internal int MeshBuilds { get; private set; }

  /// <summary>The bed.</summary>
  public BeddingBed Bed => _bed;

  /// <summary>True once the player has finished the construction stages.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  #region Lifecycle

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (GetBehavior<ExRightClickConstructable>() is { } construction)
      construction.EntityDrawsShape = true;
    Changed(notify: false);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    Changed(notify: Api?.Side == EnumAppSide.Client);
  }

  // Hand-declared, not [Persist]: a layer dropped on load is logged with this block and position.
  protected override void DeclareState(ExBlockState state) =>
    state.Tree(
      "bed",
      tree => {
        var sub = new TreeAttribute();
        _bed.ToTree(sub);
        tree["bed"] = sub;
      },
      (tree, world) => {
        if (tree.GetTreeAttribute("bed") is { } sub)
          _bed.FromTreeKeeping(
            sub,
            ExTree.CodeFilter(world, $"{Block?.Code} at {Pos} bed layer")
          );
      }
    );

  #endregion

  #region What the bed takes

  /// <summary>Whether <paramref name="stack"/> is ore for the bed: crushed or roasted iron ore,
  /// resolved through <see cref="IronOreCompat"/> on the whole code.</summary>
  public static bool IsOre(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && IronOreCompat.IsCrushedIronOre(code);

  // The kiln bed is the calcining kiln's; where its charge is withheld the floor lays no kiln fuel or flint, and the
  // coal-type fuels are stored on a lump bed instead.
  private static bool KilnWithheld =>
    ExReleases.WithheldCodes.Contains(KilnChargeCode);

  private const string KilnChargeCode = "iiex:kilncharge";

  private const string PeatCode = "game:peatbrick";

  /// <summary>Whether <paramref name="stack"/> is kiln fuel for the bed: the <c>kilnfuel</c> role. Never where
  /// the release withholds kiln charge.</summary>
  public static bool IsKilnFuel(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && MaterialRoleRegistry.IsRole(Roles.KilnFuel, code)
    && !KilnWithheld;

  /// <summary>Whether <paramref name="stack"/> is flux for the bed: lime and the like.</summary>
  public static bool IsFlux(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && MaterialRoleRegistry.IsRole(Roles.Flux, code);

  /// <summary>Whether <paramref name="stack"/> is flint, the kiln bed's ore. Never where the release withholds kiln
  /// charge.</summary>
  public static bool IsFlint(ItemStack? stack) =>
    stack?.Collectible?.Code?.ToString() == BeddingBed.FlintCode
    && !KilnWithheld;

  /// <summary>Whether <paramref name="stack"/> is burden, laid back to join a new mix.</summary>
  public static bool IsBurden(ItemStack? stack) => Burden.Is(stack);

  /// <summary>Whether <paramref name="stack"/> is kiln charge, laid back to join a kiln mix.</summary>
  public static bool IsKilnCharge(ItemStack? stack) => KilnCharge.Is(stack);

  private static readonly string[] StoredFamilies =
  [
    "ore-",
    "nugget-",
    "metalbit-",
  ];

  /// <summary>Whether <paramref name="stack"/> is stored on a lump bed, a general store of lumps: an item whose code
  /// is an ore chunk, nugget or metal bit of any metal (<c>ore-*</c>, <c>nugget-*</c>, <c>metalbit-*</c>), an item
  /// that crushes to crushed iron ore, furnace scrap (the <c>scrap</c> role) or a cast iron part. Where kiln charge
  /// is withheld the coal-type fuels (the <c>kilnfuel</c> role but peat) are stored too. Otherwise fuel, flint and
  /// the other roles keep their own bed.</summary>
  public static bool IsLump(ItemStack? stack) => RoleOf(stack) == BedRole.Lump;

  private static bool IsStorable(ItemStack? stack) =>
    stack?.Collectible is { Code: { } code } collectible
    && (
      MaterialRoleRegistry.IsRole(Roles.KilnFuel, code)
        ? KilnWithheld && code.ToString() != PeatCode
        : (
          collectible is Item
          && StoredFamilies.Any(f =>
            code.Path.StartsWith(f, StringComparison.Ordinal)
          )
        )
          || (
            collectible.CrushingProps?.CrushedStack?.Code is { } crushed
            && IronOreCompat.IsCrushedIronOre(crushed)
          )
          || MaterialRoleRegistry.IsRole(Roles.Scrap, code)
          || CastIronParts.UnitsOf(code.ToString()) > 0
    );

  private static BedRole? RoleOf(ItemStack? stack) =>
    IsFlint(stack) ? BedRole.Flint
    : IsOre(stack) ? BedRole.Ore
    : IsFlux(stack) ? BedRole.Flux
    : IsBurden(stack) ? BedRole.Burden
    : IsKilnCharge(stack) ? BedRole.KilnCharge
    : IsKilnFuel(stack) ? BedRole.KilnFuel
    : IsStorable(stack) ? BedRole.Lump
    : null;

  #endregion

  #region Laying, taking back and digging

  /// <summary>Lays one item, or the whole stack, from <paramref name="from"/> onto the bed.</summary>
  /// <param name="from">The slot lent; the items laid leave it.</param>
  /// <param name="wholeStack">True to lay the whole stack, else one item.</param>
  public LayResult TryLay(ItemSlot from, bool wholeStack = false) {
    if (
      Refusal(from?.Itemstack, out BedRole role, out string? chargeOre) is { } refusal
    )
      return refusal;
    ItemStack held = from!.Itemstack!;

    float value = role switch {
      BedRole.KilnFuel => MaterialRoleRegistry.ValueOf(
        Roles.KilnFuel,
        held.Collectible.Code
      ),
      BedRole.KilnCharge => KilnCharge.FuelPerOreUnit(held),
      _ => 1f,
    };
    BurdenMix stamp = Burden.Read(held);
    float share =
      role != BedRole.Burden ? 0f
      : stamp.Iron + stamp.Flux > 0f ? stamp.Iron / (stamp.Iron + stamp.Flux)
      : 1f - IiexValues.BfDefaultFluxFrac;
    int per = BeddingBed.LaidPer(role);
    int laid =
      _bed.Lay(
        held.Collectible.Code.ToString(),
        role,
        (wholeStack ? held.StackSize : 1) * per,
        value,
        share,
        chargeOre
      ) / per;
    if (laid == 0)
      return LayResult.Full;

    from.TakeOut(laid);
    from.MarkDirty();
    Changed();
    return LayResult.Laid;
  }

  /// <summary>Whether <see cref="TryLay"/> would not refuse <paramref name="from"/> for its kind or a cut bed; a
  /// full bed is not looked for.</summary>
  public bool CanLay(ItemSlot from) =>
    Refusal(from?.Itemstack, out _, out _) == null;

  private LayResult? Refusal(
    ItemStack? held,
    out BedRole role,
    out string? chargeOre
  ) {
    role = default;
    chargeOre = null;
    if (held == null || RoleOf(held) is not { } found)
      return LayResult.NotBedding;
    role = found;
    if (_bed.IsCut)
      return LayResult.Cut;
    chargeOre = role == BedRole.KilnCharge ? KilnCharge.OreCode(held) : null;
    if (!_bed.Accepts(role, chargeOre))
      return LayResult.Kind;
    return null;
  }

  /// <summary>Whether <see cref="TryTakeBack"/> has a layer to give: the bed is neither empty nor cut.</summary>
  public bool CanTakeBack => !_bed.IsCut && !_bed.IsEmpty;

  /// <summary>Whether <see cref="TryDig"/> has anything to dig: the bed is not empty.</summary>
  public bool CanDig => !_bed.IsEmpty;

  /// <summary>Removes one item, or one stack, off the top layer of the bed.</summary>
  /// <param name="wholeStack">True to take a full stack of the top layer's item (less if the layer holds
  /// less), else one item.</param>
  /// <returns>The items, or null when the bed is empty or cut, or the top layer's item is no longer
  /// in the game.</returns>
  public ItemStack? TryTakeBack(bool wholeStack = true) {
    if (_bed.IsCut || _bed.IsEmpty || Api == null)
      return null;
    if (Resolve(_bed.Layers[^1].Code) is not { } collectible)
      return null;

    BedLayer? taken = _bed.TakeBack(
      (wholeStack ? collectible.MaxStackSize : 1)
        * BeddingBed.LaidPer(_bed.Layers[^1].Role)
    );
    if (taken is not { } layer)
      return null;
    Changed();
    return StackOf(collectible, layer);
  }

  // One stack of a layer's laid items as the item they came as: burden at the layer's share, kiln charge at its stamp.
  private static ItemStack StackOf(
    CollectibleObject collectible,
    BedLayer layer
  ) {
    var stack = new ItemStack(
      collectible,
      layer.Count / BeddingBed.LaidPer(layer.Role)
    );
    if (layer.Role == BedRole.Burden)
      Burden.Write(stack, new BurdenMix(layer.Share, 1f - layer.Share, 0f));
    else if (layer.Role == BedRole.KilnCharge)
      KilnCharge.Write(stack, layer.Value, layer.ChargeOre ?? "");
    return stack;
  }

  private IEnumerable<ItemStack> StacksOf(BedLayer layer) {
    if (Resolve(layer.Code) is not { } collectible)
      yield break;
    int max =
      Math.Max(1, collectible.MaxStackSize) * BeddingBed.LaidPer(layer.Role);
    for (int left = layer.Count; left > 0; left -= max)
      yield return StackOf(
        collectible,
        layer with {
          Count = Math.Min(max, left),
        }
      );
  }

  /// <summary>
  /// Digs one cut out of the bed through every layer and spawns it at <paramref name="at"/>: stacks of
  /// <c>iiex:burden</c> at the bed's stamp, or on a kiln bed <c>iiex:kilncharge</c> stamped with the fuel per ore
  /// unit. The last cut also spawns the laid items left under the final burden item as ore and lime.
  /// </summary>
  /// <param name="at">The world point the stacks appear at.</param>
  /// <returns>Whether anything was dug; false on an empty bed.</returns>
  public bool TryDig(Vec3d at) {
    if (_bed.IsEmpty || Api == null)
      return false;
    if (!_bed.Mixes)
      return DigStore(at);
    bool kiln = _bed.Kind == BedKind.Kiln;
    Item? item = Api.World.GetItem(
      new AssetLocation(
        "iiex",
        kiln ? KilnItemDefinitions.ChargeCode : "burden"
      )
    );
    if (item == null || _bed.Dig() is not { } dig)
      return false;

    foreach (ItemStack stack in Stacks(item, dig.Units, dig))
      Api.World.SpawnItemEntity(stack, at);
    SpawnReturned(dig.Returned, at);
    Changed();
    return true;
  }

  // A bed with no ore gives the top layer back, up to a cut's bulk, as the items it was laid with.
  private bool DigStore(Vec3d at) {
    if (Resolve(_bed.Layers[^1].Code) == null)
      return false;
    BedLayer? taken = _bed.TakeBack(
      BeddingBed.DigItems * IiexValues.BurdenLaidItemsPerItem
    );
    if (taken is not { } layer)
      return false;
    foreach (ItemStack stack in StacksOf(layer))
      Api!.World.SpawnItemEntity(stack, at);
    Changed();
    return true;
  }

  // The top layer of a store into the box, as many items as the box takes; the box's own refusal when it takes none.
  private int DigStoreInto(ItemStack box, out string? failure) {
    failure = null;
    BedLayer top = _bed.Layers[^1];
    if (Resolve(top.Code) is not { } collectible)
      return 0;
    int per = BeddingBed.LaidPer(top.Role);
    int room = ItemChargingBox.RoomFor(
      Api!.World,
      box,
      StackOf(collectible, top with { Count = per }),
      out failure
    );
    if (room <= 0 || _bed.TakeBack(room * per) is not { } taken)
      return 0;

    int moved = ItemChargingBox.Fill(
      Api.World,
      box,
      new DummySlot(StackOf(collectible, taken)),
      out failure
    );
    Changed();
    return moved;
  }

  /// <summary>
  /// Digs into <paramref name="box"/> only what it takes: up to its measure, joining its load when that is the
  /// same material or burden of the same grade band. Nothing of the cut drops, except the laid items the last cut
  /// returns, which spawn at <paramref name="at"/>. A refused dig leaves the bed unchanged.
  /// </summary>
  /// <param name="failure">The in-game error code when nothing was dug, as <see cref="ItemChargingBox.RoomFor"/>;
  /// null when something was.</param>
  /// <returns>Items dug into the box; 0 on an empty bed, a kiln mix or a refusal. A bed with no ore gives its top
  /// layer, when <see cref="ItemChargingBox.IsStock"/> takes it.</returns>
  public int TryDigInto(Vec3d at, ItemStack box, out string? failure) {
    failure = null;
    if (_bed.IsEmpty || Api == null)
      return 0;
    if (!_bed.Mixes)
      return DigStoreInto(box, out failure);
    if (_bed.Kind == BedKind.Kiln)
      return 0;
    Item? item = Api.World.GetItem(new AssetLocation("iiex", "burden"));
    if (item == null)
      return 0;
    var probe = new ItemStack(item, 1);
    Burden.Write(probe, _bed.DigMix);
    int room = ItemChargingBox.RoomFor(Api.World, box, probe, out failure);
    if (room <= 0 || _bed.Dig(room) is not { } dig)
      return 0;

    ItemStack stack = BeddingBed.MakeBurden(item, dig.Units, dig.Ore, dig.Flux);
    int moved = ItemChargingBox.Fill(
      Api.World,
      box,
      new DummySlot(stack),
      out failure
    );
    SpawnReturned(dig.Returned, at);
    Changed();
    return moved;
  }

  private void SpawnReturned(IReadOnlyList<BedLayer>? returned, Vec3d at) {
    foreach (BedLayer layer in returned ?? [])
      if (Resolve(layer.Code) is { } collectible)
        for (int left = layer.Count; left > 0; left -= collectible.MaxStackSize)
          Api!.World.SpawnItemEntity(
            new ItemStack(
              collectible,
              Math.Min(Math.Max(1, collectible.MaxStackSize), left)
            ),
            at
          );
  }

  private static IEnumerable<ItemStack> Stacks(Item item, int units, BedDig dig) {
    int max = Math.Max(1, item.MaxStackSize);
    for (int left = units; left > 0; left -= max) {
      int size = Math.Min(max, left);
      if (dig.Kiln) {
        var stack = new ItemStack(item, size);
        KilnCharge.Write(stack, dig.FuelPerOreUnit, dig.OreCode ?? "");
        yield return stack;
      } else
        yield return BeddingBed.MakeBurden(item, size, dig.Ore, dig.Flux);
    }
  }

  private CollectibleObject? Resolve(string code) {
    var location = new AssetLocation(code);
    return (CollectibleObject?)Api!.World.GetItem(location)
      ?? Api.World.GetBlock(location);
  }

  /// <summary>Drops the bed: its layers as their items before the cut, the stamped remainder after it.
  /// Called by the break; the construction refunds come from the construction behaviour.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Api?.Side == EnumAppSide.Server)
      Spill();
    base.OnBlockBroken(byPlayer);
  }

  private void Spill() {
    Vec3d at = Pos.ToVec3d().Add(0.5, 0.5, 0.5);
    if (_bed.IsCut) {
      Item? item = Api!.World.GetItem(
        new AssetLocation(
          "iiex",
          _bed.Kind == BedKind.Kiln ? KilnItemDefinitions.ChargeCode : "burden"
        )
      );
      if (item == null)
        return;
      foreach (
        ItemStack stack in Stacks(item, _bed.Left, _bed.Frozen(_bed.Left))
      )
        Api.World.SpawnItemEntity(stack, at);
      SpawnReturned(_bed.Returned(), at);
      return;
    }

    foreach (BedLayer layer in _bed.Layers)
      foreach (ItemStack stack in StacksOf(layer))
        Api!.World.SpawnItemEntity(stack, at);
  }

  #endregion

  #region Collision

  /// <inheritdoc/>
  public Cuboidf[]? CollisionAt(Vec3i northOffset, int angle) =>
    northOffset.Y == 0
    && _collision.TryGetValue(
      (northOffset.X, northOffset.Z),
      out Cuboidf[]? boxes
    )
      ? ExOrientation.RotateBoxes(boxes, angle)
      : null;

  private IReadOnlyDictionary<(int Cx, int Cz), Cuboidf[]> CollisionOf(
    BeddingBed bed
  ) {
    var cells = new Dictionary<(int, int), Cuboidf[]>();
    for (int cx = BeddingGeometry.MinCx; cx <= BeddingGeometry.MaxCx; cx++)
      for (int cz = BeddingGeometry.MinCz; cz <= BeddingGeometry.MaxCz; cz++)
        if (BeddingGeometry.BedCollisionBoxes(bed, cx, cz) is { Count: > 0 } over)
          cells[(cx, cz)] =
          [
            BeddingGeometry.FloorBox(cx, cz)!,
          .. BeddingGeometry.WallBoxes(cx, cz),
          .. over,
        ];
    return cells;
  }

  #endregion

  #region Render

  // True: the construction behaviour suppresses the block's own mesh and nothing animates, so the built
  // shell and the courses are drawn here.
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);

    string[]? built =
      GetBehavior<ExRightClickConstructable>()?.shape?.SelectiveElements;
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        "shell|" + string.Join(",", built ?? []),
        () => BuildShell(tesselator, built)
      ) is { } shell
    )
      mesher.AddMeshData(shell);

    Drawing drawing = _drawing;
    BeddingBed view = drawing.Bed;
    if (!view.IsEmpty) {
      string key =
        string.Join(",", view.Layers.Select(l => $"{l.Code}:{l.Count}"))
        + $"|{view.Left}|{view.BurdenAtCut}|{Seed}";
      if (key != _bedMeshKey) {
        _bedMesh = BuildMesh(
          tesselator,
          BeddingGeometry.Pieces(view, Seed),
          view.Layers,
          drawing.Textures
        );
        _bedMeshKey = key;
        MeshBuilds++;
      }
      if (_bedMesh != null)
        mesher.AddMeshData(_bedMesh);
    }
    base.OnTesselation(mesher, tesselator);
    return true;
  }

  private MeshData? BuildShell(ITesselatorAPI tesselator, string[]? built) {
    if (
      ExMeshCache.LoadShape(Api!, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return null;

    tesselator.TesselateShape(
      Block,
      built == null ? shape : ExShapeElements.Pruned(shape, built),
      out MeshData mesh
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  internal int Seed =>
    unchecked(Pos.X * 7919 + Pos.Y * 104729 + Pos.Z * 1299709);

  private MeshData? BuildMesh(
    ITesselatorAPI tesselator,
    IReadOnlyList<BeddingGeometry.BedPiece> pieces,
    IReadOnlyList<BedLayer> layers,
    Dictionary<string, TextureAtlasPosition> textures
  ) {
    var shape = new Shape {
      Elements = [.. pieces.Select(p => Element(p, layers, textures))],
      Textures = [],
    };
    shape.Elements = [.. shape.Elements.Where(e => e.HasFaces())];
    if (shape.Elements.Length == 0)
      return null;

    tesselator.TesselateShape(
      "beddingfloor",
      shape,
      out MeshData mesh,
      new LayerTextures(textures)
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  internal static ShapeElement Element(
    BeddingGeometry.BedPiece piece,
    IReadOnlyList<BedLayer> layers,
    Dictionary<string, TextureAtlasPosition> textures
  ) {
    string code = layers[Math.Min(piece.Layer, layers.Count - 1)].Code;
    var element = new ShapeElement {
      Name = AtlasLayerPrefix + piece.Layer + "_" + piece.Cx + "_" + piece.Cz,
      From = [piece.X0, piece.Y0, piece.Z0],
      To = [piece.X1, piece.Y1, piece.Z1],
    };
    if (piece.RotateY != 0) {
      element.RotationOrigin =
      [
        (piece.X0 + piece.X1) / 2,
        piece.Y0,
        (piece.Z0 + piece.Z1) / 2,
      ];
      element.RotationY = piece.RotateY;
    }
    if (textures.ContainsKey(code)) {
      float u0 = (float)(piece.X0 - 16 * piece.Cx);
      float u1 = (float)(piece.X1 - 16 * piece.Cx);
      float w0 = (float)(piece.Z0 - 16 * piece.Cz);
      float w1 = (float)(piece.Z1 - 16 * piece.Cz);
      if (piece.UvOrigin is var (originU, originV)) {
        u1 = originU + (float)(piece.X1 - piece.X0);
        u0 = originU;
        w1 = originV + (float)(piece.Z1 - piece.Z0);
        w0 = originV;
      }
      float v0 = 16f - (float)piece.Y1;
      float v1 = 16f - (float)piece.Y0;
      void Face(BlockFacing facing, float a, float b, float c, float d) =>
        element.FacesResolved[facing.Index] = new ShapeElementFace {
          Texture = code,
          Uv =
          [
            Math.Clamp(a, 0f, 16f),
            Math.Clamp(b, 0f, 16f),
            Math.Clamp(c, 0f, 16f),
            Math.Clamp(d, 0f, 16f),
          ],
        };
      if (piece.Top)
        Face(BlockFacing.UP, u0, w0, u1, w1);
      if (piece.Face || piece.Flank)
        Face(BlockFacing.SOUTH, u0, v0, u1, v1);
      if (piece.Flank)
        Face(BlockFacing.NORTH, u0, v0, u1, v1);
      if (piece.Flank || piece.Ends) {
        Face(BlockFacing.EAST, w0, v0, w1, v1);
        Face(BlockFacing.WEST, w0, v0, w1, v1);
      }
    }
    return element;
  }

  internal sealed class LayerTextures(
    Dictionary<string, TextureAtlasPosition> positions
  ) : ITexPositionSource {
    public Size2i AtlasSize { get; } = new Size2i(1, 1);

    public TextureAtlasPosition this[string textureCode] =>
      positions[textureCode];
  }

  private Dictionary<string, TextureAtlasPosition> ResolveTextures(
    BeddingBed view
  ) {
    var positions = new Dictionary<string, TextureAtlasPosition>();
    if (Api is not ICoreClientAPI capi)
      return positions;
    foreach (BedLayer layer in view.Layers) {
      if (positions.ContainsKey(layer.Code))
        continue;
      if (Resolve(layer.Code) is { } collectible)
        positions[layer.Code] = BedStockTextures.PositionOf(capi, collectible);
    }
    return positions;
  }

  private sealed record Drawing(
    BeddingBed Bed,
    Dictionary<string, TextureAtlasPosition> Textures
  );

  #endregion

  #region Readout

  /// <summary>The lang key of the grade the bed digs as: <c>iiex:burden-profile-standard</c>,
  /// <c>-underfluxed</c>, <c>-overfluxed</c>, <c>-offspec</c> or <c>-empty</c>.</summary>
  public string DigGradeKey => Burden.ProfileLangKey(_bed.DigMix);

  /// <summary>Reports what is laid, the burden it would dig as, the courses top first and whether the
  /// bed is still being laid or is cut; a bed with no ore reports what it stores instead.</summary>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder sb) {
    base.GetBlockInfo(forPlayer, sb);
    if (!IsConstructed)
      return;

    if (_bed.IsEmpty)
      return;

    bool mixes = _bed.Mixes;
    bool kiln = _bed.Kind == BedKind.Kiln;
    if (!mixes) {
      sb.AppendLine(Lang.Get("iiex:beddingfloor-stored"));
      sb.AppendLine(
        Lang.Get(
          "iiex:beddingfloor-stored-laid",
          _bed.Total,
          BeddingBed.Capacity
        )
      );
    } else {
      sb.AppendLine(
        kiln
          ? Lang.Get(
            "iiex:beddingfloor-kiln-laid",
            (int)MathF.Round(_bed.Ore),
            _bed.Fuel,
            BeddingBed.Capacity
          )
          : Lang.Get(
            "iiex:beddingfloor-laid",
            (int)MathF.Round(_bed.Ore),
            (int)MathF.Round(_bed.Flux),
            BeddingBed.Capacity
          )
      );
      if (LaidBackText() is { Length: > 0 } laidBack)
        sb.AppendLine(Lang.Get("iiex:beddingfloor-laidback", laidBack));
    }

    if (mixes && kiln) {
      sb.AppendLine(
        Lang.Get(
          "iiex:beddingfloor-kiln-willdig",
          (int)MathF.Round(_bed.KilnHeat),
          Lang.Get(_bed.KilnGradeKey)
        )
      );
      sb.AppendLine(
        Lang.Get(
          "iiex:beddingfloor-kiln-digsto",
          _bed.IsCut ? _bed.BurdenAtCut : (int)MathF.Round(_bed.Ore)
        )
      );
    } else if (mixes) {
      BurdenMix mix = _bed.DigMix;
      sb.AppendLine(
        Lang.Get(
          "iiex:beddingfloor-willdig",
          (int)MathF.Round(mix.FluxFrac * 100f),
          Lang.Get(Burden.GradeLangKey(mix))
        )
      );
      sb.AppendLine(
        Lang.Get(
          "iiex:beddingfloor-digsto",
          _bed.IsCut
            ? _bed.BurdenAtCut
            : _bed.Total / IiexValues.BurdenLaidItemsPerItem,
          MathF.Round(
            _bed.IronPerOreUnit
              * IiexValues.BurdenLaidItemsPerItem
              * mix.IronFrac,
            1
          )
        )
      );
    }

    const int Shown = 4;
    string layers = string.Join(
      ", ",
      _bed.Layers.Reverse().Take(Shown).Select(LayerText)
    );
    if (_bed.Layers.Count > Shown)
      layers +=
        ", "
        + Lang.Get("iiex:beddingfloor-layers-more", _bed.Layers.Count - Shown);
    sb.AppendLine(Lang.Get("iiex:beddingfloor-layers", layers));

    if (!mixes)
      return;
    sb.AppendLine(
      _bed.IsCut
        ? Lang.Get(
          kiln ? "iiex:beddingfloor-cut-kiln" : "iiex:beddingfloor-cut",
          _bed.Left,
          _bed.BurdenAtCut
        )
        : Lang.Get("iiex:beddingfloor-laying")
    );
  }

  private string LaidBackText() =>
    string.Join(
      ", ",
      new[] { BedRole.Burden, BedRole.KilnCharge }
        .Select(role =>
          (
            Role: role,
            Count: _bed.Layers.Where(l => l.Role == role).Sum(l => l.Count)
              / BeddingBed.LaidPer(role),
            Code: _bed.Layers.FirstOrDefault(l => l.Role == role).Code
          )
        )
        .Where(g => g.Count > 0)
        .Select(g => NameOf(g.Code) + " " + g.Count)
    );

  private string NameOf(string code) =>
    Resolve(code) is { } collectible
      ? new ItemStack(collectible).GetName()
      : code;

  private string LayerText(BedLayer layer) =>
    layer.Role == BedRole.Burden
      ? NameOf(layer.Code)
        + ", "
        + Lang.Get(
          Burden.GradeLangKey(new BurdenMix(layer.Share, 1f - layer.Share, 0f))
        )
        + " "
        + layer.Count / BeddingBed.LaidPer(layer.Role)
      : NameOf(layer.Code) + " " + layer.Count / BeddingBed.LaidPer(layer.Role);

  #endregion

  private void Changed(bool notify = true) {
    var copy = new BeddingBed();
    var tree = new TreeAttribute();
    _bed.ToTree(tree);
    copy.FromTree(tree, Api?.World!);
    _drawing = new Drawing(copy, ResolveTextures(copy));
    _collision = CollisionOf(copy);
    if (Api == null)
      return;

    if (!notify)
      return;
    if (Api.Side == EnumAppSide.Server)
      MarkDirty(true);
    else
      Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }
}
