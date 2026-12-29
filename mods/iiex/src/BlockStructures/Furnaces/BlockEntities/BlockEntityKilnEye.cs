using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;

/// <summary>A calcining kiln's draw eye: the charge door's door, and an air register that slides on the
/// shut door's outer face.</summary>
[BlockEntityRegister]
public class BlockEntityKilnEye : BlockEntityChargeDoor {
  /// <summary>The synced key of the register's bit, which the declared register clips follow.</summary>
  public const string RegisterKey = "registerOpen";

  private const string RegisterOpenClip = "registeropen";
  private const string RegisterClosedClip = "registerclosed";

  /// <summary>The id of the door's control.</summary>
  public const string DoorControl = "door";

  /// <summary>The id of the register's control.</summary>
  public const string RegisterControl = "register";

  /// <summary>Whether the register stands open.</summary>
  [Persist(RegisterKey)]
  public bool RegisterOpen { get; private set; }

  /// <summary>The shaft column this eye draws, as the kiln names it.</summary>
  /// <returns>The column's structure-local (X, Z), or null when the eye is not part of a kiln.</returns>
  public (int X, int Z)? Column =>
    Core is BlockEntityCalciningKiln kiln ? kiln.ColumnOfEye(Pos) : null;

  /// <summary>The state of the eye's door and register controls. The register has no box while the door
  /// stands open, since it is carried on the leaf.</summary>
  /// <returns>Null for any other id.</returns>
  public override ControlState? StateOf(string controlId) =>
    controlId switch {
      DoorControl => MainOpen ? ControlState.Open : ControlState.Shown,
      RegisterControl => MainOpen ? ControlState.Hidden : ControlState.Shown,
      _ => base.StateOf(controlId),
    };

  /// <summary>Slides the register open or shut.</summary>
  public void ToggleRegister() {
    RegisterOpen = !RegisterOpen;
    MarkDirty(true);
    ApplyPose();
  }

  protected override void ApplyPose() {
    base.ApplyPose();
    GetBehavior<BEBehaviorClipActions>()
      ?.Play(RegisterOpen ? RegisterOpenClip : RegisterClosedClip);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    dsc.AppendLine(
      Lang.Get(
        IiexLang.KilneyeRegister,
        Lang.Get(
          RegisterOpen ? "iiex:chargedoor-open" : "iiex:chargedoor-closed"
        )
      )
    );
    if (Column is { } column && Core is BlockEntityCalciningKiln kiln)
      kiln.AppendColumnInfo(dsc, column);
  }
}
