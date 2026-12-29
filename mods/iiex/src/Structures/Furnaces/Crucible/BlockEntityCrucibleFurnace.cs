using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Furnaces.Crucible;

/// <summary>
/// The crucible furnace (Huntsman, 1740): a deep coke fire with four sealed pots, drawn by a stack tall
/// enough to reach 1600 C on natural draught alone.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCrucibleFurnace : BlockEntityFireboxFurnace {
  #region Geometry

  // No ShaftMin/ShaftMax override: the base derives the single-cell box from the drawing's Firebox cell.

  /// <summary>The pot hole; both the fuel bed and the pots stand in it.</summary>
  protected override Vec3i ShaftCentre => new(0, 3, -2);

  /// <summary>The charge lid over the pot hole; the furnace's only opening.</summary>
  protected override Vec3i? DoorCell => new(0, 4, -2);

  #endregion

  #region Parts

  /// <summary>The hearth the pots stand in.</summary>
  public BlockEntityCrucibleHearth? Hearth =>
    HearthPart as BlockEntityCrucibleHearth;

  /// <summary>The chimney damper at the foot of the stack: the vanilla coke-oven door the drawing
  /// places in its <see cref="FurnaceCellRoles.Damper"/> cell. Null when the drawing marks no such
  /// cell or the block entity has no world yet.</summary>
  public Block? Damper {
    get {
      IReadOnlyList<BlockPos> cells = CellsWithRole(FurnaceCellRoles.Damper);
      return cells.Count == 0
        ? null
        : Api?.World.BlockAccessor.GetBlock(cells[0]);
    }
  }

  /// <summary>Open only while the damper cell holds the door in its <c>opened</c> state; any other
  /// block there reads shut.</summary>
  protected override bool DamperOpen => Damper?.Variant["state"] == "opened";

  #endregion

  #region Flame

  // Off the top of the coal and along the roof of the passage to the foot of the stack; there is no bed to fall on.
  private static readonly FlameLick[] Course =
  [
    new(
      new Vec3d(0.2, 3.89, -1.3),
      new Vec3d(0.8, 3.95, -1.05),
      new Vec3f(0f, 0f, 0.4f),
      new Vec3f(0f, 0f, 1.6f),
      FlameLife,
      1f,
      1.5f
    ),
  ];

  /// <inheritdoc/>
  internal override IEnumerable<FlameLick> BridgeLicks => Course;

  /// <summary>The charge lid lies straight on the hearth's cell.</summary>
  internal override double ChamberTop => ShaftCentre.Y + 1;

  #endregion

  #region The chimney

  // Counted, not drawn: courses above the base course are the player's. Re-walked once per production
  // tick, not per read. Serialized: GetBlockInfo runs client-side.
  [Persist("builtCourses")]
  private int _builtCourses;

  /// <summary>Height in m of the stack: the drawn stack plus every valid course the player stacked on top, a course being 1 m.</summary>
  protected override float StackHeightMetres =>
    base.StackHeightMetres + _builtCourses;

  /// <summary>Walked courses the furnace is rated with, each 1 m of stack.</summary>
  private const int RatedWalkedCourses = 9;

  /// <summary>The stack the furnace is rated for: the drawn stack and <see cref="RatedWalkedCourses"/> courses on top.</summary>
  public override float RatedStackHeightMetres =>
    base.StackHeightMetres + RatedWalkedCourses;

  /// <summary>
  /// Walks up from the highest drawn flue course, counting player-built courses ringed by brick on all
  /// four sides.
  /// </summary>
  public int WalkChimney() {
    IReadOnlyList<BlockPos> flue = CellsWithRole(FurnaceCellRoles.Flue);
    if (flue.Count == 0 || Api?.World == null)
      return 0;

    BlockPos above = flue.Aggregate((a, b) => b.Y > a.Y ? b : a).UpCopy();
    int courses = 0;
    while (courses < MaxWalkedCourses && IsCourse(above)) {
      courses++;
      above = above.UpCopy();
    }
    return courses;
  }

  private bool IsCourse(BlockPos centre) {
    IBlockAccessor blocks = Api.World.BlockAccessor;
    if (blocks.GetBlock(centre).Id != 0)
      return false;

    foreach (BlockFacing side in BlockFacing.HORIZONTALS)
      if (
        !WildcardUtil.Match(
          new AssetLocation(VanillaCodes.AnyBricks),
          blocks.GetBlock(centre.AddCopy(side)).Code
        )
      )
        return false;
    return true;
  }

  // Bounds the walk against the world height.
  private const int MaxWalkedCourses = 32;

  #endregion

  #region Render

  /// <summary>Constant: the core draws the block's own cube, which no furnace state changes.</summary>
  protected override string? DrawnKey => "";

  #endregion

  #region The heat

  /// <summary>The furnace's own tick, plus the pots' preheat and crack pass.</summary>
  protected override void OnProductionTick(float dt) {
    _builtCourses = WalkChimney();
    base.OnProductionTick(dt);

    if (State != FurnaceState.Idle)
      Hearth?.FireTick((float)TickGameHours, DamperOpen);
  }

  /// <summary>One melt cycle over the four holes; each pot heats on its own clock.</summary>
  protected override void SmeltCycle(object chargeHandle, float dt) {
    Hearth?.MeltStep(IiexValues.CrucibleMeltIntervalHours);
  }

  #endregion

  #region Draught and losses

  /// <summary>Zero: the pots stand in the fire rather than across a bridge from it.</summary>
  protected override float TransferLoss => 0f;

  /// <summary>Half a plain firebox's loss: the charge is walled off from the fire rather than lying in it.</summary>
  protected override float ChargeLossFull => IiexValues.CrucibleChargeLoss;

  #endregion

  #region Tunables

  // Crucible steel's melting point, the highest in the mod; needs both loss overrides above and a
  // tall stack.
  protected override float MeltingPoint => IiexValues.CrucibleMeltingPointC;

  protected override float FlueAreaM2 => IiexValues.CrucibleFlueAreaM2;

  protected override float FiringKgPerHour =>
    IiexValues.CrucibleFiringKgPerHour;

  protected override float BedResistance => IiexValues.CrucibleBedResistance;

  protected override float MeltIntervalHours =>
    IiexValues.CrucibleMeltIntervalHours;

  #endregion

  #region HUD

  /// <summary>The chimney and the damper: the two things the player controls.</summary>
  protected override void AppendHeatExtras(StringBuilder sb) {
    base.AppendHeatExtras(sb);

    sb.AppendLine(
      Lang.Get(
        DamperOpen
          ? IiexLang.CruciblefurnaceDamperMelt
          : IiexLang.CruciblefurnaceDamperPreheat
      )
    );
    if (Hearth is null)
      sb.AppendLine(Lang.Get(IiexLang.CruciblefurnaceNohearth));
  }

  #endregion
}
