using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>Indexes a reaching structure in <see cref="FreeCellReach"/> when its principal's block entity
/// initialises, and a block of a mod's domain that gives selection boxes past its cell when it is placed,
/// exchanged or removed, each when <see cref="CellSplitBlocks"/> says. A block entity class that overrides <c>Initialize</c> without calling the base
/// escapes it.</summary>
[HarmonyPatch]
internal static class FreeCellReachPatch {
  [HarmonyPatch(typeof(BlockEntity), nameof(BlockEntity.Initialize))]
  [HarmonyPostfix]
  public static void TrackPrincipal(BlockEntity __instance, ICoreAPI api) {
    if (__instance.Pos is { } pos && api?.World?.BlockAccessor is { } accessor)
      CellSplitBlocks.Index(api, pos, accessor.GetBlock(pos), __instance);
  }

  [HarmonyPatch(typeof(Block), nameof(Block.OnBlockPlaced))]
  [HarmonyPostfix]
  public static void TrackPlaced(
    Block __instance,
    IWorldAccessor world,
    BlockPos blockPos
  ) {
    if (CellSplitBlocks.Gives(__instance))
      CellSplitBlocks.Track(world.Api, blockPos);
  }

  [HarmonyPatch(typeof(Block), nameof(Block.OnBlockRemoved))]
  [HarmonyPostfix]
  public static void ForgetRemoved(Block __instance, BlockPos pos) {
    if (CellSplitBlocks.Gives(__instance))
      FreeCellReach.Forget(pos);
  }

  [HarmonyPatch]
  internal static class Exchanged {
    private const string LibName = "VintagestoryLib";

    // Each accessor of the game's library keeps its world here, not public.
    private const string WorldField = "worldAccessor";

    /// <summary>The <c>ExchangeBlock(int, BlockPos)</c> each block accessor of the game's library declares
    /// itself.</summary>
    internal static IEnumerable<MethodBase> Accessors() =>
      AppDomain
        .CurrentDomain.GetAssemblies()
        .Where(a => a.GetName().Name == LibName)
        .SelectMany(a => AccessTools.GetTypesFromAssembly(a))
        .Where(t => typeof(IBlockAccessor).IsAssignableFrom(t))
        .Select(t =>
          t.GetMethod(
            nameof(IBlockAccessor.ExchangeBlock),
            BindingFlags.Public
              | BindingFlags.Instance
              | BindingFlags.DeclaredOnly,
            null,
            [typeof(int), typeof(BlockPos)],
            null
          )
        )
        .OfType<MethodBase>()
        .Where(m => !m.IsAbstract);

    private static bool Prepare() => Accessors().Any();

    private static IEnumerable<MethodBase> TargetMethods() => Accessors();

    // Asked of the loaded world, not of the accessor: a world generation accessor exchanges on its own thread, in
    // a column that is indexed when it loads.
    internal static void Postfix(IBlockAccessor __instance, object[] __args) {
      if (
        AccessTools
          .Field(__instance.GetType(), WorldField)
          ?.GetValue(__instance)
        is IWorldAccessor world
      )
        CellSplitBlocks.Track(world.Api, (BlockPos)__args[1]);
    }
  }

  /// <summary>The overrides of <see cref="Names"/> in the loaded assemblies. They are other mods' code, so each
  /// is patched alone (<see cref="Apply"/>) and not with the assembly's <c>[HarmonyPatch]</c> classes.</summary>
  internal static class Overrides {
    private static readonly string[] Names =
    [
      nameof(Block.OnBlockPlaced),
      nameof(Block.OnBlockRemoved),
    ];

    private static readonly object Gate = new();

    /// <summary>The override of <see cref="Block"/>'s <c>OnBlockPlaced</c> and <c>OnBlockRemoved</c> each block
    /// class of the loaded assemblies declares itself. An overload is none, and a generic class is left
    /// out.</summary>
    internal static IEnumerable<MethodBase> Declared() =>
      AppDomain
        .CurrentDomain.GetAssemblies()
        .Where(a => !a.IsDynamic)
        .SelectMany(a => AccessTools.GetTypesFromAssembly(a))
        .Where(t =>
          t != typeof(Block)
          && !t.IsGenericTypeDefinition
          && typeof(Block).IsAssignableFrom(t)
        )
        .SelectMany(t =>
          t.GetMethods(
            BindingFlags.Public
              | BindingFlags.Instance
              | BindingFlags.DeclaredOnly
          )
        )
        // The parameters are not read: an overload may take a type of an absent assembly.
        .Where(m =>
          !m.IsAbstract
          && Names.Contains(m.Name)
          && m.GetBaseDefinition().DeclaringType == typeof(Block)
        );

    /// <summary>Patches each of <see cref="Declared"/> under <paramref name="harmony"/>'s id, one that is patched
    /// already excepted. One that cannot be patched is left as it is, with a warning, and the rest go
    /// on.</summary>
    /// <param name="harmony">The id whose <c>UnpatchAll</c> takes the patches off.</param>
    /// <param name="logger">Receives one warning for each method that cannot be patched.</param>
    /// <param name="loader">Names the mod a method belongs to; a method of no loaded mod's own assembly is named
    /// by its assembly.</param>
    internal static void Apply(
      Harmony harmony,
      ILogger logger,
      IModLoader loader
    ) {
      MethodInfo own = AccessTools.Method(typeof(Overrides), nameof(Postfix));
      lock (Gate)
        foreach (MethodBase target in Declared())
          try {
            if (
              Harmony
                .GetPatchInfo(target)
                ?.Postfixes.Any(p => p.PatchMethod == own) != true
            )
              harmony.Patch(target, postfix: new HarmonyMethod(own));
          } catch (Exception e) {
            logger.Warning(
              "{0}.{1} of {2} could not be patched: {3} {4}",
              target.DeclaringType!.FullName,
              target.Name,
              OwnerOf(target.DeclaringType.Assembly, loader),
              e.GetBaseException().Message,
              Loss(target)
            );
          }
    }

    // A block with a block entity is indexed by TrackPrincipal, and an override that calls the base by TrackPlaced.
    private static string Loss(MethodBase target) =>
      target.Name == nameof(Block.OnBlockPlaced)
        ? "If such a block is larger than its cell, the part outside the cell may not answer the mouse until the "
          + "chunk loads again. Everything else works."
        : "Nothing is lost in play.";

    private static string OwnerOf(Assembly assembly, IModLoader loader) =>
      loader
        .Mods.FirstOrDefault(m =>
          m.Systems.Any(s => s.GetType().Assembly == assembly)
        )
        ?.Info.ModID
        is { } id
        ? "mod " + id
        : assembly.GetName().Name + ".dll";

    internal static void Postfix(
      Block __instance,
      MethodBase __originalMethod,
      object[] __args
    ) {
      var world = (IWorldAccessor)__args[0];
      var pos = (BlockPos)__args[1];
      if (!CellSplitBlocks.Gives(__instance))
        return;
      if (__originalMethod.Name == nameof(Block.OnBlockRemoved))
        FreeCellReach.Forget(pos);
      else
        CellSplitBlocks.Track(world.Api, pos);
    }
  }
}
