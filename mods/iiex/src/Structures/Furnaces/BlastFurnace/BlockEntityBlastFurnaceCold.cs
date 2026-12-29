using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Compat;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>The cold blast furnace. Its behaviour lives in <see cref="BlockEntityShaftFurnace"/>; the
/// blast arrives at ambient off a mechanical blower, with no preheat. Its door and hopper take charcoal
/// as well as coke. The body derives no gas outlets.</summary>
[BlockEntityRegister]
public class BlockEntityBlastFurnaceCold
  : BlockEntityShaftFurnace,
    ICourseIron,
    ILinedPart,
    IStructureFittings {
  /// <summary>A blast furnace pays <see cref="BlockEntityFurnaceCore.ChargeLossFull"/> at a full stock and
  /// <see cref="IiexConfig.BfLetDownLossShare"/> of it more at an empty one: its top gas leaves hotter and the charge
  /// reaching the raceway arrives rawer.</summary>
  protected override float ChargeLossAt(float fill) =>
    ChargeLossFull * (1f + IiexValues.BfLetDownLossShare * (1f - fill));

  private int _bands;

  /// <summary>The banded courses as a mask, bit <c>i</c> set when the course <c>i</c> cells above the principal is banded.</summary>
  public int Bands => _bands;

  /// <inheritdoc/>
  public override int ChimneyTopY =>
    ChargeDoorEntity is { IsGrown: false } ? 13 : 15;

  /// <summary>Whether the course <paramref name="course"/> cells above the principal is banded; false outside 0..<see cref="ColdBlastHearthLayout.BandGroups"/> - 1.</summary>
  public bool IsBanded(int course) =>
    course is >= 0 and < ColdBlastHearthLayout.BandGroups
    && (_bands >> course & 1) == 1;

  /// <summary>Sets whether the course <paramref name="course"/> cells above the principal is banded and redraws the part.</summary>
  /// <param name="course">0..<see cref="ColdBlastHearthLayout.BandGroups"/> - 1; any other value is ignored.</param>
  public void SetBanded(int course, bool banded) {
    if (
      course is < 0 or >= ColdBlastHearthLayout.BandGroups
      || IsBanded(course) == banded
    )
      return;
    _bands ^= 1 << course;
    MarkDirty(true);
  }

  private readonly PartLining _lining = new(ColdBlastHearthLayout.LinedCourses);

  /// <summary>The lined courses of the hearth part as a mask, see
  /// <see cref="ColdBlastHearthLayout.LinedCourses"/>.</summary>
  public int LinedCourses => _lining.Lined;

  LiningFurnace ILinedPart.Lining => HearthLining;

  private LiningFurnace HearthLining =>
    LiningFurnace.BlastHearths[SideAngle / 90];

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

  private void LineOldBuild() {
    if (Api != null)
      _lining.LineOldBuild(IsConstructed);
  }

  /// <summary>The refusal code for an iron other than the wide band on a hearth course, resolved through <c>placefailure-</c>.</summary>
  public const string WideBandOnlyCode = "iiex-courseband";

  /// <inheritdoc/>
  public IReadOnlyList<BlockPos> Course(BlockPos cell) {
    int course = cell.Y - Pos.Y;
    if (course is < 0 or >= ColdBlastHearthLayout.BandGroups)
      return [];
    List<BlockPos> cells = course == 0 ? [Pos.Copy()] : [];
    foreach (FillerCellSpec c in BlockColdBlastHearth.Footprint)
      if (c.Y == course)
        cells.Add(ExOrientation.GlobalPos(Pos, c.X, c.Y, c.Z, SideAngle));
    return cells;
  }

  /// <inheritdoc/>
  public CourseIron IronAt(BlockPos cell) =>
    IsBanded(cell.Y - Pos.Y) ? CourseIron.Band : CourseIron.None;

  /// <inheritdoc/>
  /// <remarks>Only a bare course takes an iron, and only the band.</remarks>
  public CourseAnswer Asks(BlockPos cell, CourseIron iron) =>
    iron != CourseIron.Band ? new(WideBandOnlyCode)
    : Course(cell).Count > 0 && !IsBanded(cell.Y - Pos.Y) ? new(null)
    : new(ItemBand.NothingToBandCode);

  /// <inheritdoc/>
  /// <remarks>An iron other than the band or none is ignored.</remarks>
  public void Set(BlockPos cell, CourseIron iron) {
    if (iron is CourseIron.Band or CourseIron.None)
      SetBanded(cell.Y - Pos.Y, iron == CourseIron.Band);
  }

  /// <inheritdoc/>
  public string? KeepsIron(BlockPos cell) => null;

  /// <summary>The courses of the hearth part and of the top part all banded are part of their being finished: until
  /// then the furnace does not form. The line, at the part's own cell, names how many courses are still bare. A common
  /// brick with no lining in a lining cell, or a cell of the built hearth part's unlined course, is a course still to line,
  /// and its line names how many courses are.</summary>
  protected override string? UnfinishedReason(BlockPos at) {
    if (at.Equals(Pos))
      return BareCourses() is > 0 and var bare
        ? Lang.Get(
          IiexLang.BfInfoUnbanded,
          bare,
          ColdBlastHearthLayout.BandGroups
        )
        : HearthToLineText(at);
    if (ChargeDoorEntity is { } door && at.Equals(door.Pos)) {
      (int wide, int small) = BlockColdBlastTop.Bare(door);
      return wide + small > 0
        ? Lang.Get(
          IiexLang.BfInfoTopunbanded,
          wide + small,
          BlockColdBlastTop.CoursesOf(door)
        )
        : null;
    }
    return
      IsLiningCell(at)
      && LiningCourse.IsBare(Api.World.BlockAccessor.GetBlock(at))
      ? ToLineText()
      : HearthToLineText(at);
  }

  private string? HearthToLineText(BlockPos at) =>
    IsConstructed && PartLining.IsBare(this, Pos, at) ? ToLineText() : null;

  // The lining ring is the same at every turn of the hearth.
  private bool IsLiningCell(BlockPos at) =>
    LiningFurnace
      .Blast.CellsOf(at.Y - Pos.Y)
      .Any(c => c.Pos.X == at.X - Pos.X && c.Pos.Z == at.Z - Pos.Z);

  private string? ToLineText() {
    (int bare, int total) = LiningCourse.ToLine(
      Api.World.BlockAccessor,
      Pos,
      LiningFurnace.Blast
    );
    (int hearthBare, int hearthTotal) = LiningCourse.ToLine(this);
    return bare + hearthBare > 0
      ? Lang.Get(IiexLang.BfInfoToline, bare + hearthBare, total + hearthTotal)
      : null;
  }

  /// <inheritdoc/>
  protected override void BuildInfo(
    StringBuilder sb,
    FurnaceTapHole? tap,
    bool board
  ) {
    base.BuildInfo(sb, tap, board);
    if (ToLineText() is { } line)
      sb.AppendLine(line);
  }

  /// <inheritdoc/>
  public void FitRemaining() {
    for (int course = 0; course < ColdBlastHearthLayout.BandGroups; course++)
      PartIronClick.Fit(this, Pos.UpCopy(course), CourseIron.Band);
    if (IsConstructed)
      foreach (int course in HearthLining.Levels)
        Line(course);
    if (ChargeDoorEntity is not { } door)
      return;
    for (int course = 0; course < BlockColdBlastTop.CoursesOf(door); course++)
      PartIronClick.Fit(
        door,
        door.Pos.UpCopy(course),
        CourseIron.Band,
        CourseIron.SmallBand
      );
  }

  private int BareCourses() {
    int bare = 0;
    for (int course = 0; course < ColdBlastHearthLayout.BandGroups; course++)
      if (!IsBanded(course))
        bare++;
    return bare;
  }

  private ExRightClickConstructable? Construction =>
    GetBehavior<ExRightClickConstructable>();

  /// <summary>The common brick colour the part was placed in and its courses take; null with no construction behaviour or
  /// before the part is placed.</summary>
  public string? Brick =>
    Construction?.StoredVariant(BlockColdBlastHearth.BrickKey);

  /// <summary>Lays the bottom stone in the colour <paramref name="byItemStack"/> carries, see
  /// <see cref="BlockColdBlastHearth.BrickOf"/>.</summary>
  public override void OnBlockPlaced(ItemStack? byItemStack = null) {
    base.OnBlockPlaced(byItemStack);
    Construction?.StoreVariant(
      BlockColdBlastHearth.BrickKey,
      BlockColdBlastHearth.BrickOf(byItemStack)
    );
    MarkDirty(true);
  }

  /// <summary>Whether every stage of the hearth part is built; a furnace whose block declares no construction counts as built.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>The index of the hearth part's last construction stage built, 0 before any stage is paid.</summary>
  public int Stage => StructureStanding.Of(this).StageIndex;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the hearth is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    Construction?.GetConstructionInteractionHelp();

  /// <summary>How the north tuyere is drawn, <see cref="HearthPartStages.Riveted"/> or
  /// <see cref="HearthPartStages.Cast"/>; null until its stage is built.</summary>
  public string? TuyereNorth =>
    HearthPartStages.TuyereKind(
      this,
      HearthPartStages.TuyereNorthKey,
      ColdblasthearthLayout.Stages.NorthTuyere
    );

  /// <summary>How the south tuyere is drawn, as <see cref="TuyereNorth"/>.</summary>
  public string? TuyereSouth =>
    HearthPartStages.TuyereKind(
      this,
      HearthPartStages.TuyereSouthKey,
      ColdblasthearthLayout.Stages.SouthTuyere
    );

  /// <summary>Whether the next stage takes <paramref name="stack"/> by hand, with no tool.</summary>
  public bool TakesHeld(ItemStack? stack) =>
    stack is not null && Construction?.NextStageTakesBlock(stack) == true;

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (Construction is { } construction)
      construction.EntityDrawsShape = true;
    LineOldBuild();
    LeaningWall.Claim(api, Pos, SideAngle);
    LiningCourse.ClaimCorners(api, Pos, LiningFurnace.Blast);
    if (api.Side == EnumAppSide.Server)
      RegisterGameTickListener(_ => EndStalePours(), 1000);
    else {
      IronHole.Build();
      SlagHole.Build();
    }
  }

  /// <inheritdoc/>
  protected override IEnumerable<BlockPos> NoSnowBeyondLayout() =>
    LeaningWall.Ledges.Select(c =>
      ExOrientation.GlobalPos(Pos, c.X, c.Y, c.Z, SideAngle)
    );

  /// <inheritdoc/>
  public override void OnBlockRemoved() {
    LeaningWall.Release(Api, Pos);
    LiningCourse.ReleaseCorners(Api, Pos);
    IronHole.Dispose();
    SlagHole.Dispose();
    base.OnBlockRemoved();
  }

  /// <inheritdoc/>
  public override void OnBlockUnloaded() {
    LeaningWall.Release(Api, Pos);
    LiningCourse.ReleaseCorners(Api, Pos);
    IronHole.Dispose();
    SlagHole.Dispose();
    base.OnBlockUnloaded();
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    HearthTuyereKeys.Read(tree, Construction);
    _lining.Read(tree);
    LineOldBuild();
    if (Api?.Side == EnumAppSide.Client) {
      IronHole.Refresh();
      SlagHole.Refresh();
    }
  }

  private void EndStalePours() {
    IronHole.EndStalePour();
    SlagHole.EndStalePour();
  }

  private FurnaceTapHole? _ironHole;
  private FurnaceTapHole? _slagHole;

  /// <summary>The iron tap's spout in its cell's shape frame: the stream's opening is the trough's lined channel,
  /// 2 voxels along x, and its metal runs from the hearth's end of the tap-hole.</summary>
  public static readonly MoltenSpout IronSpout = new(
    new Vec3f(8f, 3.5f, -6.5f),
    -2f,
    2f,
    1f,
    new Vec3f(8f, 3f, 16f)
  );

  /// <summary>The slag notch's spout in its cell's shape frame, 2 voxels along x like <see cref="IronSpout"/>.</summary>
  public static readonly MoltenSpout SlagSpout = new(
    new Vec3f(8f, 11.5f, 22.5f),
    -2f,
    2f,
    1f,
    new Vec3f(8f, 11f, 0f)
  );

  private int SideAngle => ExOrientation.AngleFromSide(Block.Variant["side"]);

  private float HoleTurnRad => (SideAngle + 270) % 360 * GameMath.DEG2RAD;

  /// <summary>The iron tap's hole, in the layout cell at (2, 1, 0); plugged on a newly built hearth.</summary>
  public FurnaceTapHole IronHole =>
    _ironHole ??= new FurnaceTapHole(
      this,
      ExOrientation.GlobalPos(Pos, 2, 1, 0, SideAngle),
      IronSpout,
      HoleTurnRad,
      () => ExOrientation.RotateFacing(BlockFacing.WEST, SideAngle),
      () => this
    );

  /// <summary>The slag notch's hole, in the layout cell at (-2, 1, 0); plugged on a newly built hearth.</summary>
  public FurnaceTapHole SlagHole =>
    _slagHole ??= new FurnaceTapHole(
      this,
      ExOrientation.GlobalPos(Pos, -2, 1, 0, SideAngle),
      SlagSpout,
      HoleTurnRad,
      () => ExOrientation.RotateFacing(BlockFacing.EAST, SideAngle),
      () => this
    );

  // The two tuyere walls of the north-facing hearth, each with its pass-through's cell along z.
  private static readonly (BlockFacing Wall, int Z)[] PipeWalls =
  [
    (BlockFacing.NORTH, -3),
    (BlockFacing.SOUTH, 3),
  ];

  /// <inheritdoc/>
  protected override string? WallPipeLine {
    get {
      foreach ((BlockFacing wall, int z) in PipeWalls) {
        BlockFacing side = ExOrientation.RotateFacing(wall, SideAngle);
        if (
          Api.World.BlockAccessor.GetBlock(
            ExOrientation.GlobalPos(Pos, 0, 2, z, SideAngle)
          )
            is BlockPipePassthrough pipe
          && !pipe.HasConnectorAt(side)
        )
          return Lang.Get(
            side.Code switch {
              "north" => IiexLang.BfInfoWallpipeNorth,
              "east" => IiexLang.BfInfoWallpipeEast,
              "south" => IiexLang.BfInfoWallpipeSouth,
              _ => IiexLang.BfInfoWallpipeWest,
            }
          );
      }
      return null;
    }
  }

  /// <inheritdoc/>
  public override IReadOnlyList<BlockPos> TapGlowCells =>
    Block is BlockColdBlastHearth ? [IronHole.Pos, SlagHole.Pos] : [];

  /// <summary>The hole of the tap at <paramref name="cell"/>.</summary>
  /// <param name="cell">A world cell.</param>
  /// <returns>The iron or the slag hole when the cell is that tap's; null for any other cell and for a furnace
  /// whose block is not the hearth part.</returns>
  public FurnaceTapHole? HoleAt(BlockPos cell) =>
    Block is not BlockColdBlastHearth ? null
    : cell.Equals(IronHole.Pos) ? IronHole
    : cell.Equals(SlagHole.Pos) ? SlagHole
    : null;

  /// <inheritdoc/>
  public override IFurnaceTap? TapAt(BlockPos pos) => HoleAt(pos);

  /// <inheritdoc/>
  protected override (FurnaceTapHole Iron, FurnaceTapHole Slag)? Taps =>
    IsConstructed && Block is BlockColdBlastHearth
      ? (IronHole, SlagHole)
      : null;

  /// <inheritdoc/>
  protected override (string Iron, string Slag)? TapControls =>
    (
      BlockColdBlastHearth.IronTapControl,
      BlockColdBlastHearth.SlagNotchControl
    );

  /// <inheritdoc/>
  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state.Int(
      "bands",
      () => _bands,
      v => _bands = v & ((1 << ColdBlastHearthLayout.BandGroups) - 1)
    );
    _lining.Declare(state);
    IronHole.Declare(state, "iron");
    SlagHole.Declare(state, "slag");
  }

  // Static mesh whose contents change: drawn through OnTesselation with a per-block-entity element set.
  /// <inheritdoc/>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Construction is not { } construction || Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);

    ITexPositionSource source = construction.PaidTextureSource(
      tesselator,
      out string paidKey
    );
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        MeshKey + "|" + paidKey,
        () => BuildHearthMesh(tesselator, source)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);

    // True suppresses the default block mesh.
    return true;
  }

  /// <summary>The key the hearth's mesh is cached under: the built stage, the two tuyeres paid, the banded courses,
  /// whether each hole stands stopped and the lined courses.</summary>
  internal string MeshKey =>
    $"{Stage}|{TuyereNorth}|{TuyereSouth}|{_bands}|{IronHole.IsPlugged}|{SlagHole.IsPlugged}|{LinedCourses}";

  /// <inheritdoc/>
  protected override string? DrawnKey => MeshKey;

  /// <summary>The shape elements the hearth part draws for its built stages, the tuyeres paid, the courses banded or
  /// lined and the holes stopped.</summary>
  internal string[] DrawnElements() =>
    ColdBlastHearthLayout.DrawnElements(
      Stage,
      TuyereNorth,
      TuyereSouth,
      _bands,
      IronHole.IsPlugged,
      SlagHole.IsPlugged,
      LinedCourses
    );

  private MeshData? BuildHearthMesh(
    ITesselatorAPI tesselator,
    ITexPositionSource source
  ) {
    if (
      ExMeshCache.LoadShape(Api, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return null;

    tesselator.TesselateShape(
      "block shape",
      ExShapeElements.Pruned(shape, DrawnElements()),
      out MeshData mesh,
      source
    );
    ExMesh.RotateByShape(mesh, Block);
    return mesh;
  }
}
