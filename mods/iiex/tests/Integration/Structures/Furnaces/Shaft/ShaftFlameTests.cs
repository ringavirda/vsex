using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where a shaft furnace's flame leaves: the open door's face and the throat's mouths.</summary>
public class ShaftFlameTests {
  #region The door

  // The horizontal face the door cell's shut leaves reach past, at the block's turn.
  private static BlockFacing FaceTheLeavesOpenTo(CellBoxes door, int angle) {
    Cuboidf[] leaves = ExOrientation.RotateBoxes(door.Doors![0].Shut, angle);
    float x1 = leaves.Min(b => b.X1);
    float x2 = leaves.Max(b => b.X2);
    float z1 = leaves.Min(b => b.Z1);
    float z2 = leaves.Max(b => b.Z2);
    return x2 > 1.01f ? BlockFacing.EAST
      : x1 < -0.01f ? BlockFacing.WEST
      : z2 > 1.01f ? BlockFacing.SOUTH
      : BlockFacing.NORTH;
  }

  // Fails when the burst reads the top's side as its face (mutant: DoorMouthFace as FacingFromSide of the side variant)
  // or a top names another drawn face (mutant: the cupola's DrawnDoorFace WEST).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_cupola_door_burst_leaves_by_the_face_its_door_opens_to(
    string side
  ) {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor();
    var top = (BlockCupolaTop)
      TestBlocks.Configure(
        new BlockCupolaTop(),
        "iiex:furnace-cupolatop-" + side,
        80,
        ("side", side)
      );
    rig.Door!.Block = top;

    Assert.Equal(
      FaceTheLeavesOpenTo(
        LayoutCells.Principal(BlockCupolaTop.Definitions("iiex").Single())!,
        top.StructureAngle
      ),
      rig.Furnace.DoorMouthFace
    );
  }

  // Fails as the cupola's does (mutant: the cold blast top's DrawnDoorFace EAST).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_cold_blast_door_burst_leaves_by_the_face_its_door_opens_to(
    string side
  ) {
    var rig = new ColdBlastFurnaceRig(charge: -1);
    var top = (BlockColdBlastTop)
      TestBlocks.Configure(
        new BlockColdBlastTop(),
        "iiex:furnace-coldblasttop-" + side,
        81,
        ("side", side)
      );
    rig.Hopper.Block = top;

    Assert.Equal(
      FaceTheLeavesOpenTo(
        LayoutCells.Principal(BlockColdBlastTop.Definitions("iiex").Single())!,
        top.StructureAngle
      ),
      rig.Core.DoorMouthFace
    );
  }

  #endregion

  #region The throat

  // The brim's reach from the shaft axis and its height over the cap's feet, in blocks, read off the cap's drawing:
  // the eave is the hinge of a side's pitch.
  private static (float Reach, float Height) Brim() {
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "cupolahat.json"
        )
      )
    );
    JObject side = shape["elements"]!
      .OfType<JObject>()
      .Single(e => (string?)e["name"] == "SideSouth");
    JToken eave = side["children"]!.Single(e => (string?)e["name"] == "Pitch")[
      "rotationOrigin"
    ]!;
    return (((float)eave[2]! - 8f) / 16f, (float)eave[1]! / 16f);
  }

  // Fails when a bare cupola keeps the cap's four mouths (mutant: ThroatMouths without the cap check).
  [Fact]
  public void A_cupola_without_a_cap_has_the_shaft_furnaces_one_mouth() =>
    Assert.Single(
      new CupolaRig(charge: -1).WithTunnelDoor().Furnace.ThroatMouths()
    );

  // A rig whose top part carries the cap.
  internal static CupolaRig Capped(int charge) {
    var rig = new CupolaRig(charge: charge).WithTunnelDoor();
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    rig.Door!.ToTreeAttributes(tree);
    tree.SetBool("cap", true);
    rig.Door.FromTreeAttributes(tree, rig.Structure.World.World);
    CupolaScenes.HoldCap(rig.Structure.World, rig.Door);
    rig.Door.Toggle();
    return rig;
  }

  // Fails when the flame starts at the chimney top (mutant: surface = top.Y), climbs out of the stack (mutant: speed
  // without GapVent.LifeFactor), or the vent is not the drawn brim's (mutant: HatBrimHeight 0.5).
  [Theory]
  [InlineData(-1)]
  [InlineData(0)]
  public void The_cupola_flame_starts_at_the_throat_centre_and_ends_under_the_brim(
    int charge
  ) {
    var (reach, height) = Brim();
    var rig = Capped(charge);
    BlockPos top = (BlockPos)
      ReflectionHelpers.Invoke(
        rig.Furnace,
        "GlobalOf",
        new Vec3i(0, rig.Furnace.ChimneyTopY, 0)
      )!;
    double axisX = top.X + 0.5;
    double axisZ = top.Z + 0.5;

    var mouths = rig.Furnace.ThroatMouths();

    Assert.Equal(BlockEntityCupolaFurnace.HatBrimRadius, reach, 2);
    Assert.Equal(BlockEntityCupolaFurnace.HatBrimHeight, height, 3);
    Assert.Equal(4, mouths.Count);
    foreach (var mouth in mouths) {
      Assert.True(mouth.Min.X <= axisX && axisX <= mouth.Max.X);
      Assert.True(mouth.Min.Z <= axisZ && axisZ <= mouth.Max.Z);
      Assert.True(mouth.Min.Y < top.Y - 1, $"{mouth.Min.Y} under the rim");
      Assert.Equal(0f, mouth.MinVel.X);
      Assert.Equal(0f, mouth.MaxVel.X);
      Assert.Equal(0f, mouth.MinVel.Z);
      Assert.Equal(0f, mouth.MaxVel.Z);
      double end =
        mouth.Max.Y + (mouth.MaxVel.Y * mouth.Life * GapVentTests.ClientLife);
      Assert.InRange(end, top.Y - 0.5, top.Y);
      GapVent vent = mouth.Vent!.Value;
      Assert.Equal(new Vec3d(axisX, top.Y, axisZ), vent.Mouth);
      Assert.Equal(reach, vent.HalfWidth, 2);
      Assert.Equal(height, vent.Underside, 3);
    }
    Assert.Equal(4, mouths.Select(m => m.Vent!.Value.Side).Distinct().Count());
  }

  // Fails when the throat throws sparks (mutant: a FireSparks call back in EmitFlame), or its smoke or flame leaves by
  // another side than the mouth's (mutant: Vented given the next mouth's vent).
  [Fact]
  public void The_cupola_throat_bursts_smoke_along_its_mouth_and_no_sparks() {
    var rig = Capped(-1);
    ReflectionHelpers.SetField(rig.Furnace, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(rig.Furnace, "_lastBurnFrac", 1f);
    var mouth = rig.Furnace.ThroatMouths()[0];
    ReflectionHelpers.SetField(rig.Furnace, "_throatTurn", 0);

    rig.Structure.World.World.ClearReceivedCalls();
    rig.Furnace.EmitFlame();

    var burst = rig
      .Structure.World.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<SimpleParticleProperties>()
      .ToList();
    Assert.DoesNotContain(burst, p => p.Color == ExParticles.Ember);
    SimpleParticleProperties smoke = Assert.Single(
      burst,
      p => p.Color == ExParticles.CoalSmoke
    );
    BlockFacing side = mouth.Vent!.Value.Side;
    Assert.Equal(side, GapVentTests.SideOf(smoke));
    SimpleParticleProperties lick = Assert.Single(
      burst,
      p => p.Color == ExParticles.GlowSpark && GapVentTests.Curved(p)
    );
    Assert.Equal(side, GapVentTests.SideOf(lick));
  }

  private static (double Floor, double Surface, float Life, double Reach) Cold(
    int charge
  ) {
    var rig = new ColdBlastFurnaceRig(charge: charge);
    var mouth = rig.Core.ThroatMouths()[0];
    BlockPos top = (BlockPos)
      ReflectionHelpers.Invoke(
        rig.Core,
        "GlobalOf",
        new Vec3i(0, rig.Core.ChimneyTopY, 0)
      )!;
    double speed = (mouth.MinVel.Y + mouth.MaxVel.Y) / 2f;
    return (top.Y, mouth.Min.Y, mouth.Life, mouth.Min.Y + (speed * mouth.Life));
  }

  // Fails when the flame starts at the chimney top (mutant: ThroatMouths starts at top.Y) or ignores the charge
  // (mutant: the units term dropped from the surface): a fuller shaft lifts the mouth by its units over a block's.
  [Fact]
  public void The_cold_blast_flame_starts_at_the_stock_surface_of_the_throat() {
    var empty = new ColdBlastFurnaceRig(charge: -1);
    var full = new ColdBlastFurnaceRig(charge: 0);
    var (centreX, centreZ) = (0, 0);
    int units = full.Core.ShaftColumns[(centreX, centreZ)].TotalUnits;
    Assert.True(units > 0);

    double lift =
      full.Core.ThroatMouths()[0].Min.Y - empty.Core.ThroatMouths()[0].Min.Y;

    Assert.Equal((double)units / full.Core.ChargeUnitsPerBlock, lift, 3);
    var (top, surface, _, _) = Cold(0);
    Assert.True(surface < top - 1, $"{surface} under the chimney top {top}");
  }

  // Fails when the flame dies in the shaft or climbs past the rim (mutant: the rise taken to top.Y + 1 as before, or
  // to the surface alone), at either fill.
  [Theory]
  [InlineData(-1)]
  [InlineData(0)]
  public void The_cold_blast_flame_stops_at_the_chimney_rim(int charge) {
    var (top, _, _, reach) = Cold(charge);

    Assert.Equal(31, top);
    Assert.Equal(top, reach, 1);
  }

  // Fails when the throat throws embers (mutant: FireSparks back in EmitFlame), the quads are large (mutant:
  // PlumeQuads.Cap dropped), or the smoke starts over the stock (mutant: Plume given a depth of 2.5).
  [Fact]
  public void The_cold_blast_burst_is_large_flame_and_smoke_with_no_embers() {
    var rig = new ColdBlastFurnaceRig(charge: 0);
    ReflectionHelpers.SetField(rig.Core, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(rig.Core, "_lastBurnFrac", 1f);
    double surface = rig.Core.ThroatMouths()[0].Min.Y;

    rig.World.World.ClearReceivedCalls();
    rig.Core.EmitFlame();

    var burst = rig
      .World.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<SimpleParticleProperties>()
      .ToList();
    Assert.DoesNotContain(burst, p => p.Color == ExParticles.Ember);
    SimpleParticleProperties flame = Assert.Single(
      burst,
      p => p.Color == ExParticles.GlowSpark
    );
    Assert.True(flame.MaxSize <= ExParticles.MaxPlumeQuadSize);
    Assert.True(flame.MinQuantity + flame.AddQuantity >= 24f);
    SimpleParticleProperties[] smoke =
    [
      .. burst.Where(p => p.Color == ExParticles.CoalSmoke),
    ];
    Assert.Equal(2, smoke.Length);
    Assert.Equal(surface, smoke[0].MinPos.Y, 3);
    Assert.All(smoke, p => Assert.True(p.MinVelocity.Y > 0f));
    Assert.All(
      smoke,
      p => Assert.True(p.MaxSize <= ExParticles.MaxPlumeQuadSize)
    );
    Assert.True(smoke.Sum(p => p.MinQuantity + p.AddQuantity) >= 10f);
    Assert.Equal(2, burst.Count(p => p.Color == ExParticles.Smoke));
  }

  // Fails when the throat burst keeps a floor under its quantity (mutant: Math.Max(2f, ...) back on the flame or
  // Math.Max(1f, ...) on the plume) or flames while the burn is 0 (mutant: the burn <= 0 return dropped).
  [Fact]
  public void The_cold_blast_burst_follows_the_burn_down_to_nothing() {
    var rig = new ColdBlastFurnaceRig(charge: 0);
    ReflectionHelpers.SetField(rig.Core, "<BlownIn>k__BackingField", true);

    List<SimpleParticleProperties> Burst(float burn) {
      ReflectionHelpers.SetField(rig.Core, "_lastBurnFrac", burn);
      rig.World.World.ClearReceivedCalls();
      rig.Core.EmitFlame();
      return rig
        .World.World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => c.GetArguments()[0])
        .OfType<SimpleParticleProperties>()
        .Where(p =>
          p.Color == ExParticles.GlowSpark
          || p.Color == ExParticles.CoalSmoke
          || p.Color == ExParticles.Smoke
        )
        .ToList();
    }

    Assert.Empty(Burst(0f));
    List<SimpleParticleProperties> faint = Burst(0.05f);
    List<SimpleParticleProperties> full = Burst(1f);
    Assert.NotEmpty(faint);
    foreach (SimpleParticleProperties p in faint) {
      SimpleParticleProperties same = full.First(q => q.Color == p.Color);
      Assert.True(p.MinQuantity < same.MinQuantity / 4f);
    }
  }

  // Fails when the air burst leaves the chimney top (mutant: the air box from ChimneyTopY) and not the stock
  // surface of the half-charged shaft, or the air quads pass the cap (mutant: size 2.5).
  [Fact]
  public void The_air_burst_leaves_the_throat_mouth_at_the_stock_surface() {
    var rig = new ColdBlastFurnaceRig(charge: 0);
    ReflectionHelpers.SetField(rig.Core, "_blastPassing", true);
    var mouth = rig.Core.ThroatMouths()[0];
    var (top, _, _, _) = Cold(0);
    Assert.True(mouth.Min.Y < top - 1);

    rig.World.World.ClearReceivedCalls();
    rig.Core.EmitFlame();

    SimpleParticleProperties air = rig
      .World.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<SimpleParticleProperties>()
      .Single(p => p.Color == ExParticles.AirTint && !Leaves(p, top));
    Assert.Equal(mouth.Min.Y, air.MinPos.Y, 3);
    Assert.Equal(mouth.Max.Y, air.MinPos.Y + air.AddPos.Y, 3);
    Assert.True(air.MaxSize <= ExParticles.MaxPlumeQuadSize);
    float rise = air.MinVelocity.Y + air.AddVelocity.Y;
    Assert.True(
      air.MinPos.Y + air.AddPos.Y + (rise * air.LifeLength) >= top - 1e-3,
      "the air dies in the bore"
    );
  }

  private static bool Leaves(SimpleParticleProperties p, double top) =>
    p.MinPos.Y > top - 0.5;

  // Fails when the air stays in the bore, waits for the fire, dies under the rim, rides the wind or is as thick as
  // the smoke (mutants: LeavingAir out of EmitFlame, or after its BlownIn return; life 0.05; quantity 20).
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  public void Faint_air_rises_out_of_the_bare_mouth_of_an_unlit_furnace(
    bool cupola,
    bool doorOpen
  ) {
    var cold = new ColdBlastFurnaceRig(charge: -1);
    CupolaRig bare = new CupolaRig(charge: -1).WithTunnelDoor();
    BlockEntityShaftFurnace furnace = cupola ? bare.Furnace : cold.Core;
    StructureRig structure = cupola ? bare.Structure : cold.Structure;
    if (doorOpen)
      cold.Hopper.Toggle();
    Assert.Equal(doorOpen, !cupola && cold.Core.ChargeDoorOpen);
    var top = (BlockPos)
      ReflectionHelpers.Invoke(
        furnace,
        "GlobalOf",
        new Vec3i(0, furnace.ChimneyTopY, 0)
      )!;
    structure.World.World.ClearReceivedCalls();

    furnace.EmitFlame();
    Assert.Empty(FireboxFlameTests.Spawned(structure));

    ReflectionHelpers.SetField(furnace, "_blastPassing", true);
    furnace.EmitFlame();

    SimpleParticleProperties air = Assert.Single(
      FireboxFlameTests.Spawned(structure),
      p => p.Color == ExParticles.AirTint && Leaves(p, top.Y)
    );
    Assert.True(air.SelfPropelled);
    Assert.InRange(air.MinQuantity + air.AddQuantity, 1f, 4f);
    Assert.InRange(air.MinPos.X, top.X, top.X + 1 - air.AddPos.X);
    Assert.InRange(air.MinPos.Z, top.Z, top.Z + 1 - air.AddPos.Z);
    float seconds = air.LifeLength * GapVentTests.ClientLife;
    Assert.InRange(
      air.MinPos.Y + (air.MinVelocity.Y * seconds) - top.Y,
      0.5,
      3
    );
  }

  // Fails when the cupola's air leaves anywhere but its mouth under the brim (mutant: the air box taken from the
  // chimney top's centre) or grows past the cap (mutant: size 2.5).
  [Fact]
  public void The_cupola_air_burst_leaves_the_brim_mouth() {
    var rig = Capped(-1);
    ReflectionHelpers.SetField(rig.Furnace, "_blastPassing", true);
    var mouth = rig.Furnace.ThroatMouths()[0];
    ReflectionHelpers.SetField(rig.Furnace, "_throatTurn", 0);

    rig.Structure.World.World.ClearReceivedCalls();
    rig.Furnace.EmitFlame();

    SimpleParticleProperties air = rig
      .Structure.World.World.ReceivedCalls()
      .Where(c =>
        c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
      )
      .Select(c => c.GetArguments()[0])
      .OfType<SimpleParticleProperties>()
      .Single(p => p.Color == ExParticles.AirTint && !GapVentTests.Curved(p));
    Assert.Equal(mouth.Min.X, air.MinPos.X, 3);
    Assert.Equal(mouth.Min.Z, air.MinPos.Z, 3);
    Assert.Equal(mouth.Min.Y, air.MinPos.Y, 3);
    Assert.Equal(mouth.Max.X, air.MinPos.X + air.AddPos.X, 3);
    Assert.True(air.MaxSize <= ExParticles.MaxPlumeQuadSize);
  }

  // Fails when a flame quad collides with the lining (mutant: WithTerrainCollision left at its default in Flame),
  // for the cold blast throat and the cupola's brim alike.
  [Fact]
  public void The_throat_and_brim_flame_quads_spawn_without_terrain_collision() {
    var cold = new ColdBlastFurnaceRig(charge: 0);
    ReflectionHelpers.SetField(cold.Core, "<BlownIn>k__BackingField", true);
    ReflectionHelpers.SetField(cold.Core, "_lastBurnFrac", 1f);
    var cupola = Capped(-1);
    ReflectionHelpers.SetField(
      cupola.Furnace,
      "<BlownIn>k__BackingField",
      true
    );
    ReflectionHelpers.SetField(cupola.Furnace, "_lastBurnFrac", 1f);

    cold.World.World.ClearReceivedCalls();
    cupola.Structure.World.World.ClearReceivedCalls();
    cold.Core.EmitFlame();
    cupola.Furnace.EmitFlame();

    foreach (
      var world in new[] { cold.World.World, cupola.Structure.World.World }
    ) {
      var flames = world
        .ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => c.GetArguments()[0])
        .OfType<SimpleParticleProperties>()
        .Where(p => p.Color == ExParticles.GlowSpark)
        .ToList();
      Assert.NotEmpty(flames);
      Assert.All(flames, p => Assert.False(p.WithTerrainCollision));
    }
  }

  #endregion
}
