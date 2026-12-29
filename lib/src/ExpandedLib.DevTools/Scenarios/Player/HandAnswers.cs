using System.Collections.Generic;
using System.Reflection;
using ExpandedLib.Assembling;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>What the server's block and held item answer a joined player's click, read by postfixes on the
/// most derived start of the clicked types, and the button packets the block entity there receives, read by a
/// prefix on its handler; each patched when first listened to.</summary>
internal static class HandAnswers {
  private const string PatchId = "exlibdev.hand";
  private static readonly Harmony Patcher = new(PatchId);
  private static readonly HashSet<MethodBase> Patched = [];
  private static string? _uid;
  private static BlockEntity? _entity;

  /// <summary>What <c>OnBlockInteractStart</c> answered, or null when it was not called. An override that
  /// calls its base leaves its own answer.</summary>
  public static bool? Block { get; private set; }

  /// <summary>Whether <c>OnHeldUseStart</c> took the use, or null when it was not called.</summary>
  public static bool? Item { get; private set; }

  private static readonly List<AssemblyResult?> Acts = [];

  /// <summary>What the server's hand assembly answered the player's packets and wrench, in order: null for
  /// an act it did.</summary>
  public static IReadOnlyList<AssemblyResult?> Assembly => [.. Acts];

  private static readonly List<(int Id, byte[] Data)> Presses = [];

  // Handlers of the packet now running; an override that calls its patched base runs two.
  private static int _receiving;

  /// <summary>The player's packets above the close packet at the block entity listened to, in order.</summary>
  public static IReadOnlyList<(int Id, byte[] Data)> Pressed => [.. Presses];

  /// <summary>Forgets every answer and hears the next ones given to the player
  /// <paramref name="uid"/>.</summary>
  /// <param name="block">The block to be clicked.</param>
  /// <param name="held">What the player holds, or null.</param>
  /// <param name="entity">The block entity of the clicked cell, or null.</param>
  public static void Listen(
    string uid,
    Block block,
    CollectibleObject? held,
    BlockEntity? entity = null
  ) {
    _uid = uid;
    _entity = entity;
    Block = Item = null;
    Acts.Clear();
    Presses.Clear();
    Patch(
      entity
        ?.GetType()
        .GetMethod(
          nameof(BlockEntity.OnReceivedClientPacket),
          [typeof(IPlayer), typeof(int), typeof(byte[])]
        ),
      nameof(Received),
      prefix: true,
      finalizer: nameof(Handled)
    );
    foreach (string server in Served)
      Patch(
        AccessTools.Method(typeof(HandAssemblyServer), server),
        nameof(Assembled)
      );
    Patch(
      block
        .GetType()
        .GetMethod(
          nameof(Vintagestory.API.Common.Block.OnBlockInteractStart),
          [typeof(IWorldAccessor), typeof(IPlayer), typeof(BlockSelection)]
        ),
      nameof(BlockStarted)
    );
    if (held != null)
      Patch(
        held.GetType()
          .GetMethod(
            nameof(CollectibleObject.OnHeldUseStart),
            [
              typeof(ItemSlot),
              typeof(EntityAgent),
              typeof(BlockSelection),
              typeof(EntitySelection),
              typeof(EnumHandInteract),
              typeof(bool),
              typeof(EnumHandHandling).MakeByRefType(),
            ]
          ),
        nameof(HeldStarted)
      );
  }

  /// <summary>Takes every patch off and hears nobody.</summary>
  public static void Stop() {
    _uid = null;
    _entity = null;
    Block = Item = null;
    Acts.Clear();
    Presses.Clear();
    if (Patched.Count > 0)
      Patcher.UnpatchAll(PatchId);
    Patched.Clear();
  }

  private static readonly string[] Served =
  [
    nameof(HandAssemblyServer.Fix),
    nameof(HandAssemblyServer.TakeOff),
    nameof(HandAssemblyServer.Fit),
    nameof(HandAssemblyServer.FitCap),
    nameof(HandAssemblyServer.Cap),
  ];

  private static void Assembled(IPlayer __1, AssemblyResult? __result) {
    if (__1?.PlayerUID == _uid)
      Acts.Add(__result);
  }

  private static void Received(
    BlockEntity __instance,
    IPlayer __0,
    int __1,
    byte[]? __2
  ) {
    if (
      _receiving++ == 0
      && __instance == _entity
      && __0?.PlayerUID == _uid
      && __1 > WindowStep.ClosePacketId
    )
      Presses.Add((__1, __2 ?? []));
  }

  private static void Handled() => _receiving--;

  private static void Patch(
    MethodInfo? found,
    string name,
    bool prefix = false,
    string? finalizer = null
  ) {
    MethodBase? method =
      found?.DeclaringType == null
        ? null
        : AccessTools.GetDeclaredMember(found);
    if (method == null || !Patched.Add(method))
      return;
    var patch = new HarmonyMethod(typeof(HandAnswers), name);
    Patcher.Patch(
      method,
      prefix: prefix ? patch : null,
      postfix: prefix ? null : patch,
      finalizer: finalizer == null
        ? null
        : new HarmonyMethod(typeof(HandAnswers), finalizer)
    );
  }

  private static void BlockStarted(
    IWorldAccessor __0,
    IPlayer __1,
    bool __result
  ) {
    if (__0.Side == EnumAppSide.Server && __1?.PlayerUID == _uid)
      Block = __result;
  }

  private static void HeldStarted(EntityAgent __1, EnumHandHandling __6) {
    if (
      __1 is EntityPlayer player
      && player.World.Side == EnumAppSide.Server
      && player.PlayerUID == _uid
    )
      Item = __6 != EnumHandHandling.NotHandled;
  }
}
