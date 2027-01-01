using System;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Mono.Cecil;
using Xunit;

namespace ExpandedLib.Tests.Released;

/// <summary>Released mods are not rebuilt, so what their binaries use of the library has to stay as it
/// was: released-mods-use.txt lists it.</summary>
public class ReleasedModsContractTests {
  private static string Record =>
    Path.Combine(
      LibTree.Root,
      "tests",
      "ExpandedLib.Tests",
      "Rules",
      "Released",
      "released-mods-use.txt"
    );

  // Fails when a recorded field is made a property, or a recorded method is renamed.
  [Fact]
  public void WhatReleasedModsUse_StillResolves() {
    if (Environment.GetEnvironmentVariable("EXLIB_RELEASED_MODS") is { } mods)
      ReleasedModsUse.Write(
        mods,
        "exlib",
        nameof(ReleasedModsContractTests),
        "EXLIB_RELEASED_MODS",
        Record
      );

    string[][] lines = ReleasedModsCheck.Read(Record);
    foreach (string mod in new[] { "ppex", "smex", "iiex", "bbm" })
      Assert.Contains(lines, l => l[0].Split(',').Contains(mod));

    var broken = new ReleasedModsCheck(
      typeof(BlockEntityMultiblockStructure).Assembly,
      typeof(MoltenStream).Assembly
    ).Broken(lines);
    Assert.True(broken.Count == 0, string.Join('\n', broken));
  }

  // Fails when the abstract members of a type are looked up over all mods: a later mod that supplies a new one hides
  // that an earlier mod does not.
  [Fact]
  public void An_abstract_member_only_a_later_mod_supplies_is_reported_for_the_earlier() {
    string on = typeof(Machine).FullName!.Replace('+', '/');
    string[][] Lines(string supplies) =>
      [
        ["old,new", "derives", "class", on, "Mod.Machine"],
        [supplies, "abstract", on, "Run`0():System.Void"],
      ];
    var check = new ReleasedModsCheck(typeof(Machine).Assembly);

    Assert.Equal(
      [$"old {on}: new abstract member Run`0():System.Void"],
      check.Broken(Lines("new"))
    );
    Assert.Empty(check.Broken(Lines("old,new")));
  }

  // Fails when the library in the working folder is read in place of the one the mod was released against.
  [Fact]
  public void A_member_the_released_library_left_open_is_recorded_as_abstract() {
    string dir = Directory.CreateTempSubdirectory("released").FullName;
    string built = typeof(IFillerInteractionTarget).Assembly.Location;
    using (var game = new DefaultAssemblyResolver())
    using (
      var library = ModuleDefinition.ReadModule(
        built,
        new ReaderParameters { AssemblyResolver = game }
      )
    ) {
      game.AddSearchDirectory(VsAssemblyResolver.InstallPath!);
      game.AddSearchDirectory(
        Path.Combine(VsAssemblyResolver.InstallPath!, "Lib")
      );
      MethodDefinition start = library
        .GetType(typeof(IFillerInteractionTarget).FullName)
        .Methods.Single(m =>
          m.Name == nameof(IFillerInteractionTarget.OnFillerInteractStart)
        );
      Assert.False(start.IsAbstract);
      start.Body = null;
      start.IsAbstract = true;
      library.Write(Path.Combine(dir, Path.GetFileName(built)));
    }
    string record = Path.Combine(dir, "record.txt");

    ReleasedModsUse.Write(
      $"old 1.0.0={GetType().Assembly.Location}={dir}={Path.GetDirectoryName(built)}",
      "exlib",
      nameof(ReleasedModsContractTests),
      "EXLIB_RELEASED_MODS",
      record
    );

    Assert.Contains(
      ReleasedModsCheck.Read(record),
      l =>
        l[1] == "abstract"
        && l[2] == typeof(IFillerInteractionTarget).FullName
        && l[3]
          .StartsWith(nameof(IFillerInteractionTarget.OnFillerInteractStart))
    );
  }

  public abstract class Machine {
    public abstract void Run();
  }
}
