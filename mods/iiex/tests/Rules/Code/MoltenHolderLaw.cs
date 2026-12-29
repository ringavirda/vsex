using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Products.BlockEntities;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block entity that is a molten cell or surface lists each hold it keeps in
/// <see cref="IMoltenHeld.MoltenHolds"/>. A hosted <see cref="BEBehaviorMoltenCell"/> lists its own.</summary>
public class MoltenHolderLaw {
  private const BindingFlags Own =
    BindingFlags.Instance
    | BindingFlags.Public
    | BindingFlags.NonPublic
    | BindingFlags.DeclaredOnly;

  /// <summary>Block entity type, and what it keeps its metal in instead of a hold.</summary>
  private static readonly Dictionary<string, string> Excused = new() {
    [nameof(BlockEntityHearthMetal)] =
      "draws the furnace's HearthPool, bands of several materials with a break-out",
  };

  private static readonly Dictionary<string, string> None = new();

  private static bool Judged(Type type) =>
    typeof(BlockEntity).IsAssignableFrom(type)
    && !type.IsAbstract
    && (
      typeof(IMoltenCell).IsAssignableFrom(type)
      || typeof(IMoltenSurface).IsAssignableFrom(type)
      || typeof(IMoltenHeld).IsAssignableFrom(type)
    );

  private static IEnumerable<FieldInfo> HoldFields(Type type) {
    for (Type? t = type; t != null && t != typeof(BlockEntity); t = t.BaseType)
      foreach (FieldInfo f in t.GetFields(Own))
        if (
          f.FieldType == typeof(MoltenHold)
          || typeof(BEBehaviorMoltenCell).IsAssignableFrom(f.FieldType)
        )
          yield return f;
  }

  // One line per judged type that is no IMoltenHeld, and per hold of a field its list leaves out.
  public static IEnumerable<string> Unexposed(IEnumerable<Type> types) {
    foreach (Type type in types.Where(Judged)) {
      object entity = Activator.CreateInstance(type, nonPublic: true)!;
      if (entity is not IMoltenHeld held) {
        yield return $"{type.Name}: no IMoltenHeld";
        continue;
      }
      foreach (FieldInfo field in HoldFields(type)) {
        IEnumerable<MoltenHold> kept = field.GetValue(entity) switch {
          MoltenHold hold => [hold],
          BEBehaviorMoltenCell cell => cell.MoltenHolds,
          _ => [],
        };
        if (kept.Except(held.MoltenHolds).Any())
          yield return $"{type.Name}: {field.Name} is not in MoltenHolds";
      }
    }
  }

  // Fails when a molten cell or surface keeps a hold it does not list, or an excused type is gone or
  // lists its holds (mutant: the tap's MoltenHolds removed).
  [Fact]
  public void Every_molten_block_entity_exposes_its_holds() {
    Type[] types = typeof(IronIndustryExpandedModSystem).Assembly.GetTypes();
    Premise.NotEmpty(types.Where(Judged), "iiex molten block entities");
    FindingLists.Assert(Unexposed(types), None, Excused, f => f.Split(':')[0]);
  }

  // Fails when an unlisted hold or a surface without the interface passes, or a listed hold is found.
  [Fact]
  [PlantedDefect(typeof(MoltenHolderLaw), nameof(Unexposed))]
  public void A_hold_left_out_is_found() =>
    Assert.Equal(
      ["Bare: no IMoltenHeld", "Partial: _second is not in MoltenHolds"],
      Unexposed([typeof(Bare), typeof(Partial), typeof(Whole)])
    );

  private sealed class Bare : BlockEntity, IMoltenSurface {
    public float? SurfaceTemperature => null;
  }

  private class Whole : BlockEntity, IMoltenHeld {
    private readonly MoltenHold _first = new(
      ArrivalHeat.Mean,
      static () => { }
    );

    public virtual IReadOnlyList<MoltenHold> MoltenHolds => [_first];
  }

  private sealed class Partial : Whole {
    private readonly MoltenHold _second = new(
      ArrivalHeat.Mean,
      static () => { }
    );

    public int Second => _second.Units;
  }
}
