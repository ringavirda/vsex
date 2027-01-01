using System;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.SmokeStack;

/// <summary>The smoke stack: a base of plain brick and a shaft of eight ironed courses, and up to eight more the
/// player lays on it.</summary>
[BlockEntityRegister]
public class BlockEntitySmokeStackIntake : BlockEntityMultiblockMachine {
  /// <summary>Lit forges one stack takes.</summary>
  public const int MostForges = SmokeStackDraught.MostForges;

  // Fewest and most smoke quads a call; the most is what a full puddling stack throws, 13 quads a call after PlumeQuads.Cap or 86 a second.
  private const float LeastSmoke = 1f;
  private const float MostSmoke = 4f;
  private const int SmokeIntervalMs = 150;

  private readonly BlockPos _at = new(0);
  private CourseRing? _shaft;
  private FlueOpening[]? _openings;
  private SmokeStackDraught? _draught;
  private long _lastDraughtSoundMs;

  private CourseRing Shaft => _shaft ??= SmokeStackCourse.Shaft(Pos, Block);

  /// <summary>Shaft courses that count from the foot up, 0 to 16.</summary>
  public int Courses =>
    SmokeStackCourse.Counted(Api.World.BlockAccessor, Shaft, _at);

  /// <summary>Whether nothing stands over the open column.</summary>
  public bool IsOpenAbove =>
    Api.World.BlockAccessor.GetRainMapHeightAt(Shaft.Bore) < Pos.Y;

  /// <summary>Whether the chimney is whole and open to the sky.</summary>
  public bool Draws => StructureComplete && IsOpenAbove;

  /// <summary>What the chimney gives each fire joined to it, as the last tick on the server left it; null while it does not
  /// draw.</summary>
  public SmokeStackDraught? Draught => Draws ? _draught : null;

  // The same records until the chimney begins or ends to draw.
  internal FlueOpening[] Openings {
    get {
      bool draws = Draws;
      if (_openings is not { } kept || kept[0].Lit != draws)
        _openings = kept = ((BlockSmokeStackIntake)Block).OpeningsAt(
          Pos,
          draws
        );
      return kept;
    }
  }

  /// <summary>The smoke stack a chimney opening belongs to.</summary>
  /// <param name="opening">An opening of kind <see cref="FlueOpeningKind.Chimney"/>.</param>
  /// <returns>Null for the opening of another chimney.</returns>
  internal static BlockEntitySmokeStackIntake? Of(
    IBlockAccessor blocks,
    FlueOpening opening
  ) {
    if (
      blocks.GetBlockEntity(opening.Cell) is BlockEntitySmokeStackIntake front
    )
      return front;
    for (int down = 0; down <= FlueOpenings.ColumnReach; down++)
      foreach (BlockFacing side in BlockFacing.HORIZONTALS)
        if (
          blocks.GetBlockEntity(opening.Cell.AddCopy(side).Down(down))
            is BlockEntitySmokeStackIntake stack
          && stack.Openings.Contains(opening)
        )
          return stack;
    return null;
  }

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side == EnumAppSide.Client)
      RegisterGameTickListener(_ => EmitSmoke(), SmokeIntervalMs);
  }

  /// <summary>Smoke out of the last course that counts while a fire draws or a hollow fire is lit, more the more fires draw
  /// and the harder a hollow fire is blown.
  /// Client only.</summary>
  internal void EmitSmoke() {
    if (Draught is not { Smokes: true, Pull: var pull } draught)
      return;
    float blown = draught
      .Fires.Where(f => f.Kind == FlueOpeningKind.Fire)
      .Sum(f =>
        BlockEntityStructureFiller
          .PrincipalEntityAt<BlockEntityHollowFire>(Api.World, f.Cell)
          ?.SmokeOfBlast - PlumeQuads.ByBlast(0f)
        ?? 0f
      );
    SmokeUp(
      Math.Min(
        MostSmoke,
        LeastSmoke
          + (MostSmoke - LeastSmoke) * Math.Min(1f, pull / MostForges)
          + blown
      )
    );
  }

  /// <summary>Sends a puff up the column and out over the last course that counts, whether or not the chimney is whole. Client
  /// only.</summary>
  /// <param name="quantity">As <see cref="PlumeQuads.StackSmoke(IWorldAccessor, Vec3d, double, float)"/> takes it.</param>
  internal void SmokeUp(float quantity) {
    BlockPos bore = Shaft.Bore;
    int courses = Courses;
    PlumeQuads.StackSmoke(
      Api.World,
      bore.ToVec3d().Add(0, courses, 0),
      courses + bore.Y - Openings.Min(o => o.Cell.Y),
      quantity
    );
  }

  /// <inheritdoc/>
  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    state.Tree(
      "draught",
      tree => {
        if (_draught != null)
          tree["draught"] = _draught.Written(Pos);
      },
      (tree, _) =>
        _draught = tree["draught"] is ITreeAttribute written
          ? SmokeStackDraught.Read(written, Pos)
          : null
    );
  }

  /// <inheritdoc/>
  protected override void UpdateStructureRotation() {
    if (Block != null)
      SetStructureAngle(ExOrientation.AngleFromSide(Block.Variant["side"]));
  }

  /// <inheritdoc/>
  protected override string GetIncompleteMessage(int missingCount) =>
    Lang.Get("iiex:structure-incomplete-count", missingCount);

  /// <inheritdoc/>
  protected override string GetCompleteMessage() =>
    Lang.Get("iiex:smokestack-complete");

  /// <inheritdoc/>
  protected override void OnProductionTick(float dt) {
    if (!Draws) {
      Tell(null);
      return;
    }
    IBlockAccessor blocks = Api.World.BlockAccessor;
    int courses = Courses;
    float airC = HeatBody.AmbientAt(
      Api.World,
      Pos,
      IiexValues.BfAmbientFallbackTemp
    );
    if (_draught?.Stands(blocks, courses, airC) != true)
      Tell(SmokeStackDraught.From(blocks, Openings, courses, airC, _draught));
    if (_draught!.Pull > 0f)
      ExSounds.PlayThrottled(
        Api,
        Pos,
        ExSounds.Fire,
        ref _lastDraughtSoundMs,
        ExSounds.ClipLengthMs(ExSounds.Fire),
        0.3f,
        32f
      );
  }

  private void Tell(SmokeStackDraught? draught) {
    bool same = draught?.Gives(_draught) ?? _draught == null;
    _draught = draught;
    if (!same)
      MarkDirty();
  }

  /// <inheritdoc/>
  protected override string? UnfinishedReason(BlockPos at) {
    IBlockAccessor blocks = Api.World.BlockAccessor;
    if (
      SmokeStackCourse.RingAt(blocks, Pos, at) is not { } ring
      || !SmokeStackCourse.IsLaid(blocks, ring, at.Y)
    )
      return null;
    CourseIron iron = SmokeStackCourse.IronAt(blocks, ring, at.Y);
    if (iron == CourseIron.None)
      return Lang.Get("iiex:smokestack-bare");
    if (iron != CourseIron.ThinHoop)
      return null;
    int foot = at.Y;
    while (
      foot > ring.FootY
      && SmokeStackCourse.IronAt(blocks, ring, foot - 1) == CourseIron.ThinHoop
    )
      foot--;
    return
      foot > ring.FootY
      && SmokeStackCourse.IronAt(blocks, ring, foot - 1) == CourseIron.Hoop
      && Courses <= foot - ring.FootY
      ? Lang.Get("iiex:smokestack-taper", SmokeStackCourse.TaperCourses)
      : null;
  }

  /// <inheritdoc/>
  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    if (!StructureComplete) {
      int before = dsc.Length;
      AppendUnfinished(dsc);
      if (dsc.Length == before)
        dsc.AppendLine(Lang.Get("iiex:structure-incomplete"));
      return;
    }
    dsc.AppendLine(
      Lang.Get(
        "iiex:smokestack-height",
        Courses,
        SmokeStackCourse.MostCourses,
        MostForges
      )
    );
    AppendNextCourse(dsc);
    if (!IsOpenAbove)
      dsc.AppendLine(Lang.Get("iiex:smokestack-covered"));
    else if (Draught is { } draught)
      AppendJoined(dsc, draught);
  }

  private void AppendNextCourse(StringBuilder dsc) {
    IBlockAccessor blocks = Api.World.BlockAccessor;
    int courses = Courses;
    BlockPos next = Shaft.Bore.UpCopy(courses);
    if (
      courses == SmokeStackCourse.MostCourses
      || !CourseRing.Round.Any(o =>
        CourseRing.IsBrick(blocks, next.AddCopy(o.X, 0, o.Z))
      )
    )
      return;
    dsc.AppendLine(Lang.Get("iiex:smokestack-next", courses));
    if (
      SmokeStackCourse.IronAt(blocks, Shaft, next.Y) == CourseIron.ThinHoop
      && blocks.GetBlock(next).BlockId == 0
    )
      dsc.AppendLine(
        Lang.Get("iiex:smokestack-taper", SmokeStackCourse.TaperCourses)
      );
  }

  private static void AppendJoined(StringBuilder dsc, SmokeStackDraught draught) {
    if (draught.HasJoined)
      AppendForges(dsc, draught);
    else
      dsc.AppendLine(Lang.Get("iiex:smokestack-nothing"));
    if (draught.IsCrowded)
      dsc.AppendLine(Lang.Get("iiex:smokestack-crowded"));
    foreach (BlockFacing side in draught.CrowdedSides)
      dsc.AppendLine(Lang.Get("iiex:smokestack-crowded-" + side.Code));
    if (draught.IsFrontOpen)
      dsc.AppendLine(Lang.Get("iiex:smokestack-openfront"));
    foreach (StackEnd end in draught.OpenFlues)
      dsc.AppendLine(
        Lang.Get(
          "iiex:smokestack-openend-" + end.Side.Code,
          end.Block,
          Lang.Get("iiex:flue-openend-" + end.Face.Code)
        )
      );
  }

  private static void AppendForges(StringBuilder dsc, SmokeStackDraught draught) {
    StackFire[] drawing = [.. draught.Fires.Where(f => f.Draws)];
    int hoods = drawing.Count(f => f.Kind == FlueOpeningKind.Hood);
    StackFire[] fires = [.. drawing.Where(f => f.Kind == FlueOpeningKind.Fire)];
    if (hoods > 0)
      dsc.AppendLine(Lang.Get("iiex:smokestack-hoods", hoods));
    if (fires.Length > 0)
      dsc.AppendLine(
        Lang.Get(
          "iiex:smokestack-fires",
          fires.Length,
          string.Join(
            ", ",
            fires.Select(f => $"{(int)MathF.Round(f.Share * 100f)}%").Distinct()
          )
        )
      );
    if (hoods + fires.Length == 0)
      dsc.AppendLine(Lang.Get("iiex:smokestack-forges", 0));
  }

  private void AppendUnfinished(StringBuilder dsc) {
    int bricks = 0,
      reasoned = 0,
      emptyInShaft = 0;
    bool blocked = false;
    IncompleteBlockCount(cell => {
      if (cell.Unfinished)
        reasoned++;
      else if (cell.Wanted.Path != "air") {
        bricks++;
        if (
          cell.At.Y >= Pos.Y + SmokeStackCourse.FootCourse
          && cell.Actual.BlockId == 0
        )
          emptyInShaft++;
      } else
        blocked = true;
    });
    if (blocked)
      dsc.AppendLine(Lang.Get("iiex:smokestack-blocked"));
    int courses = Courses;
    if (
      bricks > 0
      && bricks == emptyInShaft
      && bricks == 8 * (SmokeStackCourse.LeastCourses - courses)
    )
      dsc.AppendLine(
        Lang.Get(
          "iiex:smokestack-courses",
          courses,
          SmokeStackCourse.LeastCourses
        )
      );
    else if (bricks > 0)
      dsc.AppendLine(
        Lang.Get("iiex:smokestack-bricks", bricks, CountForm(bricks))
      );
    AppendCourses(dsc, reasoned);
  }

  // 1, 2 or 3: the form a Russian or Ukrainian noun takes after 1, 21; after 2 to 4, 22; after 5 to 20.
  private static int CountForm(int count) =>
    count % 100 / 10 == 1
      ? 3
      : (count % 10) switch {
        1 => 1,
        2 or 3 or 4 => 2,
        _ => 3,
      };

  private void AppendCourses(StringBuilder dsc, int reasoned) {
    if (reasoned == 0)
      return;
    IBlockAccessor blocks = Api.World.BlockAccessor;
    BlockPos side = SmokeStackCourse
      .Column(Pos, Block)
      .AddCopy(1, SmokeStackCourse.FootCourse, 0);
    int bare = 0,
      taper = 0;
    for (int i = 0; i < SmokeStackCourse.LeastCourses; i++) {
      BlockPos at = side.UpCopy(i);
      if (UnfinishedReason(at) == null)
        continue;
      CourseRing ring = SmokeStackCourse.RingAt(blocks, Pos, at)!;
      if (SmokeStackCourse.IronAt(blocks, ring, at.Y) == CourseIron.None)
        bare++;
      else
        taper++;
    }
    if (bare > 0)
      dsc.AppendLine(Lang.Get("iiex:smokestack-irons", bare));
    if (taper > 0)
      dsc.AppendLine(
        Lang.Get("iiex:smokestack-taper", SmokeStackCourse.TaperCourses)
      );
  }
}
