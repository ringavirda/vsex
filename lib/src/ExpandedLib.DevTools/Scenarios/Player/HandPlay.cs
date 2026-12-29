using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>What the server shows of the player a <see cref="IScenarioHand"/> moves.</summary>
internal interface IHandPlayer {
  /// <summary>The did-use events fired so far.</summary>
  int Uses { get; }

  /// <summary>The did-place events fired so far.</summary>
  int Places { get; }

  /// <summary>The did-break events fired so far.</summary>
  int Breaks { get; }

  /// <summary>The active-slot-changed events fired so far.</summary>
  int SlotChanges { get; }

  /// <summary>Whether the server holds the player in an interaction or a held use.</summary>
  bool Using { get; }

  /// <summary>Whether the player is no longer in the game.</summary>
  bool Left { get; }

  /// <summary>What the server's <c>OnBlockInteractStart</c> answered since <see cref="Listen"/>, or null
  /// when it was not called.</summary>
  bool? BlockAnswer { get; }

  /// <summary>Whether the server's <c>OnHeldUseStart</c> took the use since <see cref="Listen"/>, or null
  /// when it was not called.</summary>
  bool? ItemAnswer { get; }

  /// <summary>What the server's hand assembly answered since <see cref="Listen"/>, in order: null for an act
  /// it did.</summary>
  IReadOnlyList<AssemblyResult?> Assembled { get; }

  /// <summary>Forgets every answer and hears the next click on <paramref name="at"/> with the stack now in
  /// hand.</summary>
  void Listen(BlockPos at);

  /// <summary>The size of the active hotbar slot's stack on the server, 0 when empty.</summary>
  int Holding { get; }

  /// <summary>The size of the stack on the server's mouse cursor, 0 when empty.</summary>
  int Carried { get; }

  /// <summary>Whether the server holds the inventory of the block entity at <paramref name="at"/> open for
  /// the player.</summary>
  bool HasOpen(BlockPos at);

  /// <summary>The button packets, those above the close packet, the player sent the block entity listened to
  /// since <see cref="Listen"/>, in order; null data reads as empty.</summary>
  IReadOnlyList<(int Id, byte[] Data)> Pressed { get; }

  /// <summary>The size of the stack in the player's crafting grid at <paramref name="cell"/>, 0 when
  /// empty.</summary>
  int Laid(int cell);
}

/// <summary>One act of a setup done by a client's hand and followed on the server. Each member is a step's
/// coroutine; when <see cref="Unable"/> is set after it, nothing was pressed and the server does the
/// act.</summary>
/// <param name="hand">The hand asked.</param>
/// <param name="player">The server's side of the same player.</param>
/// <param name="ctx">The running case, whose clock the waits read and whose timeout the hand's own seconds
/// are added to.</param>
internal sealed class HandPlay(
  IScenarioHand hand,
  IHandPlayer player,
  ScenarioContext ctx
) {
  /// <summary>How long an act may take the client, in seconds.</summary>
  public const double ActSeconds = 60;

  /// <summary>How long the server may take to follow an act the client has done, in seconds.</summary>
  public const double FollowSeconds = 5;

  /// <summary>How long the server waits for a changed slot before the change counts as vetoed, in
  /// seconds.</summary>
  public const double VetoSeconds = 2;

  /// <summary>The most placements stepped through for the one wanted.</summary>
  public const int MostOffers = 32;

  /// <summary>Why the hand did not do the act, or null.</summary>
  public string? Unable { get; private set; }

  /// <summary>What the press sent.</summary>
  public HandSent Sent { get; private set; }

  /// <summary>What the server's block or item answered the press; false for a press that sent
  /// nothing.</summary>
  public bool Answered { get; private set; }

  /// <summary>Whether the last <see cref="Select"/> changed the slot or found it active.</summary>
  public bool Went { get; private set; }

  /// <summary>Clicks what <paramref name="aim"/> names and holds the button for <paramref name="seconds"/>
  /// from the press, or until the server ends the use.</summary>
  /// <exception cref="StepFailure">The hand failed, the player left, the server did not follow, or it fired
  /// another number of did-use events than the click sent.</exception>
  public IEnumerable<bool> Click(HandAim aim, double seconds) {
    int uses = player.Uses;
    int places = player.Places;
    player.Listen(aim.Selection.Position);
    bool released = false;
    try {
      HandAct press = hand.Start(aim with { HoldSeconds = seconds });
      foreach (bool wait in Await(press, "click"))
        yield return wait;
      if (Unable != null)
        yield break;
      Sent = press.Sent;
      double started = ctx.Now;
      foreach (
        bool wait in Follow(
          () =>
            Sent switch {
              HandSent.Block => player.Uses > uses,
              HandSent.Item => player.ItemAnswer != null,
              HandSent.Placement => player.Places > places,
              _ => true,
            },
          "click"
        )
      )
        yield return wait;
      Answered = Sent switch {
        HandSent.Block => player.BlockAnswer == true,
        HandSent.Item => player.ItemAnswer == true,
        _ => false,
      };
      while (InteractStep.Goes(player.Using, ctx.Now - started, seconds)) {
        yield return true;
        HandAct step = hand.Step(ctx.Now - started);
        foreach (bool wait in Await(step, "hold"))
          yield return wait;
      }
      released = true;
      foreach (bool wait in Await(hand.Stop(), "let go"))
        yield return wait;
      foreach (bool wait in Follow(() => !player.Using, "release"))
        yield return wait;
    } finally {
      if (!released)
        hand.Stop();
    }
    int wanted = Sent == HandSent.Block ? 1 : 0;
    if (player.Uses != uses + wanted)
      throw new StepFailure(
        $"the server fired {player.Uses - uses} did-use events for one click, not {wanted}."
      );
  }

  /// <summary>Holds the button on a fire, the lighter in hand, until it is lit.</summary>
  /// <param name="aim">The fire's cell and the active slot with the lighter.</param>
  /// <param name="seconds">The longest one hold lasts, from the press.</param>
  /// <param name="holds">The most holds, more than one for a lighter that does not catch every
  /// time.</param>
  /// <param name="unlit">Whether the fire would still take a flame.</param>
  /// <param name="changed">Whether the fire's saved state is no longer what it was; with it, a fire that
  /// takes no hold is clicked once and is lit when that click changes it.</param>
  /// <exception cref="StepFailure">The fire takes no flame: before the first hold, or with
  /// <paramref name="changed"/> after the one click; as <see cref="Click"/> throws; a click did not reach
  /// the held item's use; or the fire is unlit after <paramref name="holds"/> holds.</exception>
  public IEnumerable<bool> Light(
    HandAim aim,
    double seconds,
    int holds,
    Func<bool> unlit,
    Func<bool>? changed = null
  ) {
    const string takesNone = "the fire takes no flame from the held lighter.";
    bool held = unlit();
    if (!held && changed == null)
      throw new StepFailure(takesNone);
    Func<bool> dark = held ? unlit : () => !changed!();
    int most = held ? holds : 1;
    for (int hold = 0; hold < most && dark(); hold++) {
      foreach (bool wait in Click(aim, seconds))
        yield return wait;
      if (Unable != null)
        yield break;
      if (Sent != HandSent.Item)
        throw new StepFailure(
          $"the click on the fire sent {Sent}, not the held item's use."
        );
    }
    if (dark())
      throw new StepFailure(
        held
          ? $"the fire is not lit after {holds} hold(s) by the client's hand."
          : takesNone
      );
  }

  /// <summary>The refusal of the last <see cref="Assemble"/>, its code and the line a failure prints; null
  /// when the part was fixed.</summary>
  public (string Code, string Line)? Refused { get; private set; }

  /// <summary>Fixes the held part as a player does: looks at what <paramref name="aim"/> names, right-clicks
  /// until the client offers <paramref name="candidate"/>, then right-clicks with sneak held. A cap taken off is
  /// one plain right click.</summary>
  /// <param name="aim">The cell, face, slot and stack; its keys are replaced.</param>
  /// <param name="candidate">The code to step to; null sneak-clicks what the client shows.</param>
  /// <param name="sneak">Whether the last click holds sneak.</param>
  /// <exception cref="StepFailure">The hand failed, or neither the server nor the client answered the sneak
  /// click.</exception>
  public IEnumerable<bool> Assemble(
    HandAim aim,
    string? candidate,
    bool sneak = true
  ) {
    Refused = null;
    if (candidate != null) {
      HandAct look = hand.Look(aim);
      foreach (bool wait in Await(look, "look"))
        yield return wait;
      if (Unable != null)
        yield break;
      string? offered = look.Offered;
      for (int presses = 0; offered != candidate; presses++) {
        if (offered == null || presses == MostOffers) {
          Unable =
            $"the client offers {offered ?? "no placement"}, not {candidate}";
          yield break;
        }
        HandAct step = hand.Start(aim);
        foreach (bool wait in Await(step, "step"))
          yield return wait;
        foreach (bool wait in Await(hand.Stop(), "let go"))
          yield return wait;
        if (Unable != null)
          yield break;
        offered = step.Offered;
      }
    }
    foreach (bool wait in Fix(aim with { Keys = sneak ? ["sneak"] : [] }))
      yield return wait;
  }

  // One press hand assembly takes, and its answer: the server's for a packet or a wrench click, else the line the client showed.
  private IEnumerable<bool> Fix(HandAim aim) {
    player.Listen(aim.Selection.Position);
    bool released = false;
    try {
      HandAct press = hand.Start(aim);
      foreach (bool wait in Await(press, "click"))
        yield return wait;
      if (Unable != null)
        yield break;
      Sent = press.Sent;
      foreach (
        bool wait in Follow(
          () => player.Assembled.Count > 0 || press.Line != null,
          "hand assembly"
        )
      )
        yield return wait;
      if (player.Assembled.Count == 0)
        Refused = (press.Line!, press.Line!);
      else if (player.Assembled[0] is { } refusal)
        Refused = (refusal.Code, HandAssemblyPlay.Describe(refusal));
      released = true;
      foreach (bool wait in Await(hand.Stop(), "let go"))
        yield return wait;
    } finally {
      if (!released)
        hand.Stop();
    }
  }

  /// <summary>Places the held block so that <paramref name="code"/> stands in <paramref name="at"/>.</summary>
  /// <exception cref="StepFailure">The hand failed, or the server placed nothing.</exception>
  public IEnumerable<bool> Place(string code, BlockPos at, HandAim aim) {
    int places = player.Places;
    foreach (bool wait in Await(hand.Place(code, at, aim), "place"))
      yield return wait;
    if (Unable != null)
      yield break;
    foreach (bool wait in Follow(() => player.Places > places, "placement"))
      yield return wait;
  }

  /// <summary>Breaks the block <paramref name="aim"/> names.</summary>
  /// <exception cref="StepFailure">The hand failed, or the server fired other than one did-break
  /// event.</exception>
  public IEnumerable<bool> Break(HandAim aim) {
    int breaks = player.Breaks;
    bool ended = false;
    try {
      foreach (bool wait in Await(hand.Break(aim), "break"))
        yield return wait;
      ended = true;
    } finally {
      if (!ended)
        hand.Stop();
    }
    if (Unable != null)
      yield break;
    foreach (bool wait in Follow(() => player.Breaks > breaks, "break"))
      yield return wait;
    if (player.Breaks != breaks + 1)
      throw new StepFailure(
        $"the server fired {player.Breaks - breaks} did-break events for one break, not 1."
      );
  }

  /// <summary>Opens the window of the block entity <paramref name="aim"/> names by a right click.</summary>
  /// <exception cref="StepFailure">The hand failed, or the server opened no inventory.</exception>
  public IEnumerable<bool> Open(HandAim aim) {
    BlockPos at = aim.Selection.Position;
    foreach (bool wait in Await(hand.Open(aim), "window"))
      yield return wait;
    if (Unable != null)
      yield break;
    foreach (bool wait in Follow(() => player.HasOpen(at), "open window"))
      yield return wait;
  }

  /// <summary>Moves the stack in hand into <paramref name="slots"/> of the open window.</summary>
  /// <param name="aim">The block entity's cell and the active slot with its stack.</param>
  /// <param name="slots">The slot indices clicked in turn.</param>
  /// <exception cref="StepFailure">The hand failed, or the server's window did not take the whole
  /// stack.</exception>
  public IEnumerable<bool> Put(HandAim aim, IReadOnlyList<int> slots) {
    foreach (bool wait in Await(hand.Put(aim, slots), "put"))
      yield return wait;
    if (Unable != null)
      yield break;
    double asked = ctx.Now;
    while (player.Holding + player.Carried > 0) {
      if (ctx.Now - asked > FollowSeconds)
        throw new StepFailure(
          $"the window took {aim.Count - player.Holding - player.Carried} of {aim.Count} by the client's hand."
        );
      yield return true;
    }
    ctx.HandSeconds += ctx.Now - asked;
  }

  /// <summary>Takes the stack in <paramref name="slot"/> of the open window into the empty active
  /// slot.</summary>
  /// <param name="aim">The block entity's cell and the empty active slot.</param>
  /// <param name="slot">The slot index taken from.</param>
  /// <exception cref="StepFailure">The hand failed, or nothing reached the server's hand.</exception>
  public IEnumerable<bool> Take(HandAim aim, int slot) {
    foreach (bool wait in Await(hand.Take(aim, slot), "take"))
      yield return wait;
    if (Unable != null)
      yield break;
    foreach (
      bool wait in Follow(
        () => player.Holding > 0 && player.Carried == 0,
        "take"
      )
    )
      yield return wait;
  }

  /// <summary>Presses a button of the open window by the controls <paramref name="clicks"/> names.</summary>
  /// <param name="at">The absolute cell of the block entity.</param>
  /// <param name="id">The packet id the server must receive.</param>
  /// <param name="data">The packet data the server must receive; null for none.</param>
  /// <param name="clicks">The controls worked in order.</param>
  /// <exception cref="StepFailure">The hand failed, the server received no button packet, or it received
  /// another or more than the one.</exception>
  public IEnumerable<bool> Press(
    BlockPos at,
    int id,
    byte[]? data,
    IReadOnlyList<HandClick> clicks
  ) {
    player.Listen(at);
    foreach (bool wait in Await(hand.Press(at, clicks), "press"))
      yield return wait;
    if (Unable != null)
      yield break;
    foreach (bool wait in Follow(() => player.Pressed.Count > 0, "press"))
      yield return wait;
    yield return true;
    byte[] wanted = data ?? [];
    if (
      player.Pressed is not [var sent]
      || sent.Id != id
      || !sent.Data.AsSpan().SequenceEqual(wanted)
    )
      throw new StepFailure(
        $"the window sent {string.Join(" and ", player.Pressed.Select(p => Told(p.Id, p.Data)))}, not {Told(id, wanted)}."
      );
  }

  private static string Told(int id, byte[] data) =>
    $"press {id} [{string.Join(", ", data)}]";

  /// <summary>Lays the stack in the active slot into the player's crafting grid.</summary>
  /// <param name="slot">The active hotbar slot.</param>
  /// <param name="code">The stack's code.</param>
  /// <param name="count">The stack's size.</param>
  /// <param name="cell">The grid's slot index.</param>
  /// <exception cref="StepFailure">The hand failed, or the server's grid did not take the stack.</exception>
  public IEnumerable<bool> Lay(int slot, string code, int count, int cell) {
    foreach (bool wait in Await(hand.Lay(slot, code, count, cell), "lay"))
      yield return wait;
    if (Unable != null)
      yield break;
    foreach (
      bool wait in Follow(
        () => player.Laid(cell) == count && player.Carried == 0,
        "lay"
      )
    )
      yield return wait;
  }

  /// <summary>Takes the product of the player's crafting grid into the empty active slot.</summary>
  /// <param name="slot">The active hotbar slot.</param>
  /// <exception cref="StepFailure">The hand failed, or nothing reached the server's hand.</exception>
  public IEnumerable<bool> Make(int slot) {
    foreach (bool wait in Await(hand.Make(slot), "craft"))
      yield return wait;
    if (Unable != null)
      yield break;
    foreach (
      bool wait in Follow(
        () => player.Holding > 0 && player.Carried == 0,
        "craft"
      )
    )
      yield return wait;
  }

  /// <summary>Closes the window of the block entity.</summary>
  /// <param name="at">The absolute cell of the block entity.</param>
  /// <exception cref="StepFailure">The hand failed, or the server kept the inventory open.</exception>
  public IEnumerable<bool> Shut(BlockPos at) {
    foreach (bool wait in Await(hand.Shut(at), "close"))
      yield return wait;
    if (Unable != null)
      yield break;
    foreach (bool wait in Follow(() => !player.HasOpen(at), "closed window"))
      yield return wait;
  }

  /// <summary>Presses the key of <paramref name="slot"/>. The key of the slot already active changes
  /// nothing and fires no event.</summary>
  /// <param name="from">The slot active on the server.</param>
  /// <param name="slot">The slot chosen.</param>
  /// <exception cref="StepFailure">The hand failed.</exception>
  public IEnumerable<bool> Select(int from, int slot) {
    int changes = player.SlotChanges;
    foreach (bool wait in Await(hand.Select(slot), "select"))
      yield return wait;
    if (Unable != null)
      yield break;
    double asked = ctx.Now;
    while (
      from != slot
      && player.SlotChanges == changes
      && ctx.Now - asked < VetoSeconds
    )
      yield return true;
    ctx.HandSeconds += ctx.Now - asked;
    Went = from == slot || player.SlotChanges != changes;
  }

  private IEnumerable<bool> Await(HandAct act, string what) {
    double asked = ctx.Now;
    while (!act.Done) {
      if (player.Left)
        throw new StepFailure($"the client left the game during its {what}.");
      if (ctx.Now - asked > ActSeconds)
        throw new StepFailure(
          $"the client's hand did not end its {what} in {ActSeconds} s."
        );
      yield return true;
    }
    ctx.HandSeconds += ctx.Now - asked;
    if (act.Failure is { } failure)
      throw new StepFailure($"the client's hand: {failure}.");
    Unable = act.Unable;
  }

  private IEnumerable<bool> Follow(Func<bool> done, string what) {
    double asked = ctx.Now;
    while (!done()) {
      if (ctx.Now - asked > FollowSeconds)
        throw new StepFailure(
          $"the server did not follow the client's {what} in {FollowSeconds} s."
        );
      yield return true;
    }
    ctx.HandSeconds += ctx.Now - asked;
  }
}
