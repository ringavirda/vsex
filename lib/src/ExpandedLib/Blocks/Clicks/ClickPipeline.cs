using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Blocks;

/// <summary>Answers the start of every right-click on a machine in one fixed order; the first answer other than
/// <see cref="ClickAnswer.Pass"/> ends it.</summary>
/// <remarks>
/// The order: the build projection, the padlock (<see cref="BlockLock"/>, which passes
/// the click on), the clicks left by <see cref="LeavesToPlacement"/>, the <see cref="Before"/> rules, the
/// construction until no stage is left that the machine needs (an optional stage and one past
/// <see cref="WorksFrom"/> are not needed), the
/// <see cref="Controls"/>, the <see cref="Rule"/> rules, and for a click on the principal's own cell the block's
/// behaviors.
/// Built once in the block's constructor. Holds no state of a click; steps, stops and cancels are not its.
/// </remarks>
public sealed class ClickPipeline {
  private sealed record Step(
    string Name,
    System.Func<StructureClick, ClickAnswer> Handler
  );

  private readonly List<Step> _before = [];
  private readonly List<Step> _rules = [];
  private ControlRouter? _controls;
  private bool _takesBlocks;
  private bool _ignoresLock;
  private System.Func<StructureClick, bool>? _leaves;

  /// <summary>The stage given to <see cref="WorksFrom"/>; null when none was.</summary>
  internal string? BuiltStage { get; private set; }

  internal ControlRouter? Router => _controls;

  /// <summary>The names given to <see cref="Before"/>, in registration order.</summary>
  internal IReadOnlyList<string> BeforeNames =>
    [.. _before.Select(s => s.Name)];

  /// <summary>The names given to <see cref="Rule"/>, in registration order.</summary>
  internal IReadOnlyList<string> RuleNames => [.. _rules.Select(s => s.Name)];

  /// <summary>Adds a rule asked before the construction, on a finished machine too, after those added
  /// earlier.</summary>
  /// <param name="name">What the rule is called in laws and reports.</param>
  /// <param name="handler">Answers the click; its <see cref="StructureClick.Id"/> is null.</param>
  /// <returns>This pipeline.</returns>
  public ClickPipeline Before(
    string name,
    System.Func<StructureClick, ClickAnswer> handler
  ) {
    _before.Add(new Step(name, handler));
    return this;
  }

  /// <summary>Sets the router asked once the construction passed the click. It replaces an earlier
  /// one.</summary>
  /// <returns>This pipeline.</returns>
  public ClickPipeline Controls(ControlRouter controls) {
    _controls = controls;
    return this;
  }

  /// <summary>Adds a rule asked when the controls and the body passed the click, after those added
  /// earlier.</summary>
  /// <param name="name">What the rule is called in laws and reports.</param>
  /// <param name="handler">Answers the click; its <see cref="StructureClick.Id"/> is null.</param>
  /// <returns>This pipeline.</returns>
  public ClickPipeline Rule(
    string name,
    System.Func<StructureClick, ClickAnswer> handler
  ) {
    _rules.Add(new Step(name, handler));
    return this;
  }

  /// <summary>Lets the controls and the body answer a shift click with a block in hand, which otherwise skips
  /// them. On a footprint cell the host's <see cref="IFillerInteractionTarget.TakesHeldBlock"/> must take the
  /// block as well.</summary>
  /// <returns>This pipeline.</returns>
  public ClickPipeline TakesBlocks() {
    _takesBlocks = true;
    return this;
  }

  /// <summary>Leaves the padlock out of the machine's clicks, for a block whose work a lock does not bar, as
  /// the base game's anvil: its <c>Lockable</c> behavior is not asked about a click.</summary>
  /// <returns>This pipeline.</returns>
  public ClickPipeline IgnoresLock() {
    _ignoresLock = true;
    return this;
  }

  /// <summary>Passes the clicks <paramref name="leaves"/> answers true for, after the padlock and ahead of every
  /// rule, the construction and the behaviors: for a held item that answers the click itself, or a held block the
  /// engine places against the machine, which an unfinished construction would otherwise take. It replaces an
  /// earlier one.</summary>
  /// <param name="leaves">Whether the click is left to the held item or to placement; its <see cref="StructureClick.Id"/> is
  /// null. Asked on both sides.</param>
  /// <returns>This pipeline.</returns>
  public ClickPipeline LeavesToPlacement(
    System.Func<StructureClick, bool> leaves
  ) {
    _leaves = leaves;
    return this;
  }

  /// <summary>Makes the machine work from <paramref name="stage"/> on, every later construction stage being optional:
  /// once that stage is paid the construction takes no click outside <see cref="Construct"/>, while its block info
  /// and help still ask for the stages that remain.</summary>
  /// <param name="stage">The name of a stage in the host's construction.</param>
  /// <returns>This pipeline.</returns>
  public ClickPipeline WorksFrom(string stage) {
    BuiltStage = stage;
    return this;
  }

  /// <summary>Answers a click on the machine. Called on both sides from the start of the interaction.</summary>
  /// <param name="world">The world of the click.</param>
  /// <param name="player">The clicking player; on the server a refusal's line is sent to them.</param>
  /// <param name="principalSelection">The selection at the principal's cell, box id kept.</param>
  /// <param name="clickedCell">The footprint cell clicked; null, or the principal's own cell, for a direct
  /// click.</param>
  /// <returns>True when the click was taken or refused; false leaves it to the held item.</returns>
  public bool Run(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection principalSelection,
    BlockPos? clickedCell
  ) {
    BlockPos principal = principalSelection.Position;
    EntityControls? keys = player.Entity?.Controls;
    var click = new StructureClick(
      world,
      player,
      principalSelection,
      clickedCell ?? principal,
      null,
      player.InventoryManager?.ActiveHotbarSlot?.Itemstack,
      keys?.ShiftKey == true,
      keys?.CtrlKey == true
    );
    ClickAnswer answer = Answer(click);
    answer.Tell(world, player);
    return answer.Handled;
  }

  /// <summary>Asks the block's behaviors, its construction among them, to pay the next stage: for a verb that
  /// fits an optional stage, or one past <see cref="WorksFrom"/>, to a finished machine.</summary>
  /// <param name="click">The click the verb was given.</param>
  /// <returns><see cref="ClickAnswer.Taken"/> when a behavior took the click, a refused payment included, whose
  /// line the client shows itself; else <see cref="ClickAnswer.Pass"/>.</returns>
  public ClickAnswer Construct(StructureClick click) {
    if (ConstructionOf(click) is not { } construction)
      return Behaviors(click);
    construction.TakingStage = true;
    try {
      return Behaviors(click);
    } finally {
      construction.TakingStage = false;
    }
  }

  private ClickAnswer Answer(StructureClick click) {
    BlockPos principal = click.PrincipalSelection.Position;
    if (
      click.Shift
      && click.Ctrl
      && BlockBehaviorMultiblockStructure.TryToggleProjection(
        click.World,
        click.Player,
        principal
      )
    )
      return ClickAnswer.Taken;

    if (
      !_ignoresLock
      && BlockLock.Refuses(click.World, click.Player, click.PrincipalSelection)
    )
      return ClickAnswer.Pass;

    if (_leaves?.Invoke(click) == true)
      return ClickAnswer.Pass;

    ClickAnswer answer = First(_before, click);
    if (answer.Handled)
      return answer;

    bool building = ConstructionOf(click) is { IsFinished: false };
    if (building && Construct(click) is { Handled: true } built)
      return built;

    bool direct = click.ClickedCell.Equals(principal);
    if (
      (_takesBlocks || !click.PlacesBlock)
      && _controls?.Answer(click) is { Handled: true } controlled
    )
      return controlled;

    answer = First(_rules, click);
    return answer.Handled || !direct || building ? answer : Behaviors(click);
  }

  private static ClickAnswer First(List<Step> steps, StructureClick click) {
    foreach (Step step in steps)
      if (step.Handler(click) is { Handled: true } answer)
        return answer;
    return ClickAnswer.Pass;
  }

  private static ExRightClickConstructable? ConstructionOf(
    StructureClick click
  ) =>
    click
      .World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      ?.GetBehavior<ExRightClickConstructable>();

  // Block.OnBlockInteractStart's own body, which a call through the block would not reach past the
  // host's override.
  private ClickAnswer Behaviors(StructureClick click) {
    BlockSelection selection = click.PrincipalSelection;
    if (
      !click.World.Claims.TryAccess(
        click.Player,
        selection.Position,
        EnumBlockAccessFlags.Use
      )
    )
      return ClickAnswer.Pass;
    Block block = click.World.BlockAccessor.GetBlock(selection.Position);
    bool result = true;
    bool answered = false;
    foreach (BlockBehavior behavior in block.BlockBehaviors) {
      if (_ignoresLock && behavior is BlockBehaviorLockable)
        continue;
      EnumHandling handling = EnumHandling.PassThrough;
      bool taken = behavior.OnBlockInteractStart(
        click.World,
        click.Player,
        selection,
        ref handling
      );
      if (handling == EnumHandling.PassThrough)
        continue;
      result &= taken;
      answered = true;
      if (handling == EnumHandling.PreventSubsequent)
        break;
    }
    return answered && result ? ClickAnswer.Taken : ClickAnswer.Pass;
  }
}
