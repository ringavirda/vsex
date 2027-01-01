using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Canals;

/// <summary>
/// Canal tap: drains network metal each tick into the ladle, large mold or other <see cref="IMoltenFillable"/> vessel
/// parked beneath it; with nothing parked, onto the floor under its spout: into the cell below when that is open,
/// else held in the tap's own cell as a puddle (<see cref="Spill"/>).
/// </summary>
[BlockEntityRegister]
public class BlockEntityMoltenCanalTap
  : BlockEntityMoltenCanal,
    IChiselableMolten,
    IMoltenStreamSource {
  private readonly MoltenStream _stream;

  private readonly MoltenHold _ladle = new(ArrivalHeat.Mean, static () => { });

  private readonly MoltenHold _mold = new(
    ArrivalHeat.Incoming,
    static () => { }
  );

  private static readonly MoltenHoldKeys LadleKeys = MoltenHoldKeys.OfStack(
    "ladleContents",
    "ladleCurrentUnits",
    "ladleSlagUnits"
  );

  private static readonly MoltenHoldKeys MoldKeys = MoltenHoldKeys.OfStack(
    "moldContents",
    "moldCurrentUnits",
    "moldSlagUnits"
  );

  /// <inheritdoc/>
  public bool Pouring => _stream.Pouring;

  /// <inheritdoc/>
  public float? StreamFoot {
    get {
      if (IsLadle)
        return ShankLadleSurface.Level(
          LadleHeld,
          LadleMaxUnits,
          BlockShankLadle.ConstructionOf(Api?.World.GetBlock(ParkedLadleCode))
        );
      if (IsMold && MoldStack?.Block is { } mold) {
        ExtractFootprint(mold, out float start, out float levels);
        return MoltenFeet.Surface(
          start * 16f,
          levels,
          MoldHeld / (float)Math.Max(1, MoldMaxUnits)
        );
      }
      if (Api == null)
        return null;
      IBlockAccessor blocks = Api.World.BlockAccessor;
      return StandsOnFloor(blocks)
        ? SpillSurfaceVoxels
        : MoltenFeet.Floor(blocks, Pos.DownCopy(), Pos);
    }
  }

  /// <summary>A tap alone holds half the canal's default unit capacity.</summary>
  public override int MaxUnitCapacity =>
    (int)Math.Ceiling(IiexValues.CanalDefaultUnitCapacity / 2.0);

  /// <summary>A drain fitting: a levelling edge into it moves the whole difference, so a run empties into it.</summary>
  public override bool AcceptsSubMinimumFlow => true;

  /// <summary>True while a large mold is parked under the tap with room left, its cast still liquid,
  /// and the tap's own cell not solidified; a parked ladle is no mold.</summary>
  public override bool IsOpenMold =>
    IsMold && !Solidified && MoldHeld < MoldMaxUnits && !IsMoldHardened;

  /// <summary>The hottest of the tap's own cell, the parked ladle's metal, the parked mold's metal and the floor spill; null when none holds any.</summary>
  public override float? SurfaceTemperature {
    get {
      float? hottest = base.SurfaceTemperature;
      if (IsLadle && LadleCurrentUnits > 0 && LadleMetalContent != null)
        hottest = Math.Max(
          hottest ?? float.MinValue,
          MoltenMetal.GetTemperature(Api.World, LadleMetalContent)
        );
      if (IsMold && MoldCurrentUnits > 0 && MoldMetalContent != null)
        hottest = Math.Max(
          hottest ?? float.MinValue,
          MoltenMetal.GetTemperature(Api.World, MoldMetalContent)
        );
      if (Spill.CellAmount > 0)
        hottest = Math.Max(hottest ?? float.MinValue, Spill.CellTemperature);
      return hottest;
    }
  }

  /// <inheritdoc/>
  public override IReadOnlyList<MoltenHold> MoltenHolds =>
    [.. base.MoltenHolds, _ladle, _mold, .. Spill.MoltenHolds];

  /// <summary>Whether the tap's own cell, the parked ladle, the parked mold or the floor spill holds metal that has not set.</summary>
  public override bool SurfaceLiquid =>
    base.SurfaceLiquid
    || Spill is { Solidified: false, CellAmount: > 0 }
    || (
      IsLadle
      && LadleCurrentUnits > 0
      && LadleMetalContent != null
      && !BlockEntityShankLadle.IsSetMetal(Api.World, LadleMetalContent)
    )
    || (
      IsMold
      && MoldCurrentUnits > 0
      && MoldMetalContent != null
      && !IsMoldHardened
    );

  #region Ladle content
  /// <summary>Whether a ladle is parked under the tap.</summary>
  public bool IsLadle { get; set; } = false;

  /// <summary>The code of the parked ladle, preserving its construction variant across park and detach.</summary>
  public AssetLocation? LadleCode { get; private set; }

  /// <summary>Metal stored in the parked ladle, or <c>null</c>.</summary>
  public ItemStack? LadleMetalContent => _ladle.Carrier;

  /// <summary>The fuel of the cover on the parked ladle's metal (<see cref="LadleCover.Charcoal"/> or
  /// <see cref="LadleCover.Coke"/>), or <c>null</c> for a bare bath.</summary>
  public string? LadleCoverFuel { get; private set; }

  /// <summary>Units of metal in the parked ladle.</summary>
  public int LadleCurrentUnits => _ladle.Units;

  /// <summary>Units of slag floating over the parked ladle's metal; 0 when none.</summary>
  public int LadleSlagUnits => _ladle.Slag;

  /// <summary>Units of metal and slag together in the parked ladle.</summary>
  public int LadleHeld => LadleCurrentUnits + LadleSlagUnits;

  /// <summary>Capacity of the parked ladle, in units.</summary>
  public int LadleMaxUnits { get; private set; } =
    IiexValues.ShankLadleMaxUnits;
  #endregion

  #region Mold content (large molds only - anvil, helve hammer)
  /// <summary>Whether a large tool mold is parked under the tap.</summary>
  public bool IsMold { get; set; } = false;

  /// <summary>The parked mold item, or <c>null</c>.</summary>
  public ItemStack? MoldStack { get; private set; }

  /// <summary>Metal cast into the parked mold, or <c>null</c>.</summary>
  public ItemStack? MoldMetalContent => _mold.Carrier;

  /// <summary>Units of metal in the parked mold.</summary>
  public int MoldCurrentUnits => _mold.Units;

  /// <summary>Units of slag lying over the parked mold's metal; 0 when none.</summary>
  public int MoldSlagUnits => _mold.Slag;

  /// <summary>Units of metal and slag together in the parked mold.</summary>
  public int MoldHeld => MoldCurrentUnits + MoldSlagUnits;

  /// <summary>Whether the parked mold holds slag, over its metal or alone.</summary>
  public bool IsRuined =>
    IsMold
    && MoldBath.IsRuined(MoldMetalContent, MoldCurrentUnits, MoldSlagUnits);

  /// <summary>The parked mold's capacity, in units.</summary>
  public int MoldMaxUnits { get; private set; } = IiexValues.MoldDefaultUnits;
  #endregion

  #region Vessel content
  private const string VesselKey = "parkedVessel";
  private const string VesselSideKey = "parkedSide";

  /// <summary>The parked <see cref="IMoltenFillable"/> other than a shank ladle, as its item with its own
  /// contents, or <c>null</c>.</summary>
  public ItemStack? ParkedVessel { get; private set; }

  // The way the parker looked (n, e, s or w), which turns the drawn vessel.
  private string _vesselSide = "n";
  #endregion

  #region Floor spill
  /// <summary>
  /// The metal spilled on the floor the tap stands on, held in the tap's own cell under its spout as a puddle
  /// of <see cref="BlockMoltenPuddle.CellCapacity"/> units that cools, sets, chips and burns as one. Filled only while
  /// nothing is parked and the cell below is not open.
  /// </summary>
  public BEBehaviorMoltenCell Spill { get; }

  /// <summary>The share of the spill, 0 to 1, that clearing it once set gives back; the yield of the floor under the tap.</summary>
  [Persist("spillYield")]
  public float SpillYield { get; set; } = IndustryValues.MoltenSpillYield;

  /// <summary>The uid of the player who left the tap over the bare floor: who last lifted what stood on it, or else
  /// who laid it. A fire its stream starts is laid to him; empty when nobody is known.</summary>
  public string LeftOpenByUid { get; set; } = "";

  private PuddleRenderer? _spillRenderer;
  private int _drawnSpillLevel;

  private int SpillLevel =>
    PuddleShapes.LevelOf(
      (float)Spill.CellAmount / Math.Max(1, Spill.MaxUnitCapacity)
    );

  // Height of the spill's surface in voxels above the tap's floor.
  private float SpillSurfaceVoxels =>
    Api != null && PuddleShapes.Get(Api, 0) is { } entry
      ? PuddleShapes.Bounds(entry.Levels[SpillLevel - 1]).Y2 * 16f
      : 1f;

  // Whether the cell below is no way for a stream to fall through and its top catches a spill.
  private bool StandsOnFloor(IBlockAccessor blocks) {
    BlockPos below = Pos.DownCopy();
    return MoltenSpill.FallCell(blocks, below) == null
      && MoltenSpill.IsCatchingFloor(blocks.GetBlock(below));
  }

  // The set spill is the chisel's and the crowbar's target once the tap's own cell holds nothing set.
  private bool SpillSet =>
    !Solidified && Spill is { Solidified: true, CellAmount: > 0 };

  bool IChiselableMolten.HasChiselableContent => Solidified || SpillSet;

  bool IChiselableMolten.CanChiselOut =>
    SpillSet ? Spill.IsHardened : Solidified && IsHardened;

  bool IChiselableMolten.CanBreakOut =>
    SpillSet || (Solidified && CellAmount > 0);

  string? IChiselableMolten.ChiselBlockedError => "iiex-canaltoohot";

  ItemStack? IChiselableMolten.ChiselOut() =>
    SpillSet ? ClearSpill() : ClearSolidified(false);

  private ItemStack? ClearSpill() {
    if (Api?.Side != EnumAppSide.Server)
      return null;
    ItemStack? drop = Spill.GetSpillRecoveryDrop(Api.World, SpillYield);
    Spill.ClearContents();
    MarkDirty();
    return drop;
  }

  /// <summary>The bits breaking the tap gives back for a set spill, by the floor's yield.</summary>
  /// <returns>Null when the spill is liquid, empty or too small to give a bit.</returns>
  public ItemStack? SpillDrop(IWorldAccessor world) =>
    Spill is { Solidified: true }
      ? Spill.GetSpillRecoveryDrop(world, SpillYield)
      : null;

  private void TickSpill() {
    if (Spill.CellAmount <= 0)
      return;
    Spill.SetExposure(
      PuddleShapes.Get(Api, 0) is { } entry
        ? PuddleShapes.SurfaceOverVolume(entry, SpillLevel)
        : 0f,
      CoolingContact.Sand
    );
    Spill.EnsureMetalStack(Api.World);
    Spill.UpdateThermal(Api.World);
    if (SpillLevel != _drawnSpillLevel) {
      _drawnSpillLevel = SpillLevel;
      MarkDirty();
    }
  }

  private void UpdateSpillRenderer(ICoreClientAPI capi) {
    if (Spill.CellAmount <= 0 || Spill.CellMetalType.Length == 0) {
      if (_spillRenderer != null) {
        _spillRenderer.FillRatio = 0f;
        _spillRenderer.MetalStack = null;
      }
      return;
    }
    if (_spillRenderer == null) {
      _spillRenderer = new PuddleRenderer(Pos, capi);
      if (PuddleShapes.Get(capi, 0) is { } entry)
        _spillRenderer.SetShape(entry);
      capi.Event.RegisterRenderer(_spillRenderer, EnumRenderStage.Opaque);
    }
    _spillRenderer.MetalStack = MoltenHold.StackOf(
      capi.World,
      Spill.CellMetalType,
      _spillRenderer.MetalStack
    );
    _spillRenderer.FillRatio =
      (float)Spill.CellAmount / Math.Max(1, Spill.MaxUnitCapacity);
    _spillRenderer.Temperature = Spill.CellTemperature;
  }

  private void DisposeSpillRenderer() {
    _spillRenderer?.Dispose();
    _spillRenderer = null;
  }
  #endregion

  #region Held boxes

  /// <summary>The box of a mold block drawn in a tap cell, in cell units: the mold's own selection boxes
  /// turned by <paramref name="rotY"/> degrees and raised <paramref name="raise"/> blocks, one box with the id <c>mold</c>.</summary>
  public static Cuboidf MoldBox(Block mold, int rotY, float raise) {
    Cuboidf[] own =
      mold.SelectionBoxes is { Length: > 0 } ? mold.SelectionBoxes
      : mold.CollisionBoxes is { Length: > 0 } ? mold.CollisionBoxes
      : [Cuboidf.Default()];
    Cuboidf hull = own[0].Clone();
    foreach (Cuboidf box in own.Skip(1)) {
      hull.X1 = Math.Min(hull.X1, box.X1);
      hull.Y1 = Math.Min(hull.Y1, box.Y1);
      hull.Z1 = Math.Min(hull.Z1, box.Z1);
      hull.X2 = Math.Max(hull.X2, box.X2);
      hull.Y2 = Math.Max(hull.Y2, box.Y2);
      hull.Z2 = Math.Max(hull.Z2, box.Z2);
    }
    Cuboidf turned = ExOrientation.RotateBoxes([hull], rotY)[0];
    return new CuboidfWithId(turned.Translate(0f, raise, 0f)) { Id = "mold" };
  }

  /// <summary>The boxes of what stands in the cell, in cell units, each with an id: the parked ladle's bowl (<c>ladle</c>),
  /// the parked mold (<c>mold</c>), the metal spilled under the spout at its drawn level (<c>spill</c>). Nothing parked or
  /// spilled gives none, and neither does a parked vessel.</summary>
  /// <param name="collision">True for the boxes a body meets: the ladle, the mold and a set spill, not liquid metal.</param>
  public Cuboidf[] HeldBoxes(bool collision) {
    if (Api == null)
      return [];
    var boxes = new List<Cuboidf>();
    if (IsLadle) {
      string side = BlockShankLadle.SideOf(Api.World.GetBlock(ParkedLadleCode));
      boxes.AddRange(
        BlockShankLadle
          .BowlBoxes(side)
          .Select(box => new CuboidfWithId(box) { Id = "ladle" })
      );
    } else if (IsMold && MoldStack?.Block is { } mold) {
      boxes.Add(
        MoldBox(mold, (int)(Block?.Shape?.rotateY ?? 0f), MoldMeshRaiseY)
      );
    }
    if (
      Spill.CellAmount > 0
      && (!collision || Spill.Solidified)
      && PuddleShapes.Get(Api, 0) is { } entry
    )
      boxes.Add(
        new CuboidfWithId(PuddleShapes.Bounds(entry.Levels[SpillLevel - 1])) {
          Id = "spill",
        }
      );
    return [.. boxes];
  }

  #endregion

  // Shared by the mold mesh and its molten-surface renderer.
  private const float MoldMeshRaiseY = 0f;

  private MeshData? _ladleMesh;
  private AssetLocation? _tessellatedLadleCode;
  private MeshData? _moldMesh;
  private AssetLocation? _tessellatedMoldCode;

  // One renderer for whatever sits in the tap, rebuilt on content change.
  private MoltenRenderer? _contentRenderer;
  private ShankLadleSurfaceRenderer? _ladleRenderer;
  private AssetLocation? _ladleRendererCode;
  private string? _contentRendererKey;
  private string? _cachedContentMetalType;
  private ItemStack? _cachedContentMetalStack;

  // Throttle for the looping molten-pour hiss while draining into the content.
  private long _lastDrainSoundMs;

  // Units per tick. Read live; falls back to the config value when the block def sets none.
  private float DrainSpeed =>
    Block.Attributes?["drainSpeed"].AsFloat(IiexValues.CanalDefaultDrainSpeed)
    ?? IiexValues.CanalDefaultDrainSpeed;

  // Applies to a parked mold only; a parked ladle cools at a fixed slow rate. Read live.
  private static float MoldCooldownSpeed =>
    MoltenMetal.VanillaMoldCooldownSpeed
    * IiexValues.TapMoldCooldownCoefficient;

  public BlockEntityMoltenCanalTap() {
    _stream = new MoltenStream(this) { Foot = () => StreamFoot };
    Spill = new BEBehaviorMoltenCell(this);
    Spill.ConfigureFromFiller(
      null,
      null,
      new JsonObject(
        new JObject {
          ["key"] = "sp_",
          ["capacity"] = BlockMoltenPuddle.CellCapacity,
          ["solidifies"] = true,
        }
      )
    );
    Behaviors.Add(Spill);
    Behaviors.Add(new BEBehaviorFastForward(this, OnServerTick, 1000));
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side != EnumAppSide.Server) {
      // Refreshes the surface glow from the stack's live temperature.
      RegisterGameTickListener(_ => UpdateRenderer(), 1000);
      _stream.Build();
    }
  }

  public override void OnExchanged(Block block) {
    _ladleMesh = null;
    _moldMesh = null;
    _contentRendererKey = null;
    base.OnExchanged(block);
    _stream.Build();
    MarkDirty();
  }

  public override void OnBlockRemoved() {
    RemoveShankFiller();
    _contentRenderer?.Dispose();
    _contentRenderer = null;
    _ladleRenderer?.Dispose();
    _ladleRenderer = null;
    DisposeSpillRenderer();
    _stream.Dispose();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    _contentRenderer?.Dispose();
    _contentRenderer = null;
    _ladleRenderer?.Dispose();
    _ladleRenderer = null;
    DisposeSpillRenderer();
    _stream.Dispose();
    base.OnBlockUnloaded();
  }

  #region Renderer

  protected override void UpdateRenderer() {
    base.UpdateRenderer();
    if (this.IsOverAir())
      return;
    UpdateContentRenderer();
    if (Api is ICoreClientAPI capi)
      UpdateSpillRenderer(capi);
  }

  private void UpdateContentRenderer() {
    if (Api is not ICoreClientAPI capi)
      return;

    UpdateLadleRenderer(capi);

    Block? contentBlock = null;
    string? key = null;
    float raiseY = 0f;
    ItemStack? content = null;
    int currentUnits = 0;
    int maxUnits = 0;

    if (!IsLadle && IsMold && MoldStack?.Block != null) {
      contentBlock = MoldStack.Block;
      key = "mold:" + contentBlock.Code;
      raiseY = MoldMeshRaiseY;
      content = MoldBath.SurfaceStack(
        Api.World,
        MoldMetalContent,
        MoldSlagUnits
      );
      currentUnits = MoldHeld;
      maxUnits = MoldMaxUnits;
    }

    EnsureContentRenderer(capi, key, contentBlock, raiseY);

    if (_contentRenderer == null)
      return;

    if (content == null || currentUnits <= 0 || maxUnits <= 0) {
      _contentRenderer.FillRatio = 0f;
      _contentRenderer.MetalStack = null;
      return;
    }

    _contentRenderer.FillRatio = (float)currentUnits / maxUnits;
    _contentRenderer.Temperature = content.Collectible.GetTemperature(
      Api.World,
      content
    );

    string metalCode = content.Collectible.Code.ToString();
    if (metalCode != _cachedContentMetalType) {
      _cachedContentMetalStack = new ItemStack(content.Collectible);
      _cachedContentMetalType = metalCode;
    }
    _contentRenderer.MetalStack = _cachedContentMetalStack;
  }

  // The parked ladle's metal disc, rebuilt when the ladle's code changes and hidden when it holds none.
  private void UpdateLadleRenderer(ICoreClientAPI capi) {
    Block? ladle = IsLadle ? capi.World.GetBlock(ParkedLadleCode) : null;
    if (ladle == null || !Equals(_ladleRendererCode, ladle.Code)) {
      _ladleRenderer?.Dispose();
      _ladleRenderer = null;
      _ladleRendererCode = null;
    }
    if (ladle == null)
      return;
    if (_ladleRenderer == null) {
      _ladleRenderer = new ShankLadleSurfaceRenderer(
        Pos,
        capi,
        ladle,
        BlockShankLadle.ConstructionOf(ladle)
      );
      _ladleRendererCode = ladle.Code;
      capi.Event.RegisterRenderer(_ladleRenderer, EnumRenderStage.Opaque);
    }

    if (LadleMetalContent == null || LadleCurrentUnits <= 0) {
      _ladleRenderer.Units = 0;
      return;
    }
    _ladleRenderer.Units = LadleHeld;
    _ladleRenderer.MaxUnits = LadleMaxUnits;
    _ladleRenderer.Temperature = LadleMetalContent.Collectible.GetTemperature(
      Api.World,
      LadleMetalContent
    );
    _ladleRenderer.MetalStack =
      MoldBath.SurfaceStack(capi.World, LadleMetalContent, LadleSlagUnits)
      ?? LadleMetalContent;
    _ladleRenderer.Cover = LadleCoverFuel;
  }

  private void EnsureContentRenderer(
    ICoreClientAPI capi,
    string? key,
    Block? block,
    float raiseY
  ) {
    if (key == _contentRendererKey && _contentRenderer != null)
      return;

    _contentRenderer?.Dispose();
    _contentRenderer = null;
    _contentRendererKey = key;
    _cachedContentMetalType = null;
    _cachedContentMetalStack = null;

    if (key == null || block == null)
      return;

    Cuboidf[] boxes = ExtractFootprint(
      block,
      out float baseFillStartY,
      out float fillHeightLevels
    );
    // A mold takes only the tap's facing rotation, not its own shape rotation.
    float rotY = (Block?.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;

    _contentRenderer = new MoltenRenderer(
      Pos,
      capi,
      boxes,
      rotY,
      raiseY + baseFillStartY,
      fillHeightLevels
    );
    capi.Event.RegisterRenderer(_contentRenderer, EnumRenderStage.Opaque);
  }

  private static Cuboidf[] ExtractFootprint(
    Block block,
    out float fillStartY,
    out float fillHeightLevels
  ) {
    // Follows the content block's own fill geometry, read from its live attributes, not the tap's.
    fillStartY = (block.Attributes?["fillStart"].AsFloat(1f) ?? 1f) / 16f;
    fillHeightLevels = block.Attributes?["fillHeight"].AsFloat(8f) ?? 8f;
    return FillQuads.BoxesFrom(
      block.Attributes?["fillQuadsByLevel"],
      new Cuboidf(4f, 0f, 4f, 12f, 16f, 12f)
    );
  }

  #endregion

  #region Ladle attach / detach

  /// <summary>The filler cell the shank of a ladle parked on <paramref name="side"/> takes: the horizontal neighbour opposite the way the parker looked.</summary>
  private FillerCell ShankCell(string side) =>
    new(
      BlockShankLadle.ShankPos(Pos, side),
      false,
      BlockShankLadle.ShankBoxes(side)
    );

  /// <summary>Whether the shank cell of a ladle parked on <paramref name="side"/> (<c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>, the way the parker looked) is free and in no land claim that shuts <paramref name="player"/> out.</summary>
  public bool CanParkLadle(string side, IPlayer? player) =>
    StructureFillers.CanPlace(Api.World, [ShankCell(side)], player);

  /// <summary>Whether an interactable entity stands where the shank of a ladle parked on <paramref name="side"/> would.</summary>
  public bool EntityInShankCell(string side) =>
    StructureFillers.EntityInTheWay(Api.World, Block, Pos, [ShankCell(side)])
    != null;

  private void RemoveShankFiller() {
    if (!IsLadle || Api == null)
      return;
    string side = BlockShankLadle.SideOf(Api.World.GetBlock(ParkedLadleCode));
    StructureFillers.RemoveFillers(Api.World, Pos, [ShankCell(side)]);
  }

  /// <summary>Parks <paramref name="ladleStack"/> under the tap with its bowl facing <paramref name="side"/> and its shank in the cell opposite, adopting any metal it already holds, and fills that cell.</summary>
  public void AddLadle(ItemStack ladleStack, string side) {
    (ItemStack? content, int units) = MoltenContents.Read(
      ladleStack,
      MoltenContents.BarrelUnitsKey,
      Api.World
    );
    _ladle.Hold(
      content,
      units,
      units > 0 ? BlockShankLadle.SlagOf(ladleStack) : 0
    );
    LadleCoverFuel = LadleCover.Of(ladleStack);
    // Reads capacity off the parked block instance.
    LadleMaxUnits =
      (ladleStack.Block as BlockShankLadle)?.MaxUnits
      ?? IiexValues.ShankLadleMaxUnits;
    // Stores the exact construction(riveted|cast) variant code, avoiding a mismatch on detach.
    LadleCode =
      (ladleStack.Block as BlockShankLadle)?.CodeFacing(side)
      ?? ladleStack.Block?.Code?.Clone();
    IsLadle = true;
    IsMold = false;
    ParkedVessel = null;
    StructureFillers.PlaceFillers(Api.World, Pos, [ShankCell(side)]);
  }

  /// <summary>Removes the parked ladle and returns it, preserving its contents in <c>blockEntityAttributes</c>.</summary>
  public ItemStack RemoveLadle() {
    RemoveShankFiller();
    IsLadle = false;
    Block ladleBlock = Api.World.GetBlock(ParkedLadleCode);
    var stack = new ItemStack(
      (ladleBlock as BlockShankLadle) is { } ladle
        ? Api.World.GetBlock(ladle.CodeFacing("n")) ?? ladleBlock
        : ladleBlock
    );
    BlockShankLadle.Store(
      stack,
      LadleMetalContent,
      LadleCurrentUnits,
      LadleSlagUnits,
      LadleCoverFuel
    );
    LadleCoverFuel = null;
    _ladle.Clear();
    LadleMaxUnits = IiexValues.ShankLadleMaxUnits;
    LadleCode = null;
    return stack;
  }

  /// <summary>The code of the ladle actually parked here; falls back to the dried riveted variant when none was stored.</summary>
  private AssetLocation ParkedLadleCode =>
    LadleCode
    ?? new AssetLocation(
      IiexBlocks.MoltenShankladle.Of(
        IiexBlocks.MoltenShankladle.Construction.Riveted,
        IiexBlocks.MoltenShankladle.Daub.Dried,
        IiexBlocks.MoltenShankladle.Side.N
      )
    );

  #endregion

  #region Mold attach / detach

  /// <summary>Parks <paramref name="itemStack"/> (a large mold) under the tap, adopting any metal it already holds.</summary>
  public void AddMold(ItemStack itemStack) {
    MoldStack = itemStack.Clone();
    MoldStack.StackSize = 1;

    (ItemStack? content, int units) = MoltenContents.Read(
      itemStack,
      MoltenContents.MoldUnitsKey,
      Api.World
    );
    _mold.Hold(content, units);
    MoldMaxUnits =
      MoldStack.Block?.Attributes?["requiredUnits"].AsInt(
        IiexValues.MoldDefaultUnits
      ) ?? IiexValues.MoldDefaultUnits;
    IsMold = true;
    IsLadle = false;
    ParkedVessel = null;
  }

  /// <summary>Empties the cast out of the parked mold, leaving the mold itself parked.</summary>
  public void EmptyCast(out ItemStack? content, out int units, out int slag) {
    content = MoldMetalContent;
    units = MoldCurrentUnits;
    slag = MoldSlagUnits;
    _mold.Clear();
  }

  /// <summary>Removes the parked mold and returns it, preserving any cast metal in <c>blockEntityAttributes</c>.</summary>
  public ItemStack RemoveMold() {
    IsMold = false;
    var stack = MoldStack!.Clone();
    stack.Attributes?.RemoveAttribute("blockEntityAttributes");

    MoltenContents.Write(
      stack,
      MoltenContents.MoldUnitsKey,
      MoldMetalContent,
      MoldCurrentUnits
    );

    MoldStack = null;
    _mold.Clear();
    MoldMaxUnits = IiexValues.MoldDefaultUnits;
    _moldMesh = null;
    _tessellatedMoldCode = null;
    return stack;
  }

  /// <summary>Parks one of <paramref name="vesselStack"/>, an <see cref="IMoltenFillable"/>, under an empty tap,
  /// drawn turned to <paramref name="side"/> (<c>n</c>, <c>e</c>, <c>s</c> or <c>w</c>, the way the parker
  /// looked).</summary>
  public void AddVessel(ItemStack vesselStack, string side) {
    ParkedVessel = vesselStack.Clone();
    ParkedVessel.StackSize = 1;
    _vesselSide = side;
  }

  /// <summary>Removes the parked vessel and returns its stack with whatever it was filled with.</summary>
  public ItemStack RemoveVessel() {
    ItemStack stack = ParkedVessel!;
    ParkedVessel = null;
    return stack;
  }

  /// <summary>Whether a ladle, a mold or another vessel is currently parked under the tap.</summary>
  public bool HasContent => IsLadle || IsMold || ParkedVessel != null;

  #endregion

  #region Server tick: drain network into the current content

  private void OnServerTick(float dt) {
    string metal = CellMetalType;
    float temperature = CellTemperature;
    TickSpill();
    _stream.Update(Drain() > 0, metal, temperature);
  }

  // Units moved into the parked content this tick.
  private int Drain() {
    // Must run ahead of the pour gate: keeps a live coefficient change applied to already-cast metal.
    if (IsMold && MoldMetalContent != null && MoldCurrentUnits > 0)
      MoltenMetal.SyncCooldownSpeed(
        Api.World,
        MoldMetalContent,
        MoldCooldownSpeed
      );

    if (!HasMoltenMetal)
      return 0;

    if (!HasContent)
      return DropToFloor();

    if (ParkedVessel != null)
      return DrainIntoVessel(ParkedVessel);

    // Ladles accept metal even when hardened; it re-melts once the mean reaches the melting point. A hardened mold
    // holds a finished cast.
    if (IsLadle) {
      if (BlockShankLadle.IsWet(Api.World.GetBlock(ParkedLadleCode)))
        return 0;
      return DrainIntoLadle();
    } else if (IsMold && !IsMoldHardened) {
      return DrainInto(_mold, MoldMaxUnits, MoldCooldownSpeed);
    }
    return 0;
  }

  // Offers the vessel one tick's pour from the tap's cell, writing into its stack; returns the units it took.
  private int Offer(ItemStack vessel) {
    int offered = (int)Math.Min(DrainSpeed, CellAmount);
    if (
      offered <= 0
      || vessel.Collectible is not IMoltenFillable fillable
      || MoltenMetal.CreateStack(Api.World, CellMetalType, CellTemperature)
        is not { } metal
    )
      return 0;
    return fillable.FillHeld(Api.World, vessel, metal, offered);
  }

  // The vessel is filled first, so the cell loses only what the vessel took.
  private int DrainIntoVessel(ItemStack vessel) {
    int taken = Offer(vessel);
    if (taken <= 0)
      return 0;
    int drained = (int)DrainMetal(taken);
    PlayDrainSound();
    MarkDirty();
    return drained;
  }

  // Units poured into the parked ladle's bath this tick; slag floats over the metal in the ladle's one capacity.
  private int DrainIntoLadle() {
    int taken = DrainInto(
      _ladle,
      LadleMaxUnits,
      LadleCooling.ShankRate(LadleMaxUnits, LadleCoverFuel)
    );
    if (taken > 0)
      MoltenMetal.SyncCooldownSpeed(
        Api.World,
        LadleMetalContent!,
        LadleCooling.ShankRate(LadleHeld, LadleCoverFuel)
      );
    return taken;
  }

  private int DrainInto(MoltenHold hold, int capacity, float rate) {
    int held = hold.Units + hold.Slag;
    if (held >= capacity)
      return 0;
    string type = CellMetalType;
    float temp = CellTemperature;
    int toDrain = (int)Math.Min(DrainSpeed, capacity - held);
    if (toDrain <= 0)
      return 0;
    // Units a schematic paste left without their metal are replaced by what pours next.
    if (hold.Carrier == null && hold.Units > 0)
      hold.Clear();
    hold.ReadCarrier(Api.World);
    hold.Bath.Add(type, toDrain, temp, capacity, out int room);
    if (room <= 0)
      return 0;
    float drained = DrainMetal(toDrain);
    if (drained <= 0f)
      return 0;
    int taken = hold.RunIn(Api.World, (int)drained, type, temp, capacity, rate);
    if (taken <= 0)
      return 0;
    PlayDrainSound();
    MarkDirty();
    return taken;
  }

  // With nothing parked the stream falls from the tap through open cells and lands by the spill rule, slag as a heap;
  // a tap standing on a floor holds the spill in its own cell.
  private int DropToFloor() {
    if (Api.Side != EnumAppSide.Server)
      return 0;
    IBlockAccessor blocks = Api.World.BlockAccessor;
    BlockPos below = Pos.DownCopy();
    if (MoltenSpill.FallCell(blocks, below) == null)
      return HoldSpill(MoltenSpill.FloorOf(blocks.GetBlock(below)));
    if (MoltenSpill.CatchCell(blocks, below) is not { } cell)
      return 0;

    int landed = MoltenSpill.Pour(
      Api,
      Pos,
      cell,
      CellMetalType,
      CellTemperature,
      Math.Min((int)DrainSpeed, CellAmount),
      ref _lastDrainSoundMs,
      LeftOpenByUid
    );
    if (landed > 0)
      DrainMetal(landed);
    return landed;
  }

  // Takes what the spill has room for: none over a floor that loses it, onto set metal or another metal, or once full.
  private int HoldSpill(SpillFloor floor) {
    string type = CellMetalType;
    if (
      floor == SpillFloor.None
      || Spill.Solidified
      || (Spill.CellAmount > 0 && Spill.CellMetalType != type)
    )
      return 0;
    int room = Spill.MaxUnitCapacity - Spill.CellAmount;
    if (room <= 0)
      return 0;

    float temp = CellTemperature;
    float drained = DrainMetal(Math.Min((int)DrainSpeed, room));
    if (drained <= 0f)
      return 0;
    bool started = Spill.CellAmount == 0;
    Spill.PushMetalRaw((int)drained, type, temp, Api.World);
    if (started) {
      SpillYield = MoltenSpill.YieldOf(floor);
      if (floor == SpillFloor.Burnt)
        MoltenSpill.Ignite(Api.World, [Pos], LeftOpenByUid);
    }
    PlayDrainSound();
    MarkDirty();
    return (int)drained;
  }

  private void PlayDrainSound() =>
    ExSounds.PlayThrottled(
      Api,
      Pos,
      ExSounds.MoltenMetal,
      ref _lastDrainSoundMs,
      ExSounds.ClipLengthMs(ExSounds.MoltenMetal),
      0.5f
    );

  /// <summary>True while the parked mold holds metal that has cooled below its hardened threshold.</summary>
  public bool IsMoldHardened =>
    MoldMetalContent != null
    && MoltenMetal.IsHardened(Api.World, MoldMetalContent);

  #endregion

  #region Serialization

  protected override void DeclareState(ExBlockState state) {
    _stream.Declare(state);
    state.String(
      "leftOpenBy",
      () => LeftOpenByUid.Length > 0 ? LeftOpenByUid : null,
      v => LeftOpenByUid = v ?? ""
    );
    // Content stacks are written unconditionally, even when null, unlike ExBlockState.Stack.
    state.Tree(
      "tapContent",
      tree => {
        tree.SetBool("isLadle", IsLadle);
        tree.SetString("ladleCode", LadleCode?.ToString() ?? "");
        _ladle.Save(tree, LadleKeys);
        tree.SetInt("ladleMaxUnits", LadleMaxUnits);
        if (LadleCoverFuel != null)
          tree.SetString("ladleCover", LadleCoverFuel);

        tree.SetBool("isMold", IsMold);
        tree.SetItemstack("moldStack", MoldStack);
        _mold.Save(tree, MoldKeys);
        tree.SetInt("moldMaxUnits", MoldMaxUnits);

        if (ParkedVessel != null) {
          tree.SetItemstack(VesselKey, ParkedVessel);
          tree.SetString(VesselSideKey, _vesselSide);
        }
      },
      (tree, world) => {
        IsLadle = tree.GetBool("isLadle");
        // Empty when the save carries no code; ParkedLadleCode then falls back to the dried riveted ladle.
        string savedLadle =
          PlatedToRiveted.Ladle(tree.GetString("ladleCode", "")) ?? "";
        LadleCode =
          savedLadle.Length > 0 ? new AssetLocation(savedLadle) : null;
        _ladle.Load(tree, LadleKeys, world);
        LadleMaxUnits = tree.GetInt(
          "ladleMaxUnits",
          IiexValues.ShankLadleMaxUnits
        );
        LadleCoverFuel = tree.GetString("ladleCover");

        IsMold = tree.GetBool("isMold");
        MoldStack = tree.GetResolvedStack("moldStack", world);
        _mold.Load(tree, MoldKeys, world);
        MoldMaxUnits = tree.GetInt("moldMaxUnits", IiexValues.MoldDefaultUnits);

        ParkedVessel = tree.GetResolvedStack(VesselKey, world);
        _vesselSide = tree.GetString(VesselSideKey, "n");
      }
    );
  }

  /// <inheritdoc/>
  protected override string DrawnKey =>
    $"{base.DrawnKey}|{IsLadle}|{ParkedLadleCode}|{IsMold}|{MoldStack?.Collectible?.Code}"
    + $"|{ParkedVessel?.Collectible?.Code}|{_vesselSide}";

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool wasLadle = IsLadle;
    bool wasMold = IsMold;
    base.FromTreeAttributes(tree, worldForResolving);

    if (IsLadle != wasLadle || IsMold != wasMold) {
      _moldMesh = null;
      _tessellatedMoldCode = null;
    }
    if (Api?.Side == EnumAppSide.Client) {
      UpdateRenderer();
      _stream.Refresh();
    }
  }

  /// <summary>Maps the tap's parked content stacks to the destination world's item ids for schematic paste.</summary>
  public override void OnStoreCollectibleMappings(
    Dictionary<int, AssetLocation> blockIdMapping,
    Dictionary<int, AssetLocation> itemIdMapping
  ) {
    base.OnStoreCollectibleMappings(blockIdMapping, itemIdMapping);
    _ladle.StoreMapping(Api.World, blockIdMapping, itemIdMapping);
    MoldStack?.Collectible?.OnStoreCollectibleMappings(
      Api.World,
      new DummySlot(MoldStack),
      blockIdMapping,
      itemIdMapping
    );
    _mold.StoreMapping(Api.World, blockIdMapping, itemIdMapping);
    ParkedVessel?.Collectible?.OnStoreCollectibleMappings(
      Api.World,
      new DummySlot(ParkedVessel),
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
    // FixMapping false means the destination world lacks the item; each stack is nulled to avoid a mis-resolved id.
    _ladle.LoadMapping(worldForResolve, oldBlockIdMapping, oldItemIdMapping);
    if (
      MoldStack?.FixMapping(
        oldBlockIdMapping,
        oldItemIdMapping,
        worldForResolve
      ) == false
    )
      MoldStack = null;
    else
      MoldStack?.Collectible.OnLoadCollectibleMappings(
        worldForResolve,
        new DummySlot(MoldStack),
        oldBlockIdMapping,
        oldItemIdMapping,
        resolveImports
      );
    _mold.LoadMapping(worldForResolve, oldBlockIdMapping, oldItemIdMapping);
    if (
      ParkedVessel?.FixMapping(
        oldBlockIdMapping,
        oldItemIdMapping,
        worldForResolve
      ) == false
    )
      ParkedVessel = null;
    else
      ParkedVessel?.Collectible.OnLoadCollectibleMappings(
        worldForResolve,
        new DummySlot(ParkedVessel),
        oldBlockIdMapping,
        oldItemIdMapping,
        resolveImports
      );
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);

    if (IsLadle)
      AppendContentInfo(
        dsc,
        Lang.Get("iiex:canal-label-ladle"),
        LadleMetalContent,
        LadleCurrentUnits,
        LadleMaxUnits,
        LadleSlagUnits
      );
    else if (IsMold)
      AppendContentInfo(
        dsc,
        Lang.Get("iiex:canal-label-mold"),
        MoldMetalContent,
        MoldCurrentUnits,
        MoldMaxUnits,
        MoldSlagUnits
      );
    else if (ParkedVessel != null)
      AppendVesselInfo(dsc, ParkedVessel);
    AppendLadleWaitingInfo(dsc);
    AppendSpillInfo(dsc);
  }

  private void AppendLadleWaitingInfo(StringBuilder dsc) {
    if (
      !IsLadle
      || !HasMoltenMetal
      || BlockShankLadle.IsWet(Api.World.GetBlock(ParkedLadleCode))
    )
      return;
    string offered = MoltenMetal.DisplayName(CellMetalType);
    if (
      LadleMetalContent != null
      && BlockEntityShankLadle.HoldsOtherMetal(
        LadleMetalContent,
        LadleCurrentUnits,
        CellMetalType
      )
    )
      dsc.AppendLine(
        Lang.Get(
          IiexLang.LadleWaitsCanalLadleMetal,
          offered,
          MoltenMetal.DisplayName(LadleMetalContent.Collectible.Code.ToString())
        )
      );
    else if (LadleHeld >= LadleMaxUnits)
      dsc.AppendLine(Lang.Get(IiexLang.LadleWaitsCanalLadleFull, offered));
  }

  private void AppendVesselInfo(StringBuilder dsc, ItemStack vessel) {
    dsc.AppendLine(vessel.GetName());
    // Asked on a copy, so reading the block info fills nothing.
    if (HasMoltenMetal && Offer(vessel.Clone()) <= 0)
      dsc.AppendLine(
        Lang.Get(
          IiexLang.VesselWaitsCanal,
          MoltenMetal.DisplayName(CellMetalType)
        )
      );
  }

  private void AppendSpillInfo(StringBuilder dsc) {
    if (Spill is not { CellAmount: > 0 } cell)
      return;
    string metal = MoltenMetal.DisplayName(cell.CellMetalType);
    string temperature = MoltenMetal.FormatTemperature(cell.CellTemperature);
    dsc.AppendLine(
      cell.Solidified
        ? Lang.Get(
          "iiex:canal-solidified",
          cell.CellAmount,
          cell.MaxUnitCapacity,
          metal,
          temperature
        )
        : Lang.Get(
          "iiex:canal-content2",
          cell.CellAmount,
          cell.MaxUnitCapacity,
          metal,
          Lang.Get("iiex:metalstate-liquid"),
          temperature
        )
    );
  }

  private void AppendContentInfo(
    StringBuilder dsc,
    string label,
    ItemStack? content,
    int currentUnits,
    int maxUnits,
    int slagUnits = 0
  ) {
    if (content == null || currentUnits <= 0) {
      dsc.AppendLine(Lang.Get("iiex:canal-content-empty", label));
      return;
    }

    float temp = MoltenMetal.GetTemperature(Api.World, content);
    string state = Lang.Get(
      MoltenMetal.StateOf(Api.World, content) switch {
        MoltenState.Liquid => "iiex:metalstate-liquid",
        MoltenState.Hardened => "iiex:metalstate-hardened",
        _ => "iiex:metalstate-cooling",
      }
    );
    if (slagUnits > 0) {
      dsc.AppendLine(
        Lang.Get(
          "iiex:canal-content-slag",
          label,
          currentUnits + slagUnits,
          maxUnits,
          currentUnits,
          MoltenMetal.DisplayName(content.Collectible.Code.ToString()),
          slagUnits,
          state,
          MoltenMetal.FormatTemperature(temp)
        )
      );
      return;
    }
    dsc.AppendLine(
      Lang.Get(
        "iiex:canal-content",
        label,
        currentUnits,
        maxUnits,
        MoltenMetal.DisplayName(content.Collectible.Code.ToString()),
        state,
        MoltenMetal.FormatTemperature(temp)
      )
    );
  }

  #endregion

  #region Tessellation

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    base.OnTesselation(mesher, tesselator);

    if (IsLadle) {
      if (_ladleMesh == null || !Equals(_tessellatedLadleCode, ParkedLadleCode)) {
        Block? ladleBlock = Api.World.GetBlock(ParkedLadleCode);
        if (ladleBlock != null) {
          tesselator.TesselateBlock(ladleBlock, out _ladleMesh);
          _tessellatedLadleCode = ParkedLadleCode;
        }
      }
      if (_ladleMesh != null)
        mesher.AddMeshData(_ladleMesh);
    } else if (IsMold && MoldStack?.Block != null) {
      if (
        _moldMesh == null
        || !Equals(_tessellatedMoldCode, MoldStack.Block.Code)
      ) {
        tesselator.TesselateBlock(MoldStack.Block, out _moldMesh);
        _tessellatedMoldCode = MoldStack.Block.Code;
        _moldMesh.Translate(0f, MoldMeshRaiseY, 0f);

        float rotY = (Block?.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;
        if (rotY != 0f)
          _moldMesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0f, rotY, 0f);
      }
      mesher.AddMeshData(_moldMesh);
    } else if (ParkedVessel != null) {
      AddVesselMesh(mesher, tesselator, ParkedVessel);
    }

    return true;
  }

  // The vessel's own shape at the ladle's place, turned as a ladle parked from the same side is.
  private void AddVesselMesh(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator,
    ItemStack vessel
  ) {
    MeshData? mesh = null;
    if (vessel.Block is { } block)
      tesselator.TesselateBlock(block, out mesh);
    else if (vessel.Item is { } item && Api is ICoreClientAPI capi)
      mesh = ExChunkMesh.OfItem(capi, tesselator, item);
    if (mesh == null)
      return;

    int turn = ExOrientation.AngleFromSide(_vesselSide);
    if (turn != 0)
      mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0f, turn * GameMath.DEG2RAD, 0f);
    mesher.AddMeshData(mesh);
  }

  #endregion
}
