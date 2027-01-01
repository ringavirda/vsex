using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;
using static IronIndustryExpanded.Tests.SmokeStackSite;

namespace IronIndustryExpanded.Tests;

/// <summary>Where the smoke of a lit hollow fire no stack draws on leaves its flue and how much of it, and the brick the
/// forge is drawn in.</summary>
[Collection(ItemViewsCollection.Name)]
public class HollowFireSmokeTests : IClassFixture<SmokeStackSite.Loaded> {
  // A fire with its hood, its leaves to the south; the hood opens to the north.
  private static HollowFireSite Hooded(BlockPos at) {
    var site = new HollowFireSite(
      HollowFireBlockTests.Stand(World, at, BlockFacing.SOUTH)
    );
    site.Pay(3);
    return site;
  }

  private static HollowFireSite Lit(HollowFireSite site) {
    BlockEntityHollowFire fire = site.Rig.Fire;
    fire.ToggleWest();
    Assert.Equal(Refusal.None, site.Coke());
    Assert.Equal(Refusal.None, fire.TryLight());
    return site;
  }

  private static List<SimpleParticleProperties> Smokes(HollowFireSite site) =>
    [
      .. HollowFireFireTests
        .Puffed(site.Rig)
        .Where(p => p.Color == ExParticles.Smoke),
    ];

  private static float Quantity(IEnumerable<SimpleParticleProperties> puffs) =>
    puffs.Sum(p => p.MinQuantity + p.AddQuantity);

  // The middle of a puff's box from a cell's corner.
  private static (double X, double Y, double Z) Middle(
    SimpleParticleProperties puff,
    BlockPos cell
  ) =>
    (
      Math.Round(puff.MinPos.X + (puff.AddPos.X / 2) - cell.X, 3),
      Math.Round(puff.MinPos.Y + (puff.AddPos.Y / 2) - cell.Y, 3),
      Math.Round(puff.MinPos.Z + (puff.AddPos.Z / 2) - cell.Z, 3)
    );

  // Fails when a hood with nothing on it does not smoke, starts it at the face or by another side (mutant: EndDepth 0.2) (mutant: the ends' loop of
  // SmokeOffFlue dropped).
  [Fact]
  public void A_hood_alone_smokes_out_of_its_back() {
    HollowFireSite site = Lit(Hooded(Origin()));

    SimpleParticleProperties puff = Assert.Single(Smokes(site));

    Assert.Equal((0.5, 0.5, 0.65), Middle(puff, site.Rig.Fire.Pos.UpCopy(2)));
    Assert.True(puff.MinVelocity.Z + puff.AddVelocity.Z < 0f);
    Assert.True(puff.MinVelocity.Y > 0f);
  }

  // Fails when the smoke stays at the hood under a flue (mutant: EndSmoke given the hood's cell).
  [Fact]
  public void One_flue_carries_the_smoke_to_its_far_end() {
    HollowFireSite site = Hooded(Origin());
    BlockPos flue = site.Rig.Fire.Pos.UpCopy(2).NorthCopy();
    Set(flue, "iiex:flue-straight-red-ns");
    Lit(site);

    Assert.Equal((0.5, 0.5, 0.65), Middle(Assert.Single(Smokes(site)), flue));
  }

  // Fails when one end of two is left out, or each end smokes as much as one alone (mutant: `/ ends` dropped).
  [Fact]
  public void The_ends_of_a_junction_share_the_smoke() {
    float alone = Quantity(Smokes(Lit(Hooded(Origin()))));
    HollowFireSite site = Hooded(Origin());
    BlockPos tee = site.Rig.Fire.Pos.UpCopy(2).NorthCopy();
    Set(tee, "iiex:flue-junction-red-esw");
    Lit(site);

    List<SimpleParticleProperties> puffs = Smokes(site);

    Assert.Equal(
      [(0.35, 0.5, 0.5), (0.65, 0.5, 0.5)],
      puffs.Select(p => Middle(p, tee)).Order()
    );
    Assert.Equal(alone / 2f, Quantity(puffs.Take(1)), 1e-4f);
    Assert.Equal(alone, Quantity(puffs), 1e-4f);
  }

  // Fails when smoke leaves a junction by a closed side, or passes it to the flue behind (mutant: OpensTo true for every
  // side of a junction).
  [Fact]
  public void No_smoke_passes_a_closed_side_of_a_junction() {
    float alone = Quantity(Smokes(Lit(Hooded(Origin()))));
    HollowFireSite site = Hooded(Origin());
    BlockPos junction = site.Rig.Fire.Pos.UpCopy(2).NorthCopy();
    Set(junction, "iiex:flue-junction-red-es");
    Set(junction.WestCopy(), "iiex:flue-straight-red-we");
    Lit(site);

    SimpleParticleProperties puff = Assert.Single(Smokes(site));

    Assert.Equal((0.35, 0.5, 0.5), Middle(puff, junction));
    Assert.Equal(alone, Quantity([puff]), 1e-4f);
  }

  // Fails when a fire with its leaves shut and no air smokes as much as an open one (mutant: DampedSmokeShare 1).
  [Fact]
  public void A_damped_fire_smokes_half() {
    HollowFireSite site = Lit(Hooded(Origin()));
    float open = Quantity(Smokes(site));

    site.Rig.Fire.ToggleWest();

    Assert.False(site.Rig.Fire.WestLifted || site.Rig.Fire.EastLifted);
    Assert.Equal(open / 2f, Quantity(Smokes(site)), 1e-4f);
  }

  // A fire at the end of a level flue out of a stack's left side; `open` puts a junction with an open end into the flue.
  private static (Stack Stack, HollowFireSite Site) Joined(
    string shaft,
    bool open = false
  ) {
    Stack stack = Closed(shaft);
    for (int x = 1; x <= 6; x++)
      Set(stack.At(-x, 2, 1), "iiex:flue-straight-red-we");
    if (open)
      Set(stack.At(-3, 2, 1), "iiex:flue-junction-red-esw");
    Set(stack.At(-7, 2, 1), Red);
    HollowFireSite site = new(
      HollowFireBlockTests.Stand(
        World,
        stack.At(-5, 0, 2),
        BlockFacing.FromNormal(
          stack.At(0, 0, 1).SubCopy(stack.At(0, 0, 0)).AsVec3i
        )
      )
    );
    site.Pay(3);
    FlueJoining.Join(World, stack.At(-5, 2, 1));
    Lit(site);
    for (int i = 0; i < 3; i++)
      World.AdvanceBlockEntityTime(stack.Entity.CompletionTickMs * 2);
    return (stack, site);
  }

  // Fails when the smoke of a stack short of a course leaves at the flue or not at all (mutant: the columns' loop
  // of SmokeOffFlue dropped).
  [Fact]
  public void The_smoke_rises_in_the_column_of_an_unfinished_stack() {
    (Stack stack, HollowFireSite site) = Joined("bbbbb");
    Assert.False(stack.Entity.Draws);
    BlockPos bore = stack.At(0, 0, 1);

    List<SimpleParticleProperties> puffs = Smokes(site);

    Assert.Equal(5, stack.Entity.Courses);
    Assert.Equal(
      [(0.5, 2.75, 0.5), (0.5, 5.7, 0.5)],
      puffs.Select(p => Middle(p, bore))
    );
    Assert.Empty(Smoke(stack));
  }

  // Fails when a fire not told of its stack yet smokes up a chimney that smokes by itself (mutant: the `!c.Lit` test of
  // SmokeOffFlue dropped).
  [Fact]
  public void A_chimney_that_draws_takes_no_second_smoke() {
    (Stack stack, HollowFireSite site) = Joined("bbbbbbbb");
    ReflectionHelpers.SetField(site.Rig.Fire, "_stackShare", null);

    Assert.True(stack.Entity.Draws && !site.Rig.Fire.OnStack);
    Assert.Empty(Smokes(site));
  }

  // Fails when smoke leaves by a side with an end above open, or by the foot with a side open (mutants: SmokingEnds gives
  // OpenEnds; its sign turned).
  [Theory]
  [InlineData("neswud", "u")]
  [InlineData("neswd", "new")]
  [InlineData("sd", "d")]
  [InlineData("su", "u")]
  [InlineData("esd", "e")]
  public void Smoke_leaves_a_junction_by_the_highest_open_sides(
    string open,
    string smoking
  ) {
    HollowFireSite site = Hooded(Origin());
    BlockPos junction = site.Rig.Fire.Pos.UpCopy(2).NorthCopy();
    Set(junction, "iiex:flue-junction-red-" + open);
    Lit(site);

    Assert.Equal(
      smoking,
      string.Concat(
        FlueRun
          .Through(World.Accessor, junction)!
          .SmokingEnds.Select(e => e.Face.Code[0])
      )
    );
    List<SimpleParticleProperties> puffs = Smokes(site);
    Assert.Equal(smoking.Length, puffs.Count);
    Assert.All(
      puffs,
      p => {
        (double x, _, double z) = Middle(p, junction);
        Assert.Equal(smoking is "u" or "d", (x, z) == (0.5, 0.5));
        Assert.Equal(smoking == "d", p.MinVelocity.Y + p.AddVelocity.Y < 0f);
      }
    );
  }

  // Fails when an unfinished stack takes a share of the smoke with an end open (mutant: `ends.Count > 0 ? []` dropped).
  [Fact]
  public void An_open_end_leaves_an_unfinished_stack_no_smoke() {
    (Stack stack, HollowFireSite site) = Joined("bbbbb", open: true);
    Assert.Equal(
      (0.5, 0.5, 0.35),
      Middle(Assert.Single(Smokes(site)), stack.At(-3, 2, 1))
    );
  }

  // Fails when the stack draws or smokes with a gap, or the last side closed does not complete the run (mutants: `draws`
  // always true; FlueRun.IsUnchanged always true).
  [Fact]
  public void Two_stacked_junctions_draw_once_the_trowel_closed_every_side() {
    using IDisposable lang = RealLang.Use("en");
    (Stack stack, HollowFireSite site) = Joined("bbbbbbbb");
    BlockPos low = stack.At(-3, 1, 1),
      high = stack.At(-3, 2, 1);
    Set(low, "iiex:flue-junction-red-nswu");
    Set(high, "iiex:flue-junction-red-nesd");
    Set(stack.At(-4, 1, 1), "iiex:flue-junction-red-eu");
    Set(stack.At(-4, 2, 1), "iiex:flue-junction-red-wd");
    BlockEntityHollowFire fire = site.Rig.Fire;
    void Settle() {
      for (int i = 0; i < 3; i++)
        World.AdvanceBlockEntityTime(stack.Entity.CompletionTickMs * 2);
    }
    string Info() {
      StringBuilder text = new();
      fire.GetBlockInfo(site.Rig.Player.Player, text);
      return text.ToString();
    }
    Settle();

    Assert.True(stack.Entity.Draws);
    Assert.False(fire.OnStack);
    Assert.Empty(Smoke(stack));
    Assert.Equal(0f, stack.Entity.Draught!.Pull);
    Assert.Equal(4, Smokes(site).Count);
    Assert.Contains("No draught: block 4 of the flue is open to the", Info());

    TestPlayer mason = World.Player();
    foreach (
      (BlockPos at, BlockFacing side) in new[]
      {
        (low, BlockFacing.NORTH),
        (low, BlockFacing.SOUTH),
        (high, BlockFacing.NORTH),
        (high, BlockFacing.SOUTH),
      }
    ) {
      Assert.False(fire.OnStack);
      ((BlockBrickFlue)World.GetBlock(at)).CloseSide(
        World.World,
        mason.Player,
        at,
        side
      );
      Settle();
    }

    Assert.True(fire.OnStack);
    Assert.Empty(Smokes(site));
    Assert.NotEmpty(Smoke(stack));

    ((BlockBrickFlue)World.GetBlock(high)).OpenSide(
      World.World,
      mason.Player,
      high,
      BlockFacing.UP
    );
    Settle();
    Assert.False(fire.OnStack);
    Assert.Empty(Smoke(stack));
    Assert.Single(Smokes(site));
  }

  // Fails when a fire read back with the open end of its run not loaded takes the run for whole (mutant: the Unread test
  // of AskStack dropped).
  [Fact]
  public void A_fire_waits_for_the_part_of_its_run_not_loaded() {
    (Stack stack, HollowFireSite site) = Joined("bbbbbbbb");
    BlockEntityHollowFire fire = site.Rig.Fire;
    // A flue past the fire, over the chunk's edge, its far end open.
    int length = 6;
    while (stack.At(-length, 2, 1).X / 32 == fire.Pos.X / 32)
      Set(stack.At(-++length, 2, 1), "iiex:flue-straight-red-we");
    Set(stack.At(-6, 2, 1), "iiex:flue-straight-red-we");
    for (int i = 0; i < 3; i++)
      World.AdvanceBlockEntityTime(stack.Entity.CompletionTickMs * 2);
    Assert.False(fire.OnStack);

    World.UnloadChunkAt(stack.At(-length, 0, 1));
    try {
      ReflectionHelpers.SetField(fire, "_run", null);
      fire.AskStack();
      Assert.False(fire.OnStack);
    } finally {
      World.LoadChunkAt(stack.At(-length, 0, 1));
    }
  }

  private static List<SimpleParticleProperties> Thrown(Action throwing) {
    World.World.ClearReceivedCalls();
    throwing();
    return
    [
      .. World
        .World.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IWorldAccessor.SpawnParticles)
        )
        .Select(c => (SimpleParticleProperties)c.GetArguments()[0]!),
    ];
  }

  // Where the slowest or the fastest quad that starts at a corner of the box is, step by step over its life.
  // The client multiplies a quad's first velocity by the evolution at the share of its life lived.
  private static IEnumerable<Vec3d> Path(
    SimpleParticleProperties quad,
    Vec3d from,
    Vec3f velocity
  ) {
    EvolvingNatFloat[] evolve = (
      (IParticlePropertiesProvider)quad
    ).VelocityEvolve;
    double seconds = quad.LifeLength * GapVent.LifeFactor;
    const double Step = 0.01;
    Vec3d at = from.Clone();
    for (double t = 0; t < seconds; t += Step) {
      float share = (float)(t / seconds);
      at.Add(
        velocity.X * evolve[0].nextFloat(0f, share) * Step,
        velocity.Y * evolve[1].nextFloat(0f, share) * Step,
        velocity.Z * evolve[2].nextFloat(0f, share) * Step
      );
      yield return at.Clone();
    }
  }

  private const double Rim = 20;

  // Where a quad is after each of its moves, stepped as the client steps it: it ages on every frame and moves once in a
  // tick of 33 ms.
  private static IEnumerable<Vec3d> Stepped(
    SimpleParticleProperties quad,
    Vec3d from,
    Vec3f velocity,
    double frame
  ) {
    EvolvingNatFloat[] evolve = (
      (IParticlePropertiesProvider)quad
    ).VelocityEvolve;
    double life = quad.LifeLength * GapVent.LifeFactor;
    const double Tick = 0.033;
    Vec3d at = from.Clone();
    for (double age = 0, waited = Tick; age < life;) {
      waited += frame;
      if (waited < Tick) {
        age += frame;
        continue;
      }
      waited = 0;
      age += Tick;
      float share = (float)(age / life);
      at.Add(
        velocity.X * evolve[0].nextFloat(0f, share) * Tick,
        velocity.Y * evolve[1].nextFloat(0f, share) * Tick,
        velocity.Z * evolve[2].nextFloat(0f, share) * Tick
      );
      yield return at.Clone();
    }
  }

  // The paths of the quads at the corners of a puff's box and of its speeds, in the plane of x and height.
  private static Vec3d[] Paths(SimpleParticleProperties quad, double frame) =>
    [
      .. from x in new[] { 0.0, quad.AddPos.X }
      from y in new[] { 0.0, quad.AddPos.Y }
      from vx in new[] { 0f, quad.AddVelocity.X }
      from vy in new[] { 0f, quad.AddVelocity.Y }
      let start = new Vec3d(quad.MinPos.X + x, quad.MinPos.Y + y, 0.5)
      from at in Stepped(
          quad,
          start,
          new Vec3f(quad.MinVelocity.X + vx, quad.MinVelocity.Y + vy, 0f),
          frame
        )
        .Prepend(start)
      select at,
    ];

  public static TheoryData<double, double> DepthsAndFrames() {
    var data = new TheoryData<double, double>();
    foreach (double depth in new[] { 4.0, 10, 18 })
      foreach (double frame in new[] { 0.007, 0.0166, 0.033 })
        data.Add(depth, frame);
    return data;
  }

  // Fails at StackSmokeLife 0.5, ShaftRise 1, a shaft quad half a block wide or drifting 0.05 aside, no shaft quads,
  // or a plume that starts a block higher.
  [Theory]
  [MemberData(nameof(DepthsAndFrames))]
  public void Smoke_fills_the_shaft_and_its_plume_clears_the_rim_at_any_frame_rate(
    double depth,
    double frame
  ) {
    List<SimpleParticleProperties> puffs = Thrown(() =>
      PlumeQuads.StackSmoke(World.World, new Vec3d(0, Rim, 0), depth, 4f)
    );
    SimpleParticleProperties shaft = puffs[0],
      plume = puffs[1];
    Vec3d[] under = Paths(shaft, frame),
      over = Paths(plume, frame);

    Assert.Equal(2, puffs.Count);
    Assert.Equal(Rim - depth, shaft.MinPos.Y, 3);
    Assert.Equal(
      Rim - PlumeQuads.BoreDepth,
      shaft.MinPos.Y + shaft.AddPos.Y,
      3
    );
    Assert.Equal(0f, shaft.MinVelocity.X);
    Assert.Equal(0f, shaft.AddVelocity.X);
    Assert.Equal(0f, shaft.MinVelocity.Z);
    Assert.Equal(0f, shaft.AddVelocity.Z);
    double reach = GapVent.QuadReach * shaft.MaxSize;
    Assert.All(
      under,
      p => {
        Assert.InRange(p.X, reach, 1 - reach);
        Assert.True(p.Y + reach < Rim, $"a quad of the shaft at {p.Y}");
      }
    );
    Assert.All(over.Where(p => p.Y < Rim), p => Assert.InRange(p.X, 0, 1));
    Assert.True(
      over.Max(p => p.Y) >= Rim + 6,
      $"the plume ends at {over.Max(p => p.Y)}"
    );
    Assert.Equal(shaft.MinPos.Y + shaft.AddPos.Y, plume.MinPos.Y, 3);
  }

  // Fails when a shallow bore gets quads under its plume or splits its smoke (mutant: the depth test of BoreSmoke
  // made `depth > 0`), or its plume starts under its foot (mutant: the plume's start held at BoreDepth).
  [Theory]
  [InlineData(1.5)]
  [InlineData(2.5)]
  public void A_shallow_bore_has_the_plume_alone(double depth) {
    SimpleParticleProperties plume = Assert.Single(
      Thrown(() =>
        PlumeQuads.StackSmoke(World.World, new Vec3d(0, Rim, 0), depth, 4f)
      )
    );

    Assert.Equal(Rim - depth, plume.MinPos.Y, 3);
    Assert.Equal(
      4f * PlumeQuads.Scale(PlumeQuads.StackSmokeMaxSize),
      Quantity([plume]),
      1e-4f
    );
  }

  // Fails when the smoke of an open end starts on a line or in the brick (mutant: half of EndSmoke 0.05), or passes the
  // brick over the mouth on its way out (mutant: the rise's Late changed to Stop).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("up")]
  [InlineData("down")]
  public void The_smoke_of_an_open_end_fills_the_flue_and_leaves_by_its_mouth(
    string side
  ) {
    BlockFacing face = BlockFacing.FromCode(side);
    Vec3i n = face.Normali;
    SimpleParticleProperties quad = Assert.Single(
      Thrown(() =>
        PlumeQuads.EndSmoke(World.World, new BlockPos(0, 0, 0, 0), face, 4f)
      )
    );
    double reach = GapVent.QuadReach * quad.MaxSize;
    double low = 0.5 - (PlumeQuads.FlueSide / 2);
    double[] from = [quad.MinPos.X, quad.MinPos.Y, quad.MinPos.Z];
    double[] add = [quad.AddPos.X, quad.AddPos.Y, quad.AddPos.Z];
    int[] toward = [n.X, n.Y, n.Z];
    for (int i = 0; i < 3; i++) {
      Assert.InRange(from[i], toward[i] == 0 ? low + reach : 0, 1);
      Assert.InRange(from[i] + add[i], 0, toward[i] == 0 ? 1 - low - reach : 1);
      // The plume out of an upward end starts near the axis.
      Assert.True(
        toward[i] != 0 || add[i] > (face == BlockFacing.UP ? 0.2 : 0.4)
      );
    }

    // The slowest quad from the back of the box, at its highest.
    var start = new Vec3d(
      n.X < 0 ? from[0] + add[0]
        : n.X > 0 ? from[0]
        : 0.5,
      n.Y > 0 ? from[1] : from[1] + add[1],
      n.Z < 0 ? from[2] + add[2]
        : n.Z > 0 ? from[2]
        : 0.5
    );
    var velocity = new Vec3f(
      Slow(n.X, quad.MinVelocity.X, quad.AddVelocity.X),
      n.Y == 0
        ? quad.MinVelocity.Y + quad.AddVelocity.Y
        : Slow(n.Y, quad.MinVelocity.Y, quad.AddVelocity.Y),
      Slow(n.Z, quad.MinVelocity.Z, quad.AddVelocity.Z)
    );
    double Out(Vec3d p) =>
      ((p.X - 0.5) * n.X) + ((p.Y - 0.5) * n.Y) + ((p.Z - 0.5) * n.Z) - 0.5;
    Vec3d[] path = [.. Path(quad, start, velocity)];
    Assert.True(Out(start) < -0.8);
    Assert.True(Out(path[^1]) > 0.5);
    if (n.Y == 0)
      Assert.All(
        path.Where(p => Out(p) < 0),
        p => Assert.True(p.Y < 1 - low, $"{p.Y} at {Out(p)}")
      );

    static float Slow(int toward, float min, float add) =>
      toward switch {
        0 => 0f,
        > 0 => min,
        _ => min + add,
      };
  }

  // Fails when the blast leaves the smoke as it is (mutant: ByBlast given 0 in SmokeOfBlast), or a step is out of order.
  [Fact]
  public void A_blown_fire_smokes_more_step_by_step() {
    HollowFireSite site = Lit(Hooded(Origin()));
    float At(float share) {
      site.Rig.Fire.MainBlast = share * MaxBlast;
      return Quantity(Smokes(site));
    }

    float still = At(0f);

    Assert.Equal(
      [2f, 2f, 3f, 4f, 4f],
      new[] { 0.05f, 0.33f, 0.6f, 0.7f, 1f }.Select(s =>
        MathF.Round(At(s) / still, 3)
      )
    );
  }

  // Fails with `+ blown` dropped in EmitSmoke, the Math.Min of MostSmoke or the halving of BoreSmoke dropped, or the
  // plume's quantities held at 1.
  [Fact]
  public void A_blown_fire_smokes_more_up_its_stack() {
    (Stack stack, HollowFireSite site) = Joined("bbbbbbbb");
    float Plume() => Quantity([Smoke(stack)[1]]);
    float still = Quantity(Smoke(stack));
    float stillOver = Plume();

    site.Rig.Fire.MainBlast = MaxBlast / 2f;
    float half = Quantity(Smoke(stack));
    float halfOver = Plume();
    site.Rig.Fire.MainBlast = MaxBlast;
    float full = Quantity(Smoke(stack));
    float fullOver = Plume();

    Assert.True(half > still && full > half, $"{still} {half} {full}");
    Assert.True(
      halfOver > stillOver && fullOver > halfOver,
      $"{stillOver} {halfOver} {fullOver}"
    );
    float most = 4f * PlumeQuads.Scale(PlumeQuads.StackSmokeMaxSize);
    Assert.Equal(most, full, 2);

    // The blown fire alone reaches the most; a hood forge adds its draught on top.
    Join(stack, 1, 2, "h");
    Tick(stack);
    Assert.Equal(most, Quantity(Smoke(stack)), 2);
  }

  // Fails when a part is drawn in another stage's brick (mutant: "brick5" and "brick6" exchanged in the definition).
  [Theory]
  [InlineData(2, 3, 1, 2)]
  [InlineData(1, 1, 2, 3)]
  public void Each_part_wears_the_brick_its_own_stage_paid(
    int hearth,
    int walls,
    int roof,
    int hood
  ) {
    HollowFireSite site = Hooded(Origin());
    site.Rcc.StoreVariant("brick3", $"tier{hearth}");
    site.Rcc.StoreVariant("brick5", $"tier{walls}");
    site.Rcc.StoreVariant("brick6", $"tier{roof}");
    site.Rcc.StoreVariant("brickflue", $"tier{hood}");
    var synced = new TreeAttribute();
    site.Rcc.ToTreeAttributes(synced);
    site.Rcc.FromTreeAttributes(synced, World.World);
    var own = Substitute.For<ITexPositionSource>();
    var tiers = new TextureAtlasPosition[4];
    for (int tier = 1; tier <= 3; tier++) {
      tiers[tier] = new TextureAtlasPosition();
      own[$"common-refractorybrick-fired-tier{tier}"].Returns(tiers[tier]);
    }
    var tesselator = Substitute.For<ITesselatorAPI>();
    tesselator.GetTextureSource((Block)null!).ReturnsForAnyArgs(own);

    ITexPositionSource worn = PartBrick.Worn(site.Rcc, tesselator).Source()!;

    Assert.Same(tiers[hearth], worn["fire1"]);
    Assert.Same(tiers[walls], worn["firewall"]);
    Assert.Same(tiers[roof], worn["firetop"]);
    Assert.Same(tiers[hood], worn["firehood"]);
  }

  // Fails when the brick of a leaf's lining is drawn under a code no stage binds (mutant: `fire1` changed to another code in
  // the definition's first binding).
  [Fact]
  public void The_door_linings_wear_a_paid_brick() {
    var bound = BlockHollowFire.Definitions("iiex").Single().ToJson()[
      "entityBehaviors"
    ]!.Single(b => (string?)b["name"] == "ExRightClickConstructable")[
      "properties"
    ]!["paidTextures"]!
      .Children<Newtonsoft.Json.Linq.JProperty>()
      .Select(p => "#" + p.Name)
      .ToHashSet();
    var shape = Newtonsoft.Json.Linq.JObject.Parse(
      System.IO.File.ReadAllText(HollowFireBuildTests.ShapeFile())
    );
    string[] linings =
    [
      .. shape
        .SelectTokens("$..children[?(@.name =~ /^Brick[EW][0-9]/)]")
        .SelectMany(e => e["faces"]!.Children())
        .Select(f => (string)f.First!["texture"]!)
        .Distinct(),
    ];
    Assert.NotEmpty(linings);
    Assert.Subset(bound, linings.ToHashSet());
  }

  // Fails when the hollow or the coke bed answers the tool of a marked flue with its own refusal (mutant: the
  // IsRefitTool test of Worked dropped), or any other item goes by unnamed.
  [Theory]
  [InlineData("game:chisel-iron", true, false)]
  [InlineData("game:chisel-iron", false, true)]
  [InlineData("game:clay-fire", true, true)]
  public void The_flues_tool_is_left_to_the_flue(
    string held,
    bool marked,
    bool refused
  ) {
    var site = new HollowFireSite();
    Lit(site);
    if (marked)
      Assert.Null(site.Rcc.MarkRefit(site.Rcc.Refits[0].Name).Code);

    HollowFireFireTests.Mouth(
      site.Rig,
      site.Of(held),
      HollowFireFireTests.WestBack
    );
    HollowFireFireTests.Fuel(site.Rig, site.Of(held));

    Assert.Equal(
      refused ? ["iiex-hollowfire-notstock", "iiex-firebox-notfuel"] : [],
      HollowFireFireTests.Errors(site.Rig)
    );
    Assert.False(site.Rig.Fire.IsRefitTool(null));
    Assert.Equal(0, site.Rcc.RefitStagesBuilt(site.Rcc.Refits[0].Name));
  }

  // Fails when a leaf is not worked by the tool of a marked flue (mutant: the `!turns` test of Worked dropped).
  [Fact]
  public void The_flues_tool_still_turns_a_leaf() {
    var site = new HollowFireSite();
    Assert.Null(site.Rcc.MarkRefit(site.Rcc.Refits[0].Name).Code);
    ItemStack chisel = site.Of("game:chisel-iron");
    Assert.True(site.Rig.Fire.IsRefitTool(chisel));

    HollowFireBlockTests.Click(site.Rig, "doorW", held: chisel);

    Assert.True(site.Rig.Fire.WestLifted);
  }
}
