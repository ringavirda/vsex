using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Molten;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>
/// Reverberatory puddling furnace, standing on its hearth part and holding the bed, the door's two leaves and
/// the cinder tap under the door. Inherits the fire, heat-balance and extinguish path of
/// <see cref="BlockEntityFireboxFurnace"/>; puddled iron leaves as pasty balls through the door, with no pool.
/// </summary>
[BlockEntityRegister]
public class BlockEntityPuddlingFurnace
  : BlockEntityFireboxFurnace,
    IControlStates,
    ICasingPart,
    ILinedPart,
    IStructureFittings,
    IGlowsWithHeat,
    IMoltenStreamSource {
  #region Reverberatory geometry

  // No shaft bounds declared: the base derives the firebox cell from FurnaceCellRoles.Firebox.

  /// <summary>The bed's cell, where the work sits.</summary>
  protected override Vec3i ShaftCentre => new(0, 0, -1);

  /// <summary>The world cell of the bed's fire-end row, where the work sits.</summary>
  public BlockPos BedCell => ShaftCentrePos;

  /// <summary>The cell of the working door's opening, over the tap front.</summary>
  /// <summary>Structure-local offset of the door's opening cell.</summary>
  public static Vec3i DoorOffset => new(0, 1, 0);

  protected override Vec3i? DoorCell => DoorOffset;

  // MetalTapPos stays null: puddled iron leaves as pasty balls through the door; SlagTapPos is the cinder tap.

  #endregion

  #region Casing cells

  private PuddlingFrame Frame => PuddlingFrame.Of(Block);

  /// <summary>The fit states of the hearth part's cells.</summary>
  public PartCasing Casing { get; } = new(PuddlingCasingLayout.HearthPart);

  /// <inheritdoc/>
  public BlockPos CellPos(PuddlingCasingLayout.Row row) =>
    Frame.At(Pos, PuddlingCasingLayout.LocalOf(row));

  /// <inheritdoc/>
  public string FaceOf(PuddlingCasingLayout.Row row) => Frame.Side(row.Side);

  /// <inheritdoc/>
  public void CasingChanged() => MarkDirty();

  /// <summary>The cased cells of both parts as the furnace stands: each row's world cell and the wall it is on in the
  /// hearth's north frame, turned with the structure.</summary>
  public IEnumerable<(
    PuddlingCasingLayout.Row Row,
    BlockPos Cell,
    string Side
  )> CasingCells() {
    foreach (PuddlingCasingLayout.Row row in PuddlingCasingLayout.Rows)
      yield return (row, Frame.At(Pos, row.Cell), row.Side);
  }

  /// <summary>The cased cell at a world position.</summary>
  /// <param name="pos">Any world position.</param>
  /// <returns>The cell's row, its world cell and wall; null when no cased cell of this furnace is there.</returns>
  public (
    PuddlingCasingLayout.Row Row,
    BlockPos Cell,
    string Side
  )? CasingCellAt(BlockPos pos) {
    foreach (var cell in CasingCells())
      if (cell.Cell.Equals(pos))
        return cell;
    return null;
  }

  /// <summary>The fire end part of the furnace, or null when none stands at its place.</summary>
  public BlockEntityPuddlingFirebox? FirePart =>
    Api?.World.BlockAccessor.GetBlockEntity(
      Frame.At(Pos, PuddlingCasingLayout.FirePrincipal)
    ) as BlockEntityPuddlingFirebox;

  /// <summary>The world cell of a stack foot row, turned with the structure.</summary>
  public BlockPos FootCellPos(StackFoot.Row row) => Frame.At(Pos, row.Cell);

  /// <summary>The wall a stack foot row's block faces, a letter of <see cref="BandedBrick.Sides"/>, turned with the structure.</summary>
  public string FootSide(StackFoot.Row row) => Frame.Side(row.Side);

  // The kind a stack foot row's block is placed as, without the lined suffix.
  internal string FootKind(StackFoot.Row row) => Frame.KindDrawn(row.Kind);

  private IReadOnlyList<(StackFoot.Row Row, StackFoot.Held? Held)> FootHeld(
    IBlockAccessor blocks
  ) =>
    [
      .. StackFoot.Rows.Select(row =>
        (
          row,
          StackFoot.Read(
            blocks.GetBlock(FootCellPos(row)),
            row,
            FootSide(row),
            FootKind(row)
          )
        )
      ),
    ];

  // A plain cell that is not turned counts at any fit it holds no block for.
  private static bool Ironed(StackFoot.Row row, StackFoot.Held held) {
    FurnaceCasing.Kind kind = StackFoot.KindOf(row.Kind);
    return held.At == kind.ReachableFits.Length - 1
      || held.At < 0 && kind is { Plates: 0, Stay: false };
  }

  /// <inheritdoc/>
  /// <remarks>The lining of the built parts, the narrow irons of the chimney ring and the pull's chain; the stack
  /// foot's irons and lining are not among them.</remarks>
  public void FitRemaining() {
    foreach (ILinedPart part in LinedParts)
      if (
        part is BlockEntityPuddlingFurnace
          ? IsConstructed
          : FirePart!.IsConstructed
      )
        foreach (int course in part.Lining.Levels)
          part.Line(course);
    PuddlingCourse.IronBare(Api.World, Pos);
    if (
      Api.World.BlockAccessor.GetBlockEntity(PullPos)
      is BlockEntityPuddlingPull pull
    )
      pull.HangRemaining();
  }

  private bool FootIroned =>
    Api?.World.BlockAccessor is { } blocks
    && FootHeld(blocks).All(c => c.Held is { } held && Ironed(c.Row, held));

  // A cell with no brick, or one its row does not take, holds nothing.
  private bool FootLaid =>
    FootHeld(Api.World.BlockAccessor).All(c => c.Held != null);

  // Every brick of the foot is laid and the parts have all their iron, but the foot does not.
  private bool OnlyFootWantsIron =>
    Casing.Complete
    && FirePart?.Casing.Complete == true
    && !FootIroned
    && FootLaid;

  /// <summary>Whether every cell of the stack foot holds its kind at its last fit state in one common brick or a
  /// refractory one, every wall and floor cell lined; a cell whose kind takes no iron also counts while it holds its brick as
  /// laid or lined.</summary>
  public bool FootComplete {
    get {
      if (Api?.World.BlockAccessor is not { } blocks)
        return false;
      var cells = FootHeld(blocks);
      return cells.All(c =>
          c.Held is { } held
          && Ironed(c.Row, held)
          && (!c.Row.Lines || held.Lined)
        )
        && StackFoot.CommonHeld(cells.Select(c => c.Held)).Length <= 1;
    }
  }

  /// <summary>Whether every cell of both parts is at its kind's last fit state, every course of both is lined and the
  /// stack foot is fitted. False while the fire end is missing.</summary>
  public bool CasingComplete =>
    Casing.Complete
    && FirePart?.Casing.Complete == true
    && PartsToLine.Bare == 0
    && FootComplete;

  // LinedKey names another state of this entity.
  private readonly PartLining _lining = new(
    PuddlingHearthLayout.LinedCourses,
    "linedCourses"
  );

  /// <summary>The lined courses of the hearth part as a mask, see
  /// <see cref="PuddlingHearthLayout.LinedCourses"/>.</summary>
  public int LinedCourses => _lining.Lined;

  LiningFurnace ILinedPart.Lining => LiningFurnace.PuddlingHearthOf(Frame);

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

  private IEnumerable<ILinedPart> LinedParts =>
    new BlockEntity?[] { this, FirePart }.OfType<ILinedPart>();

  // The bare courses of the hearth part and the fire end, and all of them.
  private (int Bare, int Total) PartsToLine =>
    LinedParts
      .Select(LiningCourse.ToLine)
      .Aggregate((a, b) => (a.Bare + b.Bare, a.Total + b.Total));

  #endregion

  #region Construction

  private const float BoilLoopVolume = 0.4f;
  private const float BoilLoopSettledVolume = 0.2f;

  private readonly ExSoundLoop _boilLoop = new(ExSounds.Lava, BoilLoopVolume);
  private long _clientTickId;
  private long _workClipTickId;
  private readonly TapPort _tap;

  private ExRightClickConstructable? Construction =>
    GetBehavior<ExRightClickConstructable>();

  /// <summary>Whether every stage of the hearth part is built; an unfinished hearth takes no fettle and no pig
  /// and the furnace does not light on it. A hearth with no construction behaviour counts as built.</summary>
  public bool IsConstructed => Construction?.IsComplete ?? true;

  /// <summary>The index of the hearth part's last construction stage built, 0 before any stage is paid.</summary>
  public int Stage => StructureStanding.Of(this).StageIndex;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the hearth is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    Construction?.GetConstructionInteractionHelp();

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (Construction is { } construction)
      construction.EntityDrawsShape = true;
    _lining.LineOldBuild(IsConstructed);
    if (api is ICoreClientAPI) {
      _clientTickId = RegisterGameTickListener(OnClientTick, 250);
      _workClipTickId = RegisterGameTickListener(KeepWorkClip, WorkClipTickMs);
      _tap.Build();
    } else {
      RegisterGameTickListener(TickTap, TapTickMs);
      RegisterGameTickListener(ExpireWork, WorkExpiryTickMs);
      _soakedAtHours = api.World.Calendar?.TotalHours ?? 0.0;
      RegisterGameTickListener(_ => SoakCharge(), SoakTickMs);
    }
    if (api is ICoreClientAPI && !this.IsOverAir() && Motion is { } motion) {
      motion.Drive(
        new MotionSetup {
          OwnBody = true,
          Compose = _ => IsConstructed ? [.. DoorStages, .. ToolStages] : [],
          Hidden = () => HiddenTools,
        }
      );
      _motionDriven = true;
      motion.Play(MainClip, 0f);
      ApplyPose();
      SyncTool();
    }
    if (_savedGlow is { } saved)
      _litGlow = saved;
    else
      _litGlow = GlowLightLevel;
    _glow.Resume(this, RecheckGlow);
    LiningCourse.ClaimCorners(api, Pos, FootLining);
  }

  /// <summary>A player's break drops what the bed holds (<see cref="PuddlingHearth.BreakDrops"/>) and the irons and
  /// bolts the hearth part's casing cells were paid, over the bed's cell; nothing refuses the break, lit, hot or loaded.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Api?.Side == EnumAppSide.Server) {
      Vec3d at = BedCell.ToVec3d().Add(0.5, 1.0, 0.5);
      foreach (ItemStack stack in Hearth.BreakDrops(Api.World))
        Api.World.SpawnItemEntity(stack, at);
      foreach (ItemStack stack in Casing.Drops(Api.World))
        Api.World.SpawnItemEntity(stack, at);
    }
    base.OnBlockBroken(byPlayer);
  }

  public override void OnBlockRemoved() {
    GlowRelight.Clear(
      this,
      _glow,
      ref _litGlow,
      [.. PuddlingHearthLayout.GlowCells().Select(c => Frame.At(Pos, c))]
    );
    LiningCourse.ReleaseCorners(Api, Pos);
    DisposeClient();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    LiningCourse.ReleaseCorners(Api, Pos);
    DisposeClient();
    base.OnBlockUnloaded();
  }

  private void DisposeClient() {
    if (_clientTickId != 0) {
      UnregisterGameTickListener(_clientTickId);
      _clientTickId = 0;
    }
    if (_workClipTickId != 0) {
      UnregisterGameTickListener(_workClipTickId);
      _workClipTickId = 0;
    }
    _boilLoop.Dispose();
    _tap.Dispose();
  }

  // Quieter once the bath has begun to settle.
  private void OnClientTick(float dt) {
    _boilLoop.Volume = Hearth.ShowsSkin
      ? BoilLoopSettledVolume
      : BoilLoopVolume;
    _boilLoop.Update(
      Api,
      Pos,
      Hearth.HasBath && !Hearth.IsFrozen && Hearth.Carbon > 0f && !DamperShut
    );
  }

  #endregion

  #region Render

  // Static mesh whose contents change: drawn through OnTesselation with a per-block-entity element set.
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);

    Drawing bed = TakeDrawing();
    string key = KeyOf(bed);
    if (!BlockEntityStructureFiller.AsksForCell(mesher))
      _drawnKey = key;
    string paidKey = "";
    ITexPositionSource source =
      Construction?.PaidTextureSource(tesselator, out paidKey)
      ?? tesselator.GetTextureSource(Block);
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        key + "|" + paidKey,
        () => BuildHearthMesh(capi, tesselator, bed, source)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);

    // True suppresses the default block mesh.
    return true;
  }

  /// <summary>The key the hearth's mesh is cached under: the built stage, every state the bed draws, whether
  /// the motion layer draws the door, whether the tap is open, and the heat each glowing element shows.</summary>
  internal string MeshKey => KeyOf(TakeDrawing());

  private string KeyOf(Drawing bed) =>
    bed.Stage
    + "|"
    + bed.BedKey
    + "|"
    + Casing.Key
    + (bed.DoorAnimated ? "|door" : "")
    + (bed.Plugged ? "" : "|open")
    + "|l"
    + bed.Lined
    + "|g"
    + bed.Heat?.Key;

  // The client's last drawn or redrawn MeshKey; written off-thread by OnTesselation.
  private volatile string? _drawnKey;

  /// <summary>Constant: the client redraws itself when its <see cref="MeshKey"/> moves, and a redraw packet is a
  /// same-id exchange that relights the lit door cells.</summary>
  protected override string? DrawnKey => "";

  private static readonly Vec3i PullCell = new(3, 1, 1);

  private BlockPos PullPos => Frame.At(Pos, PullCell);

  /// <summary>The pull's cell holds a pull facing as the hearth with its chain hung.</summary>
  protected override string? UnfinishedReason(BlockPos at) {
    if (!at.Equals(PullPos))
      return null;
    string? missing = Api.World.BlockAccessor.GetBlock(at) switch {
      BlockPuddlingPull pull
        when pull.Variant["side"] != Block.Variant["side"] =>
        IiexLang.PuddlingNopull,
      BlockPuddlingPull
        when Api.World.BlockAccessor.GetBlockEntity(at)
          is not BlockEntityPuddlingPull { ChainedTop: not null } =>
        IiexLang.PuddlingNochain,
      _ => null,
    };
    return missing is null ? null : Lang.Get(missing);
  }

  #region Chimney

  private const string StackMetresKey = "stackMetres";
  private const string LinedKey = "lined";

  // m: the stack of the chimney read last; a tree without the key has the 11 m one.
  private int _stackMetres = 11;

  // False on a hearth placed before the key was saved.
  private bool _lined;

  private PuddlingChimney.Reading? _chimney;

  /// <inheritdoc/>
  public override float RatedStackHeightMetres => 11f;

  protected override float StackHeightMetres => _stackMetres;

  protected override BlockPos? StackTopCell =>
    base.StackTopCell is { } drawn
      ? new BlockPos(drawn.X, Pos.Y + _stackMetres, drawn.Z, drawn.dimension)
      : null;

  public override void OnBlockPlaced(ItemStack? byItemStack = null) {
    base.OnBlockPlaced(byItemStack);
    _lined = true;
  }

  // The chimney as it stands; the last reading while a chunk under it is unloaded.
  private PuddlingChimney.Reading? Chimney() {
    if (Api is null || !ChimneyLoaded())
      return _chimney;
    PuddlingChimney.Reading read = PuddlingChimney.Read(
      Api.World.BlockAccessor.GetBlock,
      Pos,
      Block.Variant["side"],
      at =>
        Api.World.BlockAccessor.GetBlockEntity(at)
          is BlockEntityStackDamper { IsConstructed: true },
      Frame.Mirrored
    );
    if (
      Api.Side == EnumAppSide.Server
      && read.StackTop is not null
      && read.Metres != _stackMetres
    ) {
      _stackMetres = read.Metres;
      MarkDirty(true);
    }
    _chimney = read;
    return read;
  }

  // Both chunk corners of the ring's square: it is narrower than a chunk, so it spans no third one a side.
  private bool ChimneyLoaded() {
    foreach (int x in (ReadOnlySpan<int>)[2, 4])
      foreach (int z in (ReadOnlySpan<int>)[-2, 0])
        if (
          Api.World.BlockAccessor.GetChunkAtBlockPos(
            Frame.At(Pos, new Vec3i(x, 0, z))
          ) == null
        )
          return false;
    return true;
  }

  protected override IEnumerable<MissingCell> MissingBeyondLayout() {
    if (Chimney() is not { } chimney)
      yield break;
    foreach (PuddlingChimney.Lack lack in chimney.Missing)
      yield return new MissingCell(
        Api.World.BlockAccessor.GetBlock(lack.At),
        lack.Wanted,
        lack.At,
        null
      ) {
        Reason = lack.Reason,
        Unfinished = lack.Unfinished,
      };
  }

  // A top's cells are the furnace's at every stage; ring and flue once the walk finds them whole.
  protected override bool OwnsBeyondLayout(BlockPos worldCell) {
    if (
      Math.Abs(worldCell.X - Pos.X) > 5
      || Math.Abs(worldCell.Z - Pos.Z) > 5
      || worldCell.Y <= Pos.Y
    )
      return false;
    BlockPos principal = Api.World.BlockAccessor.GetBlockEntity(worldCell)
      is BlockEntityStructureFiller { Principal: { } named }
      ? named
      : worldCell;
    Block part = Api.World.BlockAccessor.GetBlock(principal);
    if (part is BlockPuddlingTop && InBore(principal))
      return true;
    return Chimney() is { StackTop: { } stackTop }
      && worldCell.Y >= Pos.Y + 3
      && worldCell.Y <= stackTop.Y
      && Math.Abs(worldCell.X - stackTop.X) <= 1
      && Math.Abs(worldCell.Z - stackTop.Z) <= 1;
  }

  private bool InBore(BlockPos pos) {
    BlockPos bore = Frame.At(Pos, new Vec3i(3, 0, -1));
    return pos.X == bore.X && pos.Z == bore.Z;
  }

  /// <summary>Reads the chimney's height ahead of the base's look for the damper over it.</summary>
  protected override void ScanForOutlets() {
    Chimney();
    base.ScanForOutlets();
  }

  #endregion

  float? IGlowsWithHeat.HeatOf(string path) => Hearth.HeatOf(path);

  // What one key and one mesh are both made from: the main thread changes the bed while a mesh is built.
  private sealed record Drawing(
    int Stage,
    string[] Elements,
    string BedKey,
    int Eighths,
    bool Frozen,
    string CanalTexture,
    bool DoorAnimated,
    bool Plugged,
    int Lined,
    HeatShape? Heat
  );

  private Drawing TakeDrawing() {
    int lined = LinedCourses;
    string[] elements = Hearth.DrawnElements(Stage, IsConstructed, lined);
    return new(
      Stage,
      elements,
      Hearth.MeshKey,
      Hearth.SurfaceEighths,
      Hearth.IsFrozen,
      Hearth.CanalTexture,
      DoorAnimated,
      IsPlugged,
      lined,
      ReadHeat(elements)
    );
  }

  private sealed record KeyedShape(string Elements, Shape Shape);

  private volatile KeyedShape? _keyShape;
  internal Shape? SourceShape { get; set; }

  // The drawn part of the hearth's shape is kept until the drawn elements change: MeshKey is read too often to
  // prune the shape at each call.
  private HeatShape? ReadHeat(string[] drawn) {
    string elements = string.Join(',', drawn);
    KeyedShape? keyed = _keyShape;
    if (keyed?.Elements != elements) {
      if (Source is not { } shape)
        return null;
      _keyShape = keyed = new(elements, ExShapeElements.Pruned(shape, drawn));
    }
    return HeatShape.Read(keyed.Shape, Block, this);
  }

  private Shape? Source =>
    SourceShape ??= ExMeshCache.SharedShape(
      Api,
      ExMeshCache.ShapePathOf(Block)
    );

  /// <summary>The shape elements the hearth part draws for its built stages and what the bed holds.</summary>
  internal string[] DrawnElements() =>
    Hearth.DrawnElements(Stage, IsConstructed, LinedCourses);

  private MeshData? BuildHearthMesh(
    ICoreClientAPI capi,
    ITesselatorAPI tesselator,
    Drawing bed,
    ITexPositionSource source
  ) {
    if (Source is not { } shape)
      return null;

    tesselator.TesselateShape(
      "puddling hearth",
      DrawnShape(shape, bed),
      out MeshData mesh,
      HeatTextures.ForCollectible(capi, Block, shape, source)
    );
    if (Casing.Draw(capi, tesselator, Block) is { } casing)
      mesh.AddMeshData(casing);
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }

  /// <summary>The part of the hearth's shape this furnace draws: its <see cref="DrawnElements"/>, less the door
  /// while the motion layer draws it, with the tap canal faced in the bed's surface, a set bath in its own texture and
  /// sunk by what was broken out of it, and the declared groups glowing with their heat.</summary>
  /// <param name="shape">The hearth's full shape; not modified.</param>
  internal Shape DrawnShape(Shape shape) => DrawnShape(shape, TakeDrawing());

  private static Shape DrawnShape(Shape shape, Drawing bed) {
    // Prunes the element tree directly, not through selectiveElements matching.
    Shape drawn = ExShapeElements.Pruned(shape, bed.Elements);
    if (bed.DoorAnimated)
      drawn = ExShapeElements.Without(drawn, DoorParts);
    Shape canal = ExShapeElements.Retextured(
      ExShapeElements.Pruned(
        drawn,
        [PuddlingHearthLayout.TapCanalElement + "/*"]
      ),
      PuddlingHearthLayout.SoleTexture,
      bed.CanalTexture
    );
    drawn.Elements =
    [
      .. ExShapeElements
        .Without(drawn, [PuddlingHearthLayout.TapCanalElement])
        .Elements,
      .. canal.Elements,
    ];
    int eighths = bed.Eighths;
    foreach (ShapeElement group in drawn.Elements)
      if (eighths < 8 && group.Name + "/*" == PuddlingHearthLayout.BathElement)
        foreach (ShapeElement surface in group.Children ?? [])
          Sunk(surface, eighths / 8.0);
    if (bed.Frozen)
      drawn = ExShapeElements.Retextured(drawn, "bath", "bathset");
    return bed.Heat?.Heated(drawn) ?? drawn;
  }

  // Scales the element's height about its foot, and what stands on it with it.
  private static void Sunk(ShapeElement el, double share) {
    if (el.From is not { } from || el.To is not { } to)
      return;
    el.To = [to[0], from[1] + (to[1] - from[1]) * share, to[2]];
    foreach (ShapeElement child in el.Children ?? [])
      SunkWithin(child, share);
  }

  // A child's heights are measured from its parent's foot.
  private static void SunkWithin(ShapeElement el, double share) {
    if (el.From is not { } from || el.To is not { } to)
      return;
    el.From = [from[0], from[1] * share, from[2]];
    el.To = [to[0], to[1] * share, to[2]];
    foreach (ShapeElement child in el.Children ?? [])
      SunkWithin(child, share);
  }

  #endregion

  #region Door

  /// <summary>The synced key of the main leaf's bit.</summary>
  public const string MainOpenKey = "mainOpen";

  private const string SmallOpenKey = "smallOpen";
  private const string StrokeCountKey = "strokeCount";
  private const string StrokeDrawingOutKey = "strokeDrawingOut";
  private const string WorkKey = "work";

  private int _strokeCount;
  private bool _strokeDrawingOut;

  // The hearth shape's working clips.
  private const string SmallClip = "open-small";
  private const string RabblingClip = "rabbling";
  private const string PaddleClip = "paddle";

  /// <summary>The parts the door's clips move; the motion layer draws them, and the static mesh drops them while
  /// it does.</summary>
  internal static readonly string[] DoorParts =
  [
    "Stage9/Lever",
    "Stage10/Door",
    "Stage10/Chain",
    "Stage10/HandChain",
  ];

  private string[] HiddenTools =>
    _work switch {
      WorkRabble => ["Paddle"],
      WorkPaddle => ["Rabble"],
      _ => ["Rabble", "Paddle"],
    };

  private static readonly string[] DoorStages = ["Stage9/*", "Stage10/*"];

  private static readonly string[] ToolStages = ["Tools/*"];

  private const int WorkNone = 0;
  private const int WorkRabble = 1;
  private const int WorkPaddle = 2;

  private const int WorkClipTickMs = 50;
  private const int WorkExpiryTickMs = 100;

  /// <summary>Milliseconds after the last working click or step that a held bar still counts as held; a hold
  /// that ends without its stop reaching the server lapses by itself.</summary>
  public const long WorkGraceMs = 700;

  private int _work;
  private long _workUntilMs;
  private int _shownWork;

  private const float WorkClipSpeed = 1.5f;

  // Seconds a door or damper clip takes, and the shares of weight a second a held clip comes in and goes out at.
  private const float DoorSeconds = 29f / 30f;
  private const float SmallSeconds = 29f / (30f * WorkClipSpeed);
  private const float EaseIn = 6f * WorkClipSpeed;
  private const float EaseOut = 14f;

  /// <summary>Frames of the hearth shape's <c>paddle</c> clip.</summary>
  public const int PaddleClipFrames = 60;

  /// <summary>Milliseconds the paddle is held in the hole for one ball: the length of its clip as it is played.</summary>
  public const long PaddleClipMs = (long)(
    (PaddleClipFrames - 1) * 1000f / (30f * WorkClipSpeed)
  );

  private string? _drawerUid;
  private long _drawStartMs;

  // Client only: the paddle's clip has been started for the stroke under way.
  private bool _paddleRan;

  // Client only: the motion layer was handed the door and the bars.
  private bool _motionDriven;
  private byte _litGlow;
  private byte? _savedGlow;
  private readonly GlowHold _glow = new();

  /// <summary>Whether the main leaf stands lifted: the opening the bed is charged and drawn through.</summary>
  public bool MainDoorOpen { get; private set; }

  /// <summary>Whether the small working door in the main leaf stands open.</summary>
  public bool SmallDoorOpen { get; private set; }

  /// <summary>The stack's pull spills into the room through the lifted main leaf; the small door does not count.</summary>
  protected override bool Venting => MainDoorOpen;

  private BEBehaviorMotion? Motion => GetBehavior<BEBehaviorMotion>();

  private string MainClip => MainDoorOpen ? "open" : "closed";

  private bool DoorAnimated => _motionDriven && IsConstructed;

  /// <summary>The state of the door's controls. The small door stands open with the main leaf, which carries it.</summary>
  /// <returns>Null for any id but <see cref="BlockPuddlingHearth.MainDoorControl"/> and
  /// <see cref="BlockPuddlingHearth.SmallDoorControl"/>.</returns>
  public ControlState? StateOf(string controlId) =>
    controlId switch {
      BlockPuddlingHearth.SmallDoorControl => MainDoorOpen || SmallDoorOpen
        ? ControlState.Open
        : ControlState.Shown,
      BlockPuddlingHearth.MainDoorControl => MainDoorOpen
        ? ControlState.Open
        : ControlState.Shown,
      _ => null,
    };

  /// <summary>Lifts or lowers the main leaf.</summary>
  public void ToggleMain() {
    MainDoorOpen = !MainDoorOpen;
    MarkDirty();
    ApplyPose();
    RelightGlow();
  }

  /// <summary>Swings the small working door in the main leaf.</summary>
  public void ToggleSmall() {
    SmallDoorOpen = !SmallDoorOpen;
    MarkDirty();
    ApplyPose();
    RelightGlow();
  }

  /// <summary>Whether a bar is held working in the hole: the rabble or the paddle drawn in the door's opening
  /// with its clip, the rabble's looping and the paddle's run once, while the player who holds the button keeps it up.</summary>
  public bool Working => _work != WorkNone;

  /// <summary>Puts the bar in the hole, or keeps it there another <see cref="WorkGraceMs"/>; server only.</summary>
  /// <param name="drawingOut">True for the paddle, false for the rabble.</param>
  public void HoldWork(bool drawingOut) {
    if (Api?.Side != EnumAppSide.Server)
      return;
    int work = drawingOut ? WorkPaddle : WorkRabble;
    _workUntilMs = Api.World.ElapsedMilliseconds + WorkGraceMs;
    if (work == _work)
      return;
    _work = work;
    MarkDirty();
  }

  /// <summary>Takes the bar out of the hole; server only, a no-op when none is in it.</summary>
  public void ReleaseWork() {
    if (Api?.Side != EnumAppSide.Server || _work == WorkNone)
      return;
    _work = WorkNone;
    _drawerUid = null;
    MarkDirty();
  }

  /// <summary>Puts the paddle in the hole for one ball and starts its clip; server only.</summary>
  /// <param name="playerUid">The player who holds it.</param>
  /// <returns>False while another player is drawing.</returns>
  public bool BeginDraw(string playerUid) {
    if (DrawnByOther(playerUid))
      return false;
    _drawerUid = playerUid;
    _drawStartMs = Api!.World.ElapsedMilliseconds;
    HoldWork(drawingOut: true);
    PlayWorkingStroke(drawingOut: true);
    return true;
  }

  /// <summary>Whether the paddle in the hole is held by a player other than <paramref name="playerUid"/>.</summary>
  public bool DrawnByOther(string playerUid) =>
    _work == WorkPaddle && _drawerUid != playerUid;

  /// <summary>Keeps the paddle in the hole for the player who put it there; server only.</summary>
  /// <param name="playerUid">The player who holds it.</param>
  /// <returns>True once <see cref="PaddleClipMs"/> has run, when the paddle has left the hole and the ball is due; false
  /// before then and with no draw of this player's under way.</returns>
  public bool StepDraw(string playerUid) {
    if (_work != WorkPaddle || _drawerUid != playerUid)
      return false;
    if (Api!.World.ElapsedMilliseconds - _drawStartMs < PaddleClipMs) {
      HoldWork(drawingOut: true);
      return false;
    }
    ReleaseWork();
    return true;
  }

  private void ExpireWork(float dt) {
    if (_work != WorkNone && Api!.World.ElapsedMilliseconds > _workUntilMs)
      ReleaseWork();
  }

  private string? WorkClip =>
    _work switch {
      WorkRabble => RabblingClip,
      WorkPaddle => PaddleClip,
      _ => null,
    };

  // The held rabble's loop is the clip asked again as soon as it has reached its end.
  private void KeepWorkClip(float dt) {
    if (WorkClip is not { } clip || (_work == WorkPaddle && _paddleRan))
      return;
    if (!_motionDriven || Motion is not { } motion || motion.Played(clip) < 1f)
      return;
    StartHeld(motion, clip);
  }

  // Takes the bar now held into the drawn parts and starts its clip; the door's clips stay as they stand.
  private void SyncTool() {
    if (!_motionDriven || _work == _shownWork || Motion is not { } motion)
      return;
    _shownWork = _work;
    motion.Stop(RabblingClip);
    motion.Stop(PaddleClip);
    motion.Refresh();
    if (WorkClip is { } clip)
      StartHeld(motion, clip);
  }

  private void StartHeld(BEBehaviorMotion motion, string clip) {
    motion.Play(
      clip,
      PaddleClipMs / 1000f,
      hold: false,
      easeIn: EaseIn,
      easeOut: EaseOut
    );
    _paddleRan = _work == WorkPaddle;
  }

  /// <summary>Plays one working stroke through the door, the rabble gathering or the paddle drawing a ball out;
  /// one-shot. Called on the server, it counts the stroke into the synced state and every client plays the clip
  /// when the count reaches it; called on the client, it plays at once. A client whose bar is held in the hole
  /// (<see cref="Working"/>) already runs the clip and plays none. The bars are drawn only while held.</summary>
  public void PlayWorkingStroke(bool drawingOut) {
    if (Api?.Side == EnumAppSide.Server) {
      _strokeCount++;
      _strokeDrawingOut = drawingOut;
      MarkDirty();
      return;
    }
    if (Working)
      return;
    Motion?.Play(
      drawingOut ? PaddleClip : RabblingClip,
      PaddleClipMs / 1000f,
      hold: false
    );
  }

  /// <summary>Block-light value (0-24) the door's opening and the bed emit while a door stands open: the glow of the bath,
  /// liquid or set, or a lit chamber's at <see cref="ChamberGlowShare"/> of the level its heat would give metal, whichever is
  /// brighter, in <see cref="HeatGlow.Light"/>'s steps; 0 otherwise.</summary>
  public byte GlowLightLevel =>
    GlowFor(
      MainDoorOpen || SmallDoorOpen,
      Hearth.HasBath,
      BathTemperature,
      IsLit,
      InternalTemperature,
      _litGlow
    );

  /// <summary>The share of the incandescent level for the chamber's heat that a lit chamber gives through an open door.</summary>
  public const float ChamberGlowShare = 0.5f;

  /// <inheritdoc/>
  internal override IEnumerable<FlameLick> BridgeLicks =>
    PuddlingHearthLayout.BridgeLicks.Select(Frame.Lick);

  /// <inheritdoc/>
  internal override double ChamberTop => PuddlingHearthLayout.GrateRoof;

  /// <inheritdoc/>
  protected override (float Min, float Max) GrateLicks => (2f, 3f);

  /// <inheritdoc/>
  protected override (double X0, double Z0, double X1, double Z1) GratePlan(
    Vec3i cell
  ) => Frame.Plan(PuddlingHearthLayout.GratePlan);

  /// <inheritdoc/>
  protected override void ApplyProcessTemperature(float targetTemp, float hours) {
    base.ApplyProcessTemperature(targetTemp, hours);
    if (GlowLightLevel != _litGlow)
      RelightGlow();
  }

  /// <inheritdoc/>
  protected override void ExtinguishResidue() {
    base.ExtinguishResidue();
    RelightGlow();
  }

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _litGlow;

  /// <summary>The block-light value (0-24) a door shows.</summary>
  /// <param name="open">Whether the main or the small door stands open.</param>
  /// <param name="bath">Whether a bath stands in the bed, liquid or set.</param>
  /// <param name="bathTempC">The bath's temperature in C.</param>
  /// <param name="lit">Whether the fire is going.</param>
  /// <param name="chamberTempC">The chamber's temperature in C.</param>
  /// <param name="litGlow">The value the cells last lit at, for the bath's <see cref="HeatGlow.Light"/>
  /// hysteresis.</param>
  public static byte GlowFor(
    bool open,
    bool bath,
    float bathTempC,
    bool lit = false,
    float chamberTempC = 0f,
    byte litGlow = 0
  ) {
    if (!open)
      return 0;
    byte metal = bath ? HeatGlow.Light(bathTempC, litGlow) : (byte)0;
    byte chamber = lit
      ? (byte)(HeatGlow.Light(chamberTempC) * ChamberGlowShare)
      : (byte)0;
    return Math.Max(metal, chamber);
  }

  /// <summary>Re-lights the cells that glow when <see cref="GlowLightLevel"/> has changed since the last time it did,
  /// taking out the light they showed; server only.</summary>
  public void RelightGlow() {
    if (Api?.Side == EnumAppSide.Server)
      RelightLitCells();
  }

  private void RecheckGlow() {
    byte before = _litGlow;
    RelightGlow();
    if (_litGlow != before)
      MarkDirty();
  }

  private void RelightLitCells() {
    byte before = _litGlow;
    BlockPos[] cells =
    [
      .. PuddlingHearthLayout.GlowCells().Select(c => Frame.At(Pos, c)),
    ];
    if (Api!.Side == EnumAppSide.Client) {
      _litGlow = _savedGlow ?? GlowLightLevel;
      GlowRelight.Follow(this, before, _litGlow, cells);
      return;
    }
    _litGlow = _glow.Held(this, GlowLightLevel, before, RecheckGlow);
    GlowRelight.Apply(Api.World.BlockAccessor, before, _litGlow, cells);
  }

  private void ApplyPose() {
    if (Motion is not { } motion)
      return;
    motion.Throw(MainClip, MainDoorOpen ? "closed" : "open", DoorSeconds);
    // The small door has an open clip only; shut is the clip stopped.
    if (!SmallDoorOpen)
      motion.Stop(SmallClip);
    else if (motion.Played(SmallClip) == null)
      motion.Play(SmallClip, SmallSeconds, easeIn: EaseIn, easeOut: EaseOut);
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _tap.Build();
    Motion?.Refresh();
  }

  #endregion

  #region Serialization

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    _tap.Declare(state);
    Hearth.Declare(state);
    Casing.Declare(state);
    _lining.Declare(state);
    state.Bool(MainOpenKey, () => MainDoorOpen, v => MainDoorOpen = v);
    state.Bool(SmallOpenKey, () => SmallDoorOpen, v => SmallDoorOpen = v);
    state.Int(StrokeCountKey, () => _strokeCount, v => _strokeCount = v);
    state.Bool(
      StrokeDrawingOutKey,
      () => _strokeDrawingOut,
      v => _strokeDrawingOut = v
    );
    state.Int(WorkKey, () => _work, v => _work = v);
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt(StackMetresKey, _stackMetres);
    tree.SetBool(LinedKey, _lined);
    _glow.Save(tree, _litGlow);
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool wasMain = MainDoorOpen;
    bool wasSmall = SmallDoorOpen;
    int wasStrokes = _strokeCount;
    AlphaCommon.Rewrite(tree, "brick2", "game:refractorybrick-fired-tier1");
    base.FromTreeAttributes(tree, worldForResolving);
    _stackMetres = tree.GetInt(StackMetresKey, 11);
    _lined = tree.GetBool(LinedKey);
    _lining.Read(tree);
    if (Api != null)
      _lining.LineOldBuild(IsConstructed);
    _savedGlow = _glow.Load(tree, out byte lit) ? lit : null;
    if (Api?.Side != EnumAppSide.Client)
      return;
    _tap.Refresh();
    if (_strokeCount != wasStrokes) {
      _paddleRan = false;
      PlayWorkingStroke(_strokeDrawingOut);
    }
    if (wasMain != MainDoorOpen || wasSmall != SmallDoorOpen)
      ApplyPose();
    SyncTool();
    RelightLitCells();
    string key = MeshKey;
    if (key == _drawnKey)
      return;
    _drawnKey = key;
    Api.World.BlockAccessor.MarkBlockDirty(Pos);
  }

  #endregion

  #region Tunables

  // A process temperature, not a melting point: this furnace never melts iron.
  protected override float MeltingPoint => IiexValues.PuddlingProcessTempC;

  protected override float FlueAreaM2 => IiexValues.PuddlingFlueAreaM2;

  protected override float FiringKgPerHour =>
    IiexValues.PuddlingFiringKgPerHour;

  #endregion

  #region Parts

  /// <summary>The fettled bed the pigs stand on.</summary>
  public PuddlingHearth Hearth { get; }

  /// <summary>A furnace with a bare bed.</summary>
  public BlockEntityPuddlingFurnace() {
    Hearth = new PuddlingHearth(this);
    _tap = new TapPort(this, () => ReceiverPos, _ => Ladle) {
      Spills = () => true,
      Floor = (from, metal, temperature) =>
        FurnaceTapHole.SpillToFloor(
          Api.World,
          from,
          metal,
          temperature,
          _tap.OpenedByUid
        ),
      SinkLevel = _ => MoltenFeet.Over(Ladle),
    };
  }

  /// <summary>The damper on the stack's top, or null before one stands there.</summary>
  public IStackDamper? Damper => Cap;

  /// <summary>Whether a damper stands on the stack and is shut: the bath neither boils, wastes nor settles.</summary>
  public bool DamperShut => !DamperOpen;

  /// <summary>Why a gathering stroke is refused for the chamber's heat, under
  /// <see cref="IiexConfig.PuddlingGatherTempC"/>: the <c>iiex-hearth-cold...</c> error code naming the shut damper, then the
  /// open main door, then the fire. Null when the chamber is hot enough or there is no ball to gather.</summary>
  public string? GatherRefusal() =>
    Hearth.IsFrozen
    || Hearth.BallsRemaining == 0
    || InternalTemperature >= IiexValues.PuddlingGatherTempC
      ? null
    : DamperShut ? "iiex-hearth-colddamped"
    : MainDoorOpen ? "iiex-hearth-coldvented"
    : "iiex-hearth-coldfire";

  // The door's outer face and the way out of it, taken from where the door's cell stands against the bed.
  private (Vec3d At, Vec3f Out)? DoorMouth() {
    if (DoorCell is not { } local)
      return null;
    BlockPos door = GlobalOf(local);
    BlockPos bed = BedCell;
    int dx = Math.Sign(door.X - bed.X);
    int dz = Math.Sign(door.Z - bed.Z);
    return (
      new Vec3d(door.X + 0.5 + dx * 0.5, door.Y + 0.5, door.Z + 0.5 + dz * 0.5),
      new Vec3f(dx, 0f, dz)
    );
  }

  /// <summary>Throws the sparks of a gathering stroke out of the open door's mouth.</summary>
  public void ThrowSparks() {
    if (DoorMouth() is not { } mouth || Api is null)
      return;
    ExParticles.MetalSparks(Api.World, mouth.At, BathTemperature);
  }

  // Blue flames lick out of the open door while the bath boils.
  private void FlickerAtDoor() {
    if (
      Api is null
      || Hearth.Phase != BathPhase.Boil
      || DamperShut
      || !(SmallDoorOpen || MainDoorOpen)
      || DoorMouth() is not { } mouth
    )
      return;
    float minQuantity = 1f;
    float maxQuantity = 3f;
    float minSize = 0.3f;
    float maxSize = 0.6f;
    PlumeQuads.Cap(ref minQuantity, ref maxQuantity, ref minSize, ref maxSize);
    ExParticles.Spawn(
      Api.World,
      FlameBlue,
      mouth.At.AddCopy(-0.2, -0.2, -0.2),
      mouth.At.AddCopy(0.2, 0.2, 0.2),
      new Vec3f(mouth.Out.X * 0.4f, 0.3f, mouth.Out.Z * 0.4f),
      new Vec3f(mouth.Out.X * 1.2f, 1.0f, mouth.Out.Z * 1.2f),
      minQuantity,
      maxQuantity,
      0.45f,
      -0.05f,
      minSize,
      maxSize,
      EnumParticleModel.Quad,
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -255f),
      new EvolvingNatFloat(EnumTransformFunction.LINEAR, -0.5f),
      false,
      (byte)160
    );
  }

  private static readonly int FlameBlue = ColorUtil.ToRgba(200, 90, 150, 255);

  /// <summary>The bath temperature, equal to the hearth's internal temperature.</summary>
  public float BathTemperature => InternalTemperature;

  #endregion

  #region Cinder tap

  private const int TapTickMs = 250;

  /// <summary>Whether the tap-hole under the door is stopped with fire clay; true on a newly built hearth.</summary>
  public bool IsPlugged => _tap.IsPlugged;

  /// <summary>The cell the tap's spout reaches, one step out of the front wall: the bowl cell of the ladle that
  /// receives the cinder.</summary>
  public BlockPos ReceiverPos => Frame.At(Pos, new Vec3i(0, 0, 1));

  /// <summary>The shank ladle standing at <see cref="ReceiverPos"/>, or null when none does.</summary>
  public BlockEntityShankLadle? Ladle =>
    Api == null ? null : this.BlockEntityAt<BlockEntityShankLadle>(ReceiverPos);

  /// <inheritdoc/>
  public bool Pouring => _tap.Pouring;

  /// <summary>The molten surface drawn on the cinder spout's floor while the cinder runs, in voxels of the block's
  /// frame before its rotation; its far edge in z is the lip's. Null while not running.</summary>
  public Cuboidf? Surface => _tap.Surface;

  /// <inheritdoc/>
  /// <remarks>The metal in the ladle at <see cref="ReceiverPos"/>, or the floor the cinder falls to without one.</remarks>
  public float? StreamFoot => _tap.StreamFoot;

  /// <summary>Stops the tap-hole with fire clay or breaks it out, and republishes the furnace; server-side only.</summary>
  /// <param name="plugged">True to stop it, false to break it out.</param>
  /// <param name="byUid">The player who does it, to whom a fire of the falling cinder is laid; empty for nobody.</param>
  public void SetPlugged(bool plugged, string byUid = "") =>
    _tap.SetPlugged(plugged, byUid);

  /// <summary>Why the clay plug cannot be broken out now: the full <c>iiex-puddlingtap-</c> or <c>iiex-ladlewet</c>
  /// error code. Null when the cinder can run; a bath with no cinder needs no ladle, and with no ladle in front the
  /// cinder runs to the floor.</summary>
  public string? BreakOutRefusal() {
    PuddlingHearth bed = Hearth;
    if (bed.TapState != TapReadiness.Ready)
      return "iiex-puddlingtap-" + bed.TapState.ToString().ToLowerInvariant();
    if (bed.CinderUnits == 0)
      return null;
    if (Ladle is not { } ladle)
      return null;
    if (ladle.IsWet)
      return "iiex-ladlewet";
    if (
      !ladle.CanReceive(CinderStack(bed.CinderUnits))
      || ladle.MaxUnitAmount - ladle.CurrentUnitAmount < bed.CinderUnits
    )
      return "iiex-puddlingtap-noroom";
    return null;
  }

  /// <summary>Runs the open tap for <paramref name="seconds"/>: cinder leaves the bath at the ladle's fill rate
  /// into the ladle in front, or with no ladle there to a heap on the floor below <see cref="ReceiverPos"/>, and the
  /// bed is left bare when the last of it is gone. Does nothing while the tap is stopped, the bath is not ready, the
  /// ladle in front cannot take it or no floor is in reach.</summary>
  /// <returns>The units run into the ladle or onto the floor.</returns>
  public int RunTap(float seconds) {
    int run = Run(seconds);
    if (run == 0)
      _tap.EndPour();
    return run;
  }

  private void TickTap(float dt) {
    if (IsPartlyUnloaded)
      _tap.EndPour();
    else
      RunTap(dt);
  }

  private int Run(float seconds) {
    PuddlingHearth bed = Hearth;
    if (IsPlugged || bed.TapState != TapReadiness.Ready)
      return 0;
    if (bed.CinderUnits == 0) {
      bed.RunCinder(0);
      return 0;
    }
    if (Ladle is { CanReceiveAny: false })
      return 0;

    int units = Math.Min(
      bed.CinderUnits,
      Math.Max(1, (int)Math.Round(IiexValues.CanalDefaultDrainSpeed * seconds))
    );
    int run = _tap.TryPour(CinderStack(units), BathTemperature);
    bed.RunCinder(run);
    return run;
  }

  private ItemStack CinderStack(int units) {
    ItemStack stack = MoltenMetal.CreateStack(
      Api.World,
      FettleItemDefinitions.MoltenCinderCode,
      BathTemperature
    )!;
    stack.StackSize = units;
    return stack;
  }

  #endregion

  #region Charge heat

  private const int SoakTickMs = 1000;

  private double _soakedAtHours;

  private void SoakCharge() {
    double now = Api?.World.Calendar?.TotalHours ?? _soakedAtHours;
    if (!IsPartlyUnloaded)
      Hearth.Soak((float)(now - _soakedAtHours));
    _soakedAtHours = now;
  }

  #endregion

  #region Firebox charge

  /// <summary>Fuel does not catch over a hearth that is still being built or a casing with a cell unfinished.</summary>
  protected override bool TryIgniteCharge(object chargeHandle) =>
    IsConstructed && CasingComplete && base.TryIgniteCharge(chargeHandle);

  /// <inheritdoc/>
  public override string? IgniteRefusal =>
    Lit ? null
    : !IsConstructed ? IgniteRefusals.Unbuilt
    : !CasingComplete ? CasingRefusal()
    : base.IgniteRefusal;

  // The linings and the one brick of the foot are named only once every iron is on.
  private string CasingRefusal() {
    if (Api?.World.BlockAccessor is not { } blocks)
      return IgniteRefusals.Casing;
    if (!FootLaid)
      return IgniteRefusals.FootBrick;
    if (!Casing.Complete || FirePart?.Casing.Complete != true || !FootIroned)
      return OnlyFootWantsIron
        ? IgniteRefusals.FootUncased
        : IgniteRefusals.Casing;
    if (LiningCourse.ToLine(blocks, Pos, FootLining).Bare > 0)
      return IgniteRefusals.FootUnlined;
    if (PartsToLine.Bare > 0)
      return IgniteRefusals.PartsUnlined;
    return StackFoot.CommonHeld(FootHeld(blocks).Select(c => c.Held)).Length > 1
      ? IgniteRefusals.FootTwoBricks
      : IgniteRefusals.Casing;
  }

  /// <summary>The bath freezes as the cooling chamber crosses the process line.</summary>
  protected override void CoolingTick(object chargeHandle, float gameHours) {
    if (InternalTemperature < MeltingPoint)
      Hearth.FreezeBath();
    if (GlowLightLevel != _litGlow)
      RelightGlow();
  }

  /// <summary>One machine second of the charge's melt and boil, at the heat factor.</summary>
  protected override void SmeltCycle(object chargeHandle, float dt) {
    Hearth.Work(dt, MeltSpeedFactor());
    FlickerAtDoor();
    RelightGlow();
  }

  protected override float MeltIntervalHours => 1f / 120f;

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!StructureComplete || !IsConstructed)
      return;
    PuddlingHearth bed = Hearth;
    PuddlingHeatBoard.Step step = PuddlingHeatBoard.StepOf(
      bed,
      Lit,
      CasingComplete
    );
    if (step == PuddlingHeatBoard.Step.Tap && bed.CinderUnits > 0)
      dsc.AppendLine(Lang.Get(IiexLang.PuddlingtapCinder, bed.CinderUnits));
    PuddlingHeatBoard.Append(
      dsc,
      step,
      ControlHit.LookedAt(Block, Api.World, Pos, forPlayer).Id
        == BlockPuddlingHearth.BoardControl,
      bed.NeedsRabble,
      DamperTool()
    );
  }

  // The step's tool when the damper is what the bath waits on, or null.
  private string? DamperTool() {
    PuddlingHearth bed = Hearth;
    if (!bed.HasBath || bed.IsFrozen)
      return null;
    if (!bed.AtNature)
      return DamperShut ? IiexLang.PuddlingboardToolDamperopen : null;
    if (bed.BallsRemaining == 0)
      return null;
    bool cold = GatherRefusal() != null;
    return DamperShut
      ? cold
        ? IiexLang.PuddlingboardToolDamperopen
        : null
      : cold
        ? null
        : IiexLang.PuddlingboardToolDampershut;
  }

  /// <summary>The work rate while the charge melts. Printed by the firebox part, which names its fuel itself.</summary>
  /// <param name="sb">The block info being written.</param>
  public void AppendFireInfo(StringBuilder sb) {
    if (State == FurnaceState.Melting)
      AppendRateInfo(sb);
  }

  protected override string CoolingKey => IiexLang.BfInfoChamber;

  /// <summary>The chamber and its working heat, not the shaft furnace's melt line.</summary>
  protected override HeatBalanceLedgerKeys LedgerKeys =>
    HeatLedgerKeys with {
      Temp = IiexLang.BfInfoChamber,
      HeatOk = IiexLang.PuddlingHeatok,
      HeatStall = IiexLang.PuddlingHeatunder,
    };

  /// <summary>The draught and the fuel line belong to the chimney top and the firebox.</summary>
  protected override void AppendHeatExtras(StringBuilder sb) { }

  /// <summary>The work rate is told by the firebox, not the hearth.</summary>
  protected override bool ShowsMeltRate => false;

  protected override string MeltRateKey => IiexLang.PuddlingWorkrate;

  /// <summary>Appends what the bed is doing: the charge or the softening pigs, with their heat, or the bath.</summary>
  protected override void AppendWorkInfo(StringBuilder sb) {
    PuddlingHearth bed = Hearth;
    if (!IsConstructed)
      return;
    if (!CasingComplete)
      AppendUnfinished(sb);
    else if (bed.HasBath)
      AppendBath(sb, bed);
    else
      AppendCharge(sb, bed);
  }

  private void AppendUnfinished(StringBuilder sb) {
    if (OnlyFootWantsIron)
      sb.AppendLine(Lang.Get(IiexLang.PuddlingFootuncased));
    else if (
      !Casing.Complete
      || FirePart?.Casing.Complete != true
      || !FootIroned
    )
      sb.AppendLine(Lang.Get(IiexLang.PuddlingCasingunfinished));
    IBlockAccessor blocks = Api.World.BlockAccessor;
    if (LiningCourse.ToLine(blocks, Pos, FootLining).Bare > 0)
      sb.AppendLine(Lang.Get(IiexLang.PuddlingFootunlined));
    if (PartsToLine is { Bare: > 0 } parts)
      sb.AppendLine(Lang.Get(IiexLang.BfInfoToline, parts.Bare, parts.Total));
    if (
      StackFoot.CommonHeld(FootHeld(blocks).Select(c => c.Held)) is { Length: > 1 } bricks
    )
      sb.AppendLine(
        Lang.Get(
          "placefailure-" + CasingFit.TwoBricksCode,
          CasingFit.TwoBricksArgs(bricks[0])
        )
      );
  }

  private LiningFurnace FootLining => LiningFurnace.PuddlingFootOf(Frame);

  private static void AppendCharge(StringBuilder sb, PuddlingHearth bed) {
    sb.Append(
      bed.MeltProgress > 0f
        ? Lang.Get(
          bed.MeltProgress < 0.5f
            ? IiexLang.PuddlingSoftening
            : IiexLang.PuddlingRunningdown
        )
        : Lang.Get(
          IiexLang.PuddlinghearthCharge,
          bed.PigCount,
          bed.ChunkCount,
          PuddlingHearthLayout.PigCapacity
        )
    );
    if (bed.ChargeUnits > 0 && bed.ChargeHeat is { } heat)
      sb.Append(
        Lang.Get(IiexLang.PuddlinghearthChargeheat, ExMeasure.Temperature(heat))
      );
    sb.AppendLine();
  }

  private void AppendBath(StringBuilder sb, PuddlingHearth bed) {
    if (bed.IsFrozen) {
      sb.AppendLine(Lang.Get(IiexLang.PuddlingFrozen));
      return;
    }
    if (bed.AtNature && bed.BallsRemaining == 0 && bed.BallsOnBed == 0)
      return;
    if (!bed.AtNature && DamperShut)
      sb.AppendLine(Lang.Get(IiexLang.PuddlingBoilstands));
    else if (bed.NeedsRabble && bed.StirAge > IiexValues.PuddlingStirHoldHours)
      sb.AppendLine(
        Lang.Get(IiexLang.PuddlingSettled, (int)Math.Floor(bed.LostUnits))
      );
    else if (bed.NeedsRabble)
      sb.AppendLine(Lang.Get(IiexLang.PuddlingFallingback));
    else if (!bed.AtNature)
      sb.AppendLine(
        Lang.Get(
          bed.Carbon > PuddlingHearthLayout.BoilRisingCarbon
            ? IiexLang.PuddlingBoilrising
          : bed.Carbon >= PuddlingHearthLayout.BoilDroppingCarbon
            ? IiexLang.PuddlingBoilhigh
          : IiexLang.PuddlingBoildropping
        )
      );
    else {
      sb.Append(
        Lang.Get(IiexLang.PuddlingBalls, bed.BallsOnBed, bed.BallsRemaining)
      );
      if (bed.BallsRemaining > 0)
        sb.Append(Lang.Get(GatherAdvice()));
      sb.AppendLine();
    }
  }

  // Printed on the balls' line: the info at working heat has no line to spare.
  private string GatherAdvice() =>
    GatherRefusal() != null
      ? DamperShut
        ? IiexLang.PuddlingAdviceOpendamper
        : MainDoorOpen
          ? IiexLang.PuddlingAdviceShutdoor
          : IiexLang.PuddlingAdviceHeat
      : DamperShut
        ? IiexLang.PuddlingAdviceGather
        : IiexLang.PuddlingAdviceShutdamper;

  #endregion
}
