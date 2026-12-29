using ExpandedLib.Blocks;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Shared;

/// <summary>Makes one press of the use button one act and at most one line, while the game starts the interaction
/// again for as long as the button is down.</summary>
internal static class HeldPress {
  /// <summary>Takes a held item's repeat of a press, so that it goes no further.</summary>
  /// <param name="firstEvent">The interaction's flag, false on a repeat.</param>
  /// <param name="handling">Set to <see cref="EnumHandHandling.PreventDefault"/> on a repeat, else left.</param>
  /// <returns>Whether this is a repeat, on which the caller returns.</returns>
  internal static bool Repeats(bool firstEvent, ref EnumHandHandling handling) {
    if (firstEvent)
      return false;
    handling = EnumHandHandling.PreventDefault;
    return true;
  }

  /// <summary><paramref name="handler"/> with the press spent on the principal by a click it takes or refuses,
  /// see <see cref="ControlPress.Take"/>: a block's click has no repeat flag.</summary>
  /// <param name="handler">A step of a click pipeline.</param>
  /// <returns>The step to register in its place.</returns>
  internal static System.Func<StructureClick, ClickAnswer> Once(
    System.Func<StructureClick, ClickAnswer> handler
  ) =>
    click => {
      ClickAnswer answer = handler(click);
      if (answer.Handled)
        ControlPress.Take(click.Player, click.PrincipalSelection.Position);
      return answer;
    };
}
