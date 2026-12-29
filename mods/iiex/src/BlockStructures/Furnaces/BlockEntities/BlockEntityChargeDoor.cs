using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;

/// <summary>A reverberatory furnace's work door. Holds the open/shut flag of its door and poses the shape to match.</summary>
[BlockEntityRegister]
public class BlockEntityChargeDoor : BlockEntityFurnacePart, IControlStates {
  /// <summary>The synced key of the main door's bit, which the declared clip actions follow.</summary>
  public const string OpenKey = "mainOpen";

  /// <summary>The id of the coke oven drawing door's control.</summary>
  public const string DrawingDoorControl = "drawingdoor";

  /// <summary>The id of the charge lid's control.</summary>
  public const string LidControl = "lid";

  /// <summary>Whether the main door stands open.</summary>
  [Persist(OpenKey)]
  public bool MainOpen { get; private set; }

  /// <summary>True while the main door stands open, when the stack's pull spills into the room and the
  /// hearth cools.</summary>
  public bool IsVenting => MainOpen;

  /// <summary>The state of the charge lid's or the coke oven drawing door's door controls.</summary>
  /// <returns>Null for any other id.</returns>
  public virtual ControlState? StateOf(string controlId) =>
    controlId != LidControl && controlId != DrawingDoorControl ? null
    : MainOpen ? ControlState.Open
    : ControlState.Shown;

  #region Interaction

  /// <summary>Swings the main door.</summary>
  public void ToggleMain() {
    MainOpen = !MainOpen;
    MarkDirty(true);
    ApplyPose();
  }

  #endregion

  #region Pose

  public override void Initialize(ICoreAPI api) {
    GetBehavior<BEBehaviorClipActions>()?.Claim();
    base.Initialize(api);
  }

  protected override void ApplyPose() {
    GetBehavior<BEBehaviorClipActions>()?.Play(MainOpen ? "open" : "closed");
  }

  #endregion

  #region Serialization

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool wasMain = MainOpen;
    base.FromTreeAttributes(tree, worldForResolving);
    // Re-pose only on a real change: restarting a clip already running makes the door twitch.
    if (Api?.Side == EnumAppSide.Client && wasMain != MainOpen)
      ApplyPose();
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    dsc.AppendLine(
      Lang.Get(
        Block.Variant["type"] == "chargelid"
          ? "iiex:chargelid-state"
          : IiexLang.ChargedoorState,
        Lang.Get(MainOpen ? "iiex:chargedoor-open" : "iiex:chargedoor-closed")
      )
    );
    if (Core is null)
      dsc.AppendLine(Lang.Get(IiexLang.FurnacepartNofurnace));
  }

  #endregion
}
