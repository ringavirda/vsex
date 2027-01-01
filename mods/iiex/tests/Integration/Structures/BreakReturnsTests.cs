using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Structures;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Steam.Boilers;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a broken iiex staged machine returns: the kit and every ingredient whole, except the codes
/// <see cref="IiexBreakReturns.Lost"/> lists, which come back at the salvage ratio.</summary>
[Collection("RccSettings")]
public class BreakReturnsTests {
  private const string Domain = "iiex";
  private const string AnyTuyere = "@(iiex:riveted-tuyere|iiex:cast-tuyere)";

  private static readonly string[] BenchMade =
  [
    "iiex:furnace-hollowfire-n",
    "iiex:furnace-puddlinghearth-n",
    "iiex:furnace-twintubblower-n",
  ];

  // Every distinct non-tool code the staged machines' stages and the bench recipes of BenchMade pay, by class.
  private static readonly string[] Expendable =
  [
    "game:burnedbrick-{brick}",
    $"@({string.Join('|', PartBrick.Codes)})",
    "game:clay-fire",
    "game:metalnailsandstrips-*",
    "game:mortar",
    "game:refractorybrick-fired-*",
    "game:sand-*",
    "iiex:rivet",
  ];

  private static readonly string[] Whole =
  [
    "@(game:book-normal-.*)",
    AnyTuyere,
    "game:candle",
    "game:ingot-brass",
    "game:leather-normal-plain",
    "game:metalplate-iron",
    "game:plank-*",
    "game:plank-{wood}",
    "game:resin",
    "game:rod-iron",
    "game:stone-*",
    "game:woodenaxle-ud",
    "iiex:assembly-drillspindle",
    "iiex:assembly-lathespindle",
    "iiex:assembly-shapercrank",
    "iiex:bearing-plain",
    "iiex:bellyhelve-anvil",
    "iiex:bellyhelve-camring",
    "iiex:bellyhelve-helve",
    "iiex:bellyhelve-propstand",
    "iiex:bellyhelve-standard",
    "iiex:belt",
    "iiex:bolt",
    "iiex:breastwheel-ringshroud",
    "iiex:breastwheel-shuttle",
    "iiex:breastwheellarge-ringshroud",
    "iiex:breastwheellarge-shuttle",
    "iiex:bush-brass",
    "iiex:cast-boltcutter-diecarriage",
    "iiex:cast-boltcutter-tapcarriage",
    "iiex:cast-breastwheel-beam",
    "iiex:cast-breastwheel-centre",
    "iiex:cast-breastwheel-shroud",
    "iiex:cast-breastwheellarge-beam",
    "iiex:cast-breastwheellarge-middlering",
    "iiex:cast-breastwheellarge-shroud",
    "iiex:cast-breastwheellarge-stays",
    "iiex:cast-drillpress-tie",
    "iiex:cast-flywheel-spoke",
    "iiex:cast-flywheellarge-arm",
    "iiex:cast-flywheellarge-rim",
    "iiex:cast-hollowfire-cock",
    "iiex:cast-hollowfire-doorpost",
    "iiex:cast-hollowfire-frame",
    "iiex:cast-hollowfire-front",
    "iiex:cast-hollowfire-hearthplates",
    "iiex:cast-hollowfire-nozzle",
    "iiex:cast-hollowfire-reducer",
    "iiex:cast-hollowfire-roofplate",
    "iiex:cast-hollowfire-tueiron",
    "iiex:cast-hollowfire-upright",
    "iiex:cast-ladlesupport-launder",
    "iiex:cast-longflask-copeanchor",
    "iiex:cast-longflask-copebar",
    "iiex:cast-longflask-copeendnorth",
    "iiex:cast-longflask-copeendsouth",
    "iiex:cast-longflask-copehinge",
    "iiex:cast-longflask-copesideeast",
    "iiex:cast-longflask-copesidemiddle",
    "iiex:cast-longflask-copewest",
    "iiex:cast-longflask-dragbar",
    "iiex:cast-longflask-dragcornerl",
    "iiex:cast-longflask-dragcornerr",
    "iiex:cast-longflask-dragendnorth",
    "iiex:cast-longflask-dragendsouth",
    "iiex:cast-longflask-dragside",
    "iiex:cast-nailmachine-cutter",
    "iiex:cast-nailmachine-headingram",
    "iiex:cast-nailmachine-ramlever",
    "iiex:cast-nailmachine-wheel",
    "iiex:cast-puddlinghearth-sides",
    "iiex:cast-rivetmachine-headgear",
    "iiex:cast-rivetmachine-rivetblock",
    "iiex:cast-rollingmill-apron",
    "iiex:cast-shaper-rocker",
    "iiex:cast-shaper-table",
    "iiex:cast-shear-lever",
    "iiex:castbuckstay",
    "iiex:castcouplingbox",
    "iiex:castgratebar",
    "iiex:castplate-casing",
    "iiex:castsoleplate-full",
    "iiex:chain-iron",
    "iiex:cog-*",
    "iiex:crankhandle",
    "iiex:drillpress-basecone",
    "iiex:drillpress-brackets",
    "iiex:drillpress-column",
    "iiex:drillpress-head",
    "iiex:drillpress-headcone",
    "iiex:drillpress-headfittings",
    "iiex:drillpress-sleeve",
    "iiex:drillpress-table",
    "iiex:feedscrew",
    "iiex:flywheel-boss",
    "iiex:flywheellarge-boss",
    "iiex:handwheel",
    "iiex:helveface",
    "iiex:helvelifter",
    "iiex:helvepad",
    "iiex:helveprop",
    "iiex:lathe-brackets",
    "iiex:lathe-crossslide",
    "iiex:lathe-faceplate",
    "iiex:lathe-poppet",
    "iiex:lathe-saddle",
    "iiex:legvice",
    "iiex:lever",
    "iiex:link",
    "iiex:mpenergy-shaft-main-ns",
    "iiex:pinion",
    "iiex:pullhook",
    "iiex:rackbar",
    "iiex:rollingmill-chock",
    "iiex:rollingmill-nutplate",
    "iiex:rollingmill-pinionstand",
    "iiex:rollingmill-safetycap",
    "iiex:rollingmill-screw",
    "iiex:rollingmill-screwbox",
    "iiex:rollingmill-screwkey",
    "iiex:rollingmill-standard",
    "@(iiex:shaftkey|iiex:smallsquarehalf)",
    "iiex:shaper-ram",
    "iiex:shaper-saddle",
    "iiex:shaper-toolhead",
    "iiex:spurgear",
    "iiex:takeoff-pitwheel",
    "iiex:takeoff-standard",
    "iiex:turnedrod-iron",
  ];

  internal static void Register() {
    ExRccSettings.ResetForWorld();
    ExRccSettings.RegisterBrokenDropsRatio(
      Domain,
      () => IiexValues.RccBrokenDropsRatio
    );
    ExRccSettings.RegisterBrokenDropsLost(Domain, IiexBreakReturns.Lost);
  }

  // An any-of code is lost when every code it takes is.
  private static bool IsLost(string code) =>
    code.StartsWith("@(")
      ? code[2..^1].Split('|').All(IsLost)
      : IiexBreakReturns.Lost.Any(entry => WildcardUtil.Match(entry, code));

  private static string Qualified(string code) =>
    code.Contains(':') ? code : "game:" + code;

  private static IEnumerable<JToken> Behaviors(JObject json) =>
    ((json["entityBehaviors"] as JArray) ?? [])
      .Concat(
        (
          (json["entityBehaviorsByType"] as JObject)?.Properties() ?? []
        ).SelectMany(p => (JArray)p.Value)
      )
      .Where(b => (string?)b["name"] == "ExRightClickConstructable");

  private static IEnumerable<JToken> StagesOf(ExBlockDef def) =>
    Behaviors(def.ToJson())
      .SelectMany(b => (JArray)b["properties"]!["stages"]!);

  private static IEnumerable<(string Code, int Quantity)> PaidIn(
    JToken stage
  ) =>
    ((JArray?)stage["requireStacks"] ?? []).Select(r =>
      (Qualified((string)r["code"]!), (int?)r["quantity"] ?? 1)
    );

  internal static List<(string Code, int Quantity)> Paid(
    ExBlockDef def,
    int completed
  ) => [.. StagesOf(def).Take(completed + 1).SelectMany(PaidIn)];

  private static IEnumerable<ExBlockDef> StagedDefs() =>
    typeof(IronIndustryExpandedModSystem)
      .Assembly.GetTypes()
      .SelectMany(t => {
        try {
          return ExDefinitions.DefinitionsOf(t, Domain).ToList();
        } catch {
          return [];
        }
      })
      .Concat(
        DefinitionGoldens
          .Collect(Domain, typeof(IronIndustryExpandedModSystem).Assembly)
          .OfType<ExBlockDef>()
      )
      .Where(d => Behaviors(d.ToJson()).Any());

  private static HashSet<string> Census() {
    var codes = new HashSet<string>(
      StagedDefs()
        .SelectMany(d => StagesOf(d).SelectMany(PaidIn))
        .Select(p => p.Code)
    );
    foreach (
      JToken recipe in typeof(IronIndustryExpandedModSystem)
        .Assembly.GetTypes()
        .SelectMany(t => ExDefinitions.RecipeDefinitionsOf(t, Domain))
        .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
        .Where(r => BenchMade.Contains((string?)r["output"]?["code"] ?? ""))
    )
      foreach (
        JProperty ingredient in ((JObject)recipe["ingredients"]!).Properties()
      )
        if (
          (bool?)ingredient.Value["isTool"] != true
          && !((string)ingredient.Value["code"]!).StartsWith("iiex:diagram-")
        )
          codes.Add(Qualified((string)ingredient.Value["code"]!));
    return codes;
  }

  // Fails when a staged machine or a bench recipe pays a code the class lists omit, or a listed code is paid by nothing:
  // dropping any code from Whole or Expendable leaves the census with a code the lists lack.
  [Fact]
  public void Every_paid_code_has_a_class() {
    HashSet<string> census = Census();

    Assert.Equal(
      "",
      string.Join("\n", census.Except(Expendable).Except(Whole))
    );
    Assert.Equal(
      "",
      string.Join("\n", Expendable.Concat(Whole).Except(census))
    );
    Assert.Empty(Expendable.Intersect(Whole));
  }

  // Fails when the list loses an entry that an expendable code needs, or lists a code the machines pay whole.
  [Fact]
  public void The_list_matches_the_expendable_codes_and_no_others() {
    HashSet<string> census = Census();

    Assert.Equal([.. Expendable.Order()], [.. census.Where(IsLost).Order()]);
  }

  // Fails when the rivet entry widens to a wildcard that also takes the riveter or the rivet block.
  [Theory]
  [InlineData("iiex:rivet", true)]
  [InlineData("iiex:riveter", false)]
  [InlineData("iiex:rivetblock", false)]
  public void Only_the_rivet_itself_is_lost(string code, bool lost) =>
    Assert.Equal(lost, IsLost(code));

  // Fails when an entry is misspelt or names a code no machine pays; game:lime is the one entry no bill pays yet.
  [Fact]
  public void Every_entry_matches_a_paid_code() {
    HashSet<string> census = Census();

    Assert.Equal(
      ["game:lime"],
      IiexBreakReturns.Lost.Where(e =>
        !census.Any(c => WildcardUtil.Match(e, c))
      )
    );
  }

  private static ExRightClickConstructable Constructable(BlockEntity be) =>
    be.GetBehavior<ExRightClickConstructable>()!;

  private static int Count(IEnumerable<ItemStack> stacks, string code) =>
    stacks
      .Where(s => s.Collectible.Code.ToString() == code)
      .Sum(s => s.StackSize);

  // Fails when the fire's bricks come back whole at 0.8 or are not capped at what was paid.
  [Fact]
  public void Hollow_fire_bricks_return_below_the_paid_count() {
    Register();
    var rig = HollowFireBlockTests.Stand();
    const string brick = "game:refractorybrick-fired-tier1";
    rig.World.RegisterItem(brick);
    foreach (
      var (code, _) in Paid(
        BlockHollowFire.Definitions(Domain).Single(),
        DefinitionStages.Last(BlockHollowFire.Definitions)
      )
    )
      rig.World.RegisterItem(Resolved(code, null));
    StoreBrickTiers(
      rig.World,
      HollowFireBlockTests.Origin,
      BlockHollowFire.Definitions(Domain).Single()
    );
    int paid = Paid(
        BlockHollowFire.Definitions(Domain).Single(),
        DefinitionStages.Last(BlockHollowFire.Definitions)
      )
      .Where(p => Resolved(p.Code, null) == brick)
      .Sum(p => p.Quantity);

    int total = 0;
    for (int seed = 0; seed < 200; seed++) {
      int got = Count(
        Constructable(rig.Fire).GetConstructionDrops(0.8f, new Random(seed)),
        brick
      );
      Assert.InRange(got, 0, paid);
      total += got;
    }

    Assert.True(paid > 0);
    Assert.True(total < 200 * paid, $"{total} of {200 * paid}");
  }

  // Fails when a casting is listed: the cock paid once at ratio 0.1 comes back as 0.
  [Fact]
  public void Hollow_fire_cock_returns_whole_at_a_low_ratio() {
    Register();
    var rig = HollowFireBlockTests.Stand();
    foreach (
      var (code, _) in Paid(
        BlockHollowFire.Definitions(Domain).Single(),
        DefinitionStages.Last(BlockHollowFire.Definitions)
      )
    )
      rig.World.RegisterItem(code);

    for (int seed = 0; seed < 200; seed++)
      Assert.Equal(
        1,
        Count(
          Constructable(rig.Fire).GetConstructionDrops(0.1f, new Random(seed)),
          "iiex:cast-hollowfire-cock"
        )
      );
  }

  // The kit once, each unlisted code at its paid count, each listed code within floor and ceiling of the ratio.
  internal static void AssertBroken(
    TestWorld world,
    ExBlockDef def,
    string kit,
    int completed,
    (string Name, string Value)? capture = null
  ) {
    float ratio = IiexValues.RccBrokenDropsRatio;
    List<(string Code, int Quantity)> paid = Paid(def, completed);
    List<ItemStack> got = world.Drops;

    Assert.Equal(1, Count(got, kit));
    foreach (
      string code in got.Select(s => s.Collectible.Code.ToString()).Distinct()
    )
      Assert.True(
        code == kit || paid.Any(p => Resolved(p.Code, capture) == code),
        $"unpaid {code} returned"
      );
    foreach (var group in paid.GroupBy(p => Resolved(p.Code, capture))) {
      int returned = Count(got, group.Key);
      if (!IsLost(group.Key))
        Assert.Equal(group.Sum(p => p.Quantity), returned);
      else {
        Assert.InRange(
          returned,
          group.Sum(p => (int)MathF.Floor(p.Quantity * ratio)),
          group.Sum(p => (int)MathF.Ceiling(p.Quantity * ratio))
        );
      }
    }
  }

  // A paid code with the variant the block was placed as filled in for its `{name}` capture.
  internal static string Resolved(
    string code,
    (string Name, string Value)? capture
  ) =>
    (capture is { } c ? code.Replace("{" + c.Name + "}", c.Value) : code)
      .Replace("refractorybrick-fired-*", "refractorybrick-fired-tier1")
      .Replace(AnyTuyere, "iiex:riveted-tuyere")
      .Replace(
        $"@({string.Join('|', PartBrick.Codes)})",
        "game:refractorybrick-fired-tier1"
      )
      .Replace("game:plank-*", "game:plank-oak");

  // Records tier 1 as the brick and oak as the plank every stage of `def` was paid with, as paying the stages would.
  internal static void StoreBrickTiers(
    TestWorld world,
    BlockPos pos,
    ExBlockDef def
  ) =>
    StoreBrickTiers(
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          world.GetBlockEntity(pos)!.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!,
      def
    );

  // A wildcard bill keeps the tier, an any-of bill keeps the whole code.
  private static void StoreBrickTiers(
    ExRightClickConstruction rcc,
    ExBlockDef def
  ) {
    foreach (
      JToken r in StagesOf(def)
        .SelectMany(st => (JArray?)st["requireStacks"] ?? [])
    )
      if (((string?)r["storeAs"] ?? (string?)r["storeWildCard"]) is { } key)
        rcc.StoredWildCards[key] =
          (string?)r["code"] == AnyTuyere ? "iiex:riveted-tuyere"
          : ((string?)r["code"])?.StartsWith('@') == true
            ? "game:refractorybrick-fired-tier1"
          : key == "wood" ? "oak"
          : "tier1";
  }

  internal static void RegisterPaid(
    TestWorld world,
    ExBlockDef def,
    int completed,
    (string Name, string Value)? capture = null
  ) {
    int blockId = 4_000_000;
    foreach (var (paid, _) in Paid(def, completed)) {
      string code = Resolved(paid, capture);
      if (code.StartsWith("iiex:mpenergy-shaft-"))
        world.Register(TestBlocks.Configure(new Block(), code, blockId++));
      else
        world.RegisterItem(code);
    }
  }

  // Fails when a fire broken at stage 0 or at stage 4 does not return its kit, or returns a casting short or a brick whole.
  [Theory]
  [InlineData(0)]
  [InlineData(4)]
  public void Hollow_fire_break_returns_the_kit_and_the_rule(int completed) {
    Register();
    var rig = HollowFireBlockTests.Stand(completed);
    ExBlockDef def = BlockHollowFire.Definitions(Domain).Single();
    RegisterPaid(rig.World, def, completed);
    rig.World.RegisterItem("game:refractorybrick-fired-tier1");
    StoreBrickTiers(rig.World, HollowFireBlockTests.Origin, def);

    rig.World.Accessor.BreakBlock(
      HollowFireBlockTests.Origin,
      rig.Player.Player
    );

    AssertBroken(rig.World, def, "iiex:furnace-hollowfire-n", completed);
  }

  // Fails when a lining course of the ladle or a brick stage of the fire is laid without its mortar.
  [Fact]
  public void A_broken_ladle_and_hollow_fire_return_their_mortar_by_the_rule() {
    Register();
    ExBlockDef ladle = BlockLadle.Definitions(Domain).Single();
    TestWorld world = LadleSupportTests.Stand();
    StoreBrickTiers(world, LadleSupportTests.LadlePos, ladle);
    world.Accessor.BreakBlock(
      LadleSupportTests.LadlePos,
      world.Player().Player
    );
    int last = DefinitionStages.Last(BlockLadle.Definitions);
    Assert.Equal(3, Mortar(ladle, last));
    AssertBroken(world, ladle, "iiex:molten-ladle-n", last);

    ExBlockDef fire = BlockHollowFire.Definitions(Domain).Single();
    last = DefinitionStages.Last(BlockHollowFire.Definitions);
    var rig = HollowFireBlockTests.Stand(last);
    RegisterPaid(rig.World, fire, last);
    rig.World.RegisterItem("game:refractorybrick-fired-tier1");
    StoreBrickTiers(rig.World, HollowFireBlockTests.Origin, fire);
    rig.World.Accessor.BreakBlock(
      HollowFireBlockTests.Origin,
      rig.Player.Player
    );
    Assert.Equal(2, Mortar(fire, last));
    AssertBroken(rig.World, fire, "iiex:furnace-hollowfire-n", last);
  }

  private static int Mortar(ExBlockDef def, int completed) =>
    Paid(def, completed)
      .Where(p => p.Code == "game:mortar")
      .Sum(p => p.Quantity);

  internal static (
    TestWorld World,
    TestPlayer Player,
    BlockPos Pos
  ) StandHearth(int completed) =>
    StandBlock(
      BlockPuddlingHearth.Definitions(Domain).Single(),
      "iiex:furnace-puddlinghearth-n",
      completed
    );

  // A block of `def` placed through its own TryPlaceBlock at the first cell, `completed` stages paid.
  internal static (TestWorld World, TestPlayer Player, BlockPos Pos) StandBlock(
    ExBlockDef def,
    string code,
    int completed,
    System.Action<ItemStack>? carry = null,
    System.Action<TestWorld>? register = null,
    System.Action<TestWorld, TestPlayer, BlockPos, ItemStack>? aim = null
  ) {
    var world = new TestWorld();
    // A riveted stage resolves this tool when it loads.
    world.RegisterItem("iiex:rivetingset-iron");
    // A hearth's brick stages resolve the mortar and the brick they lay when they load.
    world.RegisterItem("game:mortar");
    world.RegisterItem("game:burnedbrick-cream");
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    var power = new Vintagestory.GameContent.Mechanics.MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
    foreach (
      ExBlockDef d in (ExBlockDef[])
        [
          ExDefinitions
            .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
            .Single(),
          .. PlacedPart.Hands(def),
        ]
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(d))
        world.DefineBlock(d, variant);

    register?.Invoke(world);
    var pos = HollowFireBlockTests.Origin.Copy();
    var block = world.World.GetBlock(new AssetLocation(code));
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    string failure = "";
    var placed = new ItemStack(block);
    carry?.Invoke(placed);
    aim?.Invoke(world, player, pos, placed);
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        placed,
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          Constructable(world.GetBlockEntity(pos)!),
          "rcc"
        )!
    ).CurrentCompletedStage = completed;
    return (world, player, pos);
  }

  private static void AssertBlockBreakReturnsKit(
    ExBlockDef def,
    string placed,
    string kit,
    int completed,
    (string Name, string Value)? capture = null
  ) {
    Register();
    var (world, player, pos) = StandBlock(def, placed, completed);
    RegisterPaid(world, def, completed, capture);
    StoreBrickTiers(world, pos, def);
    world.RegisterItem(kit);

    world.Accessor.BreakBlock(pos, player.Player);

    AssertBroken(world, def, kit, completed, capture);
  }

  // Fails when a hearth broken at stage 0 or at stage 2 does not return its kit, or returns a plate or casing short.
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  [InlineData(7)]
  [InlineData(11)]
  public void Puddling_hearth_break_returns_the_kit_and_the_rule(int completed) {
    Register();
    var (world, player, pos) = StandHearth(completed);
    ExBlockDef def = BlockPuddlingHearth.Definitions(Domain).Single();
    RegisterPaid(world, def, completed);
    StoreBrickTiers(world, pos, def);

    world.Accessor.BreakBlock(pos, player.Player);

    AssertBroken(world, def, "iiex:furnace-puddlinghearth-n", completed);
  }

  // Fails when a firebox broken unbuilt or after a stage does not return itself, or returns a casting or iron short.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  [InlineData(6)]
  public void Puddling_firebox_break_returns_the_part_and_the_rule(
    int completed
  ) {
    const string Code = "iiex:furnace-puddlingfirebox-n";
    Register();
    ExBlockDef def = BlockPuddlingFirebox.Definitions(Domain).Single();
    var (world, player, pos) = StandBlock(def, Code, completed);
    RegisterPaid(world, def, completed);
    StoreBrickTiers(world, pos, def);

    world.Accessor.BreakBlock(pos, player.Player);

    AssertBroken(world, def, Code, completed);
  }

  // Fails when a flywheel's break drops no kit, at stage 0 or after the axle stage, or a spoke short.
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void Flywheel_break_returns_the_kit_and_the_rule(int completed) =>
    AssertBlockBreakReturnsKit(
      BlockFlywheel.Definitions(Domain).Single(),
      "iiex:mpenergy-flywheel-normal-we",
      "iiex:mpenergy-flywheel-normal-ns",
      completed
    );

  // Fails when a large flywheel's break drops no kit, at stage 0 or at a later stage.
  [Theory]
  [InlineData(0)]
  [InlineData(3)]
  public void Large_flywheel_break_returns_the_kit_and_the_rule(
    int completed
  ) =>
    AssertBlockBreakReturnsKit(
      BlockFlywheelLarge.Definitions(Domain).Single(),
      "iiex:mpenergy-flywheel-large-we",
      "iiex:mpenergy-flywheel-large-ns",
      completed
    );

  // Fails when a take-off's break drops no kit, at stage 0 or at a later stage.
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void Takeoff_break_returns_the_kit_and_the_rule(int completed) =>
    AssertBlockBreakReturnsKit(
      BlockTakeoff.Definitions(Domain).Single(),
      "iiex:mpenergy-takeoff-e",
      "iiex:mpenergy-takeoff-n",
      completed
    );

  // Fails when a belly helve's break drops no kit, at stage 0 or at a later stage.
  [Theory]
  [InlineData(0)]
  [InlineData(2)]
  public void Belly_helve_break_returns_the_kit_and_the_rule(int completed) =>
    AssertBlockBreakReturnsKit(
      BlockBellyHelve.Definitions(Domain).Single(),
      "iiex:forming-bellyhelve-e",
      "iiex:forming-bellyhelve-n",
      completed
    );

  // Fails when a Cornish boiler broken by hand drops no kit.
  [Theory]
  [InlineData(0)]
  public void Cornish_boiler_break_returns_the_kit_and_the_rule(
    int completed
  ) =>
    AssertBlockBreakReturnsKit(
      BlockBoilerCornish.Definitions(Domain).Single(),
      "iiex:boilercornish-e",
      "iiex:boilercornish-n",
      completed
    );

  // Fails when a brick bedding floor's break drops no kit, at stage 0 or after the bed stage, or loses its brick or mortar.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void Brick_bedding_floor_break_returns_the_kit_and_the_rule(
    int completed
  ) =>
    AssertBlockBreakReturnsKit(
      BlockBeddingFloor.Definitions(Domain).First(),
      "iiex:ore-beddingfloor-red-e",
      "iiex:ore-beddingfloor-red-n",
      completed,
      ("brick", "red")
    );

  // Fails when a timber bedding floor's break drops no kit, at stage 0 or after the bed stage, or loses its planks or nails.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void Timber_bedding_floor_break_returns_the_kit_and_the_rule(
    int completed
  ) =>
    AssertBlockBreakReturnsKit(
      BlockBeddingFloor.Definitions(Domain).Last(),
      "iiex:ore-beddingfloor-oak-e",
      "iiex:ore-beddingfloor-oak-n",
      completed,
      ("wood", "oak")
    );
}
