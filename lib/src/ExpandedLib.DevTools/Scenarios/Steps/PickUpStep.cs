using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Scenarios;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary><c>pickup</c>: moves the item entity within one cell of <c>at</c> (lowest id, of <c>code</c> when given)
/// into the empty active slot, attributes kept, drawn from the pack only if a spawn gave it. A stack too hot to hold
/// needs a <c>heatResistant</c> <c>offHand</c>, drawn for the step and given back; a joined player keeps it while the
/// stack is too hot, until a later step fills that hand or nothing too hot is held. A drop the joined player
/// collected before the step answers it when a slot gained its count, and is moved to the active slot.</summary>
internal sealed class PickUpStep : ScenarioStep {
  // The game's collection: how far round, and how far over the feet, it gathers item entities.
  private const float Reach = 1.5f;
  private const double Middle = 0.9;

  private const string OtherSlot =
    "the game put the stack in another slot than the active one";

  /// <summary>An item entity as first seen.</summary>
  /// <param name="Item">The entity.</param>
  /// <param name="Stack">A clone of its stack then.</param>
  /// <param name="At">Its world position then.</param>
  /// <param name="Before">The stack size of each of the joined player's slots then, in
  /// <see cref="Slots"/>' order.</param>
  internal sealed record Drop(
    EntityItem Item,
    ItemStack Stack,
    Vec3d At,
    int[] Before
  );

  /// <summary>The hotbar slots of <paramref name="player"/>, then its backpack slots.</summary>
  internal static ItemSlot[] Slots(IPlayer player) {
    IPlayerInventoryManager manager = player.InventoryManager;
    return
    [
      .. manager.GetHotbarInventory(),
      .. manager.GetOwnInventory(GlobalConstants.backpackInvClassName)
        ?? Enumerable.Empty<ItemSlot>(),
    ];
  }

  private sealed class Collected {
    public ItemStack? Taken;
    public string? Unable;
  }

  public override string Kind => "pickup";

  public override string What(SetupStep step) =>
    step.Body["at"]?.ToString(Formatting.None) ?? "";

  /// <summary>The live item entities within one cell of <paramref name="cell"/>, lowest entity id first.</summary>
  /// <param name="ctx">The running case.</param>
  /// <param name="cell">The world cell the step names.</param>
  internal static List<EntityItem> Around(ScenarioContext ctx, BlockPos cell) =>
    [
      .. ctx
        .World.GetEntitiesInsideCuboid(
          new BlockPos(cell.X - 1, cell.Y - 1, cell.Z - 1),
          new BlockPos(cell.X + 2, cell.Y + 2, cell.Z + 2),
          e => e is EntityItem { Alive: true }
        )
        .Cast<EntityItem>()
        .OrderBy(e => e.EntityId),
    ];

  /// <summary>Puts a clone of <paramref name="item"/>'s stack in <paramref name="active"/>.</summary>
  /// <param name="ctx">The running case.</param>
  /// <param name="active">The player's active hotbar slot, which is empty.</param>
  /// <param name="item">The entity picked.</param>
  /// <param name="offHand">The stack held in the off hand, null when it is empty.</param>
  /// <returns>The stack now in <paramref name="active"/>.</returns>
  /// <exception cref="StepFailure">The stack is too hot to hold; nothing has changed.</exception>
  internal static ItemStack Take(
    ScenarioContext ctx,
    ItemSlot active,
    EntityItem item,
    ItemStack? offHand
  ) {
    if (SetupPickUp.HeatRefusal(ctx.World, item.Itemstack, offHand) is { } hot)
      throw new StepFailure(hot, Suspect.Scenario);
    ItemStack taken = SetupPickUp.Taken(item.Itemstack);
    Drawn(ctx, item, taken);
    active.Itemstack = taken;
    active.MarkDirty();
    return taken;
  }

  private static void Drawn(
    ScenarioContext ctx,
    EntityItem item,
    ItemStack taken
  ) {
    ctx.Drops.RemoveAll(d => d.Item == item);
    if (ctx.SpawnsSeen.Contains(item.EntityId))
      PackLedger.Draw(ctx, taken.Collectible.Code.ToString(), taken.StackSize);
    ctx.SpawnsSeen.Add(item.EntityId);
  }

  /// <summary>The drop a <c>pickup</c> asks for that the joined player has collected already.</summary>
  /// <param name="ctx">The running case.</param>
  /// <param name="cell">The world cell the step names.</param>
  /// <param name="code">The step's <c>code</c>, or null for any.</param>
  /// <param name="slots">The joined player's slots, as <see cref="Slots"/> orders them.</param>
  /// <returns>The drop and the slot that gained its count, or null when a matching item entity still lies
  /// there, or no gone drop there is matched by a slot.</returns>
  internal static (Drop Drop, ItemSlot Slot)? Gone(
    ScenarioContext ctx,
    BlockPos cell,
    string? code,
    IReadOnlyList<ItemSlot> slots
  ) {
    bool Asked(IEnumerable<(ItemStack, Vec3d)> lying) =>
      SetupPickUp.Pick([.. lying], cell, code, "", out _) != null;
    if (Asked(Around(ctx, cell).Select(e => (e.Itemstack, e.Pos.XYZ))))
      return null;
    foreach (Drop drop in ctx.Drops) {
      if (drop.Item.Alive || !Asked([(drop.Stack, drop.At)]))
        continue;
      AssetLocation wanted = drop.Stack.Collectible.Code;
      for (int i = 0; i < slots.Count; i++)
        if (
          slots[i].Itemstack?.Collectible.Code.Equals(wanted) == true
          && slots[i].StackSize - drop.Before[i] == drop.Stack.StackSize
        )
          return (drop, slots[i]);
    }
    return null;
  }

  /// <summary>Answers a <c>pickup</c> with a collected drop: its count goes to <paramref name="active"/> and is
  /// drawn from the pack it was given to.</summary>
  /// <param name="ctx">The running case.</param>
  /// <param name="gone">What <see cref="Gone"/> found.</param>
  /// <param name="slots">The slots <see cref="Gone"/> read.</param>
  /// <param name="active">The active hotbar slot, empty unless it is the one that gained the drop.</param>
  /// <param name="offHand">The stack held in the off hand, null when it is empty.</param>
  /// <returns>Whether the stack stood in another slot.</returns>
  /// <exception cref="StepFailure">The stack is too hot to hold, or the active slot holds another; nothing has
  /// changed.</exception>
  internal static bool Accept(
    ScenarioContext ctx,
    (Drop Drop, ItemSlot Slot) gone,
    IReadOnlyList<ItemSlot> slots,
    ItemSlot active,
    ItemStack? offHand
  ) {
    var (drop, from) = gone;
    if (from != active && SetupPickUp.HandRefusal(active.Itemstack) is { } full)
      throw new StepFailure(full, Suspect.Scenario);
    if (SetupPickUp.HeatRefusal(ctx.World, from.Itemstack!, offHand) is { } hot)
      throw new StepFailure(hot, Suspect.Scenario);
    int before = 0;
    for (int i = 0; i < slots.Count; i++)
      if (slots[i] == from)
        before = drop.Before[i];
    bool moved = Bring(from, before, active);
    ctx.Drops.Remove(drop);
    PackLedger.Draw(
      ctx,
      drop.Stack.Collectible.Code.ToString(),
      drop.Stack.StackSize
    );
    return moved;
  }

  /// <summary>The slot a collected stack of <paramref name="code"/> went to: the first of
  /// <paramref name="slots"/> that holds it in a greater number than <paramref name="before"/>.</summary>
  /// <param name="slots">The player's slots.</param>
  /// <param name="before">The size of each slot's stack before the collection.</param>
  /// <param name="code">The collected stack's code.</param>
  /// <returns>Null when no slot gained it.</returns>
  internal static ItemSlot? Gained(
    IReadOnlyList<ItemSlot> slots,
    IReadOnlyList<int> before,
    AssetLocation code
  ) =>
    slots
      .Where(
        (slot, i) =>
          slot.Itemstack?.Collectible.Code.Equals(code) == true
          && slot.StackSize > before[i]
      )
      .FirstOrDefault();

  /// <summary>Moves what <paramref name="from"/> gained over <paramref name="before"/> to the empty
  /// <paramref name="active"/>.</summary>
  /// <param name="from">The slot the game collected into.</param>
  /// <param name="before">The size of its stack before the collection.</param>
  /// <param name="active">The player's active hotbar slot.</param>
  /// <returns>Whether the stack stood elsewhere.</returns>
  internal static bool Bring(ItemSlot from, int before, ItemSlot active) {
    if (from == active)
      return false;
    active.Itemstack = from.TakeOut(from.StackSize - before);
    from.MarkDirty();
    active.MarkDirty();
    return true;
  }

  /// <summary>Whether a joined player keeps <paramref name="offHand"/> after picking up
  /// <paramref name="taken"/>.</summary>
  /// <param name="world">The world whose calendar the taken stack's temperature is read against.</param>
  /// <param name="taken">The stack picked up, or null when none was.</param>
  /// <param name="offHand">The stack the step put in the off hand, or null.</param>
  internal static bool Keeps(
    IWorldAccessor world,
    ItemStack? taken,
    ItemStack? offHand
  ) =>
    taken != null
    && offHand != null
    && SetupPickUp.HeatRefusal(world, taken, null) != null;

  // Stands the player on the item and waits for the game to collect it.
  private static IEnumerable<bool> Collect(
    ScenarioContext ctx,
    ScenarioPlayer player,
    EntityItem item,
    Collected outcome
  ) {
    Vec3d feet = item.Pos.XYZ;
    Entity[] others = ctx.World.GetEntitiesAround(
      feet.AddCopy(0, Middle, 0),
      Reach,
      Reach,
      e => e is EntityItem { Alive: true } && e != item
    );
    if (others.Length > 0) {
      outcome.Unable =
        "another item lies within reach, so the player would collect both";
      yield break;
    }
    IPlayerInventoryManager manager = player.Player.InventoryManager;
    ItemSlot[] slots = Slots(player.Player);
    int[] before = [.. slots.Select(s => s.StackSize)];
    AssetLocation code = item.Itemstack.Collectible.Code;
    player.SendHands();
    player.StandAt(feet);
    double asked = ctx.Now;
    while (item.Alive && ctx.Now - asked < HandPlay.FollowSeconds)
      yield return true;
    ctx.HandSeconds += ctx.Now - asked;
    if (item.Alive || Gained(slots, before, code) is not { } gained) {
      outcome.Unable = "the game did not put it in the player's slots";
      yield break;
    }
    ItemSlot active = manager.ActiveHotbarSlot;
    if (Bring(gained, before[Array.IndexOf(slots, gained)], active))
      outcome.Unable = OtherSlot;
    outcome.Taken = active.Itemstack;
    player.SendHands();
  }

  public override IEnumerable<bool> Run(
    ScenarioContext ctx,
    SetupStep step,
    string label,
    StepReport report
  ) {
    var o = (JObject)step.Body;
    ScenarioPlayer player =
      ctx.Player
      ?? throw new StepFailure(
        "\"pickup\" needs the scenario player.",
        Suspect.Scenario
      );
    PackLedger.GiveSpawns(ctx);
    ItemSlot active = player.Player.InventoryManager.ActiveHotbarSlot;
    BlockPos local = ctx.Position(step, o["at"], "at");
    BlockPos cell = ctx.Setup.Absolute(local);
    IReadOnlyList<ItemSlot>? carried = ctx.Carried();
    var gone =
      carried == null ? null : Gone(ctx, cell, (string?)o["code"], carried);
    if (gone == null && SetupPickUp.HandRefusal(active.Itemstack) is { } full)
      throw new StepFailure(full, Suspect.Scenario);
    ItemStack? offHand = o["offHand"] is JObject off
      ? StepValues.Held(ctx, off)
      : null;
    PackLedger.DrawOffHand(ctx, offHand);
    player.HoldOffhand(offHand);
    ItemStack? taken = null;
    try {
      if (gone is { } early) {
        if (
          Accept(ctx, early, carried!, active, offHand)
          && player.Hand != null
        )
          ctx.NotByHand(step, label, OtherSlot);
        taken = active.Itemstack;
        report.Value =
          $"{taken!.Collectible.Code} x{taken.StackSize} collected before the step at plot {FailureDetail.Cell(local)}";
        yield break;
      }
      List<EntityItem> near = Around(ctx, cell);
      int? chosen = SetupPickUp.Pick(
        [.. near.Select(e => (e.Itemstack, e.Pos.XYZ))],
        cell,
        (string?)o["code"],
        $"plot {FailureDetail.Cell(local)}",
        out string? problem
      );
      if (chosen is not { } index)
        throw new StepFailure(problem!, Suspect.Mod);
      EntityItem item = near[index];
      var collected = new Collected();
      if (player.Hand != null) {
        if (
          SetupPickUp.HeatRefusal(ctx.World, item.Itemstack, offHand) is { } hot
        )
          throw new StepFailure(hot, Suspect.Scenario);
        foreach (bool wait in Collect(ctx, player, item, collected))
          yield return wait;
        if (collected.Unable is { } unable)
          ctx.NotByHand(step, label, unable);
      }
      if (collected.Taken is { } got) {
        Drawn(ctx, item, got);
        taken = got;
      } else {
        taken = Take(ctx, active, item, offHand);
        item.Die(EnumDespawnReason.Removed);
      }
      report.Value =
        $"{taken.Collectible.Code} x{taken.StackSize} picked up at plot {FailureDetail.Cell(local)}";
    } finally {
      if (player.JoinedHand != null && Keeps(ctx.World, taken, offHand))
        player.KeepOffhand(() => PackLedger.Give(ctx, offHand));
      else {
        PackLedger.Give(ctx, player.LentOffhand);
        player.HoldOffhand(null);
      }
      player.SendHands();
    }
  }
}
