using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>
/// The puddling furnace's fire end: a furnace part that holds the grate bed and the fireplace bed behind
/// the fire-hole plate, and draws its courses, irons and both beds.
/// </summary>
[BlockEntityRegister]
public class BlockEntityPuddlingFirebox
  : BlockEntityFurnacePart,
    ICasingPart,
    ILinedPart,
    IGlowsWithHeat {
  /// <summary>The grate's fuel bed: the first plain bed the blocktype declares. Null only if it declares none.</summary>
  public BEBehaviorFuelBed? Grate =>
    Behaviors
      .OfType<BEBehaviorFuelBed>()
      .FirstOrDefault(b => b is not BEBehaviorSecondFuelBed);

  /// <summary>The fireplace's fuel bed. Null only if the blocktype forgot to declare it.</summary>
  public BEBehaviorSecondFuelBed? Fireplace =>
    GetBehavior<BEBehaviorSecondFuelBed>();

  /// <inheritdoc/>
  protected override int AnchorScanHorizontal =>
    BlockEntityFirebox.CoreScanHorizontal;

  #region Casing cells

  /// <summary>The fit states of the fire end's cells.</summary>
  public PartCasing Casing { get; } = new(PuddlingCasingLayout.FirePart);

  /// <inheritdoc/>
  public BlockPos CellPos(PuddlingCasingLayout.Row row) {
    Vec3i local = PuddlingCasingLayout.LocalOf(row);
    return ExOrientation.GlobalPos(
      Pos,
      local.X,
      local.Y,
      local.Z,
      (Block as BlockPuddlingFirebox)?.StructureAngle ?? 0
    );
  }

  /// <inheritdoc/>
  public string FaceOf(PuddlingCasingLayout.Row row) =>
    ExOrientation.RotateSideWord(
      row.Side,
      (Block as BlockPuddlingFirebox)?.StructureAngle ?? 0
    );

  /// <inheritdoc/>
  public void CasingChanged() => MarkDirty(true);

  /// <inheritdoc/>
  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    Casing.Declare(state);
    _lining.Declare(state);
  }

  #endregion

  #region Lining

  /// <summary>Both lining courses of the fire end as a mask, bit <c>y</c> for the course at the level <c>y</c> cells
  /// above the principal.</summary>
  internal const int AllLined = 0b110;

  // The places of each lining course, each drawn Bare or Lined.
  private static readonly (int Course, string[] Places)[] LiningPlaces =
  [
    (1, ["Sill", "Chamber", "Bridge", "Fireplace"]),
    (2, ["FireLintel", "ChamberHigh"]),
  ];

  private readonly PartLining _lining = new(AllLined);

  /// <summary>The lined courses of the fire end as a mask, bit <c>y</c> for the course at the level <c>y</c> cells
  /// above the principal.</summary>
  public int LinedCourses => _lining.Lined;

  LiningFurnace ILinedPart.Lining =>
    LiningFurnace.PuddlingFireboxes[
      ((Block as BlockPuddlingFirebox)?.StructureAngle ?? 0) / 90
    ];

  /// <inheritdoc/>
  int? ILinedPart.CourseAt(BlockPos cell) =>
    IsConstructed ? PartLining.CourseAt(this, Pos, cell) : null;

  /// <inheritdoc/>
  public bool IsLined(int course) => _lining.IsLined(course);

  /// <inheritdoc/>
  public void Line(int course) {
    if (_lining.Line(course))
      MarkDirty(true);
  }

  #endregion

  #region Construction

  private ExRightClickConstructable? Construction =>
    GetBehavior<ExRightClickConstructable>();

  /// <summary>The code of the brick the part is built from; null with no construction behaviour.</summary>
  public string? Brick => Construction?.StoredVariant(PartBrick.Key);

  /// <summary>Takes the brick <paramref name="byItemStack"/> carries, see <see cref="PartBrick.Of"/>.</summary>
  public override void OnBlockPlaced(ItemStack? byItemStack = null) {
    base.OnBlockPlaced(byItemStack);
    Construction?.StoreVariant(PartBrick.Key, PartBrick.Of(byItemStack));
    MarkDirty(true);
  }

  /// <summary>Whether every construction stage is built; an unfinished part takes no fuel. A part whose block declares no
  /// construction counts as built.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>The index of the last construction stage built, 0 before any stage is paid.</summary>
  public int Stage => StructureStanding.Of(this).StageIndex;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the part is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    Construction?.GetConstructionInteractionHelp();

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (Construction is { } construction) {
      construction.EntityDrawsShape = true;
      if (construction.StoredVariant(PartBrick.Key) == null)
        construction.StoreVariant(PartBrick.Key, PartBrick.Default);
    }
    _lining.LineOldBuild(IsConstructed);
    Snapshot();
    _drawnKey = MeshKey;
    // The chamber cools and heats without a sync of this cell.
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(_ => FollowHeat(), HeatTickMs);
    else
      RegisterGameTickListener(_ => FollowGlow(), HeatTickMs);
  }

  private string? _drawnKey;

  private const int HeatTickMs = 1000;

  private bool BedLit => Grate?.Lit == true || Fireplace?.Lit == true;

  private void FollowHeat() {
    if (BedLit)
      Redraw();
  }

  private void Redraw() {
    Snapshot();
    if (MeshKey == _drawnKey)
      return;
    _drawnKey = MeshKey;
    Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  #endregion

  #region Light

  private readonly GlowHold _glow = new();
  private byte _litGlow;

  /// <summary>The block light (0-24) the fire gives now: while a bed burns,
  /// <see cref="BlockEntityPuddlingFurnace.ChamberGlowShare"/> of <see cref="HeatGlow.Light"/> for the chamber's heat;
  /// else 0.</summary>
  public byte GlowLightLevel =>
    BedLit && Furnace is { } furnace
      ? (byte)(
        HeatGlow.Light(
          furnace.InternalTemperature,
          (byte)(_litGlow / BlockEntityPuddlingFurnace.ChamberGlowShare)
        ) * BlockEntityPuddlingFurnace.ChamberGlowShare
      )
      : (byte)0;

  /// <summary>The level the last relight published, the only one the lighting thread may read. A fall is held for
  /// <see cref="GlowHold.Hours"/>.</summary>
  public byte LitGlow => _litGlow;

  /// <summary>The cell that gives the light: the firing hole's.</summary>
  public BlockPos GlowCell =>
    ExOrientation.GlobalPos(
      Pos,
      BlockPuddlingFirebox.FireplaceCell.X,
      BlockPuddlingFirebox.FireplaceCell.Y,
      BlockPuddlingFirebox.FireplaceCell.Z,
      (Block as BlockPuddlingFirebox)?.StructureAngle ?? 0
    );

  // Publishes the live level and relights the firing hole when it moved; server only.
  private void FollowGlow() {
    byte before = _litGlow;
    _litGlow = _glow.Held(this, GlowLightLevel, before, FollowGlow);
    if (GlowRelight.Apply(Api.World.BlockAccessor, before, _litGlow, GlowCell))
      MarkDirty();
  }

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _litGlow, GlowCell);
    base.OnBlockRemoved();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _litGlow);
  }

  #endregion

  #region Charging

  /// <summary>Whether a bed of this part burns <paramref name="stack"/> and, under a furnace, that furnace takes it.</summary>
  public bool Accepts(ItemStack? stack) =>
    Burns(stack)
    && (
      Core is not BlockEntityFireboxFurnace furnace
      || furnace.AcceptsFireboxFuel(stack)
    );

  /// <summary>Whether <paramref name="stack"/> burns hot enough for either bed.</summary>
  public bool Burns(ItemStack? stack) =>
    Grate?.Burns(stack) == true || Fireplace?.Burns(stack) == true;

  /// <summary>The furnace this part is the fire of, or null when it stands on its own.</summary>
  public BlockEntityFireboxFurnace? Furnace =>
    Core as BlockEntityFireboxFurnace;

  /// <summary>Whether either bed holds fuel.</summary>
  public bool HoldsFuel => Grate?.Units > 0 || Fireplace?.Units > 0;

  /// <summary>Whether either bed would take some of <paramref name="stack"/> now.</summary>
  public bool AcceptsInAnyBed(ItemStack? stack) =>
    Grate?.Accepts(stack) == true || Fireplace?.Accepts(stack) == true;

  /// <summary>Tells <paramref name="player"/> why the owning furnace turned down a stack that burns hot enough to be fuel.</summary>
  public void RefuseFuel(IServerPlayer? player) =>
    (Core as BlockEntityFireboxFurnace)?.RefuseFireboxFuel(player);

  /// <summary>Charges the grate and then the fireplace from <paramref name="stack"/>, which is not shrunk.</summary>
  /// <param name="fill">True takes as much as the beds hold; false lays one course, the grate's
  /// <see cref="BEBehaviorFuelBed.UnitsPerLayer"/> units.</param>
  /// <returns>The total units taken, 0 before the part is constructed.</returns>
  public int Charge(ItemStack? stack, bool fill = true) {
    if (stack == null || !IsConstructed)
      return 0;
    int limit = fill ? stack.StackSize : Grate?.UnitsPerLayer ?? 0;
    int taken = Grate?.TryAdd(stack, limit) ?? 0;
    taken += Fireplace?.TryAdd(stack, limit - taken) ?? 0;
    return taken;
  }

  #endregion

  #region Render

  // The tesselation thread reads only these fields, never the behaviours or Core.
  private int _renderGrate;
  private int _renderFireplace;
  private int _renderLedge;
  private int _renderLined;
  private string _renderTexture = BlockFirebox.FuelTexture;
  private volatile HeatShape? _renderHeat;

  // The drawn part of the shape, pruned anew only when the drawn elements change.
  private (string Elements, Shape Shape)? _heatShape;

  float? IGlowsWithHeat.HeatOf(string path) =>
    BedLit && path.StartsWith("Coke/", StringComparison.Ordinal)
      ? Furnace?.InternalTemperature
      : null;

  private void Snapshot() {
    _renderGrate = Grate?.LayerCount ?? 0;
    _renderFireplace = Fireplace?.LayerCount ?? 0;
    _renderLedge = Fireplace is { } fireplace
      ? LedgeCubesFor(fireplace.Units, fireplace.CellCapacity)
      : 0;
    _renderLined = LinedCourses;
    _renderTexture = BlockFirebox.TextureKeyOf(
      Grate?.FuelCode ?? Fireplace?.FuelCode
    );
    if (Api is ICoreClientAPI && DrawnShape() is { } shape)
      _renderHeat = HeatShape.Read(shape, Block, this, _renderHeat);
  }

  private Shape? DrawnShape() {
    List<string> drawn = ElementsFor(
      IsConstructed,
      Stage,
      _renderGrate,
      _renderFireplace,
      _renderLedge,
      _renderLined
    );
    string elements = string.Join(',', drawn);
    if (_heatShape is { } kept && kept.Elements == elements)
      return kept.Shape;
    if (
      ExMeshCache.SharedShape(Api, ExMeshCache.ShapePathOf(Block))
      is not { } source
    )
      return null;
    Shape pruned = ExShapeElements.Pruned(source, [.. drawn]);
    _heatShape = (elements, pruned);
    return pruned;
  }

  /// <summary>The key this part's mesh is cached under, from the last snapshot.</summary>
  internal string MeshKey =>
    MeshKeyOf(
      IsConstructed,
      Stage,
      _renderGrate,
      _renderFireplace,
      _renderLedge,
      _renderTexture,
      Casing.Key,
      _renderLined
    )
    + "|"
    + Brick
    + "|g"
    + _renderHeat?.Key;

  /// <summary>How many ledge cubes a fireplace holding <paramref name="units"/> of <paramref name="capacity"/> draws: all from two thirds of the capacity, the lowest two below that, none at the last unit or empty.</summary>
  internal static int LedgeCubesFor(int units, int capacity) {
    if (units <= 1)
      return 0;
    return units * 3 >= capacity * 2
      ? BlockPuddlingFirebox.LedgeCubes.Length
      : Math.Min(2, BlockPuddlingFirebox.LedgeCubes.Length);
  }

  /// <summary>Shape groups each construction stage of the firebox's layout adds, by stage index 0..6. The brick the
  /// trowel lines is named by its bare groups.</summary>
  private static readonly string[][] StageGroups =
  [
    ["Stage0"],
    ["Stage1", "BareSill"],
    ["Stage2"],
    ["Stage3", "BareChamber", "BareBridge"],
    ["Stage4", "BareFireplace", "BareFireLintel"],
    ["Stage5", "BareChamberHigh"],
    ["Stage6"],
  ];

  /// <summary>The shape elements drawn for a part at <paramref name="stage"/> with beds of the given course counts and <paramref name="ledgeCubes"/> cubes of the ledge pile.</summary>
  /// <param name="lined">The lined courses, a mask as <see cref="LinedCourses"/>.</param>
  internal static List<string> ElementsFor(
    bool constructed,
    int stage,
    int grateLayers,
    int fireplaceLayers,
    int ledgeCubes,
    int lined = 0
  ) {
    var keep = new List<string>(
      LiningCourse.Drawn(
        (constructed ? StageGroups : StageGroups.Take(stage + 1)).SelectMany(
          g => g
        ),
        LiningPlaces,
        lined
      )
    );
    for (int i = 1; i <= grateLayers; i++)
      keep.Add(
        BlockPuddlingFirebox.BedElement
          + "/"
          + BlockPuddlingFirebox.GrateLayerPrefix
          + i
      );
    for (int i = 1; i <= fireplaceLayers; i++)
      keep.Add(
        BlockPuddlingFirebox.BedElement
          + "/"
          + BlockPuddlingFirebox.FireplaceLayerPrefix
          + i
      );
    for (int i = 0; i < ledgeCubes; i++)
      keep.Add(
        BlockPuddlingFirebox.LedgeElement
          + "/"
          + BlockPuddlingFirebox.LedgeCubes[i]
      );
    return keep;
  }

  /// <summary>The key the part's mesh is cached under: the built stage, both beds' courses, the ledge cubes, the fuel texture, the casing fits and the lined courses.</summary>
  internal static string MeshKeyOf(
    bool constructed,
    int stage,
    int grateLayers,
    int fireplaceLayers,
    int ledgeCubes,
    string texture,
    string casing,
    int lined = 0
  ) =>
    $"{(constructed ? "built" : stage.ToString())}|{grateLayers}|{fireplaceLayers}|{ledgeCubes}|{texture}|{casing}|l{lined}";

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return true;

    // Read once into locals; the fields can be replaced by the main thread mid-draw.
    int grate = _renderGrate;
    int fireplace = _renderFireplace;
    int ledge = _renderLedge;
    int lined = _renderLined;
    string texture = _renderTexture;
    bool constructed = IsConstructed;
    int stage = Stage;
    string casing = Casing.Key;
    HeatShape? heat = _renderHeat;
    string paidKey = "";
    ITexPositionSource paid =
      Construction?.PaidTextureSource(tesselator, out paidKey)
      ?? tesselator.GetTextureSource(Block);

    MeshData? mesh = ExMeshCache.GetOrCreate(
      capi,
      Block,
      MeshKeyOf(
        constructed,
        stage,
        grate,
        fireplace,
        ledge,
        texture,
        casing,
        lined
      )
        + "|"
        + paidKey
        + "|g"
        + heat?.Key,
      () => {
        if (
          ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(Block))
          is not { } shape
        )
          return null;

        Shape drawn = ExShapeElements.Pruned(
          shape,
          ElementsFor(constructed, stage, grate, fireplace, ledge, lined)
        );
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
          "puddlingfirebox",
          heat?.Heated(drawn) ?? drawn,
          out MeshData built,
          HeatTextures.ForCollectible(
            capi,
            Block,
            drawn,
            texture.Contains(':')
              ? new FuelOver(
                paid,
                BlockFirebox.TexturesFor(capi, Block, texture),
                texture
              )
              : paid
          )
        );
        if (Casing.Draw(capi, tesselator, Block) is { } cells)
          built.AddMeshData(cells);
        ExMesh.RotateByShape(built, Block);
        return built;
      }
    );
    if (mesh != null)
      mesher.AddMeshData(mesh);
    return true;
  }

  // A fuel texture named by a full path is no code of the block's own source.
  private sealed class FuelOver(
    ITexPositionSource part,
    ITexPositionSource fuel,
    string code
  ) : ITexPositionSource {
    public TextureAtlasPosition? this[string textureCode] =>
      textureCode == code ? fuel[textureCode] : part[textureCode];

    public Size2i? AtlasSize => part.AtlasSize;
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _lining.Read(tree);
    byte before = _litGlow;
    _glow.Load(tree, out _litGlow);
    if (Api != null)
      _lining.LineOldBuild(IsConstructed);
    // Api is null at chunk load; this branch covers only the live sync.
    if (Api?.Side != EnumAppSide.Client)
      return;
    GlowRelight.Follow(this, before, _litGlow, GlowCell);
    Redraw();
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (
      !IsConstructed
      || Grate is not { } grate
      || Fireplace is not { } fireplace
    )
      return;
    dsc.AppendLine(FuelBedText.InfoLine(grate, fireplace));
    Furnace?.AppendFuelHours(dsc);
    if (Core is { } core && (core.State != FurnaceState.Idle || HoldsFuel))
      dsc.AppendLine(
        Lang.Get(
          core.State != FurnaceState.Idle
            ? "iiex:firebox-fire-burning"
            : "iiex:firebox-fire-unlit"
        )
      );
    if (Furnace is { IgniteRefusal: { } refusal })
      dsc.AppendLine(Lang.Get(IgniteRefusals.Info(refusal)));
    (Furnace as BlockEntityPuddlingFurnace)?.AppendFireInfo(dsc);
  }

  #endregion
}
