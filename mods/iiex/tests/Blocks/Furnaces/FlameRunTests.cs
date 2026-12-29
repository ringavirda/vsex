using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the flame and sparks of the puddling, heating and crucible furnaces start and end against the
/// masonry of their layouts and shapes.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FlameRunTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  private static readonly string[] Furnaces =
  [
    "puddling",
    "heating",
    "crucible",
  ];

  private static (BlockEntityFireboxFurnace Furnace, StructureRig Rig) Lit(
    string kind,
    string side = "north"
  ) {
    var (furnace, def, code) = kind switch {
      "puddling" => (
        (BlockEntityFireboxFurnace)new BlockEntityPuddlingFurnace(),
        BlockPuddlingHearth.Definitions("iiex").Single(),
        "iiex:furnace-puddlinghearth"
      ),
      "heating" => (
        new BlockEntityHeatingFurnace(),
        BlockHeatingFurnaceCore.Definitions("iiex").Single(),
        "iiex:furnace-heatingcore-tier1"
      ),
      _ => (
        new BlockEntityCrucibleFurnace(),
        BlockCrucibleFurnaceCore.Definitions("iiex").Single(),
        "iiex:furnace-cruciblecore-tier1"
      ),
    };
    StructureRig rig = Stand(furnace, def, Anchor, code, side);
    if (kind == "crucible")
      SeatCrucibleHearth(rig, furnace, Full);
    else
      LoadFireboxes(rig, furnace, Full);
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);
    return (furnace, rig);
  }

  private static int Full => FuelBedText.DefaultCellCapacity;

  private static List<BEBehaviorFuelBed> Beds(
    BlockEntityFireboxFurnace furnace
  ) =>
    [
      .. (
        (List<(BlockPos pos, BEBehaviorFuelBed bed)>)
          ReflectionHelpers.Invoke(furnace, "CollectCharge")!
      ).Select(b => b.bed),
    ];

  private static List<SimpleParticleProperties> Fire(
    BlockEntityFireboxFurnace furnace,
    StructureRig rig,
    float heat = 1450f
  ) {
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", heat);
    rig.World.World.ClearReceivedCalls();
    furnace.EmitFlame();
    return
    [
      .. rig
        .World.World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => c.GetArguments()[0])
        .OfType<SimpleParticleProperties>()
        .Where(p =>
          p.Color == ExParticles.GlowSpark || p.Color == ExParticles.Ember
        ),
    ];
  }

  private static double[] Mix(double low, double add) =>
    add == 0 ? [low] : [low, low + add];

  /// <summary>The runs of a cloud's extremes: every mix of the ends of its start box and speeds, stepped
  /// with the engine's particle gravity (<see cref="GlobalConstants.GravityStrengthParticle"/> x 40).</summary>
  private static IEnumerable<Vec3d[]> Runs(SimpleParticleProperties p) {
    float gravity =
      p.GravityEffect * GlobalConstants.GravityStrengthParticle * 40f;
    const int steps = 16;
    foreach (double x in Mix(p.MinPos.X, p.AddPos.X))
      foreach (double y in Mix(p.MinPos.Y, p.AddPos.Y))
        foreach (double z in Mix(p.MinPos.Z, p.AddPos.Z))
          foreach (double vx in Mix(p.MinVelocity.X, p.AddVelocity.X))
            foreach (double vy in Mix(p.MinVelocity.Y, p.AddVelocity.Y))
              foreach (double vz in Mix(p.MinVelocity.Z, p.AddVelocity.Z))
                yield return
                [
                  .. Enumerable
          .Range(0, steps + 1)
          .Select(i =>
          {
            double t = p.LifeLength * i / steps;
            return new Vec3d(
              x + vx * t,
              y + vy * t - gravity * t * t / 2,
              z + vz * t
            );
          }),
      ];
  }

  #region Walls

  private static Shape ShapeOf(string name) =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        MegablockFrames.ShapeFile(
          new AssetLocation("iiex", "furnace/" + name).ToString()
        )
      )
    )!;

  // The shapes of the parts with the local cell each principal stands in, and the top-level groups that are masonry.
  private static readonly (string Shape, Vec3i Cell, string Groups)[] Puddler =
  [
    ("puddlingfirebox", new Vec3i(-2, 0, 0), "Stage"),
    ("puddlingroof", new Vec3i(-1, 2, -1), "Stage"),
    ("puddlinghearth", new Vec3i(0, 0, 0), "Stage"),
  ];

  private static readonly (string Shape, Vec3i Cell, string Groups)[] Heater =
  [
    ("heatinghearth", new Vec3i(-2, 0, 0), "B"),
  ];

  /// <summary>The path of the drawn box that holds <paramref name="at"/> (voxels, in the parent's frame), or null.</summary>
  private static string? Holding(ShapeElement element, Vec3d at) {
    double[] o = element.RotationOrigin ?? [0, 0, 0];
    double x = at.X - o[0];
    double y = at.Y - o[1];
    double z = at.Z - o[2];
    (y, z) = Turned(y, z, element.RotationX);
    (z, x) = Turned(z, x, element.RotationY);
    (x, y) = Turned(x, y, element.RotationZ);
    var own = new Vec3d(
      x + o[0] - element.From[0],
      y + o[1] - element.From[1],
      z + o[2] - element.From[2]
    );
    const double skin = 1e-3;
    if (
      own.X > skin
      && own.Y > skin
      && own.Z > skin
      && own.X < element.To[0] - element.From[0] - skin
      && own.Y < element.To[1] - element.From[1] - skin
      && own.Z < element.To[2] - element.From[2] - skin
    )
      return element.Name;
    return (element.Children ?? [])
      .Select(c => Holding(c, own))
      .FirstOrDefault(hit => hit != null);
  }

  // Undoes a turn of `degrees` that carries the first axis toward the second.
  private static (double, double) Turned(double a, double b, double degrees) {
    if (degrees == 0)
      return (a, b);
    double cos = Math.Cos(degrees * GameMath.DEG2RAD);
    double sin = Math.Sin(degrees * GameMath.DEG2RAD);
    return (a * cos + b * sin, b * cos - a * sin);
  }

  /// <summary>What stands at <paramref name="at"/> in structure-local metres: a masonry box of the parts' shapes, a
  /// block of the layout, or null for the open chamber.</summary>
  private static string? WallAt(
    string kind,
    StructureRig rig,
    System.Func<Vec3i, BlockPos> cellOf,
    (Shape Shape, Vec3i Cell, string Groups)[] parts,
    Vec3d at
  ) {
    foreach (var (shape, cell, groups) in parts) {
      var own = new Vec3d(
        (at.X - cell.X) * 16,
        (at.Y - cell.Y) * 16,
        (at.Z - cell.Z) * 16
      );
      string? hit = shape
        .Elements.Where(e =>
          e.Name.StartsWith(groups, StringComparison.Ordinal)
        )
        .Select(e => Holding(e, own))
        .FirstOrDefault(h => h != null);
      if (hit != null)
        return hit;
    }
    var local = new Vec3i(
      (int)Math.Floor(at.X),
      (int)Math.Floor(at.Y),
      (int)Math.Floor(at.Z)
    );
    Block block = rig.World.Accessor.GetBlock(cellOf(local));
    string path = block.Code?.Path ?? "air";
    if (
      block.Id == 0
      || path == "air"
      || path.StartsWith("structurefiller", StringComparison.Ordinal)
      || path.StartsWith("furnace-firebox", StringComparison.Ordinal)
      || path.StartsWith("furnace-cruciblehearth", StringComparison.Ordinal)
      || path.StartsWith("furnace-heatinghearth", StringComparison.Ordinal)
      || path.StartsWith("furnace-puddling", StringComparison.Ordinal)
    )
      return null;
    // A slab laid up fills the upper half of its cell.
    if (path.Contains("slab", StringComparison.Ordinal) && path.Contains("-up"))
      return at.Y - local.Y > 0.5 ? path : null;
    return path;
  }

  #endregion

  private static System.Func<Vec3i, BlockPos> CellOf(
    BlockEntityFireboxFurnace furnace
  ) =>
    local => (BlockPos)ReflectionHelpers.Invoke(furnace, "GlobalOf", [local])!;

  private static Vec3d LocalOf(BlockEntityFireboxFurnace furnace, Vec3d at) {
    var cell = new BlockPos(
      (int)Math.Floor(at.X),
      (int)Math.Floor(at.Y),
      (int)Math.Floor(at.Z)
    );
    Vec3i local = furnace.LocalOf(cell);
    Vec3i east = furnace.LocalOf(cell.AddCopy(1, 0, 0)) - local;
    Vec3i south = furnace.LocalOf(cell.AddCopy(0, 0, 1)) - local;
    double x = at.X - cell.X - 0.5;
    double z = at.Z - cell.Z - 0.5;
    return new Vec3d(
      local.X + 0.5 + x * east.X + z * south.X,
      local.Y + at.Y - cell.Y,
      local.Z + 0.5 + x * east.Z + z * south.Z
    );
  }

  public static IEnumerable<object[]> Stands() =>
    from kind in Furnaces
    from side in new[] { "north", "east", "south", "west" }
    select new object[] { kind, side };

  // Fails when a lick or a spark runs into a wall, at any fill of the beds and at a still or a full draught (mutants: FlameLife 1.8; the
  // spark box's ChamberTop bound dropped; the still inset used for no fire; the second lick started 0.3 higher; WorldDirection without the turn).
  [Theory]
  [MemberData(nameof(Stands))]
  public void No_flame_or_spark_reaches_a_wall(string kind, string side) {
    var (furnace, rig) = Lit(kind, side);
    (Shape Shape, Vec3i Cell, string Groups)[] parts =
    [
      .. (
        kind == "puddling" ? Puddler
        : kind == "heating" ? Heater
        : []
      ).Select(p => (ShapeOf(p.Shape), p.Cell, p.Groups)),
    ];
    System.Func<Vec3i, BlockPos> cellOf = CellOf(furnace);
    var struck = new SortedSet<string>();
    int seen = 0;
    while (Beds(furnace).Exists(b => b.Units > 0)) {
      foreach (float heat in new[] { 20f, 1450f })
        // Twice, so each of two grates sparks.
        for (int call = 0; call < 2; call++)
          foreach (SimpleParticleProperties cloud in Fire(furnace, rig, heat))
            foreach (Vec3d[] run in Runs(cloud)) {
              seen++;
              foreach (Vec3d at in run) {
                Vec3d local = LocalOf(furnace, at);
                if (WallAt(kind, rig, cellOf, parts, local) is not { } wall)
                  continue;
                struck.Add(
                  $"{(cloud.Color == ExParticles.Ember ? "spark" : "lick")} in {wall}"
                );
                break;
              }
            }
      foreach (BEBehaviorFuelBed bed in Beds(furnace))
        bed.Consume(Math.Max(1, bed.UnitsPerLayer));
    }

    Assert.True(seen > 0);
    Assert.True(struck.Count == 0, string.Join("; ", struck));
  }

  [Theory]
  [InlineData(7)]
  [InlineData(14)]
  // Fails when the smoke leaves at the drawn 11 m (mutant: StackTopCell left at the layout's flue cell).
  public void The_smoke_leaves_round_the_plate_over_the_flue(int courses) {
    var (furnace, rig, _) = Chimneyed(courses);

    SimpleParticleProperties[] smoke = Smoke(furnace, rig, ExParticles.Smoke);

    Assert.Equal(4, smoke.Length);
    // The open plate's underside: 0.5 voxel over the flue's last cell, lifted 4.2671.
    double mouth = Anchor.Y + courses + 3;
    double plate = mouth + 4.7671 / 16;
    Assert.All(
      smoke,
      p => {
        Assert.InRange(p.MinPos.Y, mouth, plate);
        Assert.InRange(p.MinPos.Y + p.AddPos.Y, mouth, plate);
      }
    );
  }

  // Fails when the smoke stops at a block over the plate, loses one of its two looks, or starts under that block
  // (mutants: no smoke with the cell over the top taken; DampedSmoke spawned as Smoke; DamperPlateHalfWidthM at 5 / 16).
  [Theory]
  [InlineData(true, false)]
  [InlineData(true, true)]
  [InlineData(false, false)]
  [InlineData(false, true)]
  public void The_smoke_leaves_beside_a_block_over_the_plate(
    bool open,
    bool covered
  ) {
    const int courses = 7;
    var (furnace, rig, top) = Chimneyed(courses);
    if (!open)
      top.Toggle();
    BlockPos over = top.Pos.UpCopy();
    if (covered)
      rig.World.Place(
        over,
        TestBlocks.Configure(new Block(), "game:stonebricks-granite", 990)
      );
    furnace.IncompleteBlockCount(_ => Assert.Fail("not whole"));

    SimpleParticleProperties[] smoke = Smoke(
      furnace,
      rig,
      open ? ExParticles.Smoke : BlockEntityFireboxFurnace.DampedSmoke
    );

    Assert.Equal(4, smoke.Length);
    Assert.Empty(
      Smoke(
        furnace,
        rig,
        open ? BlockEntityFireboxFurnace.DampedSmoke : ExParticles.Smoke
      )
    );
    (float[] min, float[] max) = DrawnFootprint.ElementsBox(
      Path.Combine(
        RepoPaths.Assets("iiex"),
        "shapes",
        "furnace",
        "puddlingtop.json"
      ),
      "Plate",
      "Cube68",
      "Cube69",
      "Cube70"
    );
    double plate = (min[1] + (open ? 4.2671 : 0)) / 16;
    Assert.All(
      smoke,
      p => {
        Assert.True(p.MinQuantity > 0);
        Assert.False(p.WithTerrainCollision);
        if (open) {
          GapVentTests.PassesRound(
            p,
            new Vec3d(top.Pos.X + 0.5, top.Pos.Y, top.Pos.Z + 0.5),
            (max[0] - min[0]) / 32,
            plate,
            smoke: true
          );
          return;
        }
        Vec3d end = p.MinPos.AddCopy(p.AddPos);
        Assert.Equal(top.Pos.Y + plate, p.MinPos.Y, 4);
        Assert.True(p.MinVelocity.Y > 0);
        Assert.True(
          end.X <= over.X
            || p.MinPos.X >= over.X + 1
            || end.Z <= over.Z
            || p.MinPos.Z >= over.Z + 1
        );
      }
    );
  }

  // A fired puddling furnace under a chimney of `courses` with an open top.
  private static (
    BlockEntityPuddlingFurnace Furnace,
    StructureRig Rig,
    BlockEntityPuddlingTop Top
  ) Chimneyed(int courses) {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );
    BlockEntityPuddlingTop top = SeatChimney(rig, "north", courses, 3);
    furnace.IncompleteBlockCount(_ => Assert.Fail("not whole"));
    LoadFireboxes(rig, furnace, Full);
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);
    ReflectionHelpers.Invoke(furnace, "ScanForOutlets");
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);
    return (furnace, rig, top);
  }

  // What one call of EmitFlame spawns in `color`.
  private static SimpleParticleProperties[] Smoke(
    BlockEntityFireboxFurnace furnace,
    StructureRig rig,
    int color
  ) {
    rig.World.World.ClearReceivedCalls();
    furnace.EmitFlame();
    return
    [
      .. rig
        .World.World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => c.GetArguments()[0])
        .OfType<SimpleParticleProperties>()
        .Where(p => p.Color == color),
    ];
  }

  // Fails when the fire starts anywhere but over the whole grate at the top of its coal (mutants: the surface held at
  // the full bed's height; GratePlan left at the part's first cell; only the first surface licking).
  [Theory]
  [InlineData("puddling", 12)]
  [InlineData("puddling", 6)]
  [InlineData("heating", 12)]
  [InlineData("heating", 6)]
  [InlineData("crucible", 12)]
  [InlineData("crucible", 6)]
  public void The_licks_start_over_the_coal_of_every_grate(
    string kind,
    int units
  ) {
    var (furnace, rig) = Lit(kind);
    foreach (BEBehaviorFuelBed bed in Beds(furnace))
      bed.Consume(bed.Units - units);
    string shapeName = kind switch {
      "puddling" => "puddlingfirebox",
      "heating" => "firebox",
      _ => "cruciblehearth",
    };
    ShapeElement coke = ShapeOf(shapeName)
      .Elements.Single(e => e.Name == "Coke");
    string prefix = kind == "puddling" ? "CokeG" : "CokeL";
    ShapeElement top = coke.Children.Single(e =>
      e.Name == prefix + Beds(furnace)[0].LayerCount
    );
    double drawnFloor = kind == "puddling" ? 0 : 1;
    (double X0, double Z0, double X1, double Z1)[] grates = kind switch {
      "puddling" => [(-2, -1, -2 + 19.5 / 16, 0)],
      "heating" => [(-5, -1, -4, 0), (-5, 0, -4, 1)],
      _ => [(0, -2, 1, -1)],
    };
    double surface = drawnFloor * (kind == "crucible" ? 3 : 1) + top.To[1] / 16;

    List<SimpleParticleProperties> fire =
    [
      .. Fire(furnace, rig).Concat(Fire(furnace, rig)),
    ];

    foreach (var (x0, z0, x1, z1) in grates)
      foreach (int color in new[] { ExParticles.GlowSpark, ExParticles.Ember })
        Assert.Contains(
          fire,
          p => {
            Vec3d a = LocalOf(furnace, p.MinPos);
            Vec3d b = LocalOf(furnace, p.MinPos.AddCopy(p.AddPos));
            double above = a.Y - surface;
            bool covers =
              a.X >= x0
              && a.X <= x0 + 0.13
              && b.X <= x1
              && b.X >= x1 - 0.13
              && a.Z >= z0
              && a.Z <= z0 + 0.13
              && b.Z <= z1
              && b.Z >= z1 - 0.13;
            return p.Color == color
              && covers
              && (
                above is > 0 and < 0.06
                // Under the crucible's lid a spark starts in the coal, or it would fly through the lid.
                || kind == "crucible" && color == ExParticles.Ember
              );
          }
        );
  }

  // Fails when the flame stays on its side of the bridge or climbs off it (mutants: BridgeLicks empty; the second
  // lick's vertical speeds made positive).
  [Theory]
  [InlineData("puddling", -2 + 19.5 / 16, 0.0)]
  [InlineData("heating", -4.0, -3.0)]
  public void The_flame_crosses_the_bridge_and_falls_toward_the_bed(
    string kind,
    double face,
    double lip
  ) {
    var (furnace, rig) = Lit(kind);

    List<Vec3d[]> licks =
    [
      .. Fire(furnace, rig)
        .Where(p => p.Color == ExParticles.GlowSpark)
        .SelectMany(Runs),
    ];

    Assert.Contains(licks, r => r[0].X < face + 1e-6 && r[^1].X > lip);
    List<Vec3d[]> over = [.. licks.Where(r => r[0].X >= lip - 1e-6)];
    Assert.NotEmpty(over);
    Assert.All(over, r => Assert.True(r[^1].Y < r[0].Y - 0.25));
    Assert.Contains(over, r => r[^1].Y < Anchor.Y + 1.5);
  }

  // Fails when the crucible's flame stops short of the passage to the stack (mutant: its course empty).
  [Fact]
  public void The_crucible_flame_reaches_the_foot_of_the_stack() {
    var (furnace, rig) = Lit("crucible");
    Assert.Contains(
      Fire(furnace, rig).SelectMany(Runs),
      r => r[0].Z < -1 && r[^1].Z > 0
    );
  }

  // The licks a call before they followed the coal: 2 to 3 from the fire cell and 1 to 2 over each puddling bed row, times the 1.2 size cap.
  // Fails when a furnace throws more (mutant: GrateLicks not shared out over the grates).
  [Theory]
  [InlineData("puddling", 4f, 7f)]
  [InlineData("heating", 2f, 3f)]
  [InlineData("crucible", 2f, 3f)]
  public void No_more_licks_fly_than_before(
    string kind,
    float least,
    float most
  ) {
    var (furnace, rig) = Lit(kind);
    List<SimpleParticleProperties> fire = Fire(furnace, rig);
    List<SimpleParticleProperties> licks =
    [
      .. fire.Where(p => p.Color == ExParticles.GlowSpark),
    ];

    Assert.True(licks.Sum(p => p.MinQuantity) <= least * 1.2f + 1e-3f);
    Assert.True(
      licks.Sum(p => p.MinQuantity + p.AddQuantity) <= most * 1.2f + 1e-3f
    );
    Assert.Single(fire, p => p.Color == ExParticles.Ember);
  }

  // Fails when a burnt-out grate goes on licking (mutant: the Units guard dropped from CoalSurfaces).
  [Fact]
  public void An_empty_grate_throws_no_fire_beside_a_burning_one() {
    var (furnace, rig) = Lit("heating");
    Beds(furnace)[0].Consume(Full);

    CoalSurface left = Assert.Single(furnace.CoalSurfaces());

    Vec3i burning = furnace.LocalOf(
      furnace.FireboxCells.Single(c =>
        rig.World.GetBlockEntity(c)!.GetBehavior<BEBehaviorFuelBed>()!.Units > 0
      )
    );
    Assert.Equal(burning.Z, left.Z0, 6);
  }

  // Fails when a course stops short of the end wall or the courses grow past the bridge (mutant: CokeG3End deleted).
  [Fact]
  public void The_grate_coal_reaches_the_end_wall() {
    ShapeElement coke = ShapeOf("puddlingfirebox")
      .Elements.Single(e => e.Name == "Coke");
    ShapeElement[] courses =
    [
      .. coke.Children.Where(e =>
        e.Name.StartsWith("CokeG", StringComparison.Ordinal)
      ),
    ];
    Assert.Equal(6, courses.Length);
    Assert.All(
      courses,
      c => {
        double y = (c.From[1] + c.To[1]) / 2;
        Assert.NotNull(Holding(c, new Vec3d(0.1, y, -15.9)));
        Assert.NotNull(Holding(c, new Vec3d(0.1, y, -0.1)));
        Assert.NotNull(Holding(c, new Vec3d(19.9, y, -8)));
        Assert.Null(Holding(c, new Vec3d(-0.1, y, -8)));
      }
    );
  }
}
