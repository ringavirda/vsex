using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The face vice holds the work: a blank is seated by one click, a tool works its route step by step and
/// an empty hand takes the piece out.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchViceTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const string Shaft = "iiex:mpenergy-shaft-main-ns";

  internal sealed record Placed(BlockEntityWorkbench Bench, TestPlayer Player);

  internal ItemStack Stack(string code, int count = 1) =>
    new(shared.World.World.GetItem(new AssetLocation(code)), count);

  internal Placed Bench(BlockPos? at = null) {
    TestWorld world = shared.World;
    BlockPos pos = at ?? new BlockPos(2, 1, 2);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    foreach (
      string tool in new[]
      {
        "game:hammer-copper",
        "game:chisel-iron",
        "iiex:file-iron",
        "iiex:scraper-iron",
        "iiex:calipers-iron",
        "iiex:handdrill-iron",
      }
    )
      world.World.GetItem(new AssetLocation(tool)).Durability = 100;
    RccFake.Complete(bench);
    Assert.True(bench.ViceFitted);
    return new Placed(bench, TestPlayer.Create(world));
  }

  // The click the filler of the vice's cell forwards to the bench, as the game sends it; a blank that lies on the
  // top, or the piece lying there, is clicked on the bench top, where the game takes it.
  internal bool ClickVice(Placed p, bool shift = false) {
    var block = (BlockWorkbench)p.Bench.Block;
    if (p.Bench.TopLaid || p.Bench.LaysOnTop(p.Player.ActiveSlot.Itemstack))
      return block.OnBlockInteractStart(
        shared.World.World,
        p.Player.Player,
        new BlockSelection { Position = p.Bench.Pos.Copy() }
      );
    var sel = new BlockSelection {
      Position = p.Bench.Pos.Copy(),
      SelectionBoxId = BlockWorkbench.ViceControl,
    };
    BlockPos cell = p.Bench.Pos.AddCopy(
      ExOrientation.RotateOffset(new Vec3i(0, 0, 1), block.StructureAngle)
    );
    p.Player.Player.Entity.Controls.ShiftKey = shift;
    try {
      return ((IFillerInteractionTarget)block).OnFillerInteractStart(
        shared.World.World,
        p.Player.Player,
        sel,
        cell
      );
    } finally {
      p.Player.Player.Entity.Controls.ShiftKey = false;
    }
  }

  // A blank several routes take is seated by naming the route, as the picker sends it.
  internal void Seat(Placed p, ItemStack blank, string? pick = null) {
    p.Bench.SetViceOpen(true);
    p.Player.Hold(blank);
    if (pick == null)
      Assert.True(ClickVice(p));
    else
      Assert.True(p.Bench.SeatPicked(p.Player.Player, pick));
    p.Player.Hold(null);
  }

  internal void Work(Placed p, string tool, string? offhand, float seconds) {
    ItemStack? held = offhand == null ? null : Stack(offhand);
    if (held != null)
      held.StackSize = held.Collectible.Durability > 0 ? 1 : 2;
    p.Player.HoldOffHand(held);
    p.Player.Interact(p.Bench.Pos, Stack(tool), seconds: seconds);
    p.Player.Hold(null);
  }

  // Seconds of a hold that finishes a step of this many hits: chisel swings take 0.5 s, file and scraper 1 s.
  internal static float Hits(string tool, int hits) =>
    (hits * (tool.Contains("chisel") ? 0.5f : 1f)) + 0.2f;

  internal void Swing(Placed p, string tool, string? offhand, int hits) =>
    Work(p, tool, offhand, Hits(tool, hits));

  private void WorkRoute(Placed p) {
    Swing(p, "iiex:file-iron", null, 4);
    Work(p, "iiex:handdrill-iron", null, 4.2f);
    Swing(p, "iiex:file-iron", null, 2);
  }

  // A hold long enough to finish the chisel and file steps of any gear or casting route.
  private void WorkGearRoute(Placed p) {
    Work(p, "game:chisel-iron", "game:hammer-copper", 40f);
    Work(p, "game:chisel-iron", "game:hammer-copper", 40f);
    Work(p, "game:chisel-iron", "game:hammer-copper", 40f);
    Work(p, "iiex:file-iron", null, 60f);
    Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  // The drill and file steps of a worked-out shaft eye, each held long enough to finish.
  private void WorkEye(Placed p) {
    Work(p, "iiex:handdrill-iron", null, 30f);
    Work(p, "iiex:file-iron", null, 30f);
  }

  private void WorkEyeRoute(Placed p) {
    WorkEye(p);
    Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  private void WorkPinionRoute(Placed p) {
    WorkEye(p);
    WorkGearRoute(p);
  }

  private void WorkLineTeethRoute(Placed p) {
    Swing(p, "game:chisel-iron", "game:hammer-copper", 51);
    Swing(p, "game:chisel-iron", "game:hammer-copper", 51);
    Swing(p, "iiex:file-iron", null, 9);
    Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  private void WorkLine21TeethRoute(Placed p) {
    for (int i = 0; i < 3; i++)
      Swing(p, "game:chisel-iron", "game:hammer-copper", 46);
    Swing(p, "iiex:file-iron", null, 12);
    Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  private void WorkShuttleRoute(Placed p, int steps = 3) {
    Swing(p, "iiex:file-iron", null, 4);
    Swing(p, "iiex:file-iron", null, 2);
    if (steps > 2)
      Work(p, "iiex:calipers-iron", null, 1.2f);
  }

  private void CutThenDress(Placed p) {
    Swing(p, "game:chisel-iron", "game:hammer-copper", 12);
    Swing(p, "iiex:file-iron", null, 4);
  }

  private void Drill(Placed p, int steps) {
    for (int i = 0; i < steps; i++)
      Work(p, "iiex:handdrill-iron", null, 6.2f);
  }

  internal List<string> Cut(
    string blank,
    Action<Placed>? route = null,
    string? pick = null
  ) {
    Placed p = Bench();
    Seat(p, Stack(blank), pick);
    (route ?? WorkGearRoute)(p);
    foreach (ItemSlot slot in p.Player.Hotbar)
      slot.Itemstack = null;
    Assert.True(ClickVice(p));
    return
    [
      .. p
        .Player.Hotbar.Append(p.Player.ActiveSlot)
        .Where(s => !s.Empty)
        .Select(s => s.Itemstack.Collectible.Code.ToString()),
    ];
  }

  // The blank worked by its first vice route, the piece taken out and seated again, then worked by the second.
  internal List<string> CutChain(
    string blank,
    Action<Placed> first,
    string between,
    Action<Placed> second
  ) {
    Placed p = Bench();
    Seat(p, Stack(blank));
    first(p);
    Assert.True(ClickVice(p));
    foreach (ItemSlot slot in p.Player.Hotbar)
      slot.Itemstack = null;
    Seat(p, Stack(between));
    second(p);
    Assert.True(ClickVice(p));
    return
    [
      .. p
        .Player.Hotbar.Append(p.Player.ActiveSlot)
        .Where(s => !s.Empty)
        .Select(s => s.Itemstack.Collectible.Code.ToString()),
    ];
  }

  private List<string> CutPinion() =>
    CutChain(
      "iiex:castgearblankpinion",
      WorkEye,
      "iiex:gearblanksmall-drilled",
      WorkGearRoute
    );

  private List<string> CutSpur() =>
    CutChain(
      "iiex:castgearblankspur",
      WorkGearRoute,
      "iiex:gearblankspur-drilled",
      WorkGearRoute
    );

  private List<string> CutBevel() =>
    CutChain(
      "iiex:castgearblankbevel",
      WorkEye,
      "iiex:gearblankbevel-turned",
      WorkGearRoute
    );

  // Fails when the pinion's route takes the large blank, so the large blank no longer ends as a spur gear, or
  // when either gear misses its bit.
  [Fact]
  public void Pinion_is_cut_from_the_small_blank_at_the_vice() {
    List<string> pinion = CutPinion();
    List<string> spur = CutSpur();

    Assert.Contains("iiex:pinion", pinion);
    Assert.Contains("iiex:metalbit-castiron", pinion);
    Assert.DoesNotContain("iiex:spurgear", pinion);
    Assert.Contains("iiex:spurgear", spur);
    Assert.DoesNotContain("iiex:pinion", spur);
  }

  // Fails when a cog bundle is cut from the planks of another wood, or from more or fewer than one plank, or when its
  // sequence is not the saw then the knife.
  [Fact]
  public void A_cog_bundle_is_one_plank_of_its_own_wood() {
    List<GridRecipe> bundles =
    [
      .. shared.World.World.GridRecipes.Where(r =>
        r.Name?.ToString() == "iiex:wooden cog bundle"
      ),
    ];
    Assert.NotEmpty(bundles);
    foreach (string wood in PatternItemDefinitions.PatternWoods) {
      GridRecipe recipe = Assert.Single(
        bundles,
        r => r.Output.ResolvedItemStack?.Collectible.Code.Path == $"cog-{wood}"
      );
      CraftingRecipeIngredient plank = recipe.ResolvedIngredients.First(i =>
        i != null
      );

      Assert.Equal(1, plank.Quantity);
      Assert.True(plank.SatisfiesAsIngredient(Stack($"game:plank-{wood}")));
      Assert.All(
        PatternItemDefinitions.PatternWoods.Where(w => w != wood),
        other =>
          Assert.False(
            plank.SatisfiesAsIngredient(Stack($"game:plank-{other}"))
          )
      );
    }

    CraftSequence sequence = CraftSequenceRegistry.Shared.Sequence(
      BlockEntityWorkbench.Machine,
      "iiex:wooden cog bundle"
    )!;
    Assert.Equal(
      ["game:saw-*", "game:knife-*"],
      sequence.Steps.Select(st => st.Tool)
    );
  }

  // Fails when the rod's route returns no millscale beside its metal bit, or finishes before its third step.
  [Fact]
  public void Turned_rod_bench_route_returns_bit_and_scale() {
    void ChiselFileGauge(Placed p) {
      Swing(p, "game:chisel-iron", "game:hammer-copper", 4);
      Swing(p, "iiex:file-iron", null, 4);
      Work(p, "iiex:calipers-iron", null, 1.2f);
    }

    List<string> turned = Cut("game:rod-iron", ChiselFileGauge);
    List<string> short2 = Cut(
      "game:rod-iron",
      p => {
        Swing(p, "game:chisel-iron", "game:hammer-copper", 4);
        Swing(p, "iiex:file-iron", null, 4);
      }
    );

    Assert.Contains("iiex:turnedrod-iron", turned);
    Assert.Contains("game:metalbit-iron", turned);
    Assert.Contains("iiex:millscale", turned);
    Assert.DoesNotContain("iiex:turnedrod-iron", short2);
  }

  // Fails when any grid recipe, a vice route included, makes the slide bar, or when the rod's vice route is no longer
  // the turned rod's.
  [Fact]
  public void Slidebar_has_no_bench_route() {
    IWorldAccessor world = shared.World.World;

    Assert.DoesNotContain(
      world.GridRecipes,
      r => r.Output?.Code?.ToString() == "iiex:slidebar-iron"
    );
    Assert.Equal(
      "iiex:turnedrod-iron",
      ViceRoutes.For(world, Stack("game:rod-iron"))!.Output.Code.ToString()
    );
  }

  // Fails when the helve's route leaves no bit, or its four steps in order do not give the worked helve.
  [Fact]
  public void Cast_helve_works_to_the_helve_and_returns_one_bit() {
    List<string> cut = Cut(
      "iiex:cast-bellyhelve-helve",
      p => {
        Swing(p, "iiex:file-iron", null, 5);
        Work(p, "iiex:calipers-iron", null, 1.2f);
        Swing(p, "game:chisel-iron", "game:hammer-copper", 9);
        Swing(p, "iiex:file-iron", null, 3);
      }
    );

    Assert.Contains("iiex:bellyhelve-helve", cut);
    Assert.Single(cut, "iiex:metalbit-castiron");
  }

  // Fails when the prop stand finishes on fewer than its two pin-bore drills, or still asks a drill past them.
  [Fact]
  public void Prop_stand_bores_its_pin_only() {
    List<string> two = Cut("iiex:cast-bellyhelve-propstand", p => Drill(p, 2));
    List<string> one = Cut("iiex:cast-bellyhelve-propstand", p => Drill(p, 1));

    Assert.Contains("iiex:bellyhelve-propstand", two);
    Assert.DoesNotContain("iiex:bellyhelve-propstand", one);
  }

  // Fails when the standard asks a drill after the file, so the file alone no longer finishes it.
  [Fact]
  public void Helve_standard_files_its_joints_only() {
    List<string> filed = Cut(
      "iiex:cast-bellyhelve-standard",
      p => Swing(p, "iiex:file-iron", null, 3)
    );
    List<string> drilled = Cut(
      "iiex:cast-bellyhelve-standard",
      p => Drill(p, 1)
    );

    Assert.Contains("iiex:bellyhelve-standard", filed);
    Assert.DoesNotContain("iiex:bellyhelve-standard", drilled);
  }

  // Fails when the cam ring's route returns no bit, or does not end in the worked cam ring.
  [Fact]
  public void Camring_bench_route_returns_one_bit() {
    List<string> cut = Cut("iiex:cast-bellyhelve-camring");

    Assert.Contains("iiex:bellyhelve-camring", cut);
    Assert.Single(cut, "iiex:metalbit-castiron");
  }

  // Fails when the anvil's route returns no bit, or does not end in the worked anvil.
  [Fact]
  public void Cast_anvil_works_to_the_anvil_and_returns_one_bit() {
    List<string> cut = Cut("iiex:cast-bellyhelve-anvil", CutThenDress);

    Assert.Contains("iiex:bellyhelve-anvil", cut);
    Assert.Single(cut, "iiex:metalbit-castiron");
  }

  // Fails when the anvil's steps are swapped, so dressing the seat before it is cut still finishes it.
  [Fact]
  public void Anvil_seat_is_cut_before_it_is_dressed() {
    List<string> right = Cut("iiex:cast-bellyhelve-anvil", CutThenDress);
    List<string> swapped = Cut(
      "iiex:cast-bellyhelve-anvil",
      p => {
        Swing(p, "iiex:file-iron", null, 4);
        Swing(p, "game:chisel-iron", "game:hammer-copper", 12);
      }
    );

    Assert.Contains("iiex:bellyhelve-anvil", right);
    Assert.DoesNotContain("iiex:bellyhelve-anvil", swapped);
  }

  // Fails when a ring shroud's route takes the other size's casting or the shuttle's, or misses its bit.
  [Fact]
  public void Ring_shrouds_are_cut_from_their_castings_at_the_vice() {
    List<string> normal = Cut("iiex:cast-breastwheel-ringshroud");
    List<string> large = Cut("iiex:cast-breastwheellarge-ringshroud");

    Assert.Contains("iiex:breastwheel-ringshroud", normal);
    Assert.Contains("iiex:metalbit-castiron", normal);
    Assert.DoesNotContain("iiex:breastwheellarge-ringshroud", normal);
    Assert.Contains("iiex:breastwheellarge-ringshroud", large);
    Assert.DoesNotContain("iiex:breastwheel-ringshroud", large);
  }

  // Fails when either ring shroud's route drops its calipers step, so chisel and file alone finish it.
  [Fact]
  public void Ring_shrouds_need_all_three_steps_at_the_vice() {
    void ChiselAndFile(Placed p) {
      Swing(p, "game:chisel-iron", "game:hammer-copper", 13);
      Swing(p, "iiex:file-iron", null, 4);
    }

    List<string> normal = Cut(
      "iiex:cast-breastwheel-ringshroud",
      ChiselAndFile
    );
    List<string> large = Cut(
      "iiex:cast-breastwheellarge-ringshroud",
      ChiselAndFile
    );

    Assert.DoesNotContain("iiex:breastwheel-ringshroud", normal);
    Assert.DoesNotContain("iiex:breastwheellarge-ringshroud", large);
  }

  // Fails when a shuttle's route drops its calipers step, so two filings finish it, or when either size's casting
  // leaves the wrong worked shuttle.
  [Fact]
  public void Shuttles_are_filed_in_three_steps_at_the_vice() {
    List<string> normal = Cut(
      "iiex:cast-breastwheel-shuttle",
      p => WorkShuttleRoute(p)
    );
    List<string> large = Cut(
      "iiex:cast-breastwheellarge-shuttle",
      p => WorkShuttleRoute(p)
    );
    List<string> short2 = Cut(
      "iiex:cast-breastwheel-shuttle",
      p => WorkShuttleRoute(p, 2)
    );

    Assert.Contains("iiex:breastwheel-shuttle", normal);
    Assert.Contains("iiex:metalbit-castiron", normal);
    Assert.Contains("iiex:breastwheellarge-shuttle", large);
    Assert.DoesNotContain("iiex:breastwheel-shuttle", short2);
  }

  // Fails when the bush blank has no vice route, so the blank crafts at a grid, or when the bush needs fewer than its
  // three steps, or sheds other than the 38 bits of brass cut away.
  [Fact]
  public void Bush_is_vice_work_on_its_blank() {
    void FileScrapeGauge(Placed p) {
      Swing(p, "iiex:file-iron", null, 9);
      Swing(p, "iiex:scraper-iron", null, 9);
      Work(p, "iiex:calipers-iron", null, 1.2f);
    }

    List<string> bush = Cut("iiex:bushblank-brass", FileScrapeGauge);
    List<string> short2 = Cut(
      "iiex:bushblank-brass",
      p => {
        Swing(p, "iiex:file-iron", null, 9);
        Swing(p, "iiex:scraper-iron", null, 9);
      }
    );

    Assert.Contains("iiex:bush-brass", bush);
    Placed cut = Bench(new BlockPos(6, 1, 2));
    Seat(cut, Stack("iiex:bushblank-brass"));
    FileScrapeGauge(cut);
    foreach (ItemSlot slot in cut.Player.Hotbar)
      slot.Itemstack = null;
    Assert.True(ClickVice(cut));
    Assert.Equal(
      38,
      cut.Player.Hotbar.Append(cut.Player.ActiveSlot)
        .Where(s =>
          s.Itemstack?.Collectible.Code.ToString() == "game:metalbit-brass"
        )
        .Sum(s => s.StackSize)
    );
    Assert.DoesNotContain("iiex:bush-brass", short2);
    Assert.NotNull(
      ViceRoutes.For(shared.World.World, Stack("iiex:bushblank-brass"))
    );
  }

  // Fails when a vice route declares no place, or holds in the vice a blank whose gripped middle is thicker than the
  // jaws open (mutant: the cast shaft's pose turned to grip it along its length); a held blank may overhang the jaws.
  [Fact]
  public void Every_vice_route_declares_the_place_its_blank_s_grip_gives() {
    BenchShapes.Install();
    List<ResolvedJob> routes = [.. ViceRoutes.All(shared.World.World)];

    Assert.Equal(66, routes.Count);
    var wrong = new List<string>();
    foreach (ResolvedJob route in routes) {
      string? place = route.Job.Show.Seat;
      if (place == BenchDrawing.AtTop)
        continue;
      if (place != BenchDrawing.AtVice) {
        wrong.Add(
          $"{ViceRouteNames.Of(route)}: declares {place ?? "no place"}"
        );
        continue;
      }
      ItemStack blank = route.Piece.ResolvedItemStack!;
      float jaw = BenchDrawing.JawAngle(
        BenchPiece.Mesh(shared.World.Api, blank)!,
        ViceRoutes.Hold(route, false, 0f)!
      );
      if (jaw >= BenchDrawing.ViceMaxAngle - 0.01f)
        wrong.Add(
          $"{ViceRouteNames.Of(route)}: {blank.Collectible.Code} is thicker than the jaws open"
        );
    }

    Assert.True(wrong.Count == 0, string.Join("; ", wrong));
  }

  // Fails when Making looks a finished part's route up by anything but its output: the helve is then drawn
  // where the vice's blank goes.
  [Fact]
  public void The_finished_helve_finds_its_route_and_the_top_place() {
    ResolvedJob route = ViceRoutes.Making(
      shared.World.World,
      Stack($"iiex:{HelveBenchItemDefinitions.HelveCode}")
    )!;

    Assert.Equal("iiex:belly helve (on the top)", ViceRouteNames.Of(route));
    Assert.Equal(BenchDrawing.AtTop, ViceRoutes.PlaceOf(route));
  }

  // Fails when a top route other than the helve's declares the blank turned over, or the helve's stops: the helve
  // then lies on its flanges and lifter boss, the side its route chips, and a piece whose top is worked lies on it.
  [Fact]
  public void Only_the_helve_route_turns_its_blank_over() {
    string[] turned =
    [
      .. ViceRoutes
        .All(shared.World.World)
        .Where(ViceRoutes.TurnedOver)
        .Select(ViceRouteNames.Of),
    ];

    Assert.Equal(["iiex:belly helve (on the top)"], turned);
    Assert.False(ViceRoutes.TurnedOver(null));
  }

  // Fails when a grid recipe makes a spur gear, from ingots or from cast iron, or a vice route from the cast blank does.
  [Fact]
  public void Spur_gear_has_no_grid_route() {
    Assert.DoesNotContain(
      EnergyRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => (JArray)d.ToJson()),
      r => (string?)r["output"]?["code"] == "iiex:spurgear"
    );

    Job only = Assert.Single(
      JobRegistry.Shared.JobsOf(ViceRoutes.Machine),
      j => j.Product.Code == "iiex:spurgear"
    );
    Assert.Equal("iiex:gearblankspur-drilled", only.Piece.Code);
  }

  // Fails when a pulley's route outputs the cast blank, another size's pulley or no bit: each blank must come out as
  // the pulley of its own size bored to the main, with one cast-iron bit.
  [Theory]
  [InlineData(1, 2)]
  [InlineData(2, 1)]
  public void Pulley_route_bores_main(int size, int other) {
    List<string> made = Cut($"iiex:castpulley-{size}", WorkEyeRoute);

    Assert.Contains($"iiex:pulley-{size}-main", made);
    Assert.DoesNotContain($"iiex:pulley-{other}-main", made);
    Assert.DoesNotContain($"iiex:castpulley-{size}", made);
    Assert.Contains("iiex:metalbit-castiron", made);
  }

  // Fails when a line gear's route outputs the cast blank, another wheel or no bit: each blank must come out as
  // the wheel of its own pitch bored to the main, with one cast-iron bit.
  [Theory]
  [InlineData(16, 21)]
  [InlineData(21, 11)]
  [InlineData(11, 16)]
  public void Line_gear_route_cuts_its_own_wheel(int wheel, int other) {
    List<string> made = Cut(
      $"iiex:linegearblank-{wheel}-drilled",
      wheel == 21 ? WorkLine21TeethRoute : WorkLineTeethRoute
    );

    Assert.Contains($"iiex:linegear-{wheel}-main", made);
    Assert.DoesNotContain($"iiex:linegear-{other}-main", made);
    Assert.DoesNotContain($"iiex:castlinegearblank-{wheel}", made);
    Assert.DoesNotContain($"iiex:linegearblank-{wheel}-drilled", made);
    Assert.Contains("iiex:metalbit-castiron", made);
  }

  // Fails when an L11 or L16 casting has no eye route on the top, or its route outputs the casting, the finished wheel
  // or no bit: it must come out as the drilled blank, with one cast-iron bit.
  [Theory]
  [InlineData(11, 16)]
  [InlineData(16, 11)]
  public void Line_gear_castings_are_drilled_by_hand_to_their_blanks(
    int wheel,
    int other
  ) {
    List<string> made = Cut($"iiex:castlinegearblank-{wheel}", WorkEye);

    Assert.Contains($"iiex:linegearblank-{wheel}-drilled", made);
    Assert.DoesNotContain($"iiex:linegearblank-{other}-drilled", made);
    Assert.DoesNotContain($"iiex:linegear-{wheel}-main", made);
    Assert.DoesNotContain($"iiex:castlinegearblank-{wheel}", made);
    Assert.Contains("iiex:metalbit-castiron", made);
  }

  // Fails when the L21 casting's route outputs the casting, the finished wheel or no bit: it must come out as the
  // drilled blank, with one cast-iron bit.
  [Fact]
  public void Line_gear_21_casting_is_drilled_to_its_blank() {
    List<string> made = Cut("iiex:castlinegearblank-21", WorkEye);

    Assert.Contains("iiex:linegearblank-21-drilled", made);
    Assert.DoesNotContain("iiex:linegear-21-main", made);
    Assert.DoesNotContain("iiex:castlinegearblank-21", made);
    Assert.Contains("iiex:metalbit-castiron", made);
  }

  // Fails when the drill step of any of the eye routes is missing or the eye's file step is not its second.
  [Fact]
  public void Shaft_eye_routes_drill_then_file_the_eye() {
    _ = shared.World;
    foreach (
      string recipe in new[]
      {
        "iiex:bored bevel gear blank (at the vice)",
        "iiex:drilled pinion blank (at the vice)",
        "iiex:pulley, size 1 (at the vice)",
        "iiex:pulley, size 2 (on the top)",
        "iiex:drilled line gear 21 blank (on the top)",
        "iiex:drilled line gear 16 blank (on the top)",
        "iiex:drilled line gear 11 blank (on the top)",
      }
    ) {
      CraftSequence steps = CraftSequenceRegistry.Shared.Sequence(
        "iiex:workbench-vice",
        recipe
      )!;
      Assert.StartsWith("iiex:handdrill", steps.Steps[0].Tool);
      Assert.Equal("iiex:craftstep-eye-1", steps.Steps[0].Help);
      Assert.StartsWith("iiex:file", steps.Steps[1].Tool);
      Assert.Equal("iiex:craftstep-eye-2", steps.Steps[1].Help);
    }
  }

  // Fails when the size 2 blank's recipe leaves out the bolts, takes other than two halves or six bolts, or the
  // bench sequence is not the wrench's two hits.
  [Fact]
  public void Size2_takes_two_halves_and_bolts() {
    JToken recipe = EnergyRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => (JArray)d.ToJson())
      .Single(r => (string?)r["output"]?["code"] == "iiex:castpulley-2");

    JToken ingredients = recipe["ingredients"]!;
    Assert.Equal("iiex:castpulley-2-half", (string?)ingredients["H"]!["code"]);
    Assert.Equal(2, (int?)ingredients["H"]!["quantity"]);
    Assert.Equal("iiex:bolt", (string?)ingredients["B"]!["code"]);
    Assert.Equal(6, (int?)ingredients["B"]!["quantity"]);

    CraftStep step = Assert.Single(
      CraftSequenceRegistry
        .Shared.Sequence(
          BlockEntityWorkbench.Machine,
          "iiex:pulley blank, size 2 (bolted)"
        )!
        .Steps
    );
    Assert.Equal("game:wrench-*", step.Tool);
    Assert.Equal(2, step.Hits);
  }

  // Fails when the bevel route takes a spur blank, or when the gear misses its bit.
  [Fact]
  public void Bevel_gear_is_cut_from_the_bevel_blank_at_the_vice() {
    List<string> bevel = CutBevel();
    List<string> spur = CutSpur();

    Assert.Contains("iiex:bevelgear", bevel);
    Assert.Contains("iiex:metalbit-castiron", bevel);
    Assert.DoesNotContain("iiex:bevelgear", spur);
  }

  // Fails when a grid recipe makes a bevel gear, or a vice route from another blank does.
  [Fact]
  public void Bevel_gear_has_no_grid_route() {
    Assert.DoesNotContain(
      EnergyRecipeDefinitions
        .Definitions("iiex")
        .SelectMany(d => (JArray)d.ToJson()),
      r => (string?)r["output"]?["code"] == "iiex:bevelgear"
    );

    Job only = Assert.Single(
      JobRegistry.Shared.JobsOf(ViceRoutes.Machine),
      j => j.Product.Code == "iiex:bevelgear"
    );
    Assert.Equal("iiex:gearblankbevel-turned", only.Piece.Code);
  }

  // The thinnest side of a stack's shape, in voxels.
  private float Thickness(ItemStack stack) {
    BenchShapes.Install();
    (Vec3f min, Vec3f max) = BenchPiece.Bounds(shared.World.Api, stack)!.Value;
    return 16f
      * Math.Min(Math.Min(max.X - min.X, max.Y - min.Y), max.Z - min.Z);
  }

  // Fails when a block piece is measured by its whole shape instead of its shapeInventory: the shaft's keys and
  // doubled lips are drawn on top of its barrel, as the bench drew it twice.
  [Fact]
  public void A_block_piece_is_measured_by_its_inventory_shape() {
    BenchShapes.Install();
    Block block = shared.World.World.GetBlock(new AssetLocation(Shaft));
    Assert.NotNull(block.ShapeInventory);
    var part = new ItemStack(block);
    int drawn = BenchPiece.Mesh(shared.World.Api, part)!.Count;
    (_, Vec3f drawnMax) = BenchPiece.Bounds(shared.World.Api, part)!.Value;

    CompositeShape inventory = block.ShapeInventory;
    block.ShapeInventory = null;
    try {
      int whole = BenchPiece.Mesh(shared.World.Api, part)!.Count;
      (_, Vec3f wholeMax) = BenchPiece.Bounds(shared.World.Api, part)!.Value;
      Assert.True(drawn < whole, $"{drawn} triangles against {whole}");
      Assert.True(drawnMax.Y < wholeMax.Y);
    } finally {
      block.ShapeInventory = inventory;
    }
    Assert.Equal(0, drawn % 12);
  }

  // Fails when the moving jaw does not stand where its top edge meets the blank's mesh once it is seated: the old
  // shut pose, or a jaw angle read from the bounds or another side of the shape.
  [Theory]
  [InlineData("iiex:bushblank-brass", 4.3f)]
  [InlineData("iiex:cast-bellyhelve-camring", 3.5f)]
  [InlineData("iiex:castshaft", 4.24f)]
  public void The_moving_jaw_meets_the_seated_blank(
    string blank,
    float thickness
  ) {
    Placed p = Bench();
    ItemStack stack = Stack(blank);
    Assert.Equal(thickness, Thickness(stack), 0.02f);
    List<BenchDrawing.Triangle> mesh = BenchPiece.Mesh(
      shared.World.Api,
      stack
    )!;

    float[] pose = ViceRoutes.Hold(
      ViceRoutes.For(shared.World.World, stack),
      false,
      0f
    )!;

    Seat(p, stack);

    Assert.Equal(BenchDrawing.JawAngle(mesh, pose), p.Bench.ViceJaw, 0.01f);
    Assert.InRange(
      WorkbenchViceJawTests.Gaps(mesh, pose, p.Bench.ViceJaw).Moving,
      -0.01f,
      0.05f
    );
  }

  // Fails when the vice with nothing in it is anything but shut, or the open vice stops standing at the open
  // clip's angle, or a pull leaves the jaw at the blank.
  [Fact]
  public void The_empty_vice_is_shut_and_opens_by_hand_to_the_open_angle() {
    Placed p = Bench();
    p.Bench.MarkDirty();
    Assert.Equal(0f, p.Bench.ViceJaw);

    p.Bench.SetViceOpen(true);
    Assert.Equal(BenchDrawing.ViceOpenAngle, p.Bench.ViceJaw);

    Seat(p, Stack("iiex:castshaft"));
    Assert.True(p.Bench.ViceJaw > 0f);
    Assert.NotEqual(BenchDrawing.ViceOpenAngle, p.Bench.ViceJaw);
    Assert.True(ClickVice(p));
    Assert.Equal(BenchDrawing.ViceOpenAngle, p.Bench.ViceJaw);
  }

  // Fails when the jaw stays at the blank once its part stands in the vice: the part is thinner or thicker than
  // the blank was.
  [Fact]
  public void The_moving_jaw_meets_the_finished_part() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));
    WorkRoute(p);
    Assert.True(p.Bench.PieceInVice);

    var part = new ItemStack(
      shared.World.World.GetBlock(new AssetLocation(Shaft))
    );
    Assert.Equal(
      BenchDrawing.JawAngle(
        BenchPiece.Mesh(shared.World.Api, part)!,
        ViceRoutes.Hold(ViceRoutes.Making(shared.World.World, part), true, 0f)!
      ),
      p.Bench.ViceJaw,
      0.01f
    );
    Assert.NotEqual(Thickness(Stack("iiex:castshaft")), Thickness(part), 0.2f);
  }

  // Fails when the click leaves the vice open, or keeps the blank in hand.
  [Fact]
  public void One_click_seats_the_blank_and_shuts() {
    Placed p = Bench();
    p.Bench.SetViceOpen(true);
    p.Player.Hold(Stack("iiex:castshaft", 2));

    Assert.True(ClickVice(p));

    Assert.False(p.Bench.ViceOpen);
    Assert.Equal(
      "iiex:castshaft",
      p.Bench.Inventory[BlockEntityWorkbench.ViceSlot]
        .Itemstack.Collectible.Code.ToString()
    );
    Assert.Equal(1, p.Player.ActiveSlot.Itemstack.StackSize);
  }

  // Fails when a pull leaves the bits behind or the part in the jaws.
  [Fact]
  public void Empty_hand_pulls_the_piece_with_its_bits() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));
    WorkRoute(p);
    Assert.True(p.Bench.PieceInVice);

    Assert.True(ClickVice(p));

    var got = p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .Where(s => !s.Empty)
      .Select(s => s.Itemstack.Collectible.Code.ToString())
      .ToList();
    Assert.Contains(Shaft, got);
    Assert.Contains("iiex:metalbit-castiron", got);
    Assert.False(p.Bench.PieceInVice);
    Assert.False(p.Bench.ViceLoaded);
  }

  // The cast shaft worked and taken with every other slot full: the shaft fills the hand, its bits stay.
  private Placed Stranded() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));
    WorkRoute(p);
    foreach (ItemSlot slot in p.Player.Hotbar)
      if (slot != p.Player.ActiveSlot)
        slot.Itemstack = Stack("game:hammer-copper");
    Assert.True(ClickVice(p));
    Assert.False(p.Bench.ViceLoaded);
    Assert.False(p.Bench.Inventory[BlockEntityWorkbench.BitsSlot].Empty);
    return p;
  }

  private static string[] Lines(Placed p) =>
    [
      .. p
        .Player.ServerPlayer!.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
          && (string)c.GetArguments()[0]! == BlockEntityWorkbench.StepLineCode
        )
        .Select(c => (string)c.GetArguments()[1]!),
    ];

  // Fails when an empty hand no longer takes bits left behind (mutant: the byproducts branch of Click dropped).
  [Fact]
  public void Empty_hand_takes_the_bits_left_behind() {
    Placed p = Stranded();
    p.Player.Hold(null);

    Assert.True(ClickVice(p));

    Assert.True(p.Bench.Inventory[BlockEntityWorkbench.BitsSlot].Empty);
    Assert.Equal(
      "iiex:metalbit-castiron",
      p.Player.ActiveSlot.Itemstack.Collectible.Code.ToString()
    );
  }

  // Fails when a blank refused at the vice over waiting bits is sent to the output slot (mutant: Seat tells the
  // output-full line).
  [Fact]
  public void A_blank_is_refused_by_name_while_bits_wait() {
    Placed p = Stranded();
    p.Player.Hold(Stack("iiex:castshaft"));

    ClickVice(p);

    Assert.False(p.Bench.ViceLoaded);
    Assert.StartsWith("iiex:workbench-byproducts", Assert.Single(Lines(p)));
  }

  // Fails when a top piece refused over waiting bits is sent to the output slot (mutant: Lay tells the
  // output-full line).
  [Fact]
  public void A_top_piece_is_refused_by_name_while_bits_wait() {
    Placed p = Stranded();
    p.Player.Hold(Stack("iiex:cast-bellyhelve-helve"));

    ClickVice(p);

    Assert.False(p.Bench.TopLaid);
    Assert.StartsWith("iiex:workbench-byproducts", Assert.Single(Lines(p)));
  }

  // Fails when a finished craft stays on the bench with room in the inventory (mutant: both gives of Work dropped),
  // or what does not fit leaves the output slot.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Cast_pipes_go_to_the_inventory_as_far_as_they_fit(bool full) {
    Placed p = Bench();
    GridRecipe recipe = shared.World.World.GridRecipes.First(r =>
      r.Name.ToString() == "iiex:cast piping (straight)"
    );
    CraftOrder order = p
      .Bench.Orders(shared.World.World)
      .Single(o => ReferenceEquals(o.Grid, recipe));
    foreach (CraftInput input in order.Inputs) {
      ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
      laid.StackSize = input.Ingredient.Quantity;
      p.Bench.Inventory[input.Slot].Itemstack = laid;
    }
    ItemStack hammer = Stack("game:hammer-copper");
    if (full)
      foreach (ItemSlot slot in p.Player.Hotbar)
        slot.Itemstack = hammer.Clone();

    Assert.True(p.Player.Interact(p.Bench.Pos, hammer, seconds: 2.2f));

    ItemSlot output = p.Bench.Inventory[BlockEntityWorkbench.OutputSlot];
    ItemStack pipes = Assert
      .Single(
        p.Player.Hotbar.Append(output)
          .Where(s =>
            !s.Empty && !s.Itemstack.Collectible.Code.Path.StartsWith("hammer-")
          )
      )
      .Itemstack;
    Assert.Equal(2, pipes.StackSize);
    Assert.Equal(!full, output.Empty);
  }

  // Fails when the cast shaft's route is not the file step, the drill step, then the file step that squares the
  // holes, or the drill's holes are counted in hits instead of held seconds.
  [Fact]
  public void Cast_shaft_route_is_file_drill_file() {
    _ = shared.World;
    CraftSequence sequence = CraftSequenceRegistry.Shared.Sequence(
      "iiex:workbench-vice",
      "iiex:cast main shaft (at the vice)"
    )!;

    Assert.Equal(
      ["iiex:file-*", "iiex:handdrill-*", "iiex:file-*"],
      sequence.Steps.Select(st => st.Tool)
    );
    Assert.Equal(4, sequence.Steps[0].Hits);
    Assert.Equal(0, sequence.Steps[1].Hits);
    Assert.Equal(4f, sequence.Steps[1].Seconds);
    Assert.Equal(2, sequence.Steps[2].Hits);
    Assert.All(sequence.Steps, st => Assert.Null(st.Offhand));
  }

  // Fails when the drill step finishes before the file step, or the file step alone finishes the route.
  [Fact]
  public void Cast_shaft_drill_waits_for_the_file() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));

    Work(p, "iiex:handdrill-iron", null, 30f);
    Assert.Equal(0, p.Bench.SequenceStep);

    Swing(p, "iiex:file-iron", null, 4);
    Assert.Equal(1, p.Bench.SequenceStep);
    Assert.False(p.Bench.PieceInVice);
  }

  // Fails when the square-filing step takes the drill, finishes ahead of the drill step, or the drill step alone
  // finishes the route.
  [Fact]
  public void Cast_shaft_key_hole_is_filed_square_after_the_drill() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));
    Swing(p, "iiex:file-iron", null, 4);

    Swing(p, "iiex:file-iron", null, 2);
    Assert.Equal(1, p.Bench.SequenceStep);

    Work(p, "iiex:handdrill-iron", null, 4.2f);
    Assert.Equal(2, p.Bench.SequenceStep);
    Assert.False(p.Bench.PieceInVice);

    Work(p, "iiex:handdrill-iron", null, 30f);
    Assert.Equal(2, p.Bench.SequenceStep);

    Swing(p, "iiex:file-iron", null, 2);
    Assert.True(p.Bench.PieceInVice);
  }

  // Fails when a tool other than the step's, or the drill ahead of its turn, advances the step.
  [Fact]
  public void Wrong_tool_does_nothing() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));

    Work(p, "iiex:handdrill-iron", null, 30f);
    Work(p, "game:hammer-copper", "game:tongs", 4f);
    Work(p, "game:chisel-iron", "game:hammer-copper", 4f);

    Assert.Equal(0, p.Bench.SequenceStep);
    Assert.False(p.Bench.PieceInVice);
    Assert.False(p.Bench.Inventory[BlockEntityWorkbench.ViceSlot].Empty);
  }

  // Fails when every offhand item of a step is used up: the hammer of a chiselling step is worn, not eaten.
  [Fact]
  public void Offhand_hammer_is_kept() {
    Placed p = Bench();
    Seat(p, Stack("iiex:casthandwheel"));

    Swing(p, "game:chisel-iron", "game:hammer-copper", 2);

    Assert.Equal(1, p.Bench.SequenceStep);
    Assert.Equal(
      "game:hammer-copper",
      p.Player.OffHandSlot.Itemstack.Collectible.Code.ToString()
    );
  }

  // Fails when a shift-click on the vice still works the vice: the loaded vice then cannot be passed to open the
  // window.
  [Fact]
  public void Shift_click_opens_the_window_with_a_loaded_vice() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));
    WorkRoute(p);

    ClickVice(p, true);

    Assert.True(p.Bench.PieceInVice);
    Assert.True(p.Player.ActiveSlot.Empty);
  }

  // Fails when a click on the bench top reaches the vice: an empty hand on the top then pulls the piece.
  [Fact]
  public void A_click_on_the_top_leaves_a_loaded_vice() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));
    WorkRoute(p);

    p.Player.Interact(p.Bench.Pos);

    Assert.True(p.Bench.PieceInVice);
    Assert.True(p.Player.ActiveSlot.Empty);
  }

  // Fails when a pulled half-worked blank goes back to its first step.
  [Fact]
  public void Reseated_blank_keeps_its_step() {
    Placed p = Bench();
    Seat(p, Stack("iiex:castshaft"));
    Swing(p, "iiex:file-iron", null, 4);
    Assert.Equal(1, p.Bench.SequenceStep);

    Assert.True(ClickVice(p));
    Assert.Equal(0, p.Bench.SequenceStep);
    ItemStack blank = p
      .Player.Hotbar.Append(p.Player.ActiveSlot)
      .First(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "castshaft")
      .Itemstack;
    Seat(p, blank);

    Assert.Equal(1, p.Bench.SequenceStep);
    Assert.False(p.Bench.PieceInVice);
    Work(p, "iiex:handdrill-iron", null, 4.2f);
    Assert.Equal(2, p.Bench.SequenceStep);
    Swing(p, "iiex:file-iron", null, 2);
    Assert.True(p.Bench.PieceInVice);
  }

  private (CraftSequenceRun Run, ItemSlot[] Slots) Counted() {
    TestWorld world = shared.World;
    ItemSlot[] slots =
    [
      new DummySlot(Stack("iiex:castshaft")),
      new DummySlot(),
    ];
    var sequence = new CraftSequence(
      "test",
      [
        new CraftStep("game:chisel-*", null, 0f, null, null, null, null, 7),
        new CraftStep("game:chisel-*", null, 1f, null, null, null),
      ],
      []
    );
    CraftOrder order = new(
      "test",
      [
        new CraftInput(
          0,
          "blank",
          new CraftingRecipeIngredient
          {
            Type = EnumItemClass.Item,
            Code = new AssetLocation("iiex:castshaft"),
            Quantity = 1,
          }
        ),
      ],
      null,
      null,
      [1],
      Stack("iiex:castshaft")
    );
    order.Inputs[0].Ingredient.Resolve(world.World, "test");
    return (new CraftSequenceRun(sequence, order, slots, new Random(1)), slots);
  }

  // Fails when a held chisel stops at each hit instead of swinging on: the 7-hit step finishes in one hold.
  [Fact]
  public void A_held_tool_swings_on_to_the_step_s_hits() {
    TestWorld world = shared.World;
    (CraftSequenceRun run, _) = Counted();
    var chisel = new DummySlot(Stack("game:chisel-iron"));

    int frames = 0;
    CraftSequenceProgress progress;
    bool goes;
    do
      progress = ViceWork.Hold(
      run,
      world.World,
      0.1f,
      chisel,
      null,
      null,
      out goes
    );
    while (goes && ++frames < 100);

    Assert.Equal(CraftSequenceProgress.StepDone, progress);
    Assert.Equal(1, run.Step);
    Assert.Equal(0, run.Struck);
  }

  // Fails when a hit of a held counted step stops wearing the tool: seven hits cost seven points, the last at the step's end.
  [Fact]
  public void Each_hit_of_a_counted_step_wears_the_tool() {
    TestWorld world = shared.World;
    world.World.GetItem(new AssetLocation("game:chisel-iron")).Durability = 100;
    (CraftSequenceRun run, _) = Counted();
    ItemStack chisel = Stack("game:chisel-iron");
    var slot = new DummySlot(chisel);

    bool goes;
    int frames = 0;
    do
      ViceWork.Hold(run, world.World, 0.1f, slot, null, null, out goes);
    while (goes && ++frames < 100);

    Assert.Equal(93, chisel.Collectible.GetRemainingDurability(chisel));
  }

  // Fails when a vice step cuts although its tool removes no metal, or its tool removes metal and the step does not
  // cut. The cast main shaft's routes carry no marks and are skipped.
  [Fact]
  public void A_vice_step_cuts_exactly_when_its_tool_removes_metal() {
    string[] removing =
    [
      "game:chisel-*",
      "iiex:file-*",
      "iiex:scraper-*",
      "iiex:handdrill-*",
      "iiex:screwplate-*",
    ];
    var wrong = new List<string>();
    foreach (
      CraftSequence sequence in CraftSequenceRegistry
        .Shared.Sequences(ViceRoutes.Machine)
        .Where(s =>
          JobRegistry.Shared.Find(s.Recipe)!.Id
          != "iiex:workbench-vice/cast-main-shaft"
        )
    )
      for (int n = 0; n < sequence.Steps.Length; n++)
        if (sequence.Steps[n].Cuts != removing.Contains(sequence.Steps[n].Tool))
          wrong.Add(
            $"{sequence.Recipe} step {n + 1} ({sequence.Steps[n].Tool})"
          );

    Assert.Empty(wrong);
  }

  // Fails when a route with a cutting step names no chip item, or one that is no loaded item or block.
  [Fact]
  public void Every_cutting_route_has_a_loaded_chip_item() {
    var missing = new List<string>();
    foreach (
      CraftSequence sequence in CraftSequenceRegistry.Shared.Sequences(
        ViceRoutes.Machine
      )
    ) {
      if (!sequence.Steps.Any(s => s.Cuts))
        continue;
      var code = sequence.ChipsCode is { } c ? new AssetLocation(c) : null;
      if (
        code == null
        || (
          shared.World.World.GetItem(code) == null
          && shared.World.World.GetBlock(code) == null
        )
      )
        missing.Add(sequence.Recipe);
    }

    Assert.Empty(missing);
  }
}
