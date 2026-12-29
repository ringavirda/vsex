using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Covers the thermal kit through <see cref="KitFurnace"/>, on the mains of
/// <see cref="AirPortTests"/>.</summary>
public class KitFurnaceTests {
  #region Fixtures

  private const string Coke = "game:coke";
  private const string Ore = "game:ore-iron";
  private const string Iron = "game:ingot-iron";

  private sealed class Sink : BlockEntity, ILiquidMetalSink {
    public int Received;

    // Units accepted of one offer.
    public int Takes = int.MaxValue;

    public bool CanReceiveAny => true;

    public bool CanReceive(ItemStack key) => true;

    public void BeginFill(Vec3d hitPosition) { }

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) {
      int taken = Math.Min(amount, Takes);
      Received += taken;
      amount -= taken;
    }

    public void OnPourOver() { }
  }

  private static AirPortTests.Scene Scene() {
    var scene = new AirPortTests.Scene();
    scene.World.RegisterItem(Coke, burnTemperature: 1300f, burnDuration: 40f);
    scene.World.RegisterItem(Ore);
    scene.World.RegisterItem(Iron, 1500f);
    return scene;
  }

  private static KitFurnace Stand(
    AirPortTests.Scene scene,
    BlockPos pos,
    int fuel = 12
  ) {
    var furnace = new KitFurnace { Pos = pos };
    var bed = new BEBehaviorFuelBed(furnace);
    furnace.Behaviors.Add(bed);
    furnace.Behaviors.Add(new KitElement(furnace));
    Block block = TestBlocks.Configure(new Block(), "kit:furnace", 11);
    scene.World.Place(pos, block, furnace);
    scene.World.Attach(furnace);
    bed.Initialize(scene.World.Api, new JsonObject(new JObject()));
    Item coke = scene.World.World.GetItem(new AssetLocation(Coke));
    bed.TryAdd(new ItemStack(coke, fuel), fuel);
    return furnace;
  }

  private static KitElement Element(KitFurnace furnace) =>
    furnace.GetBehavior<KitElement>();

  private static BEBehaviorFuelBed Bed(KitFurnace furnace) =>
    furnace.GetBehavior<BEBehaviorFuelBed>();

  // Quarter-hour steps, each after one second of the blower.
  private static void Blow(
    AirPortTests.Scene scene,
    KitFurnace furnace,
    int steps
  ) {
    for (int i = 0; i < steps; i++) {
      scene.Second(300f);
      furnace.Step(1f, 0.25f);
    }
  }

  #endregion

  // Fails with the air taken not asked for.
  [Fact]
  public void It_heats_on_a_blowers_main_and_cools_without() {
    AirPortTests.Scene scene = Scene();
    KitFurnace blown = Stand(scene, new(1, 1, 0));
    KitFurnace dead = Stand(scene, new(1, 1, 9));
    blown.Load(Coke, 8);
    dead.Load(Coke, 8);
    Assert.True(blown.TryLight());
    Assert.True(dead.TryLight());
    dead.Heat.Raise(620f);

    Blow(scene, blown, 4);
    dead.Step(1f, 0.25f);

    Assert.Equal(620f, blown.Heat.Temperature, 0.01f);
    Assert.Equal(595f, dead.Heat.Temperature, 0.01f);
  }

  // Fails with the charge not asked for at the light.
  [Fact]
  public void An_empty_one_does_not_light() {
    KitFurnace furnace = Stand(Scene(), new(1, 1, 0));

    Assert.False(furnace.TryLight());
    Assert.False(furnace.Lit);
  }

  // Fails with a lit furnace heating an empty shaft.
  [Fact]
  public void A_lit_one_whose_charge_is_gone_cools() {
    AirPortTests.Scene scene = Scene();
    KitFurnace furnace = Stand(scene, new(1, 1, 0));
    furnace.Load(Coke, 4);
    furnace.TryLight();
    furnace.Heat.Raise(620f);
    furnace.Shaft.At(0, 0)!.Take(4);

    Blow(scene, furnace, 1);

    Assert.True(furnace.Lit);
    Assert.Equal(595f, furnace.Heat.Temperature, 0.01f);
  }

  // Fails with the bed not among the sources, or the fire left lit with nothing to burn.
  [Fact]
  public void It_burns_its_bed_and_goes_out_when_the_bed_is_empty() {
    AirPortTests.Scene scene = Scene();
    KitFurnace furnace = Stand(scene, new(1, 1, 0), 2);
    furnace.Load(Coke, 8);
    Assert.True(furnace.TryLight());
    Assert.True(Bed(furnace).Lit);

    Blow(scene, furnace, 2);
    Assert.Equal(0, Bed(furnace).Units);
    Assert.True(furnace.Lit);
    Blow(scene, furnace, 1);

    Assert.False(furnace.Lit);
    Assert.False(Bed(furnace).Lit);
    Assert.Equal(295f, furnace.Heat.Temperature, 0.01f);
  }

  // Fails with a source of the author's own left out of the sources.
  [Fact]
  public void A_source_of_the_authors_own_lights_it_with_an_empty_bed() {
    AirPortTests.Scene scene = Scene();
    KitFurnace furnace = Stand(scene, new(1, 1, 0), 0);
    furnace.Load(Coke, 8);
    Assert.False(furnace.TryLight());
    Element(furnace).Powered = true;

    Assert.True(furnace.TryLight());
    Blow(scene, furnace, 4);

    Assert.True(Element(furnace).Glowing);
    Assert.Equal(620f, furnace.Heat.Temperature, 0.01f);
  }

  // Fails with the charge not taken from the bottom, fuel counted as metal, or the pour not taken off.
  [Fact]
  public void The_charge_comes_down_and_the_open_tap_pours_it() {
    AirPortTests.Scene scene = Scene();
    var sink = new Sink { Pos = new(1, 1, -1) };
    scene.World.Place(
      sink.Pos,
      TestBlocks.Configure(new Block(), "kit:sink", 12),
      sink
    );
    KitFurnace furnace = Stand(scene, new(1, 1, 0));
    furnace.Load(Coke, 2);
    furnace.Load(Ore, 4);
    furnace.TryLight();
    furnace.Heat.Raise(1100f);

    Blow(scene, furnace, 1);
    Assert.Equal(2, furnace.Melted);
    Assert.Equal(2, furnace.Shaft.TotalUnits);
    Assert.Equal(0, sink.Received);

    furnace.OpenTap();
    Blow(scene, furnace, 1);

    Assert.Equal(4, sink.Received);
    Assert.Equal(0, furnace.Melted);
    Assert.Equal(0, furnace.Shaft.TotalUnits);
  }

  // Fails with the charge coming down below the melting heat.
  [Fact]
  public void A_cold_charge_stays_where_it_is() {
    AirPortTests.Scene scene = Scene();
    KitFurnace furnace = Stand(scene, new(1, 1, 0));
    furnace.Load(Ore, 8);
    furnace.TryLight();

    Blow(scene, furnace, 4);

    Assert.Equal(8, furnace.Shaft.TotalUnits);
    Assert.Equal(0, furnace.Melted);
  }

  // Fails with the port not closed.
  [Fact]
  public void A_removed_one_leaves_the_main() {
    AirPortTests.Scene scene = Scene();
    KitFurnace furnace = Stand(scene, new(1, 1, 0));
    Blow(scene, furnace, 2);
    Assert.Equal(1, BlastMain.ConsumerCount(scene.Main()));

    furnace.OnBlockRemoved();

    Assert.Equal(0, BlastMain.ConsumerCount(scene.Main()));
  }

  // Fails with the heat, the charge, the fire or the melted metal not declared.
  [Fact]
  public void It_survives_a_save() {
    AirPortTests.Scene scene = Scene();
    KitFurnace furnace = Stand(scene, new(1, 1, 0));
    furnace.Load(Coke, 4);
    furnace.Load(Ore, 4);
    furnace.Load(Coke, 2);
    furnace.TryLight();
    Blow(scene, furnace, 4);
    furnace.Heat.Raise(1100f);
    Blow(scene, furnace, 2);
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);

    AirPortTests.Scene after = Scene();
    KitFurnace read = Stand(after, new(1, 1, 0), 0);
    read.FromTreeAttributes(tree, after.World.World);

    Assert.Equal(1200f, read.Heat.Temperature, 0.01f);
    Assert.Equal(2, read.Shaft.TotalUnits);
    Assert.Equal(1, read.Shaft.Round);
    Assert.Equal(Coke, read.Shaft.At(0, 0)!.TopMaterial);
    Assert.True(read.Lit);
    Assert.Equal(4, read.Melted);
    Assert.Equal(6, Bed(read).Units);
  }

  // Fails with the call dropped after a load, a light or a step, a step's comparison leaving out the heat, the
  // charge, the fire or the melted metal, or a call made with nothing changed.
  [Fact]
  public void It_marks_itself_dirty_when_what_it_holds_changes() {
    AirPortTests.Scene scene = Scene();
    var sink = new Sink { Pos = new(1, 1, -1) };
    scene.World.Place(
      sink.Pos,
      TestBlocks.Configure(new Block(), "kit:sink", 12),
      sink
    );
    BlockPos pos = new(1, 1, 0);
    KitFurnace furnace = Stand(scene, pos, 0);
    // A fuel bed marks the entity itself.
    furnace.Behaviors.Remove(Bed(furnace));
    void Marked(bool marked, Action act) {
      scene.World.Accessor.ClearReceivedCalls();
      act();
      if (marked)
        scene.World.Accessor.Received().MarkBlockEntityDirty(pos);
      else
        scene.World.Accessor.DidNotReceive().MarkBlockEntityDirty(pos);
    }

    Marked(false, () => furnace.TryLight());
    Marked(false, () => furnace.Step(1f, 0.25f));
    Marked(true, () => furnace.Load(Coke, 8));
    Element(furnace).Powered = true;
    Marked(true, () => furnace.TryLight());
    Element(furnace).Powered = false;
    // The fire alone.
    Marked(true, () => furnace.Step(1f, 0.25f));
    Assert.False(furnace.Lit);

    Element(furnace).Powered = true;
    furnace.TryLight();
    Marked(true, () => Blow(scene, furnace, 1));
    Assert.Equal(170f, furnace.Heat.Temperature, 0.01f);

    // The charge alone: coke coming down at the fire's own heat.
    furnace.Heat.Raise(1200f);
    Marked(true, () => Blow(scene, furnace, 1));
    Assert.Equal(1200f, furnace.Heat.Temperature, 0.01f);
    Assert.Equal(4, furnace.Shaft.TotalUnits);

    // The melted metal alone: a cold, unlit furnace pouring what it holds.
    furnace.Shaft.At(0, 0)!.Take(4);
    furnace.Load(Ore, 4);
    Blow(scene, furnace, 1);
    Element(furnace).Powered = false;
    furnace.Step(1f, 1000f);
    furnace.OpenTap();
    sink.Takes = 2;
    // The first pour starts the stream, which marks the entity itself.
    furnace.Step(1f, 0.25f);
    Assert.Equal(2, furnace.Melted);
    Marked(true, () => furnace.Step(1f, 0.25f));
    Assert.Equal(0, furnace.Melted);
  }

  // Fails with a member the fixture uses made internal: the tests see internals, an outside author does not.
  [Fact]
  public void The_furnace_compiles_outside_the_friend_assemblies() {
    string source = Path.Combine(
      RepoPaths.Root,
      "lib",
      "tests",
      "ExpandedLib.Tests",
      "Support",
      "Rigs",
      "KitFurnace.cs"
    );
    IEnumerable<string> platform = (
      (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!
    ).Split(Path.PathSeparator);
    string[] libraries =
    [
      typeof(ExBlockEntity).Assembly.Location,
      typeof(HeatBody).Assembly.Location,
      typeof(Block).Assembly.Location,
      typeof(ILiquidMetalSink).Assembly.Location,
    ];

    var compilation = CSharpCompilation.Create(
      "KitAuthor",
      [CSharpSyntaxTree.ParseText(File.ReadAllText(source))],
      platform
        .Concat(libraries)
        .DistinctBy(Path.GetFileName)
        .Select(path => MetadataReference.CreateFromFile(path)),
      new CSharpCompilationOptions(
        OutputKind.DynamicallyLinkedLibrary,
        nullableContextOptions: NullableContextOptions.Enable
      )
    );

    Assert.Empty(
      compilation
        .GetDiagnostics()
        .Where(d => d.Severity == DiagnosticSeverity.Error)
    );
  }
}
