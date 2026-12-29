using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace ExpandedLib.Testing;

/// <summary>Makes a machine entity that gates on an <see cref="ExRightClickConstructable"/> (boiler,
/// engine) read as fully constructed: the behaviour it carries is set to its last stage.</summary>
/// <remarks>An entity with no initialised behaviour is given a finished one of the stages its block declares,
/// by their names, or of one blank stage with none declared. A block that carries no definition's behaviours
/// declares the stages of the definition its class authors for its variants. The machine's private <c>rcc</c>
/// field holds the same behaviour. Re-apply after a real <c>Initialize</c>, which clears it.</remarks>
public static class RccFake {
  // Never initialised, so the members that read its Api do nothing and a click passes it by.
  private sealed class Planted(BlockEntity be)
    : ExRightClickConstructable(be),
      IInteractableWithHelp {
    public new bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      ref EnumHandling handling
    ) => false;

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) { }

    public override void OnBlockBroken(IPlayer? byPlayer = null) { }
  }

  public static void Complete(BlockEntity be) {
    ExRightClickConstructable? rcc =
      be.GetBehavior<ExRightClickConstructable>();
    if (rcc is not { Construction.Stages.Length: > 0 }) {
      ExConstructionStage[] stages = Declared(be.Block);
      Plant(be, stages.Length - 1, stages);
      return;
    }
    rcc.Construction.CurrentCompletedStage = rcc.Construction.Stages.Length - 1;
    Hold(be, rcc);
  }

  /// <summary>Replaces <paramref name="be"/>'s construction behaviour with one of
  /// <paramref name="stages"/> stages with no bill, named as the block declares them and unnamed past the last it
  /// declares. The planted behaviour is never initialised: it
  /// adds no block info, takes no click and drops nothing on break.</summary>
  /// <param name="be">The entity; its private <c>rcc</c> field is set too.</param>
  /// <param name="completed">The index of the last stage paid, 0 to <paramref name="stages"/> - 1.</param>
  /// <param name="stages">How many stages the construction has, 1 or more.</param>
  /// <returns>The planted behaviour.</returns>
  public static ExRightClickConstructable Plant(
    BlockEntity be,
    int completed,
    int stages
  ) => Plant(be, completed, Stages(be.Block, stages));

  /// <summary><paramref name="count"/> stages with no bill, named as <paramref name="block"/> declares them and
  /// unnamed past the last it declares.</summary>
  /// <param name="block">A block that declares no stages takes the names of the definition its class authors for
  /// its variants; null gives unnamed stages.</param>
  /// <param name="count">How many stages, 0 or more.</param>
  /// <returns>A new array of new stages.</returns>
  public static ExConstructionStage[] Stages(Block? block, int count) {
    ExConstructionStage[] declared = Declared(block);
    return
    [
      .. Enumerable
        .Range(0, count)
        .Select(i => new ExConstructionStage
        {
          Name = i < declared.Length ? declared[i].Name : null,
        }),
    ];
  }

  private static ExConstructionStage[] Declared(Block? block) {
    JsonObject[]? declared = block
      ?.BlockEntityBehaviors?.FirstOrDefault(b =>
        b.Name == "ExRightClickConstructable"
      )
      ?.properties?["stages"].AsArray();
    string?[] names = declared is { Length: > 0 }
      ? [.. declared.Select(s => s["name"].AsString())]
      : Authored(block);
    return names.Length > 0
      ? [.. names.Select(n => new ExConstructionStage { Name = n })]
      : [new()];
  }

  private static string?[] Authored(Block? block) {
    if (block is not IExBlockDefProvider)
      return [];
    for (Type? type = block.GetType(); type != null; type = type.BaseType) {
      MethodInfo? definitions = type.GetMethod(
        nameof(IExBlockDefProvider.Definitions),
        BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly,
        [typeof(string)]
      );
      if (
        definitions?.Invoke(null, [block.Code?.Domain ?? "game"])
        is not IEnumerable<ExBlockDef> defs
      )
        continue;
      foreach (ExBlockDef def in defs) {
        JObject json = def.ToJson();
        bool sameVariant = (json["variantgroups"] as JArray ?? []).All(g =>
          g["states"] is not JArray states
          || block.Variant?[(string)g["code"]!] is not { } value
          || states.Any(s => (string?)s == value)
        );
        JToken? stages = (json["entityBehaviors"] as JArray)
          ?.FirstOrDefault(b =>
            (string?)b["name"] == "ExRightClickConstructable"
          )
          ?["properties"]?["stages"];
        if (sameVariant && stages is JArray found)
          return [.. found.Select(s => (string?)s["name"])];
      }
      return [];
    }
    return [];
  }

  private static ExRightClickConstructable Plant(
    BlockEntity be,
    int completed,
    ExConstructionStage[] stages
  ) {
    var rcc = new Planted(be);
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages = stages,
        CurrentCompletedStage = completed,
      }
    );
    be.Behaviors.RemoveAll(b => b is ExRightClickConstructable);
    be.Behaviors.Add(rcc);
    Hold(be, rcc);
    return rcc;
  }

  // A machine that composes the ConstructedAnimator helper keeps _rcc on that helper; others hold it
  // directly. The helper may be null here; a bare one is created to carry the behaviour.
  private static void Hold(BlockEntity be, ExRightClickConstructable rcc) {
    if (ReflectionHelpers.TryGetField(be, "_animator", out object? existing)) {
      object animator = existing ?? new ConstructedAnimator(be, () => "");
      ReflectionHelpers.SetField(be, "_animator", animator);
      ReflectionHelpers.SetField(animator, "_rcc", rcc);
    } else if (ReflectionHelpers.TryGetField(be, "_rcc", out _))
      ReflectionHelpers.SetField(be, "_rcc", rcc);
  }
}
