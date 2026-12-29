using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;

namespace ExpandedLib.Structures;

/// <summary>Cuts what a footprint machine's own cell adds to its chunk mesh down to that cell's section
/// (<see cref="BodySections.Principal"/>), for the block's own mesh and for every mesh an entity or behaviour
/// adds.</summary>
/// <remarks>Patched by hand: no attribute may name a game type, so a renamed one costs this patch alone.</remarks>
internal static class BodySectionsPatch {
  /// <summary>The game's member names the patch reads.</summary>
  internal sealed record Names {
    public string Tesselate { get; init; } = "Tesselate";
    public string Add { get; init; } = "AddJsonModelDataToMesh";
    public string Mesh { get; init; } = "sourceMesh";
    public string Transform { get; init; } = "tfMatrix";
    public string Block { get; init; } = "block";
    public string Decor { get; init; } = "isDecorTesselate";
  }

  private static IWorldAccessor? _world;

  [ThreadStatic]
  private static BodySections.Principal? _pass;

  /// <summary>Patches the game's JSON tesselators.</summary>
  /// <returns>False, with a warning and nothing patched, when the game has not the members <paramref name="names"/>
  /// gives.</returns>
  internal static bool Apply(
    Harmony harmony,
    IWorldAccessor world,
    ILogger logger,
    Names? names = null
  ) {
    _world = world;
    try {
      return Bind(harmony, logger, names ?? new Names());
    } catch (Exception e) {
      Off(logger, e.Message);
      return false;
    }
  }

  /// <summary>Lets go of the world <see cref="Apply"/> was given; nothing is cut until it is called again.</summary>
  internal static void ResetForWorld() => _world = null;

  private static void Off(ILogger logger, string why) =>
    logger.Warning(
      "Machine bodies are not cut into sections, so a large machine is lit from one cell: {0}",
      why
    );

  // Never inlined: a renamed game type fails this method's compilation, which must happen inside Apply's try.
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static bool Bind(Harmony harmony, ILogger logger, Names names) {
    List<MethodInfo?> passes =
    [
      .. new[]
      {
        typeof(JsonTesselator),
        typeof(BleedingJsonTesselator),
      }.Select(t => AccessTools.Method(t, names.Tesselate, [typeof(TCTCache)])),
    ];
    MethodInfo? add = AccessTools
      .GetDeclaredMethods(typeof(JsonTesselator))
      .Where(m => m.Name == names.Add)
      .MaxBy(m => m.GetParameters().Length);
    if (
      passes.Contains(null)
      || add == null
      || new[] { names.Mesh, names.Transform }.Any(n =>
        add.GetParameters().All(p => p.Name != n)
      )
      || new[] { names.Block, names.Decor }.Any(n =>
        AccessTools.Field(typeof(TCTCache), n) == null
      )
    ) {
      Off(logger, "the game's JSON tesselator has changed");
      return false;
    }

    foreach (MethodInfo? pass in passes)
      Patch(harmony, pass!, nameof(Begin), finalizer: nameof(End));
    Patch(harmony, add, nameof(Cut));
    return true;
  }

  private static void Patch(
    Harmony harmony,
    MethodInfo target,
    string prefix,
    string? finalizer = null
  ) {
    MethodInfo own = AccessTools.Method(typeof(BodySectionsPatch), prefix);
    if (
      Harmony.GetPatchInfo(target)?.Prefixes.Any(p => p.PatchMethod == own)
      == true
    )
      return;
    harmony.Patch(
      target,
      prefix: new HarmonyMethod(own),
      finalizer: finalizer == null
        ? null
        : new HarmonyMethod(typeof(BodySectionsPatch), finalizer)
    );
  }

  private static void Begin(TCTCache vars) =>
    _pass =
      _world == null
      || vars.isDecorTesselate
      || !BodySections.Sectioned(vars.block)
        ? null
        : BodySections.Principal.Begin(
          _world,
          new BlockPos(vars.posX, vars.posY, vars.posZ, vars.dimension),
          vars.block
        );

  private static void End(Exception? __exception) {
    // A pass that failed is run again, and says then what it gave.
    if (__exception == null)
      _pass?.End();
    _pass = null;
  }

  private static bool Cut(ref MeshData sourceMesh, ref float[]? tfMatrix) =>
    _pass?.Cut(ref sourceMesh, ref tfMatrix) ?? true;
}
