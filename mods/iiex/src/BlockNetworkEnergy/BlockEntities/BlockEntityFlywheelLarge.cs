using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// Block entity for <see cref="BlockFlywheelLarge"/>: the large wheel's storage, rim and clip. Its axle is two main
/// shafts, so two hub cells host a node each on the "mpshaft" run and the principal answers for both; each node
/// reads half of the wheel's inertia, which the run sums to the whole.
/// </summary>
[BlockEntityRegister]
public class BlockEntityFlywheelLarge : BlockEntityFlywheel {
  /// <summary>Speed (rad/s) at which the rim of the large wheel moves at 25 m/s.</summary>
  public new const float RimLimit = 10.9f;

  /// <summary>Hub cells that host a node of the run, each reading <see cref="Inertia"/> from this entity.</summary>
  public const int HubNodes = 2;

  /// <summary>Rotational inertia one hub node adds to its run: <c>1 / HubNodes</c> of the whole wheel once built,
  /// nothing before.</summary>
  public override float Inertia =>
    IsConstructed ? IiexValues.FlywheelInertiaLarge / HubNodes : 0f;

  /// <inheritdoc/>
  public override float WheelInertia =>
    IsConstructed ? IiexValues.FlywheelInertiaLarge : 0f;

  /// <summary>Journal friction one hub node adds to its run: <c>1 / HubNodes</c> of the whole wheel once built,
  /// nothing before.</summary>
  public override float StandingNm =>
    IsConstructed ? IiexValues.FlywheelStandingLargeNm / HubNodes : 0f;

  /// <inheritdoc/>
  public override float WheelStandingNm =>
    IsConstructed ? IiexValues.FlywheelStandingLargeNm : 0f;

  /// <inheritdoc/>
  public override float RimLimitRadS => RimLimit;

  /// <inheritdoc/>
  protected override int ScrapBits => 64;

  /// <inheritdoc/>
  protected override int HubHeight => 2;
}
