using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The helve's <c>padwork</c> jobs: the shipped files, the schema's refusals, a job of another item on the
/// pad, and pads saved without their piece's code.</summary>
[Collection(IiexWorldCollection.Name)]
public class PadworkJobTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  #region Harness

  private const string Forged = """
    { "schema": 1, "id": "test:forged", "machine": "iiex:bellyhelve",
      "inputs": [{ "type": "item", "code": "game:ingot-iron" }],
      "outputs": [{ "type": "item", "code": "game:metalplate-iron" }],
      "work": { "lay": [[5, 0, 6, 9, 2, 10]], "form": [4, 0, 4, 12, 1, 8], "grade": "raise" } }
    """;

  private const string Broken = """
    { "schema": 1, "id": "test:broken", "machine": "iiex:bellyhelve",
      "inputs": [{ "type": "item", "code": "game:ingot-tin" }],
      "outputs": [{ "type": "item", "code": "game:metalbit-tin", "quantity": 2 }],
      "work": { "lay": [[5, 0, 6, 9, 2, 10]], "break": 16 } }
    """;

  private static string Config =>
    Path.Combine(RepoPaths.Assets("iiex"), "config");

  // The shipped machine and, when asked, its jobs, then the jobs given; the messages of the files refused.
  private static List<string> Load(
    JobRegistry registry,
    bool shipped,
    params string[] jobs
  ) {
    registry.DefineSchema(new PadworkSchema());
    var files = jobs.Select((j, i) => ($"test:config/jobs/t/{i}.json", j));
    if (shipped)
      files = Directory
        .GetFiles(Path.Combine(Config, "jobs", "bellyhelve"), "*.json")
        .Order(StringComparer.Ordinal)
        .Select(f =>
          (
            "iiex:config/jobs/bellyhelve/" + Path.GetFileName(f),
            File.ReadAllText(f)
          )
        )
        .Concat(files);
    return JobLoader.Load(
      [
        (
          "iiex:config/jobmachines/bellyhelve.json",
          File.ReadAllText(
            Path.Combine(Config, "jobmachines", "bellyhelve.json")
          )
        ),
      ],
      files,
      out _,
      registry
    );
  }

  /// <summary>A registry of its own holding the helve's shipped jobs, a forged and a broken job of items no shipped
  /// job takes, and <paramref name="more"/>.</summary>
  internal static JobRegistry WithForeign(params string[] more) {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, true, [Forged, Broken, .. more]));
    return registry;
  }

  private Item Ready(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code))!;
    ReflectionHelpers.SetField(item, "api", _world.Api);
    return item;
  }

  private BellyHelvePad NewPad(JobRegistry jobs) {
    Ready(Shingling.WorkItemCode);
    Ready(PigBreaking.WorkItemCode);
    Ready(BlisterBreaking.WorkItemCode);
    return new BellyHelvePad(_world.World, jobs);
  }

  private ItemStack Hot(string code, float temperature = 1000f) {
    var stack = new ItemStack(Ready(code));
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private static void Finish(BellyHelvePad pad) {
    for (int blow = 0; !pad.Finished && blow < 500; blow++)
      pad.Strike(Shingling.StepsPerBlow);
    Assert.True(pad.Finished);
  }

  private static (string, int, int) Read(ItemStack stack) =>
    (stack.Collectible.Code.ToString(), stack.StackSize, Grades.Of(stack));

  private static (int, int, int)[] Cells(byte[,,] voxels) =>
    [
      .. from x in Enumerable.Range(0, 16)
      from y in Enumerable.Range(0, 6)
      from z in Enumerable.Range(0, 16)
      where voxels[x, y, z] != 0
      select (x, y, z),
    ];

  #endregion

  #region The shipped files

  private static PadJob Shipped(string laid) {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, true));
    return PadJob.For(registry, laid)!;
  }

  // Fails when a shipped form is not the box of the anvil's recipe (mutant: a corner of one file moved).
  [Theory]
  [InlineData("iiex:puddled-ironball", "Bloom", Shingling.RecipeCode)]
  [InlineData(Shingling.BloomPile2Code, "Ingot", Shingling.IngotRecipeCode)]
  [InlineData(Shingling.BloomPileRodCode, "Rod", Shingling.RodRecipeCode)]
  [InlineData(Shingling.BloomPile4Code, "Plate", Shingling.PlateRecipeCode)]
  public void A_shipped_form_and_recipe_are_the_anvils(
    string laid,
    string box,
    string recipe
  ) {
    PadJob job = Shipped(laid);

    Shingling.FormBox expected = box switch {
      "Bloom" => Shingling.BloomBox,
      "Ingot" => Shingling.IngotBox,
      "Rod" => Shingling.RodBox,
      _ => Shingling.PlateBox,
    };
    Assert.Equal(expected, job.Form);
    Assert.Equal(recipe, (string?)job.Job.Work!.Token["recipe"]);
  }

  // Fails when a shipped pile's lay differs from the pile's own slots.
  [Theory]
  [InlineData(Shingling.BloomPile2Code)]
  [InlineData(Shingling.BloomPileRodCode)]
  [InlineData(Shingling.BloomPile4Code)]
  public void A_shipped_pile_lies_as_the_pile_does(string pile) {
    var voxels = new byte[16, 6, 16];
    Shingling.LayPile(voxels, pile);

    Assert.Equal(Cells(voxels), Shipped(pile).LaidCells.Order().ToArray());
  }

  // Fails when a shipped pig or blister lies otherwise than on the anvil, or names another smithing recipe.
  [Theory]
  [InlineData("iiex:pig", "pig")]
  [InlineData(BlisterBreaking.IngotCode, "blister")]
  public void A_shipped_broken_piece_lies_as_on_the_anvil(
    string laid,
    string file
  ) {
    var voxels = new byte[16, 6, 16];
    if (file == "pig")
      ItemPig.CreatePigVoxels(ref voxels);
    else
      BlisterBreaking.CreateVoxels(ref voxels);
    PadJob job = Shipped(laid);
    JObject smithing = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "recipes",
          "smithing",
          file + ".json"
        )
      )
    );

    Assert.Equal(Cells(voxels), job.LaidCells.Order().ToArray());
    Assert.Equal(
      (string?)smithing["code"],
      (string?)job.Job.Work!.Token["recipe"]
    );
  }

  // Fails when the helve's page does not list the six jobs (mutant: the machine's blocks match no helve).
  [Fact]
  public void The_helves_handbook_page_lists_the_six_jobs() {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, true));
    IClientWorldAccessor world = Substitute.For<IClientWorldAccessor>();
    world
      .GetItem(Arg.Any<AssetLocation>())
      .Returns(c => _world.World.GetItem(c.Arg<AssetLocation>()));
    ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();
    capi.World.Returns(world);

    HandbookSection section = HandbookSections.Makes(
      capi,
      _world.World.GetBlock(new AssetLocation("iiex:forming-bellyhelve-n")),
      registry
    )!;

    Assert.Equal(
      [
        "game:ingot-iron",
        "game:metalplate-iron",
        "game:rod-iron",
        "iiex:blisterchunk",
        "iiex:metalchunk-pigiron",
        "iiex:stock-bloom",
      ],
      section
        .Lines.Select(line =>
          ((StackPart)line[0]).Stacks[0].Collectible.Code.ToString()
        )
        .Order(StringComparer.Ordinal)
    );
  }

  // Fails when the pad's jobs reach process text or bills (mutants: PrintsJobs true; BillsJobs true).
  [Fact]
  public void The_pads_jobs_add_no_process_text_and_no_bill() {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, true));

    Assert.Empty(new JobTextSource(registry).Edges(_world.World));
    Assert.Empty(new JobBillSource(registry).Edges(_world.World));
  }

  #endregion

  #region The schema's refusals

  // Each row breaks one rule of a job that is else accepted.
  [Theory]
  [InlineData(
    false,
    "inputs",
    """[{ "type": "item", "code": "game:ingot-copper" }, { "type": "item", "code": "game:ingot-tin" }]""",
    "takes one item"
  )]
  [InlineData(
    false,
    "inputs",
    """[{ "type": "item", "code": "game:ingot-copper", "quantity": 2 }]""",
    "takes one item"
  )]
  [InlineData(
    false,
    "inputs",
    """[{ "type": "block", "code": "game:ingot-copper" }]""",
    "takes one item"
  )]
  [InlineData(
    false,
    "outputs",
    """[{ "type": "item", "code": "game:ingot-copper" }, { "type": "item", "code": "game:ingot-tin" }]""",
    "one kind of item"
  )]
  [InlineData(
    false,
    "outputs",
    """[{ "type": "block", "code": "game:ingot-copper" }]""",
    "one kind of item"
  )]
  [InlineData(false, "work", null, "is missing")]
  [InlineData(false, "work.hits", "3", "is not a key of 'work'")]
  [InlineData(false, "work.lay", "\"heap\"", "neither")]
  [InlineData(false, "work.lay", "[]", "neither")]
  [InlineData(false, "work.lay", "[[5, 0, 6, 9, 2]]", "neither")]
  [InlineData(false, "work.lay", "[[5, 0, 6, 9, 2, 10.5]]", "neither")]
  [InlineData(false, "work.lay", "[[-1, 0, 6, 3, 2, 10]]", "neither")]
  [InlineData(
    false,
    "work.lay",
    "[[5, 0, 6, 9, 2, 10], [9, 0, 6, 5, 2, 10]]",
    "neither"
  )]
  [InlineData(false, "work.lay", "[[13, 0, 6, 17, 2, 10]]", "neither")]
  [InlineData(false, "work.form", null, "one of 'form' and 'break'")]
  [InlineData(false, "work.break", "16", "one of 'form' and 'break'")]
  [InlineData(false, "work.recipe", "5", "is not a text")]
  [InlineData(false, "work.form", "\"box\"", "not a box on layer 0")]
  [InlineData(
    false,
    "work.form",
    "[4, 1, 4, 12, 2, 8]",
    "not a box on layer 0"
  )]
  [InlineData(
    false,
    "work.form",
    "[4, 0, 4, 12, 1, 9]",
    "does not hold the 32 voxels"
  )]
  [InlineData(
    false,
    "byproducts",
    """[{ "type": "item", "code": "game:metalbit-copper" }]""",
    "sheds nothing"
  )]
  [InlineData(false, "work.grade", "\"two\"", "not one of one, raise")]
  [InlineData(false, "work.grade", "{}", "not one of one, raise")]
  [InlineData(false, "work.grade", "[\"raise\"]", "not one of one, raise")]
  [InlineData(false, "work.lay", "[[5, 0, 6, 99999999999, 2, 10]]", "neither")]
  [InlineData(
    false,
    "work.form",
    "[4, 0, 4, 99999999999999999999, 1, 8]",
    "not a box on layer 0"
  )]
  [InlineData(true, "work.break", "99999999999", "does not divide")]
  [InlineData(true, "work.grade", "\"one\"", "only beside 'form'")]
  [InlineData(true, "work.break", "\"16\"", "does not divide")]
  [InlineData(true, "work.break", "0", "does not divide")]
  [InlineData(true, "work.break", "15", "does not divide")]
  [InlineData(
    true,
    "byproducts",
    """[{ "type": "item", "code": "game:metalbit-tin" }, { "type": "item", "code": "game:metalbit-copper" }]""",
    "one kind of item at most"
  )]
  [InlineData(
    true,
    "byproducts",
    """[{ "type": "block", "code": "game:metalbit-tin" }]""",
    "one kind of item at most"
  )]
  [InlineData(
    true,
    "outputs",
    """[{ "type": "item", "code": "game:metalbit-tin", "quantity": 3 }]""",
    "the pad pays 2"
  )]
  public void The_schema_refuses_a_job_that_breaks_a_rule(
    bool broken,
    string path,
    string? value,
    string words
  ) {
    JObject job = JObject.Parse(broken ? Broken : Forged);
    JObject at = path.StartsWith("work.") ? (JObject)job["work"]! : job;
    string key = path.Split('.')[^1];
    if (value == null)
      at.Remove(key);
    else
      at[key] = JToken.Parse(value);

    string error = Assert.Single(
      Load(new JobRegistry(), false, job.ToString())
    );

    Assert.Contains(words, error);
  }

  // Fails when a wildcard and a named piece it takes go unreported (mutant: Overlap by code alone), or a variant the
  // wildcard leaves out is reported.
  [Theory]
  [InlineData("game:ingot-*", null, true, 1)]
  [InlineData("game:ingot-*", null, false, 1)]
  [InlineData("game:ingot-*", "copper", true, 0)]
  public void A_wildcard_over_a_named_piece_is_reported(
    string code,
    string? variant,
    bool namedFirst,
    int reports
  ) {
    JObject wild = JObject.Parse(Forged);
    wild["id"] = "test:wild";
    wild["inputs"]![0]!["code"] = code;
    if (variant != null)
      wild["inputs"]![0]!["allowedVariants"] = new JArray(variant);
    string[] jobs = namedFirst
      ? [Forged, wild.ToString()]
      : [wild.ToString(), Forged];

    Assert.Equal(reports, Load(new JobRegistry(), false, jobs).Count);
  }

  // Fails when two jobs take one piece (mutant: Clashes empty, or codes compared by case).
  [Fact]
  public void A_second_job_of_a_piece_is_refused() {
    string second = Forged
      .Replace("test:forged", "test:second")
      .Replace("game:ingot-iron", "game:Ingot-Iron");

    Assert.Single(Load(new JobRegistry(), false, Forged, second));
  }

  #endregion

  #region Another item on the pad

  // Fails when the pad takes its pieces by type or code of its own instead of by job, or hands out less than was laid.
  [Theory]
  [InlineData("game:ingot-iron", PadWork.Pile, 2)]
  [InlineData("game:ingot-tin", PadWork.Break, 1)]
  public void A_job_of_another_item_lays_it_and_hands_it_back_whole(
    string code,
    PadWork kind,
    int grade
  ) {
    JobRegistry jobs = WithForeign();
    BellyHelvePad pad = NewPad(jobs);
    ItemStack held = Hot(code, 900f);
    Grades.Set(held, 2);

    Assert.True(pad.TryLay(held));
    Assert.Equal(kind, pad.Kind);
    var tree = new TreeAttribute();
    pad.Save(tree);
    BellyHelvePad loaded = NewPad(jobs);
    loaded.Load(tree);

    ItemStack taken = Assert.Single(loaded.TakeOff());
    Assert.Equal((code, 1, grade), Read(taken));
    Assert.Equal(
      900f,
      taken.Collectible.GetTemperature(_world.World, taken),
      1
    );
  }

  // Fails when the product, its grade or its form is not the job's.
  [Fact]
  public void A_forged_job_of_another_item_makes_its_product() {
    BellyHelvePad pad = NewPad(WithForeign());
    ItemStack held = Hot("game:ingot-iron");
    Grades.Set(held, 2);
    Assert.True(pad.TryLay(held));

    Finish(pad);

    Assert.Equal(PadForm.Plate, pad.Form);
    Assert.Equal(80, pad.PileUnits);
    Assert.Equal(
      ("game:metalplate-iron", 1, 3),
      Read(Assert.Single(pad.TakeOff()))
    );
  }

  // Fails when a broken piece pays other than one output a chunk, or needs heat no job asks.
  [Fact]
  public void A_broken_job_of_another_item_sheds_its_product_cold() {
    BellyHelvePad pad = NewPad(WithForeign());
    Assert.True(pad.TryLay(Hot("game:ingot-tin", 20f)));

    Finish(pad);

    var drops = pad.TakeDrops();
    Assert.All(drops, d => Assert.Equal("game:metalbit-tin", d.Code));
    Assert.Equal(2, drops.Sum(d => d.Count));
  }

  // Fails when a job's own temperature is not read: at the lay (mutant: the needs branch of HotEnough dropped), at the
  // blow (mutant: the needs term of TooCold dropped) or in the refusal (mutant: ColdArgs the anvil's).
  [Fact]
  public void A_jobs_own_temperature_gates_the_lay_and_the_blows() {
    JObject job = JObject.Parse(Forged);
    job["id"] = "test:hotter";
    job["inputs"]![0]!["code"] = "game:ingot-silver";
    job["outputs"]![0]!["code"] = "game:metalplate-copper";
    job["needs"] = new JObject { ["temperature"] = 900 };
    BellyHelvePad pad = NewPad(WithForeign(job.ToString()));
    ItemStack held = Hot("game:ingot-silver", 800f);

    Assert.False(pad.TryLay(held, out PadRefusal refusal));
    Assert.Equal(PadRefusal.Cold, refusal);
    Assert.Equal([800, 900], pad.ColdArgs(held));
    Assert.True(pad.TryLay(Hot("game:ingot-silver", 950f)));
    Assert.False(pad.TooCold);
    Assert.Equal(Shingling.StepsPerBlow, pad.Strike(Shingling.StepsPerBlow));
    Assert.Equal(PadForm.Other, pad.Form);
    pad.Work!.Collectible.SetTemperature(_world.World, pad.Work, 850f);

    Assert.True(pad.TooCold);
    Assert.Equal(0, pad.Strike(Shingling.StepsPerBlow));
  }

  #endregion

  #region The heat of iiex's own pieces

  private BellyHelvePad ShippedPad() {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, true));
    return NewPad(registry);
  }

  // Fails when a ball or pile is laid or struck at another heat than 750 C (mutant: the job's heat 0 for a forged one).
  [Theory]
  [InlineData("iiex:puddled-ironball")]
  [InlineData(Shingling.BloomPile2Code)]
  [InlineData(Shingling.BloomPileRodCode)]
  [InlineData(Shingling.BloomPile4Code)]
  public void A_ball_or_pile_is_laid_and_struck_at_750(string code) {
    BellyHelvePad pad = ShippedPad();

    Assert.False(pad.TryLay(Hot(code, 749f)));
    Assert.True(pad.TryLay(Hot(code, 750f)));
    pad.Work!.Collectible.SetTemperature(_world.World, pad.Work, 749f);
    Assert.True(pad.TooCold);
    Assert.Equal(0, pad.Strike(Shingling.StepsPerBlow));
    pad.Work.Collectible.SetTemperature(_world.World, pad.Work, 750f);
    Assert.False(pad.TooCold);
    Assert.Equal(Shingling.StepsPerBlow, pad.Strike(Shingling.StepsPerBlow));
  }

  // Fails when a pig or blister needs any heat (mutant: a broken piece's heat half its melting point).
  [Theory]
  [InlineData("iiex:pig")]
  [InlineData(BlisterBreaking.IngotCode)]
  public void A_pig_or_blister_is_laid_and_struck_cold(string code) {
    BellyHelvePad pad = ShippedPad();

    Assert.True(pad.TryLay(Hot(code, 20f)));
    Assert.False(pad.TooCold);
    Assert.Equal(Shingling.StepsPerBlow, pad.Strike(Shingling.StepsPerBlow));
  }

  #endregion

  #region A piece that melts lower than iron

  // Fails when the blows ask the work item's heat and not the job's or the piece's (mutant: CanWork kept in TooCold).
  [Theory]
  [InlineData(400, 450f, 399f, 400f)]
  [InlineData(null, 600f, 479f, 481f)]
  public void A_low_melting_piece_is_struck_at_its_own_heat(
    int? needs,
    float laid,
    float cold,
    float hot
  ) {
    JObject job = JObject.Parse(Forged);
    job["id"] = "test:low";
    job["inputs"]![0]!["code"] = "game:ingot-silver";
    if (needs != null)
      job["needs"] = new JObject { ["temperature"] = needs };
    BellyHelvePad pad = NewPad(WithForeign(job.ToString()));

    Assert.True(pad.TryLay(Hot("game:ingot-silver", laid)));
    pad.Work!.Collectible.SetTemperature(_world.World, pad.Work, cold);
    Assert.True(pad.TooCold);
    Assert.Equal(0, pad.Strike(Shingling.StepsPerBlow));
    pad.Work.Collectible.SetTemperature(_world.World, pad.Work, hot);

    Assert.False(pad.TooCold);
    Assert.Equal(Shingling.StepsPerBlow, pad.Strike(Shingling.StepsPerBlow));
  }

  // Fails when a block whose code a job names is laid and lost (mutant: Taking takes any collectible).
  [Fact]
  public void A_block_is_never_laid_as_an_item() {
    JObject job = JObject.Parse(Broken);
    job["id"] = "test:block";
    job["inputs"]![0]!["code"] = "iiex:forming-bellyhelve-n";
    BellyHelvePad pad = NewPad(WithForeign(job.ToString()));
    var block = new ItemStack(
      _world.World.GetBlock(new AssetLocation("iiex:forming-bellyhelve-n"))
    );

    Assert.False(pad.TryLay(block, out PadRefusal refusal));
    Assert.Equal((PadRefusal.Wrong, PadWork.None), (refusal, pad.Kind));
  }

  #endregion

  #region A piece whose job changed

  private const string TinInEights = """
    { "schema": 1, "id": "test:eights", "machine": "iiex:bellyhelve",
      "inputs": [{ "type": "item", "code": "game:ingot-tin" }],
      "outputs": [{ "type": "item", "code": "game:metalbit-tin", "quantity": 4 }],
      "work": { "lay": [[5, 0, 6, 9, 2, 10]], "break": 8 } }
    """;

  private JobRegistry Only(params string[] jobs) {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, false, jobs));
    return registry;
  }

  // The jobs that no longer do the work of a saved piece of `code`: none at all, or one of the other kind.
  private JobRegistry Changed(string code, bool swapped) {
    if (!swapped)
      return Only();
    JObject job = JObject.Parse(code == "game:ingot-iron" ? Broken : Forged);
    job["inputs"]![0]!["code"] = code;
    return Only(job.ToString());
  }

  private BellyHelvePad Saved(
    BellyHelvePad pad,
    JobRegistry now,
    Action<TreeAttribute>? edit = null
  ) {
    var tree = new TreeAttribute();
    pad.Save(tree);
    edit?.Invoke(tree);
    BellyHelvePad loaded = NewPad(now);
    loaded.Load(tree);
    return loaded;
  }

  private static (string, int)[] Sum(
    IEnumerable<(string Code, int Count)> of
  ) =>
    [
      .. of.GroupBy(d => d.Code)
        .Select(g => (g.Key, g.Sum(d => d.Count)))
        .Order(),
    ];

  // A player with an empty hand and no room, so what is given lands in the world.
  private static IPlayer EmptyHanded() {
    IPlayer player = Substitute.For<IPlayer>();
    player.InventoryManager.ActiveHotbarSlot.Returns(new DummySlot());
    return player;
  }

  // Fails when the job's new kind is worked (mutant: Job without the kind check), when a struck piece with no job is
  // wiped, kept or doubled (mutants: no release in the tick; Orphaned always false), or what was paid is paid again.
  [Theory]
  [InlineData("game:ingot-iron", 3, false, "tick", "game:ingot-iron", 1)]
  [InlineData("game:ingot-iron", 3, true, "tick", "game:ingot-iron", 1)]
  [InlineData("game:ingot-iron", 3, true, "take", "game:ingot-iron", 1)]
  [InlineData("game:ingot-iron", 3, false, "broken", "game:ingot-iron", 1)]
  [InlineData("game:ingot-tin", 4, true, "tick", "game:ingot-tin", 1)]
  [InlineData("game:ingot-tin", 4, false, "take", "game:ingot-tin", 1)]
  [InlineData("game:ingot-tin", 4, true, "broken", "game:ingot-tin", 1)]
  [InlineData("game:ingot-tin", 10, true, "tick", "game:metalbit-tin", 3)]
  [InlineData("game:ingot-tin", 10, false, "take", "game:metalbit-tin", 3)]
  [InlineData("game:ingot-tin", 10, true, "broken", "game:metalbit-tin", 3)]
  public void A_struck_piece_whose_job_changed_is_given_back_once(
    string code,
    int steps,
    bool swapped,
    string exit,
    string given,
    int count
  ) {
    BlockEntityBellyHelve helve = HelveWith(code);
    BellyHelvePad pad = NewPad(Only(Forged, TinInEights));
    Assert.True(pad.TryLay(Hot(code, 900f)));
    Assert.Equal(steps, pad.Strike(steps));
    pad.TakeDrops();
    BellyHelvePad loaded = Saved(pad, Changed(code, swapped));
    ReflectionHelpers.SetField(helve, "_pad", loaded);
    Assert.Equal(0, loaded.Strike(2));
    Assert.False(loaded.TooCold);
    Assert.Equal(0, loaded.Progress);
    helve.GetBlockInfo(null!, new StringBuilder());
    _world.Drops.Clear();

    for (int again = 0; again < 2; again++)
      if (exit == "tick")
        helve.AdvanceStroke(0.25f);
      else if (exit == "take")
        Assert.True(helve.OnPadInteract(EmptyHanded()));
      else {
        helve.OnBlockBroken();
        break;
      }

    Assert.Equal(
      [(given, count)],
      Sum(
        _world.Drops.Select(s => (s.Collectible.Code.ToString(), s.StackSize))
      )
    );
    Assert.Equal(PadWork.None, loaded.Kind);
  }

  // Fails when a jobless piece is wiped by the take that cannot give it (mutant: TakeOff's guard gone).
  [Fact]
  public void A_jobless_piece_that_cannot_be_given_stays_on_the_pad() {
    BellyHelvePad pad = NewPad(Only(TinInEights));
    Assert.True(pad.TryLay(Hot("game:ingot-tin")));
    pad.Strike(10);
    BellyHelvePad paid = Saved(pad, Only());
    BellyHelvePad gone = Saved(
      pad,
      Only(),
      tree => tree.SetString("pileCode", "game:no-such-piece")
    );

    Assert.Empty(paid.TakeOff());
    Assert.Empty(gone.TakeOff());
    Assert.Equal((PadWork.Break, PadWork.Break), (paid.Kind, gone.Kind));
    Assert.False(gone.Orphaned);
  }

  // Fails when a jobless piece is salvaged otherwise than one with its job (mutant: the terms not saved).
  [Fact]
  public void A_jobless_blister_is_salvaged_as_with_its_job() {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, true));
    BellyHelvePad pad = NewPad(registry);
    Assert.True(pad.TryLay(Hot(BlisterBreaking.IngotCode)));
    pad.Strike(13);
    pad.TakeDrops();

    var kept = Saved(pad, registry).Salvage();
    var jobless = Saved(pad, Only()).Salvage();

    Assert.Equal([("iiex:blisterchunk", 3)], Sum(kept));
    Assert.Equal(Sum(kept), Sum(jobless));
  }

  // Fails when a struck pig saved without its terms stays on the pad once its job is gone (mutant: Unpaid false
  // without terms).
  [Fact]
  public void A_jobless_old_pig_without_terms_is_given_back_whole() {
    var voxels = new byte[16, 6, 16];
    ItemPig.CreatePigVoxels(ref voxels);
    Shed13(voxels);
    var tree = OldTree(
      2,
      voxels,
      PigBreaking.WorkItemCode,
      PigBreaking.MarkerKey,
      struck: true,
      remainder: 7.5f
    );
    Ready("iiex:pig");
    BellyHelvePad pad = NewPad(Only());
    pad.Load(tree);

    Assert.True(pad.Orphaned && pad.HasTakeable);
    Assert.Empty(pad.Salvage());
    Assert.Equal(("iiex:pig", 1, 1), Read(Assert.Single(pad.TakeOff())));
    Assert.Equal(PadWork.None, pad.Kind);
  }

  #endregion

  #region Another item on a placed helve

  // A helve with its stages built whose pad reads the foreign jobs, the piece laid on it.
  private BlockEntityBellyHelve HelveWith(string code) {
    var helve = new BlockEntityBellyHelve();
    _world.Place(
      shared.Cell(),
      _world.World.GetBlock(new AssetLocation("iiex:forming-bellyhelve-n")),
      helve
    );
    _world.Initialize(helve);
    RccFake.Plant(helve, 6, 7);
    BellyHelvePad pad = NewPad(WithForeign());
    ReflectionHelpers.SetField(helve, "_pad", pad);
    Assert.True(pad.TryLay(Hot(code, 900f)));
    return helve;
  }

  // Fails when another item's line names no piece, or the forged and broken lines are swapped.
  [Theory]
  [InlineData("game:ingot-iron", "bellyhelve-info-pad-other")]
  [InlineData("game:ingot-tin", "bellyhelve-info-pad-break")]
  public void The_info_names_the_work_of_another_item(string code, string line) {
    var info = new StringBuilder();

    HelveWith(code).GetBlockInfo(null!, info);

    Assert.Contains(line, info.ToString());
  }

  // Fails when a broken helve keeps the piece, or gives it out as the work item that draws it, before or after its
  // pad is read back from the save.
  [Theory]
  [InlineData("game:ingot-iron", false)]
  [InlineData("game:ingot-iron", true)]
  [InlineData("game:ingot-tin", false)]
  [InlineData("game:ingot-tin", true)]
  public void Another_items_piece_spills_whole_from_a_broken_helve(
    string code,
    bool reloaded
  ) {
    BlockEntityBellyHelve helve = HelveWith(code);
    if (reloaded) {
      var saved = new TreeAttribute();
      helve.ToTreeAttributes(saved);
      helve.FromTreeAttributes(saved, _world.World);
    }
    _world.Drops.Clear();

    helve.OnBlockBroken();

    ItemStack spilled = Assert.Single(_world.Drops);
    Assert.Equal(code, spilled.Collectible.Code.ToString());
    Assert.Equal(1, spilled.StackSize);
  }

  #endregion

  #region Pads saved without the piece's code

  // The pad's tree as written before every work saved its code.
  private TreeAttribute OldTree(
    int kind,
    byte[,,] voxels,
    string workCode,
    string? marker = null,
    int balls = 0,
    int blooms = 0,
    int grade = 1,
    int form = 0,
    bool struck = false,
    float remainder = 0f
  ) {
    var flat = new byte[voxels.Length];
    Buffer.BlockCopy(voxels, 0, flat, 0, flat.Length);
    ItemStack work = Hot(workCode, 1400f);
    if (marker != null)
      work.Attributes.SetBool(marker, true);
    var tree = new TreeAttribute();
    tree.SetInt("kind", kind);
    tree.SetInt("balls", balls);
    tree.SetInt("blooms", blooms);
    tree.SetInt("form", form);
    tree.SetBool("finished", false);
    tree.SetBool("struck", struck);
    tree.SetInt("pileGrade", grade);
    tree.SetFloat("remainder", remainder);
    tree.SetBytes("voxels", flat);
    tree.SetItemstack("work", work);
    return tree;
  }

  private BellyHelvePad Loaded(TreeAttribute tree) {
    var registry = new JobRegistry();
    Assert.Empty(Load(registry, true));
    BellyHelvePad pad = NewPad(registry);
    pad.Load(tree);
    return pad;
  }

  // Fails when a ball saved without its code is read as no piece (mutant: LaidByKind gives null).
  [Fact]
  public void A_saved_ball_without_its_code_finishes_as_a_bloom() {
    var voxels = new byte[16, 6, 16];
    Shingling.LayBall(voxels, new Random(1));
    BellyHelvePad pad = Loaded(
      OldTree(1, voxels, Shingling.WorkItemCode, balls: 1)
    );

    Finish(pad);

    Assert.Equal(
      ("iiex:stock-bloom", 1, 1),
      Read(Assert.Single(pad.TakeOff()))
    );
  }

  // Fails without the fallback by count, or with `raise` read as `one`.
  [Theory]
  [InlineData(2, 2, "game:ingot-iron", 3)]
  [InlineData(4, 1, "game:metalplate-iron", 2)]
  public void A_saved_pile_without_its_code_finishes_a_grade_up(
    int blooms,
    int grade,
    string output,
    int made
  ) {
    var voxels = new byte[16, 6, 16];
    Shingling.LayPile(voxels, Shingling.BloomPileCode(blooms));
    BellyHelvePad pad = Loaded(
      OldTree(1, voxels, Shingling.WorkItemCode, blooms: blooms, grade: grade)
    );

    Finish(pad);

    Assert.Equal((output, 1, made), Read(Assert.Single(pad.TakeOff())));
  }

  // Fails when the saved number of a pig is not read back as one (mutant: LaidByKind without it).
  [Fact]
  public void A_saved_pig_without_its_code_breaks_to_three_chunks() {
    var voxels = new byte[16, 6, 16];
    ItemPig.CreatePigVoxels(ref voxels);
    BellyHelvePad pad = Loaded(
      OldTree(2, voxels, PigBreaking.WorkItemCode, PigBreaking.MarkerKey)
    );

    Finish(pad);

    Assert.Equal(
      3,
      pad.TakeDrops()
        .Where(d => d.Code == "iiex:metalchunk-pigiron")
        .Sum(d => d.Count)
    );
  }

  // Fails when the saved number of a blister ingot is not read back as one (mutant: LaidByKind without it).
  [Fact]
  public void A_saved_blister_without_its_code_breaks_to_chunks_and_bits() {
    var voxels = new byte[16, 6, 16];
    BlisterBreaking.CreateVoxels(ref voxels);
    BellyHelvePad pad = Loaded(
      OldTree(
        3,
        voxels,
        BlisterBreaking.WorkItemCode,
        BlisterBreaking.MarkerKey
      )
    );
    Assert.Equal(PadWork.Break, pad.Kind);

    Finish(pad);

    var drops = pad.TakeDrops();
    Assert.Equal(
      [("game:metalbit-blistersteel", 5), ("iiex:blisterchunk", 3)],
      drops
        .GroupBy(d => d.Code)
        .Select(g => (g.Key, g.Sum(d => d.Count)))
        .Order()
    );
  }

  // Thirteen voxels of a broken piece shed, as the helve sheds them: one chunk of ten paid, 7.5 units toward the next.
  private static void Shed13(byte[,,] voxels) {
    int left = 13;
    for (int x = 15; x >= 0; x--)
      for (int y = 5; y >= 0; y--)
        for (int z = 15; z >= 0; z--)
          if (voxels[x, y, z] != 0 && left > 0) {
            voxels[x, y, z] = 0;
            left--;
          }
  }

  // Fails when a half broken piece of an old save pays its shed metal again, or drops its remainder.
  [Theory]
  [InlineData(2, "iiex:pig", new[] { "iiex:metalchunk-pigiron" }, new[] { 2 })]
  [InlineData(
    3,
    "blister",
    new[] { "game:metalbit-blistersteel", "iiex:blisterchunk" },
    new[] { 5, 2 }
  )]
  public void A_saved_half_broken_piece_pays_what_is_left(
    int kind,
    string piece,
    string[] codes,
    int[] counts
  ) {
    var voxels = new byte[16, 6, 16];
    bool pig = piece == "iiex:pig";
    if (pig)
      ItemPig.CreatePigVoxels(ref voxels);
    else
      BlisterBreaking.CreateVoxels(ref voxels);
    Shed13(voxels);
    BellyHelvePad pad = Loaded(
      OldTree(
        kind,
        voxels,
        pig ? PigBreaking.WorkItemCode : BlisterBreaking.WorkItemCode,
        pig ? PigBreaking.MarkerKey : BlisterBreaking.MarkerKey,
        struck: true,
        remainder: 7.5f
      )
    );
    Assert.False(pad.HasTakeable);

    Finish(pad);

    Assert.Equal(codes.Zip(counts), Sum(pad.TakeDrops()));
  }

  // Fails when a half forged pile of an old save loses its form, its grade or metal.
  [Fact]
  public void A_saved_half_forged_pile_finishes() {
    var voxels = new byte[16, 6, 16];
    Shingling.LayPile(voxels, Shingling.BloomPileCode(2));
    Shingling.FormBox box = Shingling.IngotBox;
    var outside = Cells(voxels)
      .Where(c => !box.Contains(c.Item1, c.Item2, c.Item3))
      .Take(3);
    var free = (
      from y in Enumerable.Range(0, box.Layers)
      from x in Enumerable.Range(box.X, box.Width)
      from z in Enumerable.Range(box.Z, box.Depth)
      where voxels[x, y, z] == 0
      select (x, y, z)
    ).Take(3);
    foreach (var (from, to) in outside.Zip(free).ToArray()) {
      voxels[to.x, to.y, to.z] = voxels[from.Item1, from.Item2, from.Item3];
      voxels[from.Item1, from.Item2, from.Item3] = 0;
    }
    BellyHelvePad pad = Loaded(
      OldTree(
        1,
        voxels,
        Shingling.WorkItemCode,
        blooms: 2,
        grade: 2,
        form: 2,
        struck: true
      )
    );
    Assert.Equal((PadForm.Ingot, true), (pad.Form, pad.Progress > 0));

    Finish(pad);

    Assert.Equal(("game:ingot-iron", 1, 3), Read(Assert.Single(pad.TakeOff())));
  }

  #endregion
}
