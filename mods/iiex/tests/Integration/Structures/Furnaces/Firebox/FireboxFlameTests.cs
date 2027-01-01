using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The firebox furnaces' flame, sparks and smoke over the stack, and the lit and damper state a client holds to draw them.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FireboxFlameTests {
  internal static List<SimpleParticleProperties> Spawned(StructureRig rig) =>
    [
      .. rig
        .World.World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => c.GetArguments()[0])
        .OfType<SimpleParticleProperties>(),
    ];

  internal static (
    BlockEntityPuddlingFurnace Furnace,
    StructureRig Rig
  ) Puddler(bool lit = true) {
    (BlockEntityPuddlingFurnace furnace, StructureRig rig) =
      FireboxTickTests.LoadedPuddler();
    ReflectionHelpers.SetField(
      furnace,
      "_state",
      lit ? FurnaceState.Firing : FurnaceState.Idle
    );
    return (furnace, rig);
  }

  internal static void SetDamper(BlockEntityPuddlingFurnace furnace, bool open) {
    var damper = new BlockEntityPuddlingTop();
    if (open)
      damper.Toggle();
    ReflectionHelpers.SetField(furnace, "<Cap>k__BackingField", damper);
  }

  private static float SmokeQuantity(
    BlockEntityFireboxFurnace furnace,
    StructureRig rig
  ) {
    rig.World.World.ClearReceivedCalls();
    furnace.EmitFlame();
    return Spawned(rig)
      .Where(p => p.Color == ExParticles.Smoke)
      .Sum(p => p.AddQuantity);
  }

  private static float SmokeQuantity(
    BlockEntityPuddlingFurnace furnace,
    StructureRig rig,
    float heat
  ) {
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", heat);
    rig.World.World.ClearReceivedCalls();
    furnace.EmitFlame();
    return Spawned(rig)
      .Where(p => p.Color == ExParticles.Smoke)
      .Sum(p => p.AddQuantity);
  }

  private static float SparkQuantity(
    BlockEntityPuddlingFurnace furnace,
    StructureRig rig,
    float heat
  ) {
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", heat);
    rig.World.World.ClearReceivedCalls();
    furnace.EmitFlame();
    SimpleParticleProperties sparks = Spawned(rig)
      .Single(p => p.Color == ExParticles.Ember);
    return sparks.MinQuantity + sparks.AddQuantity;
  }

  // Fails when the flame or the stack smoke is spawned at its old large size (mutant: PlumeQuads.Cap dropped
  // from BlockEntityFireboxFurnace.Spawn).
  [Fact]
  public void The_flame_and_the_stack_smoke_are_small_quads() {
    var (furnace, rig) = Puddler();
    SetDamper(furnace, open: true);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 900f);

    furnace.EmitFlame();

    List<SimpleParticleProperties> quads =
    [
      .. Spawned(rig)
        .Where(p =>
          p.Color == ExParticles.GlowSpark || p.Color == ExParticles.Smoke
        ),
    ];
    Assert.Contains(quads, p => p.Color == ExParticles.GlowSpark);
    Assert.Contains(quads, p => p.Color == ExParticles.Smoke);
    Assert.All(
      quads,
      p => Assert.True(p.MaxSize <= ExParticles.MaxPlumeQuadSize)
    );
  }

  // Fails when the door flicker is spawned at its old large size (mutant: PlumeQuads.Cap dropped from
  // BlockEntityPuddlingFurnace.FlickerAtDoor) or at all with the doors shut (mutant: the door guard dropped).
  [Fact]
  public void The_door_flicker_is_small_quads_and_only_at_an_open_door() {
    var (furnace, rig) = Puddler();
    PuddlingHearth bed = FireboxTickTests.ChargedBed(rig, furnace);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);
    Assert.True(bed.MeltDown(1f));
    ReflectionHelpers.SetField(bed, "_carbon", 0.5f);
    Assert.Equal(BathPhase.Boil, bed.Phase);
    rig.World.World.ClearReceivedCalls();

    ReflectionHelpers.Invoke(furnace, "FlickerAtDoor");
    Assert.Empty(Spawned(rig));

    furnace.ToggleMain();
    ReflectionHelpers.Invoke(furnace, "FlickerAtDoor");

    SimpleParticleProperties flicker = Assert.Single(Spawned(rig));
    Assert.True(flicker.MaxSize <= ExParticles.MaxPlumeQuadSize);
  }

  // Fails when the flame is thrown while the fire is out (mutant: the IsLit guard removed from EmitFlame).
  [Fact]
  public void An_unlit_furnace_shows_no_flame_and_no_smoke() {
    var (furnace, rig) = Puddler(lit: false);

    furnace.EmitFlame();

    Assert.Empty(Spawned(rig));
  }

  // Fails when the smoke ignores a door standing open at the client, which never scans (mutant: Venting reading Door alone).
  [Fact]
  public void An_open_work_door_lightens_the_smoke_without_a_scan() {
    var hearth = new BlockEntityHeatingFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      hearth,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      new BlockPos(0, 16, 0),
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    FurnaceLayoutRig.LoadFireboxes(
      rig,
      hearth,
      FuelBedText.DefaultCellCapacity
    );
    var door = new BlockEntityChargeDoor();
    var local = (Vec3i)ReflectionHelpers.GetProperty(hearth, "DoorCell")!;
    var cell = (BlockPos)ReflectionHelpers.Invoke(hearth, "GlobalOf", [local])!;
    door.Pos = cell.Copy();
    rig.Occupy(
      cell,
      TestBlocks.Configure(new Block(), "iiex:furnace-chargedoor-n", 800),
      door
    );
    ReflectionHelpers.SetField(hearth, "<Door>k__BackingField", null);
    ReflectionHelpers.SetField(hearth, "_state", FurnaceState.Firing);
    ReflectionHelpers.SetProperty(hearth, "_internalTemp", 900f);
    Assert.False((bool)ReflectionHelpers.GetProperty(hearth, "Venting")!);
    float shut = SmokeQuantity(hearth, rig);

    ReflectionHelpers.SetProperty(door, "MainOpen", true);

    Assert.True((bool)ReflectionHelpers.GetProperty(hearth, "Venting")!);
    Assert.True(SmokeQuantity(hearth, rig) < shut);
  }

  // Fails when the server asks for flame it never draws (mutant: the client-side guard dropped from Initialize).
  [Fact]
  public void The_server_registers_no_flame_listener() {
    var (furnace, rig) = Puddler();
    rig.World.Api.Event.ClearReceivedCalls();

    furnace.Initialize(rig.World.Api);

    Assert.DoesNotContain(
      rig.World.Api.Event.ReceivedCalls(),
      c =>
        c.GetMethodInfo().Name == nameof(IEventAPI.RegisterGameTickListener)
        && c.GetArguments().Contains(150)
    );
  }

  private static List<SimpleParticleProperties> StackSmoke(
    BlockEntityPuddlingFurnace furnace,
    StructureRig rig,
    bool open
  ) {
    SetDamper(furnace, open);
    rig.World.World.ClearReceivedCalls();
    furnace.EmitFlame();
    return
    [
      .. Spawned(rig)
        .Where(p =>
          p.Color == ExParticles.Smoke
          || p.Color == BlockEntityFireboxFurnace.DampedSmoke
        ),
    ];
  }

  // Fails when the shut stack smokes in the open one's colour (mutant: color held at ExParticles.Smoke), in more quads
  // (mutant: share4 doubled while shut), or from the lifted plate's height (mutant: DamperPlateLiftM added while shut).
  [Fact]
  public void A_shut_damper_smokes_dark_round_the_resting_plate_in_no_more_quads() {
    var (furnace, rig) = Puddler();
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1470f);
    double floor = rig.Cell(3, 12, -1).Y;
    double half = BlockEntityFireboxFurnace.DamperPlateHalfWidthM;
    BlockPos top = rig.Cell(3, 11, -1);

    List<SimpleParticleProperties> open = StackSmoke(furnace, rig, open: true);
    List<SimpleParticleProperties> shut = StackSmoke(furnace, rig, open: false);

    Assert.All(open, p => Assert.Equal(ExParticles.Smoke, p.Color));
    Assert.Equal(4, shut.Count);
    Assert.All(
      shut,
      p => {
        Assert.Equal(BlockEntityFireboxFurnace.DampedSmoke, p.Color);
        Assert.Equal(
          floor + BlockEntityFireboxFurnace.DamperPlateRestM,
          p.MinPos.Y,
          6
        );
        double x = p.MinPos.X + p.AddPos.X / 2 - (top.X + 0.5);
        double z = p.MinPos.Z + p.AddPos.Z / 2 - (top.Z + 0.5);
        Assert.True(
          System.Math.Max(System.Math.Abs(x), System.Math.Abs(z)) > half
        );
      }
    );
    Assert.True(
      shut.Sum(p => p.MinQuantity + p.AddQuantity)
        <= open.Sum(p => p.MinQuantity + p.AddQuantity) + 1e-4f
    );
    Assert.True(
      shut.Max(p => p.MinVelocity.Y + p.AddVelocity.Y)
        < open.Max(p => p.MinVelocity.Y + p.AddVelocity.Y)
    );
  }

  // Fails when the shut stack smokes over a dead fire (mutant: the IsLit guard removed from EmitFlame).
  [Fact]
  public void A_shut_damper_over_a_dead_fire_smokes_nothing() {
    var (furnace, rig) = Puddler(lit: false);

    Assert.Empty(StackSmoke(furnace, rig, open: false));
  }

  // Fails when the smoke ignores the draught (mutant: quantity held at a constant in EmitFlame).
  [Fact]
  public void A_stronger_draught_sends_up_more_smoke() {
    var (furnace, rig) = Puddler();
    SetDamper(furnace, open: true);

    float cold = SmokeQuantity(furnace, rig, 20f);
    float hot = SmokeQuantity(furnace, rig, 900f);

    Assert.True(hot > cold, $"{hot} vs {cold}");
  }

  // Fails when a firebox quad collides with terrain (mutant: WithTerrainCollision dropped from PlumeQuads.Spawn).
  [Fact]
  public void The_flame_and_smoke_quads_pass_through_terrain() {
    var (furnace, rig) = Puddler();
    SetDamper(furnace, open: true);

    furnace.EmitFlame();

    var quads = Spawned(rig)
      .Where(p =>
        p.Color == ExParticles.GlowSpark || p.Color == ExParticles.Smoke
      )
      .ToList();
    Assert.Contains(quads, p => p.Color == ExParticles.GlowSpark);
    Assert.Contains(quads, p => p.Color == ExParticles.Smoke);
    Assert.All(quads, p => Assert.False(p.WithTerrainCollision));
  }

  // Fails when the sparks ignore the draught (mutant: FireSparks passed 0 air in EmitFlame).
  [Fact]
  public void A_stronger_draught_throws_more_sparks_off_the_coal() {
    var (furnace, rig) = Puddler();
    SetDamper(furnace, open: true);

    float cold = SparkQuantity(furnace, rig, 20f);
    float hot = SparkQuantity(furnace, rig, 900f);

    Assert.True(hot > cold, $"{hot} vs {cold}");
  }

  // Fails when the open damper's smoke starts at the plate's edge (mutant: the shut plate's strips while open).
  [Fact]
  public void Smoke_leaves_round_the_open_damper_plate_not_through_it() {
    var (furnace, rig) = Puddler();
    SetDamper(furnace, open: true);
    BlockPos top = rig.Cell(3, 11, -1);

    furnace.EmitFlame();

    List<SimpleParticleProperties> smoke =
    [
      .. Spawned(rig).Where(p => p.Color == ExParticles.Smoke),
    ];
    double floor = top.Y + 1;
    double underside =
      floor
      + BlockEntityFireboxFurnace.DamperPlateRestM
      + BlockEntityFireboxFurnace.DamperPlateLiftM;
    Assert.Equal(4, smoke.Count);
    Assert.All(
      smoke,
      p => {
        Assert.InRange(p.MinPos.X, top.X, top.X + 1);
        Assert.InRange(p.MinPos.X + p.AddPos.X, top.X, top.X + 1);
        Assert.InRange(p.MinPos.Z, top.Z, top.Z + 1);
        Assert.InRange(p.MinPos.Z + p.AddPos.Z, top.Z, top.Z + 1);
        Assert.InRange(p.MinPos.Y, floor, underside);
        Assert.InRange(p.MinPos.Y + p.AddPos.Y, floor, underside);
      }
    );
    Assert.Equal(
      BlockFacing.HORIZONTALS.Select(f => f.Code).Order(),
      smoke.Select(p => GapVentTests.SideOf(p).Code).Order()
    );
  }

  // Fails when a stack with no damper loses its smoke, throws it from the ring (mutant: the no-damper branch
  // removed, so the ring is always used) or starts it at another height (mutant: 1 in EmitFlame's rim changed to 0.6).
  [Fact]
  public void A_stack_with_no_damper_smokes_from_the_bore() {
    var (furnace, rig) = Puddler();
    BlockPos top = rig.Cell(3, 11, -1);
    rig.World.Accessor.SetBlock(0, rig.Cell(3, 12, -1));
    ReflectionHelpers.SetField(furnace, "<Cap>k__BackingField", null);

    furnace.EmitFlame();

    SimpleParticleProperties smoke = Spawned(rig)
      .First(p => p.Color == ExParticles.Smoke);
    Assert.Equal(
      furnace
        .CellsWithRole(FurnaceCellRoles.Flue)
        .Where(c => c.X == top.X && c.Z == top.Z)
        .Min(c => c.Y),
      smoke.MinPos.Y,
      3
    );
    Assert.Equal(
      top.Y + 1 - PlumeQuads.BoreDepth,
      smoke.MinPos.Y + smoke.AddPos.Y,
      3
    );
    Assert.InRange(smoke.MinPos.X, top.X, top.X + 1);
    Assert.InRange(smoke.MinPos.Z, top.Z, top.Z + 1);
  }

  // Fails when the client finds its damper only through the server's outlet scan (mutant: DamperOpen reading Cap alone) or the fire state stays off the synced tree.
  [Fact]
  public void The_client_holds_the_lit_and_damper_state() {
    var (furnace, rig) = Puddler();
    BlockPos over = rig.Cell(3, 12, -1);
    rig.World.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    ExBlockDef def = BlockPuddlingTop.Definitions("iiex").Single();
    Block block = rig.World.DefineBlock(
      def,
      DefinitionCodes.Expand(def).First()
    );
    rig.World.Accessor.SetBlock(block.Id, over);
    var damper = (BlockEntityPuddlingTop)rig.World.GetBlockEntity(over)!;
    ClientTwin[] twins = ClientTwin.Stand(rig.World, furnace, damper);
    ClientTwin twin = twins[0];
    var shown = (BlockEntityPuddlingFurnace)twin.Twin;
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Idle);
    furnace.MarkDirty();
    twin.Sync();
    Assert.False((bool)ReflectionHelpers.GetProperty(shown, "IsLit")!);
    Assert.False((bool)ReflectionHelpers.GetProperty(shown, "DamperOpen")!);

    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);
    damper.Toggle();
    furnace.MarkDirty();
    damper.MarkDirty();
    Assert.True(twin.Sync());
    Assert.True(twins[1].Sync());

    Assert.True((bool)ReflectionHelpers.GetProperty(shown, "IsLit")!);
    Assert.True((bool)ReflectionHelpers.GetProperty(shown, "DamperOpen")!);
  }
}
