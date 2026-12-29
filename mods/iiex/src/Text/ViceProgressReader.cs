using System.Diagnostics.CodeAnalysis;
using ExpandedLib;
using ExpandedLib.Catalogues;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Text;

/// <summary>Reads how many steps of its vice route a blank taken out half worked has had.</summary>
/// <param name="world">The world the vice routes resolve in.</param>
/// <param name="say">Translates a full lang key with its arguments; <see cref="Lang.Get(string, object[])"/> when null.</param>
/// <param name="has">Whether a full lang key has a translation; <c>Lang.HasTranslation</c> when null.</param>
public sealed class ViceProgressReader(
  IWorldAccessor world,
  System.Func<string, object[], string>? say = null,
  System.Func<string, bool>? has = null
) : IProgressReader {
  private readonly System.Func<string, object[], string> _say =
    say ?? ((key, args) => Lang.Get(key, args));

  /// <inheritdoc />
  public bool Claims(CollectibleObject collectible) =>
    ViceRoutes.Offered(world, new ItemStack(collectible)).Count > 0;

  /// <inheritdoc />
  public bool TryRead(
    ItemStack stack,
    [NotNullWhen(true)] out ProgressState? state
  ) {
    state = null;
    int done = WorkProgress.Step(stack.Attributes);
    float within = WorkProgress.Within(stack.Attributes);
    if (
      (done <= 0 && within <= 0f)
      || ViceRoutes.For(world, stack) is not { } route
      || ViceRoutes.Sequence(route) is not { } sequence
      || done >= sequence.Steps.Length
      || route.Output.ResolvedItemStack?.Collectible?.Code is not { } output
    )
      return false;
    CraftStep step = sequence.Steps[done];
    string tools = BlockEntityWorkbench.ToolNames(
      world,
      step,
      Lang.CurrentLocale
    );
    state = new ProgressState(
      output.ToString(),
      done,
      sequence.Steps.Length,
      ExlibLang.ProgressUnitSteps,
      step.Help == null
        ? _say(IiexLang.WorkbenchWrongtool, [tools])
        : _say(step.Help, [])
          + (
            within > 0f
              ? " - "
                + ViceProgressText.Line(
                  step,
                  within,
                  _say,
                  has ?? (k => Lang.HasTranslation(k)),
                  sequence.Teeth
                )
              : ""
          ),
      step.Help == null ? null : tools
    );
    return true;
  }
}
