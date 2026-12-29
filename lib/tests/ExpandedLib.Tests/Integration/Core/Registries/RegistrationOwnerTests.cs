using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Who a registration is put down to, and how often a collision of two is warned.</summary>
[Collection("WorldState")]
public class RegistrationOwnerTests : RegistryLogFixture {
  private const string ModA = "ModA";
  private const string ModB = "ModB";

  private static void Call(
    Action<object?, object?[]> mod,
    object? target,
    params object?[] args
  ) => mod(target, args);

  // The warning a second instance of one type draws, and none for the instance already held.
  private void OnlyANewInstanceWarns(
    MethodInfo register,
    object? target,
    System.Func<object?, object?[]> args,
    object held,
    object other
  ) {
    Action<object?, object?[]> a = SecondAssembly.Calls(ModA, register);
    Action<object?, object?[]> b = SecondAssembly.Calls(ModB, register);
    a(target, args(held));
    b(target, args(held));
    Assert.Empty(Log.Warnings);
    Log.Expect(EnumLogType.Warning, "");

    b(target, args(other));

    Assert.Contains(ModB, Assert.Single(Log.Warnings));
  }

  [Fact]
  public void Another_mods_new_instance_of_a_schema_is_a_replacement() {
    MethodInfo register = typeof(JobRegistry).GetMethod("DefineSchema")!;
    OnlyANewInstanceWarns(
      register,
      new JobRegistry(),
      schema => [schema],
      new Schema(),
      new Schema()
    );
  }

  [Fact]
  public void Another_mods_new_instance_of_a_text_source_is_named() {
    var text = new ProcessText();
    OnlyANewInstanceWarns(
      typeof(ProcessText).GetMethod("Register")!,
      text,
      source => [source],
      new Source(),
      new Source()
    );
  }

  [Fact]
  public void Another_mods_new_instance_of_a_bill_reader_is_a_replacement() {
    BillSources.ResetForWorld();
    try {
      OnlyANewInstanceWarns(
        typeof(BillSources).GetMethod(nameof(BillSources.Register))!,
        null,
        source => ["planted:reader", source],
        new Reader(),
        new Reader()
      );
    } finally {
      BillSources.ResetForWorld();
    }
  }

  private static MaterialRoleDef Role(string code, float value) =>
    new() {
      Role = "plantedrole",
      Code = code,
      Value = value,
    };

  [Fact]
  public void A_code_call_of_a_domain_and_its_json_file_are_one_mod() {
    MaterialRoleRegistry.ResetForWorld();
    try {
      MaterialRoleLoader.Overlay(
        [new MaterialRoleCatalogue { Materials = [Role("moda:ore", 1)] }],
        sources: ["moda:config/materialroles.json"]
      );

      Action<object?, object?[]> code = SecondAssembly.Calls(
        "ModAAssembly",
        typeof(MaterialRoleRegistry).GetMethod(
          nameof(MaterialRoleRegistry.Register)
        )!,
        SecondAssembly.Domain("moda")
      );
      Call(code, null, Role("moda:ore", 2));

      Assert.Empty(Log.Warnings);
    } finally {
      MaterialRoleRegistry.ResetForWorld();
    }
  }

  [Fact]
  public void A_code_call_of_a_registered_assembly_and_its_json_file_are_one_mod() {
    var world = new TestWorld();
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "modrecorded" }
    );
    Action<object?, object?[]> code = SecondAssembly.Calls(
      "RecordedAssembly",
      typeof(MaterialRoleRegistry).GetMethod(
        nameof(MaterialRoleRegistry.Register)
      )!
    );
    MaterialRoleRegistry.ResetForWorld();
    try {
      EntityRegistry.RegisterAll(world.Api, mod, code.Method.Module.Assembly);
      MaterialRoleLoader.Overlay(
        [new MaterialRoleCatalogue { Materials = [Role("moda:ore", 1)] }],
        sources: ["modrecorded:config/materialroles.json"]
      );

      Call(code, null, Role("moda:ore", 2));

      Assert.Empty(Log.Warnings);
    } finally {
      MaterialRoleRegistry.ResetForWorld();
    }
  }

  // Fails when a mod that registers before and after its domain is recorded is told it clashes with itself (mutant:
  // OneMod answers false).
  [Fact]
  public void A_mod_registering_before_and_after_its_domain_is_known_is_one_mod() {
    var world = new TestWorld();
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "modlate" }
    );
    Action<object?, object?[]> code = SecondAssembly.Calls(
      "LateAssembly",
      typeof(MaterialRoleRegistry).GetMethod(
        nameof(MaterialRoleRegistry.Register)
      )!
    );
    MaterialRoleRegistry.ResetForWorld();
    try {
      Call(code, null, Role("moda:ore", 1));
      EntityRegistry.RegisterAll(world.Api, mod, code.Method.Module.Assembly);

      Call(code, null, Role("moda:ore", 2));

      Assert.Empty(Log.Warnings);
    } finally {
      MaterialRoleRegistry.ResetForWorld();
    }
  }

  // Fails when a def of a code and a prefix is warned as ignored beside another mod's def of the code alone, though
  // both stand (mutant: the owner's key leaves the prefix out).
  [Fact]
  public void A_role_of_a_code_and_a_prefix_is_no_collision_with_the_code_alone() {
    MaterialRoleRegistry.ResetForWorld();
    try {
      MaterialRoleDef both = Role("t:ore", 2);
      both.PathPrefix = "ore-";
      MaterialRoleLoader.Overlay(
        [
          new MaterialRoleCatalogue { Materials = [Role("t:ore", 1)] },
          new MaterialRoleCatalogue { Materials = [both] },
        ],
        sources: ["moda:config/a.json", "modb:config/b.json"]
      );

      Assert.Empty(Log.Warnings);
    } finally {
      MaterialRoleRegistry.ResetForWorld();
    }
  }

  [Fact]
  public void Material_role_files_are_put_down_to_their_domains() {
    MaterialRoleRegistry.ResetForWorld();
    try {
      MaterialRoleLoader.Overlay(
        [
          new MaterialRoleCatalogue { Materials = [Role("t:ore", 1)] },
          new MaterialRoleCatalogue { Materials = [Role("t:ore", 2)] },
        ],
        sources: ["moda:config/materialroles.json", "moda:config/b.json"]
      );
      Assert.Empty(Log.Warnings);
      Log.Expect(EnumLogType.Warning, "");

      MaterialRoleLoader.Overlay(
        [new MaterialRoleCatalogue { Materials = [Role("t:ore", 3)] }],
        sources: ["modb:config/materialroles.json"]
      );

      Assert.Contains(
        "registered by moda stands; the one from modb",
        Assert.Single(Log.Warnings)
      );
    } finally {
      MaterialRoleRegistry.ResetForWorld();
    }
  }

  [Fact]
  public void Metal_files_are_put_down_to_their_domains() {
    static MetalDef Metal() =>
      new() { Code = "plantedmetal", MoltenItem = "t:ingot-plantedmetal" };
    MetalRegistry.ResetForWorld();
    Log.Expect(EnumLogType.Warning, "");
    try {
      MetalCatalogueLoader.Populate(
        [],
        [Metal(), Metal()],
        sources: ["moda:config/metals/a.json", "modb:config/metals/a.json"]
      );

      Assert.NotEmpty(Log.Warnings);
      Assert.All(
        Log.Warnings,
        w => Assert.Contains("registered by moda is replaced by modb", w)
      );
    } finally {
      MetalRegistry.ResetForWorld();
    }
  }

  private static string Sequences(string sound) =>
    "{\"machine\":\"plantedmachine\",\"places\":[{\"material\":\"t:part\","
    + "\"sound\":\""
    + sound
    + "\"}]}";

  [Fact]
  public void Craft_sequence_files_are_put_down_to_their_domains() {
    Log.Expect(EnumLogType.Warning, "");

    List<string> errors = CraftSequenceLoader.Load(
      [
        ("moda:config/craftsequences/a.json", Sequences("a")),
        ("modb:config/craftsequences/a.json", Sequences("b")),
      ],
      new CraftSequenceRegistry()
    );

    Assert.Empty(errors);
    Assert.Contains(
      "registered by moda is replaced by modb",
      Assert.Single(Log.Warnings)
    );
  }

  // Warnings name the two assemblies, one for the declaration, the pages and the assets each.
  [Fact]
  public void Release_attributes_are_put_down_to_their_assemblies() {
    string[] order = ["r0", "r1"];
    Assembly a = SecondAssembly.Of(
      ModA,
      SecondAssembly.Ships("r0", order),
      SecondAssembly.Pages("r1", "a"),
      SecondAssembly.Assets("r1", "a.json")
    );
    Assembly b = SecondAssembly.Of(
      ModB,
      SecondAssembly.Ships("r1", order),
      SecondAssembly.Pages("r1", "b"),
      SecondAssembly.Assets("r1", "b.json")
    );
    ExReleases.DeclareFrom(a, "plantedrelease");
    Log.Expect(EnumLogType.Warning, "");

    ExReleases.DeclareFrom(b, "plantedrelease");

    Assert.Equal(3, Log.Warnings.Count());
    Assert.All(
      Log.Warnings,
      w => Assert.Contains("registered by ModA is replaced by ModB", w)
    );
  }

  [Fact]
  public void A_server_pass_and_a_client_pass_warn_one_collision_once() {
    var world = new TestWorld();
    world.ClientApi.IsSinglePlayer.Returns(true);
    var clientNetworks = new BlockNetworkModSystem();
    TestModLoader clientMods = new TestModLoader()
      .Add("exlib", "1.0.0")
      .Register(clientNetworks);
    // The test loader reports every mod as present; without versions StartPre names these two.
    foreach (TestModLoader loader in new[] { world.Mods, clientMods })
      loader.Add("smex", "9.0.0").Add("ppex", "9.0.0");
    world.ClientApi.ModLoader.Returns(clientMods);
    ((ICoreAPI)world.ClientApi).ModLoader.Returns(clientMods);
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = "exlib", Version = "1.0.0" }
    );
    MethodInfo network = typeof(BlockNetworkModSystem).GetMethod(
      nameof(BlockNetworkModSystem.RegisterNetworkType),
      [typeof(string), typeof(System.Func<BlockNetwork>)]
    )!;
    MethodInfo filler = typeof(StructureFillers)
      .GetProperty(nameof(StructureFillers.FillerCode))!
      .SetMethod!;
    MethodInfo gate = typeof(ExMoldGate).GetMethod(
      nameof(ExMoldGate.RegisterIsDisabled)
    )!;
    var made = new List<(string Mod, object?[] Args)>();
    System.Func<BlockNetwork> networkA = () => new StubNetwork(world.Networks);
    System.Func<BlockNetwork> networkB = () => new StubNetwork(clientNetworks);
    System.Func<AssetLocation?, bool> gateA = _ => false;
    System.Func<AssetLocation?, bool> gateB = _ => true;
    var fillerB = new AssetLocation("modb:filler");
    ExMoldGate.ResetForWorld();
    Log.Expect(EnumLogType.Warning, "");
    try {
      foreach (
        (ICoreAPI api, BlockNetworkModSystem networks) in new[]
        {
          (world.Api, world.Networks),
          ((ICoreAPI)world.ClientApi, clientNetworks),
        }
      ) {
        ExWorldState.ResetOnLoad(api);
        var system = new ExpandedLibModSystem();
        ReflectionHelpers.SetProperty(system, nameof(ModSystem.Mod), mod);
        system.StartPre(api);
        StructureFillers.ResetFillerCode();
        foreach (
          (
            string name,
            System.Func<BlockNetwork> factory,
            AssetLocation code,
            System.Func<AssetLocation?, bool> disabled
          ) in new[]
          {
            (ModA, networkA, new AssetLocation("moda:filler"), gateA),
            (ModB, networkB, fillerB, gateB),
          }
        ) {
          Call(
            SecondAssembly.Calls(name, network),
            networks,
            "plantednet",
            factory
          );
          Call(SecondAssembly.Calls(name, filler), null, code);
          Call(SecondAssembly.Calls(name, gate), null, disabled);
        }

        var factories =
          (Dictionary<string, System.Func<BlockNetwork>>)
            typeof(BlockNetworkModSystem)
              .GetField(
                "_factories",
                BindingFlags.Instance | BindingFlags.NonPublic
              )!
              .GetValue(networks)!;
        Assert.Same(networkB, factories["plantednet"]);
        Assert.Equal(fillerB, StructureFillers.FillerCode);
        Assert.True(ExMoldGate.IsToolMoldDisabled(new AssetLocation("t:x")));
      }

      Assert.Equal(3, Log.Warnings.Count());
      foreach (string key in new[] { "plantednet", "FillerCode", "IsDisabled" })
        Assert.Contains(
          "registered by ModA is replaced by ModB",
          Only($"'{key}'")
        );
    } finally {
      ExMoldGate.ResetForWorld();
      StructureFillers.ResetFillerCode();
      StructureFillers.ClearFillerOwners();
    }
  }

  private sealed class Schema : IJobWorkSchema {
    public string Id => "plantedschema";
    public IReadOnlyList<string> Reads => [];

    public int Steps(Job job) => 0;

    public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }

    public bool Check(
      Job job,
      JobMachine machine,
      out string? field,
      out string? error
    ) {
      (field, error) = (null, null);
      return true;
    }
  }

  private sealed class Source : IProcessTextSource {
    public string Id => "plantedtext";

    public IEnumerable<ProcessEdge> Edges(IWorldAccessor world) => [];
  }

  private sealed class Reader : IBillSource {
    public IEnumerable<BillEdge> Edges(IWorldAccessor world) => [];
  }
}
