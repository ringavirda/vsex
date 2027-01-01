using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Charging;

/// <summary>The tunnel head's charging door as a shaft top carries it: the control id and the clicks.</summary>
internal static class TunnelDoorVerbs {
  /// <summary>The id of the shutter's door control.</summary>
  public const string DoorControl = "tunneldoor";

  /// <summary>The id of the tally board's instrument box: no click, its look lists the shaft's courses.</summary>
  public const string TallyControl = "tally";

  // Right-click with a stack in hand goes to the door's deposit, which takes a charging box and refuses the rest;
  // an empty hand, ctrl or not, lifts or drops the shutter.
  internal static ClickAnswer Door(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    if (
      click.World.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntityTunnelDoor be
    )
      return ClickAnswer.Pass;
    if (click.Held != null)
      be.Use(click.Player, click.Ctrl);
    else {
      ControlPress.Take(click.Player, pos);
      if (click.World.Side == EnumAppSide.Server)
        be.Toggle();
    }
    return ClickAnswer.Taken;
  }

  // A filler cell's brick takes the click, but for the trowel's on a course to line; a charging box in hand is
  // refused pointing to the shutter.
  internal static ClickAnswer Brick(StructureClick click) =>
    ItemChargingBox.IsBox(click.Held)
      ? ClickAnswer.Refused("iiex-tunneldoor-offdoor")
    : click.Held?.Collectible is ItemTrowel
    && LiningCourse.OfPart(click.World.BlockAccessor, click.ClickedCell) != null
      ? ClickAnswer.Pass
    : click is { Shift: true, Ctrl: true, Held: null } ? ClickAnswer.Pass
    : ClickAnswer.Taken;
}
