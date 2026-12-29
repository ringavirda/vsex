using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using ExpandedLib.DevTools;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>What exlib's release pack may not hold: any of the dev tools mod's types, and the
/// recorder's network channel.</summary>
public class PackagingLawTests {
  // The assemblies a build leaves in exlib's mod folder, which its zip ships.
  private static readonly Assembly[] Released =
  [
    .. Premise
      .NotEmpty(
        Directory.GetFiles(
          Path.Combine(
            LibTree.Root,
            "src",
            "ExpandedLib",
            "bin",
            typeof(PackagingLawTests)
              .Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!
              .Configuration,
            "Mods",
            "mod"
          ),
          "*.dll"
        ),
        "released assemblies"
      )
      .Select(dll => Assembly.Load(AssemblyName.GetAssemblyName(dll))),
  ];

  // A released type that only shares its name with one of the dev tools.
  private const string Namesake = "ExpandedLib.Catalogues.CraftStep";

  // The names of the types written by hand: the compiler's and the runtime's have other roots.
  private static IEnumerable<Type> Own(Assembly assembly) =>
    assembly
      .GetTypes()
      .Where(t =>
        t.Namespace?.StartsWith("ExpandedLib", StringComparison.Ordinal) == true
        && !Generated(t)
      );

  private static bool Generated(Type type) =>
    type.Name.StartsWith('<')
    || type.IsDefined(typeof(CompilerGeneratedAttribute), false)
    || (type.DeclaringType is { } outer && Generated(outer));

  // A nested type that has the name of a dev tools type.
  private static class Holder {
    internal sealed class ScenarioModSystem;
  }

  /// <summary>One line, <c>assembly: type</c>, for every type of <paramref name="released"/> that
  /// stands in a dev tools namespace or has the name of a dev tools type.</summary>
  public static IReadOnlyList<string> DevToolsTypes(
    IEnumerable<Assembly> released
  ) {
    var devTools = Premise
      .NotEmpty(Own(typeof(ScenarioModSystem).Assembly), "dev tools types")
      .Select(t => t.Name)
      .ToHashSet();

    return
    [
      .. released
        .SelectMany(Own)
        .Where(t =>
          t.Namespace!.StartsWith(
            "ExpandedLib.DevTools",
            StringComparison.Ordinal
          ) || (devTools.Contains(t.Name) && t.FullName != Namesake)
        )
        .Select(t => $"{t.Assembly.GetName().Name}: {t.FullName}"),
    ];
  }

  /// <summary>The name of every assembly of <paramref name="released"/> whose code holds the
  /// recorder's channel name as a string literal.</summary>
  public static IReadOnlyList<string> RecorderChannel(
    IEnumerable<Assembly> released
  ) =>
    [
      .. released
        .Where(a => Literals(a).Contains(PlayRecorderModSystem.ChannelName))
        .Select(a => a.GetName().Name!),
    ];

  [Fact]
  public void NoDevToolsTypeIsInTheReleasePack() =>
    Assert.Empty(DevToolsTypes(Released));

  [Fact]
  public void NoReleasedAssemblyNamesTheRecorderChannel() =>
    Assert.Empty(RecorderChannel(Released));

  [Fact]
  [PlantedDefect(typeof(PackagingLawTests), nameof(DevToolsTypes))]
  public void A_dev_tools_type_in_a_released_assembly_is_named() =>
    Assert.Contains(
      "ExpandedLib.DevTools: ExpandedLib.DevTools.ScenarioModSystem",
      DevToolsTypes([typeof(ScenarioModSystem).Assembly])
    );

  [Fact]
  [PlantedDefect(typeof(PackagingLawTests), nameof(DevToolsTypes))]
  public void A_nested_type_named_as_a_dev_tools_type_is_named() =>
    Assert.Contains(
      $"ExpandedLib.Tests: {typeof(Holder.ScenarioModSystem).FullName}",
      DevToolsTypes([typeof(PackagingLawTests).Assembly])
    );

  [Fact]
  [PlantedDefect(typeof(PackagingLawTests), nameof(RecorderChannel))]
  public void The_recorder_channel_in_a_released_assembly_is_named() =>
    Assert.Equal(
      ["ExpandedLib.DevTools"],
      RecorderChannel([typeof(ScenarioModSystem).Assembly])
    );

  // Every string literal the assembly's code loads.
  private static HashSet<string> Literals(Assembly assembly) {
    using var file = File.OpenRead(assembly.Location);
    using var pe = new PEReader(file);
    MetadataReader reader = pe.GetMetadataReader();
    var found = new HashSet<string>();
    for (
      UserStringHandle handle = reader.GetNextHandle(
        MetadataTokens.UserStringHandle(0)
      );
      !handle.IsNil;
      handle = reader.GetNextHandle(handle)
    )
      found.Add(reader.GetUserString(handle));
    return found;
  }
}
