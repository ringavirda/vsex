using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.FastForwarding;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Types of a mod compiled against a given exlib: each is the one type of an assembly written in memory.</summary>
internal static class CompiledAgainst {
  private const string ModName = "compiledmod";

  private static readonly ConcurrentDictionary<
    (Type Base, string? Exlib),
    Type
  > Types = [];

  /// <summary>A type derived from <paramref name="baseType"/>, with its first constructor, in an assembly that references exlib at <paramref name="exlib"/>.</summary>
  /// <param name="baseType">The class derived from; it has a public constructor.</param>
  /// <param name="exlib">The assembly version of exlib referenced; null references no exlib.</param>
  public static Type Derive(Type baseType, string? exlib) =>
    Types.GetOrAdd((baseType, exlib), static key => Write(key.Base, key.Exlib));

  /// <summary>An instance of <see cref="Derive"/>'s type.</summary>
  public static object New(
    Type baseType,
    string? exlib,
    params object[] args
  ) => Activator.CreateInstance(Derive(baseType, exlib), args)!;

  private static Type Write(Type baseType, string? exlib) {
    using var assembly = AssemblyDefinition.CreateAssembly(
      new AssemblyNameDefinition(ModName, new Version(1, 0, 0, 0)),
      ModName,
      ModuleKind.Dll
    );
    ModuleDefinition module = assembly.MainModule;
    if (exlib != null)
      module.AssemblyReferences.Add(
        new AssemblyNameReference("exlib", new Version(exlib))
      );
    // A library of another name whose version is below exlib's.
    module.AssemblyReferences.Add(
      new AssemblyNameReference("otherlib", new Version(0, 1, 0, 0))
    );

    ConstructorInfo baseCtor = baseType.GetConstructors()[0];
    var type = new TypeDefinition(
      ModName,
      baseType.Name,
      Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Class,
      module.ImportReference(baseType)
    );
    module.Types.Add(type);
    var ctor = new MethodDefinition(
      ".ctor",
      Mono.Cecil.MethodAttributes.Public
        | Mono.Cecil.MethodAttributes.HideBySig
        | Mono.Cecil.MethodAttributes.SpecialName
        | Mono.Cecil.MethodAttributes.RTSpecialName,
      module.TypeSystem.Void
    );
    type.Methods.Add(ctor);
    ILProcessor il = ctor.Body.GetILProcessor();
    il.Emit(OpCodes.Ldarg_0);
    foreach (ParameterInfo parameter in baseCtor.GetParameters()) {
      var forwarded = new ParameterDefinition(
        module.ImportReference(parameter.ParameterType)
      );
      ctor.Parameters.Add(forwarded);
      il.Emit(OpCodes.Ldarg, forwarded);
    }
    il.Emit(OpCodes.Call, module.ImportReference(baseCtor));
    il.Emit(OpCodes.Ret);

    using var stream = new MemoryStream();
    assembly.Write(stream);
    return Assembly
      .Load(stream.ToArray())
      .GetType($"{ModName}.{baseType.Name}", throwOnError: true)!;
  }
}

/// <summary>A one-cell multiblock machine that leaves its mode to the base class.</summary>
internal class UnmodedMegablock : BlockEntityMultiblockMachine {
  public readonly List<double> Hours = [];

  protected override void UpdateStructureRotation() => SetStructureAngle(0);

  protected override void OnProductionTick(float dt) =>
    Hours.Add(TickGameHours);

  protected override string GetIncompleteMessage(int missingCount) =>
    $"missing {missingCount}";

  protected override string GetCompleteMessage() => "complete";
}

/// <summary>A block entity that is no machine until a test adds the behaviour.</summary>
internal class PlainHost : BlockEntity { }

/// <summary>A production behaviour for any block entity, recording the hours of each call.</summary>
internal class HostedRecorder(BlockEntity be) : BEBehaviorProductionMachine(be) {
  public readonly List<double> Hours = [];

  protected override void OnProductionTick(float dt) =>
    Hours.Add(TickGameHours);
}

/// <summary>A machine of a mod compiled against an exlib that had no replay ticks as it did there: on its loaded
/// seconds alone. The same machine compiled against 0.9.0 replays.</summary>
public class FastForwardOldModTests {
  #region Fixtures

  private const string Old = "0.8.0.0";
  private const string Current = "0.9.0.0";

  private const double Jump = 8;

  // One replay step a machine second, 120 to the game hour.
  private const int JumpSteps = 960;

  private const double LiveSecondHours = 30.0 / 3600;

  private static readonly BlockPos At = new(0, 5, 0);

  // A chunk of its own, so it is unloaded without the other.
  private static readonly BlockPos Away = new(40, 5, 0);

  private static Block MachineBlock(string? fastForward = null) {
    var block = TestBlocks.Configure(
      new Block(),
      $"test:compiled-{fastForward ?? "none"}",
      97
    );
    if (fastForward != null)
      block.Attributes = new JsonObject(
        new JObject { ["fastForward"] = fastForward }
      );
    return block;
  }

  private static ReplayMachine Place(
    TestWorld w,
    BlockPos pos,
    string exlib,
    string? fastForward = null
  ) {
    var machine = (ReplayMachine)
      CompiledAgainst.New(typeof(ReplayMachine), exlib);
    w.Place(pos, MachineBlock(fastForward), machine);
    w.Initialize(machine);
    return machine;
  }

  private static ReplayMachine MachineAt(TestWorld w, BlockPos pos) =>
    Assert.IsAssignableFrom<ReplayMachine>(w.GetBlockEntity(pos));

  // Jumps the calendar and runs one second of the network listener, then one live tick.
  private static void AssertJump(
    TestWorld w,
    BlockPos pos,
    List<double> hours,
    bool replays
  ) {
    w.FireBlockEntityTicks();
    hours.Clear();

    w.AdvanceHours(Jump);
    w.Tick();

    Assert.Equal(replays ? JumpSteps : 0, hours.Count);
    Assert.Equal(replays ? [pos] : [], w.FastForwardGroupOf(pos));

    hours.Clear();
    w.FireBlockEntityTicks();
    Assert.Equal(LiveSecondHours, Assert.Single(hours), 6);
  }

  #endregion

  #region The version

  // Fails when the comparison takes in 0.9.0.0, reads the minor alone, or takes the version of any reference for
  // exlib's.
  [Theory]
  [InlineData("0.7.0.0", true)]
  [InlineData(Old, true)]
  [InlineData(Current, false)]
  [InlineData("0.10.0.0", false)]
  [InlineData("1.0.0.0", false)]
  [InlineData(null, false)]
  public void A_mod_predates_the_replay_below_exlib_0_9(
    string? exlib,
    bool predates
  ) {
    Type machine = CompiledAgainst.Derive(typeof(ReplayMachine), exlib);

    Assert.Equal(
      exlib,
      machine
        .Assembly.GetReferencedAssemblies()
        .SingleOrDefault(r => r.Name == "exlib")
        ?.Version?.ToString()
    );
    Assert.Equal(predates, FastForwardModes.PredatesReplay(machine));
  }

  #endregion

  #region Missed time

  // Fails when PredatesReplay answers false, so the old machine takes the jump, or true, so the current one does not.
  [Theory]
  [InlineData(Old, false)]
  [InlineData(Current, true)]
  public void A_calendar_jump_replays_only_a_current_machine(
    string exlib,
    bool replays
  ) {
    var w = new TestWorld();
    ReplayMachine machine = Place(w, At, exlib);

    AssertJump(w, At, machine.Hours, replays);
  }

  // Fails when the multiblock base answers its mode without PredatesReplay.
  [Theory]
  [InlineData(Old, false)]
  [InlineData(Current, true)]
  public void A_calendar_jump_replays_only_a_current_multiblock(
    string exlib,
    bool replays
  ) {
    var w = new TestWorld();
    var machine = (UnmodedMegablock)
      CompiledAgainst.New(typeof(UnmodedMegablock), exlib);
    w.Place(
      At,
      TestBlocks.Configure(new Block(), "exlib:testmega-n", 1),
      machine
    );
    w.Attach(machine);
    ExBlockDef def = ExBlockDef
      .Create("exlib", "testmega")
      .Multiblock(b => b.Number("exlib:testmega*", 1).At(0, 0, 0, 1));
    StructureRig.Around(w, machine, def).Complete();

    AssertJump(w, At, machine.Hours, replays);
  }

  // Fails when either half of the behaviour's test is dropped: the host's assembly, or the behaviour's own.
  [Theory]
  [InlineData(Current, Old, false)]
  [InlineData(Old, Current, false)]
  [InlineData(Current, Current, true)]
  public void A_hosted_behaviour_is_as_old_as_the_older_of_the_two(
    string hostExlib,
    string behaviourExlib,
    bool replays
  ) {
    var w = new TestWorld();
    var host = (PlainHost)CompiledAgainst.New(typeof(PlainHost), hostExlib);
    var process = (HostedRecorder)
      CompiledAgainst.New(typeof(HostedRecorder), behaviourExlib, host);
    host.Behaviors.Add(process);
    w.Place(At, MachineBlock(), host);
    w.Initialize(host);

    AssertJump(w, At, process.Hours, replays);
  }

  // Fails when PredatesReplay answers false, so the reloaded machine makes eight hours of goods at once.
  [Theory]
  [InlineData(Old, 0)]
  [InlineData(Current, JumpSteps)]
  public void The_hours_a_chunk_was_away_replay_only_a_current_machine(
    string exlib,
    int steps
  ) {
    var w = new TestWorld();
    ReplayMachine machine = Place(w, At, exlib);
    w.FireBlockEntityTicks();

    w.UnloadChunkAt(At, unloadEntities: true);
    w.AdvanceHours(Jump);
    w.LoadChunkAt(At);
    ReplayMachine back = MachineAt(w, At);
    w.Tick();

    Assert.NotSame(machine, back);
    Assert.Equal(steps, back.ProductionTicks);
    w.FireBlockEntityTicks();
    Assert.Equal(steps + 1, back.ProductionTicks);
    Assert.Equal(LiveSecondHours, back.Hours[^1], 6);
  }

  #endregion

  #region The declared mode

  // Fails when the age of the assembly wins over the block's attribute.
  [Fact]
  public void An_old_machine_whose_block_says_replay_is_replayed() {
    var w = new TestWorld();
    ReplayMachine machine = Place(w, At, Old, "replay");

    AssertJump(w, At, machine.Hours, replays: true);
  }

  // Fails when "off" is read as the assembly's default, so the machine counts one second of the eight hours.
  [Fact]
  public void An_old_machine_whose_block_says_off_takes_the_span_in_one_tick() {
    var w = new TestWorld();
    ReplayMachine machine = Place(w, At, Old, "off");
    w.FireBlockEntityTicks();
    machine.Hours.Clear();

    w.AdvanceHours(Jump);
    w.Tick();
    w.FireBlockEntityTicks();

    Assert.Equal(Jump, Assert.Single(machine.Hours), 6);
  }

  // Fails when a word the attribute does not know reads as "replay" whatever the assembly.
  [Theory]
  [InlineData(Old, false)]
  [InlineData(Current, true)]
  public void An_unknown_word_leaves_the_mode_to_the_assembly(
    string exlib,
    bool replays
  ) {
    var w = new TestWorld();
    ReplayMachine machine = Place(w, At, exlib, "sometimes");

    AssertJump(w, At, machine.Hours, replays);
  }

  #endregion

  #region The live tick

  // Fails when the clamp is left out of the Loaded tick, or taken on a current machine too.
  [Theory]
  [InlineData(Old, 2)]
  [InlineData(Current, 30)]
  public void A_long_tick_is_clamped_only_on_an_old_machine(
    string exlib,
    int seconds
  ) {
    var w = new TestWorld();
    ReplayMachine machine = Place(w, At, exlib, "loaded");

    w.FireBlockEntityTicks(30f);

    Assert.Equal(seconds * LiveSecondHours, Assert.Single(machine.Hours), 6);
  }

  #endregion

  #region A world saved under 0.9.0

  // Fails when PredatesReplay answers false, so the old machine stands frozen for a cell that is not loaded, or when
  // a machine that runs only while loaded writes the keys back.
  [Theory]
  [InlineData(Old, false)]
  [InlineData(Current, true)]
  public void Saved_fast_forward_keys_hold_only_a_current_machine(
    string exlib,
    bool held
  ) {
    var w = new TestWorld();
    Place(w, At, exlib);
    w.UnloadChunkAt(Away);
    w.AdvanceHours(Jump);

    w.Reload(
      At,
      tree => {
        tree.SetDouble("pm_lastHours", 0.0);
        tree["ff_portsOff"] = new IntArrayAttribute([40, 0, 0]);
        tree["ff_peersOff"] = new IntArrayAttribute([40, 0, 0]);
      }
    );
    ReplayMachine back = MachineAt(w, At);
    w.Tick();
    w.FireBlockEntityTicks();

    Assert.Equal(held, FastForward.IsFrozen(w.World, At));
    Assert.Equal(held ? 0 : 1, back.ProductionTicks);

    var saved = new TreeAttribute();
    back.ToTreeAttributes(saved);
    Assert.Equal(held, saved.HasAttribute("pm_lastHours"));
    Assert.Equal(held, saved.HasAttribute("ff_portsOff"));
    Assert.Equal(held, saved.HasAttribute("ff_peersOff"));
  }

  // Fails when a saved peer that is no member any more keeps the group frozen after its chunk has loaded, or when the
  // old machine is still a member of the group.
  [Theory]
  [InlineData(Old, 1)]
  [InlineData(Current, 2)]
  public void A_current_machine_goes_on_once_its_saved_old_peer_has_loaded(
    string peerExlib,
    int members
  ) {
    var w = new TestWorld();
    Place(w, At, Current);
    Place(w, Away, peerExlib);
    w.UnloadChunkAt(Away, unloadEntities: true);
    w.Networks.FastForward.Remove(Away);
    w.Reload(
      At,
      tree => tree["ff_peersOff"] = new IntArrayAttribute([40, 0, 0])
    );
    ReplayMachine back = MachineAt(w, At);
    w.AdvanceHours(1);
    w.Tick();

    Assert.True(FastForward.IsFrozen(w.World, At));
    Assert.Equal(0, back.ProductionTicks);

    w.LoadChunkAt(Away);
    w.Tick();

    Assert.False(FastForward.IsFrozen(w.World, At));
    Assert.Equal(members, w.FastForwardGroupOf(At).Count);
    Assert.InRange(back.ProductionTicks, 119, 120);
    int replayed = back.ProductionTicks;
    w.FireBlockEntityTicks();
    Assert.Equal(replayed + 1, back.ProductionTicks);
  }

  #endregion
}
