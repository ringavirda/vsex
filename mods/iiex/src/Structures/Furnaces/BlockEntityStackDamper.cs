using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>A furnace part that holds the stack's damper: one saved and synced bit, the shape's <c>open</c> and
/// <c>closed</c> clips thrown by it, and its construction.</summary>
public abstract class BlockEntityStackDamper
  : BlockEntityFurnacePart,
    IStackDamper {
  /// <summary>The synced key of the damper's bit.</summary>
  public const string OpenKey = "damperOpen";

  private ExRightClickConstructable? Construction =>
    GetBehavior<ExRightClickConstructable>();

  /// <summary>Whether every construction stage is built; only a finished damper is thrown. A part whose block
  /// declares no construction counts as built.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the part is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    Construction?.GetConstructionInteractionHelp();

  /// <inheritdoc/>
  public bool IsOpen { get; protected set; }

  /// <summary>Throws the damper open or shut, and the pose with it.</summary>
  public void Toggle() {
    IsOpen = !IsOpen;
    MarkDirty(true);
    ApplyPose();
  }

  internal const float ThrowSeconds = 29f / 30f;

  private BEBehaviorMotion? Motion => GetBehavior<BEBehaviorMotion>();

  private string Clip => IsOpen ? "open" : "closed";

  protected override bool BuildsToggleAnimator => false;

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (this.IsOverAir() || Motion is not { } motion)
      return;
    motion.Drive(new MotionSetup());
    motion.WarmStages();
    motion.Play(Clip, 0f);
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    Motion?.Refresh();
  }

  protected override void ApplyPose() =>
    Motion?.Throw(Clip, IsOpen ? "closed" : "open", ThrowSeconds);

  #region Serialization

  protected override void DeclareState(ExBlockState state) =>
    state.Bool(OpenKey, () => IsOpen, v => IsOpen = v);

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool was = IsOpen;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side == EnumAppSide.Client && was != IsOpen)
      ApplyPose();
  }

  #endregion

  #region HUD

  /// <summary>The info line saying whether a damper is open or shut.</summary>
  internal static string StateLine(bool open) =>
    Lang.Get(
      IiexLang.ChimneycapState,
      Lang.Get(open ? "iiex:chargedoor-open" : "iiex:chargedoor-closed")
    );

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;
    dsc.AppendLine(StateLine(IsOpen));
    (Core as BlockEntityFireboxFurnace)?.AppendDraughtInfo(dsc);
  }

  #endregion
}
