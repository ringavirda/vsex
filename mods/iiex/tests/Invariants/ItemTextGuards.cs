using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using IronIndustryExpanded.Text.Progress;
using IronIndustryExpanded.Text.Sources;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shipped en, ru and uk lang of iiex and exlib as the game reads it, for the item text guards.</summary>
internal static class ShippedLang {
  public static readonly string[] Languages = ["en", "ru", "uk"];

  private sealed class Formatter(string code) : TranslationService(code, null!) {
    public string Apply(string text, object[] args) => Format(text, args);
  }

  /// <summary>The texts of <paramref name="code"/> by full key; a key the language lacks reads as its en text.</summary>
  public static Dictionary<string, string> Texts(string code) {
    var texts = new Dictionary<string, string>();
    foreach (string language in code == "en" ? ["en"] : new[] { "en", code })
      foreach (string domain in new[] { "iiex", "exlib" }) {
        using JsonDocument doc = JsonDocument.Parse(
          File.ReadAllText(
            Path.Combine(RepoPaths.Assets(domain), "lang", language + ".json")
          ),
          new JsonDocumentOptions {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
          }
        );
        foreach (JsonProperty p in doc.RootElement.EnumerateObject())
          texts[p.Name.Contains(':') ? p.Name : domain + ":" + p.Name] =
            p.Value.GetString() ?? "";
      }
    return texts;
  }

  /// <summary>A translation service over <see cref="Texts"/>, with the game's own plural formatting.</summary>
  public static ITranslationService Service(string code) {
    Dictionary<string, string> texts = Texts(code);
    var formatter = new Formatter(code);
    string Translate(string key, object[] args) =>
      !texts.TryGetValue(key, out string? text) ? key
      : args.Length == 0 ? text
      : formatter.Apply(text, args);
    var svc = Substitute.For<ITranslationService>();
    svc.LanguageCode.Returns(code);
    svc.Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Translate(ci.Arg<string>(), ci.Arg<object[]>()));
    svc.GetIfExists(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci =>
        texts.ContainsKey(ci.Arg<string>())
          ? Translate(ci.Arg<string>(), ci.Arg<object[]>())
          : null
      );
    svc.GetMatching(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Translate(ci.Arg<string>(), ci.Arg<object[]>()));
    svc.GetMatchingIfExists(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Translate(ci.Arg<string>(), ci.Arg<object[]>()));
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>()).Returns(true);
    svc.HasTranslation(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<bool>())
      .Returns(true);
    return svc;
  }

  /// <summary>The name of a block by its exact key, else the longest wildcard key matching it, as Lang.GetMatching reads.</summary>
  private static string? BlockName(
    Dictionary<string, string> texts,
    ITranslationService svc,
    AssetLocation location
  ) {
    string key = location.Domain + ":block-" + location.Path;
    if (texts.ContainsKey(key))
      return svc.Get(key);
    string? wildcard = texts
      .Keys.Where(k =>
        k.EndsWith('*') && key.StartsWith(k[..^1], StringComparison.Ordinal)
      )
      .OrderByDescending(k => k.Length)
      .FirstOrDefault();
    return wildcard == null ? null : svc.Get(wildcard);
  }

  /// <summary>The words of one language: iiex's item names from its lang, any other item by <paramref name="nameOf"/>.</summary>
  public static ProcessWords Words(
    string code,
    System.Func<string, string> nameOf
  ) {
    ITranslationService svc = Service(code);
    Dictionary<string, string> texts = Texts(code);
    string Name(string full) {
      var location = new AssetLocation(full);
      return svc.GetIfExists(location.Domain + ":item-" + location.Path, [])
        ?? BlockName(texts, svc, location)
        ?? nameOf(full);
    }
    return new ProcessWords(
      (key, args) => svc.Get(key, args),
      Name,
      stack => Name(stack.Collectible.Code.ToString()),
      (key, args) => svc.GetIfExists(key, args),
      Name
    );
  }
}

/// <summary>What the tooltips of iiex's items print, over the shipped en, ru and uk lang and the loaded game:
/// the lines of each item's edges and of each state of a piece in the mill.</summary>
[GuardOf(typeof(Holdable), nameof(Holdable.Run))]
[Collection(SharedIiex.Name)]
public class ItemTextGuards(SharedIiex shared) {
  private const double GuiScale = 1.5;

  private float _heat = 20f;

  private IWorldAccessor World => shared.World.World;

  private ProcessText Built(ProcessWords words) {
    var text = new ProcessText();
    text.Register(new ConstructionTextSource());
    text.Register(new CraftSequenceTextSource());
    text.Register(new JobTextSource());
    text.Register(new RecipeDiagramTextSource());
    text.Register(new RouteTextSource());
    text.Register(new PileTextSource());
    text.Register(new CastingTextSource());
    text.Register(new GridBuildTextSource());
    text.Register(new PlacedPartTextSource());
    text.Gate("iiex:squarebar", "iiex:squarebarhalf", ItemSquareBar.FeedsPile);
    text.RegisterReader(new ShearProgressReader(World, null, () => words));
    text.RegisterReader(
      new MillProgressReader(World, null, null, () => words, _ => _heat)
    );
    text.RegisterReader(new BenchStockProgressReader(null, words.Say));
    text.RegisterReader(
      new ExpandedLib.Industry.Machining.MachineProgressReader(World)
    );
    text.Build(World);
    return text;
  }

  private ProcessWords Words(string language) {
    ProcessWords real = ProcessWords.Of(World);
    return ShippedLang.Words(language, real.ItemName);
  }

  private ItemStack Graded(CollectibleObject collectible, int grade) {
    var stack = new ItemStack(collectible);
    stack.Attributes.SetInt(Grades.Attribute, grade);
    return stack;
  }

  /// <summary>Each stack whose tooltip can print our lines: every collectible an iiex edge or an edge on an iiex item takes in, the stock forms apart, the square
  /// bar and its half at both grades, and each stock form unworked.</summary>
  private IEnumerable<(string Label, ItemStack Stack)> Stacks(ProcessText text) {
    foreach (
      string code in text
        .Edges.Where(e =>
          e.Action != null
          && (e.Source.StartsWith("iiex:") || e.Input.StartsWith("iiex:"))
          && !e.Input.StartsWith("iiex:stock-")
        )
        .Select(e => e.Input)
        .Distinct()
        .Order()
    ) {
      var location = new AssetLocation(code);
      CollectibleObject? c =
        (CollectibleObject?)World.GetItem(location) ?? World.GetBlock(location);
      if (c == null)
        continue;
      if (code is "iiex:squarebar" or "iiex:squarebarhalf")
        for (int grade = 1; grade <= 2; grade++)
          yield return ($"{code} No. {grade}", Graded(c, grade));
      else
        yield return (code, new ItemStack(c));
    }
    foreach (StockForm form in StockFormRegistry.Shared.All.Values)
      if (
        World.GetItem(new AssetLocation("iiex:stock-" + form.Name)) is { } item
      ) {
        var stack = new ItemStack(item);
        WorkPiece.Fresh(form).ToStack(stack);
        yield return ("iiex:stock-" + form.Name, stack);
      }
  }

  private static string Joined(IReadOnlyList<string> lines) =>
    string.Join("\n", lines);

  private static readonly Regex WorkedOut = new(
    @"^(casting-(sandbed|smallflask|longflask|floorflask)|castanvil-|pipe-(cast|riveted)-(straight|bend|tjunction|xjunction|junction|corner|passthroughbend|valve)|molten-canal-(straight|bend|tjunction|xjunction)|mpenergy-(flywheel|breastwheel|disengagingcoupling|takeoff))"
  );

  // Fails when a flask, anvil, piping, canal or wheel block says nothing of its use in a language (mutant: one of its
  // blockdesc keys removed from ru).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void A_part_the_player_works_out_has_a_description(string language) {
    string[] keys =
    [
      .. JObject
        .Parse(
          File.ReadAllText(
            Path.Combine(RepoPaths.Assets("iiex"), "lang", language + ".json")
          )
        )
        .Properties()
        .Select(p => p.Name)
        .Where(k => k.StartsWith("blockdesc-")),
    ];
    string[] paths =
    [
      .. World
        .Blocks.Where(b => b.Code?.Domain == "iiex")
        .Select(b => b.Code.Path)
        .Where(p => WorkedOut.IsMatch(p))
        .Distinct(),
    ];

    Assert.True(paths.Length > 100);
    Assert.Empty(
      paths.Where(path =>
        !keys.Any(k =>
          k.EndsWith('*')
            ? ("blockdesc-" + path).StartsWith(
              k[..^1],
              StringComparison.Ordinal
            )
            : k == "blockdesc-" + path
        )
      )
    );
  }

  // Fails when a tooltip of ours takes more than three action lines or more rows than the column holds (mutant: the cut
  // to three lines removed from ProcessText.Actions).
  [Theory]
  [InlineData("en", 6)]
  [InlineData("ru", 8)]
  [InlineData("uk", 8)]
  public void No_tooltip_is_longer_than_its_rows(string language, int rows) {
    ProcessWords words = Words(language);
    ProcessText text = Built(words);
    var over = new List<string>();
    foreach ((string label, ItemStack stack) in Stacks(text)) {
      IReadOnlyList<string> lines = text.Lines(stack, words);
      int taken = TooltipWidth
        .Rows(Joined(lines), TooltipWidth.Column(GuiScale))
        .Count;
      if (lines.Count > ProcessText.ActionLines || taken > rows)
        over.Add($"{label}: {lines.Count} lines, {taken} rows");
    }

    Assert.Empty(over);
  }

  private static readonly Regex Segments = new(
    @"(?<!\([^)]*)(?:, | and )",
    RegexOptions.Compiled
  );

  // Fails when two lines of a tooltip give the same product by the same action, or a line names one product twice (mutant:
  // outputs of one action counted by code and not by printed name). The builds line is left out: its names carry commas.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void No_tooltip_says_one_thing_twice(string language) {
    ProcessWords words = Words(language);
    ProcessText text = Built(words);
    var twice = new List<string>();
    string built = words.Say("exlib:processtext-action-built", []) + ":";
    foreach ((string label, ItemStack stack) in Stacks(text)) {
      IReadOnlyList<string> lines = text.Lines(stack, words);
      if (lines.Distinct().Count() != lines.Count)
        twice.Add($"{label}: a line twice");
      foreach (string line in lines) {
        int at = line.IndexOf(": ", StringComparison.Ordinal);
        if (at < 0 || line.StartsWith(built, StringComparison.Ordinal))
          continue;
        string[] products = Segments.Split(line[(at + 2)..]);
        if (products.Distinct().Count() != products.Length)
          twice.Add($"{label}: {line}");
      }
    }

    Assert.Empty(twice);
  }

  // Fails when a No. 1 square bar or its half prints a pile or the halves, or No. 2 leaves one out (mutant: the pile
  // edges' Takes always true).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void No_1_iron_prints_no_pile_and_no_2_prints_both(string language) {
    ProcessWords words = Words(language);
    ProcessText text = Built(words);
    string Action(ProcessEdge e) => words.Say(e.Action!, e.ActionArgs ?? []);
    string[] lay =
    [
      .. text
        .Edges.Where(e => e.Action?.EndsWith("processtext-action-lay") == true)
        .Select(Action)
        .Distinct(),
    ];
    string no1 = words.Say("iiex:processtext-action-no1", []);
    string halves = words.Say("iiex:itemcount-squarebarhalf", [2]);
    CollectibleObject bar = World.GetItem(new AssetLocation("iiex:squarebar"));
    CollectibleObject half = World.GetItem(
      new AssetLocation("iiex:squarebarhalf")
    );

    foreach (CollectibleObject c in new[] { bar, half }) {
      IReadOnlyList<string> one = text.Lines(Graded(c, 1), words);
      IReadOnlyList<string> two = text.Lines(Graded(c, 2), words);
      Assert.DoesNotContain(one, l => lay.Any(l.StartsWith));
      Assert.DoesNotContain(one, l => l.Contains(halves));
      Assert.Contains(no1, one);
      Assert.Contains(two, l => lay.Any(l.StartsWith));
      Assert.DoesNotContain(no1, two);
    }
    Assert.Contains(text.Lines(Graded(bar, 2), words), l => l.Contains(halves));
  }

  // Fails when a stock a roll set or the shear gives has no count word in a language (mutant: one itemcount key
  // deleted from a lang file).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_output_of_a_route_a_cut_and_a_die_has_its_count_word(
    string language
  ) {
    Dictionary<string, string> texts = ShippedLang.Texts(language);
    ProcessText text = Built(Words(language));
    string[] sources = [RouteTextSource.SourceId];
    string[] missing =
    [
      .. text
        .Edges.Where(e =>
          e.Action != null
          && e.Output.Length > 0
          && (
            sources.Contains(e.Source)
            || e.Station
              is "iiex:jobmachine-shear"
                or "iiex:jobmachine-nailcutter"
                or "iiex:jobmachine-riveter"
                or "iiex:jobmachine-boltcutter"
          )
        )
        .Select(e => new AssetLocation(e.Output))
        .Select(l => l.Domain + ":itemcount-" + l.Path)
        .Distinct()
        .Where(key => !texts.ContainsKey(key))
        .Order(),
    ];

    Assert.Empty(missing);
  }

  private static readonly Regex BadPlural = new(
    @"(sss|[^aeiou]ys|xs|chs|shs|zs)\b",
    RegexOptions.Compiled
  );

  // Fails when an English count word spells a plural no noun has (mutant: "bosses" back to "bosss" in a lang file).
  [Fact]
  public void No_count_word_spells_an_impossible_plural() {
    string[] found =
    [
      .. ShippedLang
        .Texts("en")
        .Where(t => t.Key.Contains(":itemcount-") && BadPlural.IsMatch(t.Value))
        .Select(t => t.Key + ": " + t.Value)
        .Order(),
    ];

    Assert.Empty(found);
  }

  private static readonly Regex TitleWord = new(
    @"^\p{Lu}\p{Ll}+$",
    RegexOptions.Compiled
  );

  // Fails when a name inside a line starts a word, or the part of a hyphenated word, in Title Case (mutants: LowerName back
  // to the first letter; LowerName leaving the parts after a hyphen).
  [Fact]
  public void No_name_in_a_line_is_in_Title_Case() {
    ProcessWords words = Words("en");
    ProcessText text = Built(words);
    var found = new List<string>();
    foreach ((string label, ItemStack stack) in Stacks(text))
      foreach (string line in text.Lines(stack, words))
        foreach (
          string word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .SelectMany(w => w.Trim(',', ':', '(', ')', '.').Split('-'))
        )
          if (TitleWord.IsMatch(word) && !text.ProperNouns.Contains(word))
            found.Add($"{label}: {line}");

    Assert.Empty(found.Distinct());
  }

  private static readonly Regex LangKey = new(
    @"\b(exlib|iiex):[a-z]",
    RegexOptions.Compiled
  );

  // Fails when a line prints a lang key for want of the text (mutant: "processtext-action-step-bore-lathe" deleted from
  // exlib's en.json).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void No_line_prints_a_lang_key(string language) {
    ProcessWords words = Words(language);
    ProcessText text = Built(words);
    var raw = new List<string>();
    foreach ((string label, ItemStack stack) in Stacks(text))
      foreach (string line in text.Lines(stack, words))
        if (LangKey.IsMatch(line))
          raw.Add($"{label}: {line}");

    Assert.Empty(raw);
  }

  // Fails when a build line names a machine by the last word of its name or a block taken back into plates is told as
  // built (mutants: FullName dropped from the construction edges; the Block test dropped from GridBuildTextSource).
  [Fact]
  public void A_part_is_built_into_the_whole_name_and_a_block_is_built_into_nothing() {
    ProcessWords words = Words("en");
    ProcessText text = Built(words);
    string built = words.Say("exlib:processtext-action-built", []);
    var part = new ItemStack(
      World.GetItem(new AssetLocation("iiex:drillpress-basecone"))
    );
    Assert.Contains(
      text.Lines(part, words),
      l => l == $"{built}: drilling machine"
    );
    var floor = new ItemStack(
      World.GetBlock(new AssetLocation("iiex:castiron-floor-black"))
    );
    Assert.Empty(text.Lines(floor, words));
  }

  // Fails when an iiex collectible a survival player can hold prints none of our lines and has no description (mutant:
  // the construction source skipping a block's bill).
  [Fact]
  public void Every_item_a_player_holds_prints_a_line_or_has_a_description() {
    ProcessWords words = Words("en");
    ProcessText text = Built(words);
    Dictionary<string, string> texts = ShippedLang.Texts("en");
    Regex[] described =
    [
      .. texts
        .Keys.Where(k => Regex.IsMatch(k, @"^iiex:(item|block)desc-"))
        .Select(k => new Regex(
          "^" + Regex.Escape(k).Replace(@"\*", ".*") + "$"
        )),
    ];
    var noLines = new List<string>();
    Holdable.Census census = Holdable.Run(shared.World, "iiex", null);
    string[] bare =
    [
      .. Premise
        .NotEmpty(census.Entries, "iiex holdable entries")
        .Where(e =>
          e.State == Holdable.State.Yes && e.Type == EnumItemClass.Item
        )
        .Select(e => e.Code)
        .Where(code =>
        {
          var location = new AssetLocation(code);
          if (
            IiexReleases.LaterCodes.Any(w =>
              WildcardUtil.Match(w, location.Path)
            )
          )
            return false;
          CollectibleObject c =
            (CollectibleObject?)World.GetItem(location)
            ?? World.GetBlock(location);
          string desc =
            (c is Block ? "iiex:blockdesc-" : "iiex:itemdesc-") + location.Path;
          if (text.Lines(new ItemStack(c), words).Count > 0)
            return false;
          noLines.Add(
            code + (described.Any(r => r.IsMatch(desc)) ? " (described)" : "")
          );
          return !described.Any(r => r.IsMatch(desc));
        })
        .Order(),
    ];
    if (
      Environment.GetEnvironmentVariable("ITEMTEXT_LINES_OUT") is { Length: > 0 } path
    )
      File.WriteAllLines(path + ".bare", noLines.Order());

    Assert.True(bare.Length == 0, string.Join("\n", bare));
  }

  /// <summary>The printed tooltip of every stack of <see cref="Stacks"/>, in en, for reading, in the language <c>ITEMTEXT_LANG</c> names (en when unset).</summary>
  [Fact]
  public void The_tooltips_are_written_when_asked() {
    string? path = Environment.GetEnvironmentVariable("ITEMTEXT_LINES_OUT");
    if (string.IsNullOrEmpty(path))
      return;
    ProcessWords words = Words(
      Environment.GetEnvironmentVariable("ITEMTEXT_LANG") ?? "en"
    );
    ProcessText text = Built(words);
    var written = new StringBuilder();
    foreach ((string label, ItemStack stack) in Stacks(text)) {
      IReadOnlyList<string> lines = text.Lines(stack, words);
      if (lines.Count == 0)
        continue;
      written.AppendLine($"## {label} ({words.StackName(stack)})");
      foreach (string line in lines)
        written.AppendLine("    " + line);
      written.AppendLine();
    }
    File.WriteAllText(path, written.ToString());
  }
}

/// <summary>What a piece the mill has worked says in its tooltip, against what the rolls do: every state of every
/// shipped route on every roll set that takes it, hot and cold, in en, ru and uk.</summary>
[Collection(LangCollection.Name)]
public class ItemTextMillGuards : IDisposable {
  private readonly Dictionary<string, ITranslationService?> _before = [];

  public ItemTextMillGuards() {
    TestLang.Init();
    foreach (string code in ShippedLang.Languages) {
      Lang.AvailableLanguages.TryGetValue(code, out ITranslationService? was);
      _before[code] = was;
      Lang.AvailableLanguages[code] = ShippedLang.Service(code);
    }
  }

  public void Dispose() {
    foreach ((string code, ITranslationService? was) in _before)
      if (was != null)
        Lang.AvailableLanguages[code] = was;
      else
        Lang.AvailableLanguages.Remove(code);
  }

  private static readonly object Written = new();

  public static IEnumerable<object[]> Rows() => MillNoticeTests.Rows();

  private sealed record Stop(string Code, int Count, bool Shear);

  // Fails when a piece on a set says another product or pass count than the rolls take to the last stop, or the mill's
  // notice names another stop than the item does or is wider than a block info line may be.
  [Theory]
  [MemberData(nameof(Rows))]
  public void Every_state_of_a_route_counts_the_feeds_it_takes(
    string name,
    string type
  ) {
    var world = new TestWorld();
    ShippedRollSets.RegisterAll(world);
    JobRegistry jobs = ShearStationTests.Shipped();
    var routes = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      routes.Contribute(route);
    foreach (
      string code in StockFormRegistry
        .Shared.All.Values.SelectMany(f => routes.Route(f.Name)?.Stages ?? [])
        .Select(s => s.Code)
        .Concat(
          jobs.JobsOf(BlockEntityShear.MachineKey).Select(j => j.Product.Code)
        )
        .Where(c => c != null)
        .Distinct()
    )
      world.RegisterItem(code!);
    foreach (StockForm f in StockFormRegistry.Shared.All.Values)
      world.RegisterItem($"iiex:stock-{f.Name}").Attributes = new JsonObject(
        JToken.Parse($$"""{ "stockForm": "{{f.Name}}" }""")
      );

    Assert.True(StockFormRegistry.Shared.TryGet(name, out StockForm? form));
    RollSetSpec spec = ShippedRollSets.Specs[type];
    bool wide = type == MillProgressReader.ScrewedFamily;
    MillSchedule schedule = MillSchedule.For(spec, name, routes)!;

    var pieces = new List<WorkPiece> { WorkPiece.Fresh(form!) };
    var stops = new Dictionary<int, Stop>();
    for (int i = 1; ; i++) {
      WorkPiece piece = pieces[^1];
      float screw = wide ? MillFeed.NextRung(schedule, piece) ?? 0f : 0f;
      FeedPlan plan = MillFeed.Plan(spec, schedule, piece, wide, screw, null);
      if (plan.Kind != FeedPlanKind.Next)
        break;
      WorkPiece rolled = MillFeed.Rolled(piece, schedule.Gaps[plan.Rung], type);
      if (
        MillFeed.Claims(piece, rolled)
        && schedule.OutputAt(rolled.Thickness) is { } claimed
      ) {
        stops[i] = new Stop(claimed, 1, false);
        break;
      }
      pieces.Add(rolled);
      if (MillStops.ShearJobAt(jobs, rolled) is { } job)
        stops[i] = new Stop(job.Output, job.Count, true);
    }
    Assert.NotEmpty(stops);
    int last = stops.Keys.Max();

    var failures = new List<string>();
    foreach (string language in ShippedLang.Languages)
      foreach (float heat in new[] { 20f, 1100f }) {
        ProcessWords words = ShippedLang.Words(language, c => c);
        var reader = new MillProgressReader(
          world.World,
          routes,
          jobs,
          () => words,
          _ => heat
        );
        var notice = new MillNoticeText(world.World, language);
        for (int i = 1; i <= last && i < pieces.Count; i++) {
          var stack = new ItemStack(
            world.World.GetItem(new AssetLocation($"iiex:stock-{name}"))!
          );
          pieces[i].ToStack(stack);
          string where = $"{language} {name} on {type} after {i}, {heat} C";
          if (!reader.TryRead(stack, out ProgressState? state)) {
            failures.Add(where + ": says nothing");
            continue;
          }
          if (
            Environment.GetEnvironmentVariable("ITEMTEXT_MILL_OUT") is { Length: > 0 } written
          )
            lock (Written)
              File.AppendAllText(
                written,
                $"## {where}\n    "
                  + string.Join("\n    ", state.Lines ?? [])
                  + "\n\n"
              );
          Stop want = stops[last];
          string product = MillWords.Product(words, want.Code, want.Count);
          IReadOnlyList<string> lines = state.Lines ?? [];
          if (!lines.Any(l => l.Contains(product)))
            failures.Add($"{where}: no line names {product}");
          foreach (string set in ShippedRollSets.Types)
            foreach (string verb in new[] { "roll", "rollcut" })
              if (
                lines.Contains(
                  words.Say($"iiex:processtext-action-{verb}-{set}", [])
                )
              )
                failures.Add($"{where}: prints the unworked piece's lines");
          if (i < last) {
            int feeds = last - i;
            if (state.Total != feeds)
              failures.Add($"{where}: {state.Total} passes, rolls take {feeds}");
            MillStop stop = MillStops.Last(
              spec,
              routes,
              jobs,
              pieces[i],
              wide,
              wide ? MillFeed.NextRung(schedule, pieces[i]) ?? 0f : 0f
            );
            string said = notice.Passes(stop);
            if (
              stop.Code != want.Code
              || stop.Count != want.Count
              || stop.Feeds != feeds
              || !said.Contains(product)
              || !Regex.IsMatch(said, $@"\b{feeds}\b")
            )
              failures.Add(
                $"{where}: notice {said} for {stop.Code} x{stop.Count} in {stop.Feeds}"
              );
            if (said.Length > StatusLaw.MaxWidth)
              failures.Add($"{where}: notice of {said.Length}: {said}");
          }
        }
      }

    Assert.Empty(failures);
  }

  // Fails when the heat line stands at 900 C or is gone at 899 (mutant: the comparison with the rolling temperature
  // turned from < to <=).
  [Theory]
  [InlineData(899f, true)]
  [InlineData(900f, false)]
  public void The_heat_line_stands_below_the_rolling_temperature(
    float heat,
    bool stands
  ) {
    var world = new TestWorld();
    ShippedRollSets.RegisterAll(world);
    JobRegistry jobs = ShearStationTests.Shipped();
    var routes = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      routes.Contribute(route);
    world.RegisterItem("iiex:stock-pile4").Attributes = new JsonObject(
      JToken.Parse("""{ "stockForm": "pile4" }""")
    );
    foreach (string language in ShippedLang.Languages) {
      ProcessWords words = ShippedLang.Words(language, c => c);
      var reader = new MillProgressReader(
        world.World,
        routes,
        jobs,
        () => words,
        _ => heat
      );
      var stack = new ItemStack(
        world.World.GetItem(new AssetLocation("iiex:stock-pile4"))!
      );
      WorkPiece.Fresh(Stock.Pile4).ToStack(stack);
      Assert.True(reader.TryRead(stack, out ProgressState? laid));
      WorkPiece rolled = MillFeed.Rolled(
        WorkPiece.Fresh(Stock.Pile4),
        ShippedRollSets.Specs["grooved"] is { } g
          ? MillSchedule.For(g, "pile4", routes)!.Gaps[0]
          : 0f,
        "grooved"
      );
      rolled.ToStack(stack);
      Assert.True(reader.TryRead(stack, out ProgressState? worked));
      string heatLine = words.Say("iiex:processtext-heat", ["900"]);
      string weldLine = words.Say("iiex:processtext-heatweld", ["900"]);

      Assert.Equal(stands, laid.Lines!.Contains(weldLine));
      Assert.Equal(stands, worked.Lines!.Contains(heatLine));
    }
  }

  // Fails when a four-bar pile cooled at the 1.25 gap does not offer the cut or a hot one does (mutant: the cold test of
  // the cut-now line turned to hot).
  [Theory]
  [InlineData(20f, true)]
  [InlineData(1100f, false)]
  public void A_cold_pile_at_the_rescue_cut_offers_it(float heat, bool offered) {
    var world = new TestWorld();
    ShippedRollSets.RegisterAll(world);
    JobRegistry jobs = ShearStationTests.Shipped();
    var routes = new ProcessRouteRegistry();
    foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
      routes.Contribute(route);
    world.RegisterItem("iiex:stock-pile4").Attributes = new JsonObject(
      JToken.Parse("""{ "stockForm": "pile4" }""")
    );
    RollSetSpec spec = ShippedRollSets.Specs["grooved"];
    MillSchedule schedule = MillSchedule.For(spec, "pile4", routes)!;
    WorkPiece piece = WorkPiece.Fresh(Stock.Pile4);
    for (int pass = 0; pass < 3; pass++)
      piece = MillFeed.Rolled(
        piece,
        schedule.Gaps[
          MillFeed.Plan(spec, schedule, piece, false, 0f, null).Rung
        ],
        "grooved"
      );
    StrokeJob? cut = MillStops.ShearJobAt(jobs, piece);
    Assert.NotNull(cut);
    foreach (string language in ShippedLang.Languages) {
      ProcessWords words = ShippedLang.Words(language, c => c);
      var reader = new MillProgressReader(
        world.World,
        routes,
        jobs,
        () => words,
        _ => heat
      );
      var stack = new ItemStack(
        world.World.GetItem(new AssetLocation("iiex:stock-pile4"))!
      );
      piece.ToStack(stack);
      Assert.True(reader.TryRead(stack, out ProgressState? state));
      string now = words.Say(
        "iiex:processtext-cutnow",
        [MillWords.Product(words, cut.Output, cut.Count)]
      );
      MillStop last = MillStops.Last(spec, routes, jobs, piece, false, 0f);
      string then = words.Say(
        "iiex:processtext-thencut",
        [MillWords.Product(words, last.Code, last.Count)]
      );

      Assert.Equal(offered, state.Lines!.Contains(now));
      Assert.Contains(then, state.Lines!);
    }
  }
}
