using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Scenarios;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>One act of hand assembly with the player's hands filled for it.</summary>
/// <param name="Selection">What the click lands on.</param>
/// <param name="Candidate">The code of the placement to fix; null for an act with no placement to step
/// to.</param>
/// <param name="Serve">Does the act through the server's handler: null when done, else the refusal.</param>
/// <param name="Finish">Gives the pack what the hands hold and empties them; called once, after the act,
/// whoever did it.</param>
/// <param name="Sneak">Whether a player's click for the act holds sneak.</param>
internal sealed record HandAssemblyAct(
  BlockSelection Selection,
  string? Candidate,
  Func<AssemblyResult?> Serve,
  Action Finish,
  bool Sneak = true
);

/// <summary>The scenario player's hand assembly: a held part with its tool in the off hand fixed
/// through the server's own handler, and a fixed piece taken off with the tool in the main hand.
/// The tool is drawn from the case's pack; the fasteners are drawn from it under
/// <c>scope: "all"</c> and granted otherwise.</summary>
internal static class HandAssemblyPlay {
  /// <summary>The refusal code of a click that offers no candidate the pick names.</summary>
  public const string NoCandidate = AssemblyPick.NoCandidate;

  /// <summary>The refusal as a failure line: its code and arguments.</summary>
  public static string Describe(AssemblyResult result) =>
    string.Join(" ", [result.Code, .. result.Args]);

  /// <summary><see cref="Hold"/> served at once: the part is fixed through the server's handler and the
  /// hands are empty again.</summary>
  /// <returns>Null when the part was fixed; otherwise the refusal.</returns>
  /// <exception cref="StepFailure">As <see cref="Hold"/> throws it.</exception>
  public static AssemblyResult? Place(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    Block part,
    BlockPos at,
    BlockFacing face,
    Vec3d hit,
    AssemblyPick pick
  ) {
    HandAssemblyAct act = Hold(ctx, world, player, part, at, face, hit, pick);
    try {
      return act.Serve();
    } finally {
      act.Finish();
    }
  }

  /// <summary>Holds <paramref name="part"/> with its tool and the fasteners of the chosen candidate, to be
  /// fixed at <paramref name="at"/>. The act is served through <see cref="HandAssemblyServer.Fix"/> as the
  /// client's packet would, and its finish empties the active slot and the off hand.</summary>
  /// <param name="ctx">The running case, whose pack the tool and fasteners come from.</param>
  /// <param name="world">The server world.</param>
  /// <param name="player">The placing player, in survival mode and standing in reach of the cell.</param>
  /// <param name="part">The opted-in block to hold.</param>
  /// <param name="at">The absolute cell the part goes into.</param>
  /// <param name="face">The face the click lands on.</param>
  /// <param name="hit">The hit point on that face.</param>
  /// <param name="pick">Which candidate to fix.</param>
  /// <returns>The act. Served, it answers the server's refusal, the part's own refusal when it filtered every
  /// placement, or <see cref="NoCandidate"/>; the last two name no candidate.</returns>
  /// <exception cref="StepFailure">The block is not opted in, the pack holds no tool or too few fasteners, or the fastener is not a loaded item.</exception>
  public static HandAssemblyAct Hold(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    Block part,
    BlockPos at,
    BlockFacing face,
    Vec3d hit,
    AssemblyPick pick
  ) {
    HandAssemblySpec spec =
      HandAssemblySpec.Of(part)
      ?? throw new StepFailure(
        $"{part.Code} does not declare handAssembly.",
        Suspect.Scenario
      );
    ItemSlot slot = player.InventoryManager.ActiveHotbarSlot;
    ItemSlot offhand = player.Entity.LeftHandItemSlot;
    slot.Itemstack = new ItemStack(part);
    LiveOffHand.Put(
      offhand,
      pick.Bare
        ? null
        : PackLedger.Tool(ctx, $"hand assembly of {part.Code}", spec.Tool)
    );
    void Finish() {
      PackLedger.Give(ctx, offhand.Itemstack);
      offhand.Itemstack = null;
      slot.Itemstack = null;
    }
    bool held = false;
    try {
      BlockPos aimed = Aimed(world, part, at, face);
      var selection = new BlockSelection {
        Position = aimed,
        Face = face,
        HitPosition = hit,
      };
      IReadOnlyList<AssemblyCandidate> offered = HandAssemblyCandidates.Of(
        world,
        player,
        part,
        selection
      );
      HandAssemblyAct Refusing(AssemblyResult refusal) =>
        new(selection, null, () => refusal, Finish);
      HandAssemblyAct act;
      if (
        offered.Count == 0
        && HandAssemblyCandidates.EmptyRefusal(world, player, part, selection)
          is { } named
      )
        act = Refusing(HandAssemblyServer.Refusal(named));
      else if (pick.Choose(offered) is not { } chosen)
        act = Refusing(
          new AssemblyResult {
            Code = NoCandidate,
            Args =
            [
              part.Code.ToString(),
              string.Join(", ", offered.Select(c => c.Block.Code.ToString())),
            ],
          }
        );
      else {
        Supply(ctx, world, player, spec, chosen.Joints * spec.PerJoint);
        var fix = new AssemblyFix {
          X = aimed.X,
          Y = aimed.Y,
          Z = aimed.Z,
          Dimension = aimed.dimension,
          Face = face.Index,
          HitX = hit.X,
          HitY = hit.Y,
          HitZ = hit.Z,
          Slot = player.InventoryManager.ActiveHotbarSlotNumber,
          PartCode = part.Code.ToString(),
          CandidateCode = chosen.Block.Code.ToString(),
        };
        act = new HandAssemblyAct(
          selection,
          fix.CandidateCode,
          () => HandAssemblyServer.Fix(world, player, fix),
          Finish
        );
      }
      held = true;
      return act;
    } finally {
      if (!held)
        Finish();
    }
  }

  /// <summary>The click a player's crosshair can make for <paramref name="act"/>: its own selection, or,
  /// where that is a cell with nothing to select, the face of a neighbouring block that points into it
  /// and offers the act's candidate.</summary>
  /// <param name="world">The world read; the player holds what <see cref="Hold"/> gave.</param>
  /// <param name="player">The placing player.</param>
  /// <param name="part">The held block.</param>
  /// <param name="at">The absolute cell the part goes into.</param>
  /// <param name="act">The act <see cref="Hold"/> returned for that cell.</param>
  /// <returns>The selection to aim at; the act's own when no neighbour serves.</returns>
  public static BlockSelection Clickable(
    IWorldAccessor world,
    IPlayer player,
    Block part,
    BlockPos at,
    HandAssemblyAct act
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    bool Selects(BlockPos pos) =>
      accessor.GetBlock(pos) is { Id: not 0 } block
      && block.GetSelectionBoxes(accessor, pos) is { Length: > 0 };
    if (Selects(act.Selection.Position))
      return act.Selection;
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      var selection = new BlockSelection {
        Position = at.AddCopy(face.Opposite),
        Face = face,
        HitPosition = ScenarioPlayer.Hit(face),
      };
      if (
        Selects(selection.Position)
        && HandAssemblyTarget.Resolve(accessor, selection, part).Cell.Equals(at)
        && (
          act.Candidate == null
          || HandAssemblyCandidates
            .Of(world, player, part, selection)
            .Any(c => c.Block.Code.ToString() == act.Candidate)
        )
      )
        return selection;
    }
    return act.Selection;
  }

  /// <summary><see cref="HoldTakeOff"/> served at once: the piece is taken off through the server's handler,
  /// and the pack gets what came back to the player.</summary>
  /// <returns>Null when the piece came off; otherwise the server's refusal.</returns>
  /// <exception cref="StepFailure">As <see cref="HoldTakeOff"/> throws it.</exception>
  public static AssemblyResult? TakeOff(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    BlockPos at,
    Vec3d? hit = null
  ) {
    HandAssemblyAct act = HoldTakeOff(ctx, world, player, at, hit);
    try {
      return act.Serve();
    } finally {
      act.Finish();
    }
  }

  /// <summary>Holds the take-off tool of the fixed piece at <paramref name="at"/> in the main hand. The act is
  /// served through <see cref="HandAssemblyServer.TakeOff"/> with the sneak held, as the client's packet would,
  /// and its finish gives the pack the tool and what came back to the player.</summary>
  /// <param name="ctx">The running case, whose pack the tool comes from and the returns go to.</param>
  /// <param name="world">The server world.</param>
  /// <param name="player">The player, in survival mode and standing in reach of the cell.</param>
  /// <param name="at">The absolute cell of the piece.</param>
  /// <param name="hit">The hit inside the cell; the centre when null.</param>
  /// <returns>The act, with no candidate; its selection is the cell at the hit.</returns>
  /// <exception cref="StepFailure">The cell's block does not declare handAssembly or the pack holds no tool.</exception>
  public static HandAssemblyAct HoldTakeOff(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    BlockPos at,
    Vec3d? hit = null
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    BlockPos principal = HandFitAim.PrincipalOf(accessor, at);
    Block block = accessor.GetBlock(principal);
    HandAssemblySpec spec =
      HandAssemblySpec.Of(block)
      ?? throw new StepFailure(
        $"{block.Code} does not declare handAssembly, so nothing takes it off.",
        Suspect.Scenario
      );
    if (
      block is IHandFitTakeOff target
      && target.FittedAt(
        accessor,
        principal,
        new HandFitPoint(at, hit ?? new Vec3d(0.5, 0.5, 0.5))
      )
        is { Tool: { } tool }
    )
      spec = spec with { TakeOff = tool };
    ItemSlot slot = player.InventoryManager.ActiveHotbarSlot;
    Dictionary<string, int> before = ExCarried.Totals(player);
    slot.Itemstack = PackLedger.Tool(
      ctx,
      $"hand assembly take-off of {block.Code}",
      spec.TakeOffTool
    );
    return new HandAssemblyAct(
      Onto(at, hit),
      null,
      () => {
        bool sneaking = player.Entity.Controls.ShiftKey;
        player.Entity.Controls.ShiftKey = true;
        try {
          return HandAssemblyServer.TakeOff(
            world,
            player,
            new AssemblyTakeOff {
              X = at.X,
              Y = at.Y,
              Z = at.Z,
              Dimension = at.dimension,
              HitX = hit?.X ?? 0.5,
              HitY = hit?.Y ?? 0.5,
              HitZ = hit?.Z ?? 0.5,
            }
          );
        } finally {
          player.Entity.Controls.ShiftKey = sneaking;
        }
      },
      () => {
        PackLedger.Give(ctx, slot.Itemstack);
        slot.Itemstack = null;
        ReturnToPack(ctx, player, before);
      }
    );
  }

  /// <summary>Caps or uncaps the <paramref name="face"/> end of the fixed piece at <paramref name="at"/>:
  /// an uncapped end gets the def's cap held in the main hand, with the tool in the off hand and the
  /// fasteners of one joint, through <see cref="HandAssemblyServer.FitCap"/> as a finished sneak hold
  /// sends it; a capped end is clicked with the tool in the main hand and no sneak, as the wrench
  /// does, and its cap is taken off.</summary>
  /// <remarks>The tool and cap are drawn from the case's pack and what came
  /// back to the player goes to it.</remarks>
  /// <param name="ctx">The running case, whose pack the tool, cap and fasteners come from.</param>
  /// <param name="world">The server world.</param>
  /// <param name="player">The player, in survival mode and standing in reach of the cell.</param>
  /// <param name="at">The absolute cell of the piece.</param>
  /// <param name="face">The crossing the click lands on.</param>
  /// <returns>Null when a cap was fitted or taken off; otherwise the server's refusal.</returns>
  /// <exception cref="StepFailure">The cell's block does not declare handAssembly, a fit is asked of a def with no cap, or the pack holds no tool or cap.</exception>
  public static AssemblyResult? Cap(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    BlockPos at,
    BlockFacing face
  ) {
    HandAssemblyAct act = HoldCap(ctx, world, player, at, face);
    try {
      return act.Serve();
    } finally {
      act.Finish();
    }
  }

  /// <summary>Holds what a cap click on the <paramref name="face"/> end of the piece at <paramref name="at"/>
  /// takes: for an uncapped end the def's cap in the main hand, the wrench in the off hand and the fasteners
  /// of one joint carried, drawn from the case's pack and served through
  /// <see cref="HandAssemblyServer.FitCap"/>; for a capped end the wrench in the main hand, served through
  /// <see cref="HandAssemblyServer.Cap"/> with its wear.</summary>
  /// <returns>The act, with no candidate; its selection is the cell hit at the face's centre, and only a fit
  /// holds sneak. Its finish gives the pack what the hands hold and what came back to the player.</returns>
  /// <exception cref="StepFailure">As <see cref="Cap"/> throws it.</exception>
  public static HandAssemblyAct HoldCap(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    BlockPos at,
    BlockFacing face
  ) {
    Block block = world.BlockAccessor.GetBlock(at);
    HandAssemblySpec spec =
      HandAssemblySpec.Of(block)
      ?? throw new StepFailure(
        $"{block.Code} does not declare handAssembly, so nothing caps it.",
        Suspect.Scenario
      );
    bool capped =
      BEBehaviorAssembled.At(world.BlockAccessor, at)?.CapAt(face) != null;
    if (!capped && spec.Cap == null)
      throw new StepFailure($"{block.Code} declares no cap.", Suspect.Scenario);
    ItemSlot slot = player.InventoryManager.ActiveHotbarSlot;
    ItemSlot offhand = player.Entity.LeftHandItemSlot;
    string label = $"hand assembly cap of {block.Code}";
    ItemStack? wrench = PackLedger.Tool(ctx, label, spec.Tool);
    if (capped)
      slot.Itemstack = wrench;
    else {
      slot.Itemstack = PackLedger.Tool(ctx, label, spec.Cap);
      LiveOffHand.Put(offhand, wrench);
      Supply(ctx, world, player, spec, spec.PerJoint);
    }
    Dictionary<string, int> before = ExCarried.Totals(player);
    return new HandAssemblyAct(
      Onto(at, ScenarioPlayer.Hit(face)),
      null,
      () => {
        bool sneaking = player.Entity.Controls.ShiftKey;
        player.Entity.Controls.ShiftKey = false;
        try {
          if (!capped)
            return HandAssemblyServer.FitCap(
              world,
              player,
              new AssemblyCap {
                X = at.X,
                Y = at.Y,
                Z = at.Z,
                Dimension = at.dimension,
                Face = face.Index,
                Slot = player.InventoryManager.ActiveHotbarSlotNumber,
                CapCode = slot.Itemstack.Collectible.Code.ToString(),
              }
            );
          AssemblyResult? refused = HandAssemblyServer.Cap(
            world,
            player,
            at,
            ScenarioPlayer.Hit(face)
          );
          if (player.WorldData.CurrentGameMode != EnumGameMode.Creative)
            slot.Itemstack.Collectible.DamageItem(world, player.Entity, slot);
          return refused;
        } finally {
          player.Entity.Controls.ShiftKey = sneaking;
        }
      },
      () => {
        PackLedger.Give(ctx, slot.Itemstack);
        PackLedger.Give(ctx, offhand.Itemstack);
        slot.Itemstack = null;
        offhand.Itemstack = null;
        ReturnToPack(ctx, player, before);
      },
      Sneak: !capped
    );
  }

  /// <summary><see cref="HoldFit"/> served at once: the item is fitted through the server's handler, and the
  /// pack gets what came back to the player.</summary>
  /// <returns>Null when the item was fitted; otherwise the server's refusal.</returns>
  /// <exception cref="StepFailure">As <see cref="HoldFit"/> throws it.</exception>
  public static AssemblyResult? Fit(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    BlockPos at,
    string? itemCode,
    Vec3d? hit = null
  ) {
    HandAssemblyAct act = HoldFit(ctx, world, player, at, itemCode, hit);
    try {
      return act.Serve();
    } finally {
      act.Finish();
    }
  }

  /// <summary>Holds <paramref name="itemCode"/>, or what the active slot holds, to be fitted at <paramref name="at"/>:
  /// that item in the main hand, the fit's tool (<see cref="HandFitPlan.Tool"/>, else the def's) in the off hand
  /// and one fit's fasteners carried, all drawn from the case's pack but a held stack, which stays, less what the
  /// fit took. It is served by <see cref="HandAssemblyServer.Fit"/> as a sneak click; the act's finish gives the
  /// pack what came back to the player.</summary>
  /// <param name="ctx">The running case, whose pack the item, tool and fasteners come from.</param>
  /// <param name="world">The server world.</param>
  /// <param name="player">The player, in survival mode and standing in reach of the cell.</param>
  /// <param name="at">The absolute cell of the placed block.</param>
  /// <param name="itemCode">The code of the item held in the main hand; null fits what the active slot holds.</param>
  /// <param name="hit">The hit inside the cell; the centre when null.</param>
  /// <returns>The act, with no candidate; its selection is the cell at the hit.</returns>
  /// <exception cref="StepFailure">The cell's block does not declare handAssembly, the active slot is empty with no <paramref name="itemCode"/>, or the pack holds no item, tool or fastener.</exception>
  public static HandAssemblyAct HoldFit(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    BlockPos at,
    string? itemCode,
    Vec3d? hit = null
  ) {
    BlockPos principal = HandFitAim.PrincipalOf(world.BlockAccessor, at);
    Block block = world.BlockAccessor.GetBlock(principal);
    HandAssemblySpec spec =
      HandAssemblySpec.Of(block)
      ?? throw new StepFailure(
        $"{block.Code} does not declare handAssembly, so nothing fits onto it.",
        Suspect.Scenario
      );
    ItemSlot slot = player.InventoryManager.ActiveHotbarSlot;
    ItemSlot offhand = player.Entity.LeftHandItemSlot;
    string label = $"hand assembly fit onto {block.Code}";
    if (itemCode != null)
      slot.Itemstack = PackLedger.Tool(ctx, label, itemCode);
    else if (slot.Itemstack == null)
      throw new StepFailure(
        "the active slot holds nothing to fit, and the step names no stack.",
        Suspect.Scenario
      );
    ItemStack held = slot.Itemstack;
    HandFitPlan? plan = HandFitAim
      .OfCell(world.BlockAccessor, at, hit, held, out _)
      ?.Plan;
    LiveOffHand.Put(
      offhand,
      PackLedger.Tool(ctx, label, plan?.Tool ?? spec.Tool)
    );
    Supply(ctx, world, player, spec, plan?.Fasteners ?? spec.PerFit);
    foreach (HandFitCompanion companion in plan?.Companions ?? [])
      SupplyCompanion(ctx, world, player, companion, held);
    Dictionary<string, int> before = ExCarried.Totals(player);
    return new HandAssemblyAct(
      Onto(at, hit),
      null,
      () => {
        bool sneaking = player.Entity.Controls.ShiftKey;
        player.Entity.Controls.ShiftKey = true;
        try {
          return HandAssemblyServer.Fit(
            world,
            player,
            new AssemblyFit {
              X = at.X,
              Y = at.Y,
              Z = at.Z,
              Dimension = at.dimension,
              Slot = player.InventoryManager.ActiveHotbarSlotNumber,
              ItemCode = held.Collectible.Code.ToString(),
              HitX = hit?.X ?? 0.5,
              HitY = hit?.Y ?? 0.5,
              HitZ = hit?.Z ?? 0.5,
            }
          );
        } finally {
          player.Entity.Controls.ShiftKey = sneaking;
        }
      },
      () => {
        if (itemCode != null) {
          PackLedger.Give(ctx, slot.Itemstack);
          slot.Itemstack = null;
        }
        PackLedger.Give(ctx, offhand.Itemstack);
        offhand.Itemstack = null;
        ReturnToPack(ctx, player, before);
      }
    );
  }

  private static BlockSelection Onto(BlockPos at, Vec3d? hit) =>
    new() {
      Position = at.Copy(),
      Face = BlockFacing.UP,
      HitPosition = hit?.Clone() ?? new Vec3d(0.5, 0.5, 0.5),
    };

  private static BlockPos Aimed(
    IWorldAccessor world,
    Block part,
    BlockPos at,
    BlockFacing face
  ) {
    BlockPos behind = at.AddCopy(face.Opposite);
    return world.BlockAccessor.GetBlock(behind).IsReplacableBy(part)
      ? at.Copy()
      : behind;
  }

  private static void Supply(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    HandAssemblySpec spec,
    int cost
  ) {
    if (cost > 0)
      SupplyItem(
        ctx,
        world,
        player,
        spec.FirstFastener,
        cost - ExCarried.Count(player, spec.Fastener)
      );
  }

  private static void SupplyCompanion(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    HandFitCompanion companion,
    ItemStack held
  ) {
    if (companion.Code.Contains('*'))
      throw new StepFailure(
        $"the fit's companion {companion.Code} is a wildcard; a setup can supply only a named item.",
        Suspect.Scenario
      );
    int need =
      companion.Count
      + (companion.Code == held.Collectible.Code.ToString() ? 1 : 0);
    SupplyItem(
      ctx,
      world,
      player,
      companion.Code,
      need - ExCarried.Count(player, companion.Code)
    );
  }

  private static void SupplyItem(
    ScenarioContext ctx,
    IWorldAccessor world,
    IPlayer player,
    string code,
    int missing
  ) {
    if (missing <= 0)
      return;
    Item item =
      world.GetItem(new AssetLocation(code))
      ?? throw new StepFailure(
        $"{code} is not a loaded item.",
        Suspect.Scenario
      );
    if (ctx.Pack is { DrawsBlocks: true })
      PackLedger.Draw(ctx, code, missing);
    else if (ctx.Granted.Add(code))
      ctx.Line($"granted {missing} {code} for hand assembly");
    if (!player.InventoryManager.Give(new ItemStack(item, missing), true))
      throw new StepFailure(
        $"the player has no room for {missing} {code}.",
        Suspect.Scenario
      );
  }

  private static void ReturnToPack(
    ScenarioContext ctx,
    IPlayer player,
    Dictionary<string, int> before
  ) {
    foreach ((string code, int now) in ExCarried.Totals(player)) {
      int rise = now - before.GetValueOrDefault(code);
      if (rise > 0 && ExCarried.Take(player, code, rise) is { } taken)
        ctx.Pack?.Give(code, taken.StackSize);
    }
  }
}
