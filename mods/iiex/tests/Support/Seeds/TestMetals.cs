using System;
using System.Collections.Generic;
using System.Reflection;
using ExpandedLib.Industry.Metals;
using Xunit.Sdk;

namespace IronIndustryExpanded.Tests;

/// <summary>Metals a test adds to the process-wide metal registry, taken out again when the test ends.</summary>
internal static class TestMetals {
  private static readonly List<Action> Added = [];

  /// <summary>Registers <paramref name="def"/> until the running test ends; a metal already registered under its
  /// molten item stands and nothing is registered.</summary>
  public static void Register(MetalDef def) {
    if (MetalRegistry.TryGet(def.MoltenItem, out _))
      return;
    MetalRegistry.Register(def);
    Keep(() => MetalRegistry.Remove(def));
  }

  /// <summary>Runs <paramref name="undo"/> when the running test ends.</summary>
  public static void Keep(Action undo) => Added.Add(undo);

  public static void Restore() {
    foreach (Action undo in Added)
      undo();
    Added.Clear();
  }
}

/// <summary>Takes out what <see cref="TestMetals"/> added, after each test.</summary>
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class)]
public sealed class RestoreTestMetalsAttribute : BeforeAfterTestAttribute {
  public override void After(MethodInfo methodUnderTest) =>
    TestMetals.Restore();
}
