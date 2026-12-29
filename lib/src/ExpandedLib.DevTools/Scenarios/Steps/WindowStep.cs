using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Scenarios;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.Server;

namespace ExpandedLib.DevTools;

/// <summary><c>window</c>: works a block entity's dialog through the entity's own client packet handler, as
/// the dialog sends it: open, a slot click for each put or take with the stack on the cursor, a button,
/// then close.</summary>
/// <remarks>A joined player's hand does these on the client's own window; a button only where its
/// <c>press</c> names the controls in <c>clicks</c>, and the step fails unless the server then receives
/// exactly the press's id and data. The player is parked when the step ends and the active slot keeps what
/// a take left in it.</remarks>
internal sealed class WindowStep : ScenarioStep {
  private const int OpenPacketId = 1000;
  internal const int ClosePacketId = 1001;

  public override string Kind => "window";

  public override string What(SetupStep step) =>
    step.Body["at"]?.ToString(Formatting.None) ?? "";

  /// <summary>The slot indices a put or take names: one index, or each index of the inclusive range
  /// <c>[first, last]</c> in order.</summary>
  /// <exception cref="StepFailure">The range runs backward.</exception>
  public static int[] Slots(JToken token) {
    if (token is not JArray range)
      return [(int)token];
    int first = (int)range[0]!;
    int last = (int)range[1]!;
    if (last < first)
      throw new StepFailure(
        $"the slot range [{first}, {last}] runs backward.",
        Suspect.Scenario
      );
    return [.. Enumerable.Range(first, last - first + 1)];
  }

  /// <summary>The payload a press sends: each value a byte.</summary>
  /// <exception cref="StepFailure">A value is outside 0 to 255.</exception>
  public static byte[] Data(JArray values) {
    var bytes = new List<byte>();
    foreach (JToken value in values) {
      int b = (int)value;
      if (b < 0 || b > 255)
        throw new StepFailure(
          $"{b} is not a byte value, 0 to 255.",
          Suspect.Scenario
        );
      bytes.Add((byte)b);
    }
    return [.. bytes];
  }

  /// <summary>The packet id a button sends, which lies above the close packet.</summary>
  /// <exception cref="StepFailure">The id is the open, close or a slot packet.</exception>
  public static int ButtonId(int id) {
    if (id <= ClosePacketId)
      throw new StepFailure(
        $"press {id}: a button's packet id is above {ClosePacketId}.",
        Suspect.Scenario
      );
    return id;
  }

  /// <summary>The controls a press names, in the order worked: an element's key, or an object of
  /// <c>in</c>, the key, with <c>row</c> (an index, or the code of a stack the row shows), <c>zone</c> and
  /// <c>text</c>, each optional.</summary>
  /// <exception cref="StepFailure">The list is empty, or an entry is neither form, has no <c>in</c> or holds
  /// another field.</exception>
  public static IReadOnlyList<HandClick> Clicks(JToken token) {
    if (token is not JArray { Count: > 0 } list)
      throw new StepFailure(
        "\"clicks\" takes a list of at least one control.",
        Suspect.Scenario
      );
    return [.. list.Select(ClickOf)];
  }

  private static HandClick ClickOf(JToken token) {
    if (token.Type == JTokenType.String)
      return new HandClick((string)token!);
    if (
      token is not JObject o
      || o["in"]?.Type != JTokenType.String
      || o.Properties()
        .Any(p => p.Name is not ("in" or "row" or "zone" or "text"))
    )
      throw new StepFailure(
        $"{token.ToString(Formatting.None)} names no control: an element key, or \"in\" with \"row\", \"zone\" or \"text\".",
        Suspect.Scenario
      );
    JToken? row = o["row"];
    return new HandClick((string)o["in"]!) {
      Row = row?.Type == JTokenType.Integer ? (int)row : null,
      Code = row?.Type == JTokenType.String ? (string?)row : null,
      Zone = (string?)o["zone"],
      Text = (string?)o["text"],
    };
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
        "\"window\" needs the scenario player.",
        Suspect.Scenario
      );
    BlockPos local = ctx.Position(step, o["at"], "at");
    BlockEntity be = SetStep.EntityAt(ctx, local);
    BlockPos at = ctx.Setup.Absolute(local);
    player.Survive();
    HandPlay? play = player.Hand is { } clientHand
      ? new HandPlay(clientHand, player, ctx)
      : null;
    if (play == null)
      player.Face(at, BlockFacing.SOUTH);
    ServerPlayer who = player.Player;
    ItemSlot hand = who.InventoryManager.ActiveHotbarSlot;
    ctx.Touched.Add(local.Copy());
    var done = new List<string>();

    HandAim Aim() =>
      player.AimAt(
        InteractStep.SelectionFor(ctx.World.BlockAccessor, at, null, null),
        []
      );

    IEnumerable<bool> Do(
      System.Func<HandPlay, IEnumerable<bool>>? byHand,
      Action server
    ) =>
      Act(play, byHand, server, reason => ctx.NotByHand(step, label, reason));

    try {
      if (o["open"] is { } open && (bool)open) {
        if (play != null)
          player.Hold(hand.Itemstack, null);
        foreach (
          bool wait in Do(
            p => p.Open(Aim()),
            () => be.OnReceivedClientPacket(who, OpenPacketId, null)
          )
        )
          yield return wait;
        done.Add("open");
      }
      if (o["put"] is JObject put) {
        ItemStack stack = StepValues.Held(ctx, put);
        int wanted = stack.StackSize;
        PackLedger.Draw(ctx, stack.Collectible.Code.ToString(), wanted);
        int[] slots = Slots(
          put["slot"] ?? throw new StepFailure("\"put\" takes \"slot\".")
        );
        player.Hold(stack, null);
        foreach (
          bool wait in Do(
            p => p.Put(Aim(), slots),
            () => Put(who, be, slots, wanted)
          )
        )
          yield return wait;
        done.Add($"{wanted} x {stack.Collectible.Code}");
      }
      if (o["take"] is JObject take) {
        int slot = TakeSlot(take);
        if (!hand.Empty)
          throw new StepFailure("the hand must be empty to take.");
        if (play != null)
          player.Hold(null, null);
        string? taken = null;
        foreach (
          bool wait in Do(
            p => p.Take(Aim(), slot),
            () => taken = Take(who, be, slot)
          )
        )
          yield return wait;
        done.Add(
          taken
            ?? $"took {hand.Itemstack!.StackSize} x {hand.Itemstack.Collectible.Code}"
        );
      }
      PackLedger.Give(ctx, hand.Itemstack);
      if (o["press"] is JObject press) {
        int id = ButtonId((int)press["id"]!);
        byte[]? data = press["data"] is JArray values ? Data(values) : null;
        IReadOnlyList<HandClick>? clicks = press["clicks"] is { } named
          ? Clicks(named)
          : null;
        foreach (
          bool wait in Do(
            clicks == null ? null : p => p.Press(at, id, data, clicks),
            () => be.OnReceivedClientPacket(who, id, data)
          )
        )
          yield return wait;
        done.Add($"press {id}");
      }
      if (o["close"] is { } close && (bool)close) {
        foreach (
          bool wait in Do(
            p => p.Shut(at),
            () => be.OnReceivedClientPacket(who, ClosePacketId, null)
          )
        )
          yield return wait;
        done.Add("close");
      }
      report.Value = string.Join("; ", done);
    } finally {
      Finish(player);
    }
  }

  /// <summary>Does one act of a window: by the client's hand, or by <paramref name="server"/> where there is
  /// no hand, the hand refuses, or nothing names how the hand would do it.</summary>
  /// <param name="play">The client's hand; null when the server's own player acts.</param>
  /// <param name="byHand">The act by the hand; null for a press that names no control.</param>
  /// <param name="server">The act through the block entity's packet handler.</param>
  /// <param name="notByHand">Told why the server acts although there is a hand.</param>
  internal static IEnumerable<bool> Act(
    HandPlay? play,
    System.Func<HandPlay, IEnumerable<bool>>? byHand,
    Action server,
    Action<string> notByHand
  ) {
    if (play != null) {
      if (byHand == null)
        notByHand("the setup names no control for the press");
      else {
        foreach (bool wait in byHand(play))
          yield return wait;
        if (play.Unable == null)
          yield break;
        notByHand(play.Unable);
      }
    }
    server();
  }

  /// <summary>Ends the step's hold on <paramref name="player"/>, leaving the active slot's stack.</summary>
  public static void Finish(IHandRelease player) => player.Release(keep: true);

  private static void Put(
    ServerPlayer who,
    BlockEntity be,
    int[] slots,
    int wanted
  ) {
    ItemSlot hand = who.InventoryManager.ActiveHotbarSlot;
    AssetLocation code = hand.Itemstack!.Collectible.Code;
    int moved = 0;
    foreach (int slot in slots) {
      if (hand.Empty)
        break;
      moved += PutOnce(who, be, slot);
    }
    if (moved < wanted)
      throw new StepFailure($"the window took {moved} of {wanted} {code}.");
  }

  internal static int PutOnce(ServerPlayer who, BlockEntity be, int slot) {
    ItemSlot hand = who.InventoryManager.ActiveHotbarSlot;
    ItemSlot cursor = who.InventoryManager.MouseItemSlot;
    ItemStack held = hand.Itemstack!;
    int count = held.StackSize;
    cursor.Itemstack = held;
    hand.Itemstack = null;
    Click(who, be, slot);
    ItemStack? left = cursor.Itemstack;
    hand.Itemstack = left;
    cursor.Itemstack = null;
    return left != null && left.Collectible == held.Collectible
      ? count - left.StackSize
      : count;
  }

  /// <summary>The one slot index a take names.</summary>
  /// <exception cref="StepFailure">The slot is missing or not an integer.</exception>
  public static int TakeSlot(JObject take) =>
    take["slot"] is { Type: JTokenType.Integer } slot
      ? (int)slot
      : throw new StepFailure(
        "\"take\" takes one \"slot\" index.",
        Suspect.Scenario
      );

  internal static string Take(ServerPlayer who, BlockEntity be, int slot) {
    ItemSlot hand = who.InventoryManager.ActiveHotbarSlot;
    ItemSlot cursor = who.InventoryManager.MouseItemSlot;
    if (!hand.Empty)
      throw new StepFailure("the hand must be empty to take.");
    Click(who, be, slot);
    ItemStack? taken = cursor.Itemstack;
    cursor.Itemstack = null;
    hand.Itemstack = taken;
    if (taken == null)
      throw new StepFailure($"slot {slot} gave nothing to take.");
    return $"took {taken.StackSize} x {taken.Collectible.Code}";
  }

  internal static void Click(ServerPlayer who, BlockEntity be, int slot) {
    if (be is not IBlockEntityContainer { Inventory: InventoryBase inventory })
      throw new StepFailure(
        $"{be.GetType().Name} has no inventory to click.",
        Suspect.Scenario
      );
    var op = new ItemStackMoveOperation(
      who.Entity.World,
      EnumMouseButton.Left,
      0,
      EnumMergePriority.DirectMerge
    );
    var packet = (Packet_Client)
      inventory.InvNetworkUtil.GetActivateSlotPacket(slot, op);
    be.OnReceivedClientPacket(
      who,
      packet.Id,
      Packet_ClientSerializer.SerializeToBytes(packet)
    );
  }
}
