using System;
using System.Collections.Generic;
using System.Reflection;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using HarmonyLib;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary><see cref="IronIndustryExpandedModSystem"/>'s <c>Dispose</c> releases only the Harmony hold its own
/// <c>Start</c> took, and a side start that throws releases it before the exception passes on.
/// Another holder of the id stands in for the other side of a singleplayer process, patching a
/// target of this class only.</summary>
[Collection(HarmonyCollection.Name)]
public class ModSystemHarmonyTests {
  private static class Target {
    public static void Method() { }
  }

  [HarmonyPatch(typeof(Target), nameof(Target.Method))]
  private static class TargetPatch {
    private static void Prefix() { }
  }

  private static readonly MethodBase Original = typeof(Target).GetMethod(
    nameof(Target.Method)
  )!;

  private static IronIndustryExpandedModSystem System() {
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "iiex" }
    );
    var system = new IronIndustryExpandedModSystem();
    ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);
    return system;
  }

  private const string FailingId = "iiextest.failedstart";

  // Scans this assembly in place of iiex's, so its side starts reach ThrowingCommand.
  private sealed class FailingStartSystem : IronIndustryExpandedModSystem { }

  // Throws from either side's command registration for FailingId only; any other scan of this
  // assembly registers nothing.
  [CommandRegister]
  private sealed class ThrowingCommand : IExCommand {
    public static readonly InvalidOperationException Boom = new(
      "command registration"
    );

    public void Register(ICoreAPI api, Mod mod) {
      if (mod.Info.ModID == FailingId)
        throw Boom;
    }
  }

  private static Harmony HoldOnce() =>
    ExHarmony.PatchOnce("iiex", typeof(ModSystemHarmonyTests).Assembly);

  // Fails when Dispose releases a hold on an instance whose Start never took one.
  [Fact]
  public void A_system_that_never_started_leaves_the_other_sides_patches() {
    try {
      HoldOnce();

      System().Dispose();

      Assert.Contains("iiex", Harmony.GetPatchInfo(Original)!.Owners);
    } finally {
      ExHarmony.UnpatchAll("iiex");
    }
  }

  // Fails when a second Dispose of one instance releases a hold again. The system's field is set
  // as its Start leaves it once PatchOnce has returned.
  [Fact]
  public void A_system_disposed_twice_leaves_the_other_sides_patches() {
    IronIndustryExpandedModSystem system = System();
    try {
      HoldOnce();
      ReflectionHelpers.SetField(system, "_harmony", HoldOnce());

      system.Dispose();
      system.Dispose();

      Assert.Contains("iiex", Harmony.GetPatchInfo(Original)!.Owners);
    } finally {
      ExHarmony.UnpatchAll("iiex");
    }
  }

  // Another holder stands in for the other side; the system's field is set as its Start leaves it.
  // Fails when a throwing side start keeps its hold (the last assert) or swallows the exception.
  [Theory]
  [InlineData(EnumAppSide.Server)]
  [InlineData(EnumAppSide.Client)]
  public void A_side_start_that_throws_releases_its_hold_and_rethrows(
    EnumAppSide side
  ) {
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = FailingId }
    );
    var system = new FailingStartSystem();
    ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);
    Assembly assembly = typeof(ModSystemHarmonyTests).Assembly;
    var world = new TestWorld();
    try {
      ExHarmony.PatchOnce(FailingId, assembly);
      ReflectionHelpers.SetField(
        system,
        "_harmony",
        ExHarmony.PatchOnce(FailingId, assembly)
      );

      Exception thrown = Assert.ThrowsAny<Exception>(() => {
        if (side == EnumAppSide.Server)
          system.StartServerSide(world.Api);
        else
          system.StartClientSide(world.ClientApi);
      });

      Assert.Same(ThrowingCommand.Boom, thrown);
      Assert.Contains(FailingId, Harmony.GetPatchInfo(Original)!.Owners);
    } finally {
      ExHarmony.UnpatchAll(FailingId);
    }
    Assert.DoesNotContain(
      FailingId,
      (IEnumerable<string>?)Harmony.GetPatchInfo(Original)?.Owners ?? []
    );
  }
}
