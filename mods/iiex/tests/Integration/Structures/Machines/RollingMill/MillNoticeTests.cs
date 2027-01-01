using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The line the player who fed the mill reads when a pass ends: the stop the piece stands at and the feeds
/// to the next, across every shipped route and roll set.</summary>
[Collection(LangCollection.Name)]
public class MillNoticeTests : IDisposable {
  private const float HotC = 1100f;

  private readonly Dictionary<string, ITranslationService?> _before = [];

  public MillNoticeTests() {
    TestLang.Init();
    foreach (string code in new[] { "en", "ru", "uk" }) {
      Lang.AvailableLanguages.TryGetValue(code, out ITranslationService? was);
      _before[code] = was;
      Lang.AvailableLanguages[code] = Texts(code);
    }
  }

  public void Dispose() {
    foreach ((string code, ITranslationService? was) in _before)
      if (was != null)
        Lang.AvailableLanguages[code] = was;
      else
        Lang.AvailableLanguages.Remove(code);
  }

  private sealed class Formatter(string code) : TranslationService(code, null!) {
    public string Apply(string text, object[] args) => Format(text, args);
  }

  // The language file as the game reads it: plural forms and all, with the vanilla item names the lines use.
  private static ITranslationService Texts(string code) {
    var texts = new Dictionary<string, string>();
    using JsonDocument doc = JsonDocument.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "assets",
          "iiex",
          "lang",
          code + ".json"
        )
      ),
      new JsonDocumentOptions {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
      }
    );
    foreach (JsonProperty p in doc.RootElement.EnumerateObject())
      texts[p.Name.Contains(':') ? p.Name : "iiex:" + p.Name] =
        p.Value.GetString() ?? "";
    texts["exlib:processtext-times"] = "{0} x {1}";
    texts["game:item-rod-iron"] = "Iron rod";
    texts["game:item-metalplate-iron"] = "Iron plate";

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

  #region The wire

  // The server's channel and one client end per player: a line sent to named players reaches those clients, a
  // broadcast reaches every one but the excepted.
  private sealed class Net {
    private readonly Dictionary<IServerPlayer, MillNoticeSystem> _clients = [];
    private readonly Dictionary<IServerPlayer, List<string>> _received = [];

    public Net(TestWorld world, params TestPlayer[] players) {
      Server = new MillNoticeSystem();
      world.Mods.Register(Server);
      var channel = Substitute.For<IServerNetworkChannel>();
      channel
        .When(c =>
          c.SendPacket(Arg.Any<MillNoticePacket>(), Arg.Any<IServerPlayer[]>())
        )
        .Do(ci => {
          foreach (IServerPlayer to in ci.Arg<IServerPlayer[]>())
            Deliver(to, ci.Arg<MillNoticePacket>());
        });
      channel
        .When(c =>
          c.BroadcastPacket(
            Arg.Any<MillNoticePacket>(),
            Arg.Any<IServerPlayer[]>()
          )
        )
        .Do(ci => {
          foreach (IServerPlayer to in _clients.Keys)
            if (!ci.Arg<IServerPlayer[]>().Contains(to))
              Deliver(to, ci.Arg<MillNoticePacket>());
        });
      Server.Serve(channel);

      foreach (TestPlayer player in players) {
        player.ServerPlayer!.LanguageCode.Returns("en");
        var client = new MillNoticeSystem();
        NetworkServerMessageHandler<MillNoticePacket>? handler = null;
        var end = Substitute.For<IClientNetworkChannel>();
        end.When(c =>
            c.SetMessageHandler(
              Arg.Any<NetworkServerMessageHandler<MillNoticePacket>>()
            )
          )
          .Do(ci =>
            handler = ci.Arg<NetworkServerMessageHandler<MillNoticePacket>>()
          );
        client.Listen(end, () => Now);
        _clients[player.ServerPlayer!] = client;
        _received[player.ServerPlayer!] = [];
        _handlers[player.ServerPlayer!] = handler!;
      }
    }

    private readonly Dictionary<
      IServerPlayer,
      NetworkServerMessageHandler<MillNoticePacket>
    > _handlers = [];

    public MillNoticeSystem Server { get; }

    public long Now { get; set; }

    private void Deliver(IServerPlayer to, MillNoticePacket packet) {
      var copy = SerializerUtil.Deserialize<MillNoticePacket>(
        SerializerUtil.Serialize(packet)
      );
      _received[to].Add(copy.Text);
      _handlers[to](copy);
    }

    /// <summary>Every line the player's client has received, oldest first.</summary>
    public IReadOnlyList<string> Received(TestPlayer player) =>
      _received[player.ServerPlayer!];

    public MillNoticeLine LineOf(TestPlayer player) =>
      _clients[player.ServerPlayer!].Line;
  }

  #endregion

  #region The rig

  private sealed class Rig {
    public TestWorld World { get; } = new();
    public BlockEntityRollingMill Mill { get; } = new();
    public JobRegistry Jobs { get; }
    public ProcessRouteRegistry Routes { get; }

    public Rig(string setType, ProcessRouteRegistry? routes = null) {
      Jobs = ShearStationTests.Shipped();
      Routes = routes ?? Shipped();
      World.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
      foreach (string code in Codes(Routes, Jobs))
        World.RegisterItem(code);
      foreach (StockForm form in StockFormRegistry.Shared.All.Values)
        World.RegisterItem($"iiex:stock-{form.Name}").Attributes =
          new JsonObject(
            JToken.Parse($$"""{ "stockForm": "{{form.Name}}" }""")
          );

      var block = TestBlocks.Configure(
        new BlockRollingMill(),
        "iiex:forming-rollingmill-n",
        1,
        ("type", "rollingmill"),
        ("orientation", "n")
      );
      block.SetNetworkTypeForTest("rollingmill");
      block.ApplyOrientationForTest("we");
      var pos = new BlockPos(0, 0, 0);
      World.Place(pos, block, Mill);
      World.Attach(Mill);
      World.AddNode(pos, "mpshaft");
      ReflectionHelpers.SetProperty(Mill, "NetworkSystem", World.Networks);
      ReflectionHelpers.SetProperty(Mill, "Routes", Routes);
      ReflectionHelpers.SetProperty(Mill, "Jobs", Jobs);
      Assert.True(
        Mill.TryFitRollSet(RollingMillGapTests.RollSet(World, setType), out _)
      );
    }

    public static ProcessRouteRegistry Shipped() {
      var routes = new ProcessRouteRegistry();
      foreach (ProcessRoute route in ProcessRouteSeeds.Shipped())
        Assert.Empty(routes.Contribute(route));
      return routes;
    }

    private static IEnumerable<string> Codes(
      ProcessRouteRegistry routes,
      JobRegistry jobs
    ) =>
      StockFormRegistry
        .Shared.All.Values.SelectMany(f => routes.Route(f.Name)?.Stages ?? [])
        .Select(s => s.Code)
        .Concat(
          jobs.JobsOf(BlockEntityShear.MachineKey).Select(j => j.Product.Code)
        )
        .Where(c => c != null)
        .Distinct()
        .Select(c => c!);

    public ItemStack Fresh(StockForm form) {
      var stack = new ItemStack(
        World.World.GetItem(new AssetLocation($"iiex:stock-{form.Name}"))!
      );
      WorkPiece.Fresh(form).ToStack(stack);
      Heat(stack);
      return stack;
    }

    public void Heat(ItemStack stack) =>
      stack.Collectible.SetTemperature(World.World, stack, HotC);

    // Sets the wide set's screw to the rung the piece's next pass wants, by the rolls' own steps.
    public void SetScrew(ItemStack stack) {
      if (!Mill.GapAdjustable)
        return;
      float want = Mill.PlanFeed(WorkPiece.FromStack(stack)!).Want;
      for (int i = 0; i < 20 && Math.Abs(Mill.RollGap - want) > 0.001f; i++)
        Mill.TryMoveRollGap(Mill.RollGap > want ? -1 : 1);
    }

    /// <summary>The player's click on the input deck with <paramref name="stack"/> in hand, then the pass run to its end.</summary>
    /// <returns>What came out of the rolls.</returns>
    public ItemStack Pass(TestPlayer player, ItemStack stack) {
      player.Hold(stack);
      SetScrew(stack);
      Assert.True(RollingMillFeedTests.ClickFeed(World, Mill, player));
      Assert.True(Mill.IsRolling);
      Assert.True(Mill.AdvancePass(1f, speed: 100f));
      return World.Drops[^1];
    }
  }

  private static StockForm FormOf(string name) {
    Assert.True(StockFormRegistry.Shared.TryGet(name, out StockForm? form));
    return form!;
  }

  #endregion

  #region Rows

  /// <summary>Every shipped route form and the shipped roll set type that rolls it.</summary>
  public static IEnumerable<object[]> Rows() {
    ProcessRouteRegistry routes = Rig.Shipped();
    foreach (
      string name in ProcessRouteSeeds
        .Files()
        .Select(f =>
          Path.GetFileNameWithoutExtension(f.Source).Split(':').Last()
        )
    )
      foreach ((string type, RollSetSpec spec) in ShippedRollSets.Specs)
        if (MillSchedule.For(spec, name, routes) != null)
          yield return [name, type];
  }

  // The stop the rolls really brought a piece to, read off what came out: a finished item, or stock the shear has a
  // job for at its gauge and family.
  private static (bool Stopped, ItemStack Out) Judge(
    JobRegistry jobs,
    ItemStack made
  ) {
    string code = made.Collectible.Code.ToString();
    if (!code.StartsWith("iiex:stock-"))
      return (true, made);
    WorkPiece piece = WorkPiece.FromStack(made)!;
    return (
      StrokeJobs.For(
        jobs,
        BlockEntityShear.MachineKey,
        null,
        code,
        piece.Thickness,
        piece.Family
      ) != null,
      made
    );
  }

  private static string More(int feeds) =>
    feeds == 1 ? "1 more pass" : $"{feeds} more passes";

  private static StrokeJob? JobOf(JobRegistry jobs, ItemStack made) =>
    made.Collectible.Code.ToString().StartsWith("iiex:stock-")
      ? StrokeJobs.For(
        jobs,
        BlockEntityShear.MachineKey,
        null,
        made.Collectible.Code.ToString(),
        WorkPiece.FromStack(made)!.Thickness,
        WorkPiece.FromStack(made)!.Family
      )
      : null;

  private static string Said(Rig rig, string code, int count) =>
    new MillNoticeText(rig.World.World, "en").Product(code, count);

  // Walks a fresh piece through the mill, a click and a pass at a time, to the last stop the set brings it to.
  private static (List<string> Lines, List<ItemStack> Made) Walk(
    Rig rig,
    TestPlayer feeder,
    Net net,
    string formName
  ) {
    ItemStack piece = rig.Fresh(FormOf(formName));
    var lines = new List<string>();
    var made = new List<ItemStack>();
    for (int feed = 1; feed <= 40; feed++) {
      ItemStack out_ = rig.Pass(feeder, piece);
      lines.Add(Assert.Single(net.Received(feeder).Skip(lines.Count)));
      made.Add(out_);
      if (Judge(rig.Jobs, out_).Stopped && !lines[^1].Contains("more pass"))
        break;
      piece = out_;
      rig.Heat(piece);
    }
    return (lines, made);
  }

  // Fails when the count announced is not the number of real feeds to the last stop (mutants: the welding pass left out of the
  // walk; half-steps counted as stops; the walk ended at the first shear stop), the claim is not named, or the last line is not last.
  [Theory]
  [MemberData(nameof(Rows))]
  public void The_count_announced_is_the_feeds_that_reach_the_last_stop(
    string formName,
    string setType
  ) {
    var rig = new Rig(setType);
    TestPlayer feeder = TestPlayer.Create(rig.World, "anna", "Anna");
    var net = new Net(rig.World, feeder);

    (List<string> lines, List<ItemStack> made) = Walk(
      rig,
      feeder,
      net,
      formName
    );

    int feeds = lines.Count;
    ItemStack stop = made[^1];
    Assert.True(Judge(rig.Jobs, stop).Stopped);
    bool claimed = !stop.Collectible.Code.ToString().StartsWith("iiex:stock-");
    StrokeJob? job = JobOf(rig.Jobs, stop);
    string tail = claimed
      ? $" to {Said(rig, stop.Collectible.Code.ToString(), 1)}"
      : $", then the shear cuts {Said(rig, job!.Output, job.Count)}";
    for (int i = 0; i < feeds - 1; i++) {
      string at = JobOf(rig.Jobs, made[i]) is { } cut
        ? $"The shear cuts {Said(rig, cut.Output, cut.Count)} from it. "
        : "";
      Assert.Equal($"{at}{More(feeds - 1 - i)}{tail}", lines[i]);
    }
    if (claimed)
      Assert.Equal($"Finished: {stop.GetName()}", lines[^1]);
    else
      Assert.Equal(
        $"The shear cuts {Said(rig, job!.Output, job.Count)} from it",
        lines[^1]
      );
  }

  // Fails when the count stops at the first shear stop (mutant: Last returning Next) so the four-bar pile on the
  // grooved set announces the rescue cut, or when the rescue cut is named while the piece is not at it.
  [Fact]
  public void A_four_bar_pile_on_the_grooved_set_counts_to_the_four_square_bars() {
    var rig = new Rig("grooved");
    TestPlayer feeder = TestPlayer.Create(rig.World, "anna", "Anna");
    var net = new Net(rig.World, feeder);

    (List<string> lines, _) = Walk(rig, feeder, net, "pile4");

    Assert.Equal(
      [
        "3 more passes, then the shear cuts 4 square bars",
        "2 more passes, then the shear cuts 4 square bars",
        "The shear cuts 2 two-bar piles from it. 1 more pass, then the shear cuts 4 square bars",
        "The shear cuts 4 square bars from it",
      ],
      lines
    );
    WorkPiece fresh = WorkPiece.Fresh(FormOf("pile4"));
    RollSetSpec grooved = ShippedRollSets.Specs["grooved"];
    MillStop next = MillStops.Next(
      grooved,
      rig.Routes,
      rig.Jobs,
      fresh,
      false,
      0f
    );
    MillStop last = MillStops.Last(
      grooved,
      rig.Routes,
      rig.Jobs,
      fresh,
      false,
      0f
    );
    Assert.Equal(3, next.Feeds);
    Assert.Equal(4, last.Feeds);
    Assert.Equal(MillStopKind.Shear, last.Kind);
    Assert.Equal(4, last.Count);
  }

  // Fails when a player who did not feed the piece receives a line (mutant: the message sent to everyone).
  [Fact]
  public void A_second_player_nearby_gets_no_line() {
    var rig = new Rig("grooved");
    TestPlayer feeder = TestPlayer.Create(rig.World, "anna", "Anna");
    TestPlayer other = TestPlayer.Create(rig.World, "ben", "Ben");
    var net = new Net(rig.World, feeder, other);

    rig.Pass(feeder, rig.Fresh(FormOf("pile4")));

    Assert.Single(net.Received(feeder));
    Assert.Empty(net.Received(other));
    Assert.Null(net.LineOf(other).At(net.Now));
  }

  // Fails when the rod pile's one welding pass does not name the rod (mutant: the finished line dropped) or the rod
  // fed back says nothing of what rolling it on leads to.
  [Fact]
  public void A_rod_pile_names_the_rod_and_the_rod_fed_back_says_what_it_becomes() {
    var rig = new Rig("grooved");
    TestPlayer feeder = TestPlayer.Create(rig.World, "anna", "Anna");
    var net = new Net(rig.World, feeder);

    ItemStack rod = rig.Pass(feeder, rig.Fresh(FormOf("rodpile")));

    Assert.Equal("game:rod-iron", rod.Collectible.Code.ToString());
    Assert.Equal("Finished: Iron rod", Assert.Single(net.Received(feeder)));

    rig.Heat(rod);
    feeder.Hold(rod);
    Assert.True(RollingMillFeedTests.ClickFeed(rig.World, rig.Mill, feeder));
    Assert.True(
      rig.Mill.IsRolling,
      string.Join(
        "|",
        feeder
          .ServerPlayer!.ReceivedCalls()
          .Where(c => c.GetMethodInfo().Name == "SendIngameError")
          .Select(c => c.GetArguments()[0])
      )
    );

    string refed = net.Received(feeder)[1];
    Assert.Equal(
      "Rolling the Iron rod on: 4 more passes, then the shear cuts 2 square bars",
      refed
    );
  }

  // Fails when the line runs from the packet of the earlier pass, is not replaced at once, outlasts five seconds, or
  // does not stand above a showing error line.
  [Fact]
  public void The_line_is_replaced_at_once_gone_after_five_seconds_and_raised_over_a_refusal() {
    var rig = new Rig("grooved");
    TestPlayer feeder = TestPlayer.Create(rig.World, "anna", "Anna");
    var net = new Net(rig.World, feeder);
    net.Now = 1000;

    rig.Pass(feeder, rig.Fresh(FormOf("pile4")));
    net.Now = 3000;
    rig.Pass(feeder, rig.Fresh(FormOf("rodpile")));
    string second = net.Received(feeder)[1];
    Assert.Equal("Finished: Iron rod", second);

    MillNoticeLine line = net.LineOf(feeder);
    Assert.Equal(second, line.At(3000)!.Value.Text);
    Assert.Equal(1f, line.At(3000)!.Value.Alpha);
    Assert.False(line.At(3000)!.Value.Raised);
    Assert.NotNull(line.At(7999));
    Assert.True(line.At(7999)!.Value.Alpha < 1f);
    Assert.Null(line.At(8000));

    line.ErrorShown(1500);
    Assert.True(line.At(6499)!.Value.Raised);
    Assert.False(line.At(6500)!.Value.Raised);
  }

  // Fails when the hover with a piece in hand does not count to the last stop (mutant: Last returning Next), or the
  // hover over a running pass does not give the line the pass ends with.
  [Fact]
  public void The_hover_gives_the_line_for_the_held_piece_and_for_the_running_pass() {
    var rig = new Rig("grooved");
    TestPlayer player = TestPlayer.Create(rig.World, "anna", "Anna");

    player.Hold(rig.Fresh(FormOf("pile4")));
    Assert.Contains(
      "4 more passes, then the shear cuts 4 square bars",
      Hover(rig, player)
    );

    Assert.True(RollingMillFeedTests.ClickFeed(rig.World, rig.Mill, player));
    Assert.True(rig.Mill.IsRolling);
    Assert.Contains(
      "3 more passes, then the shear cuts 4 square bars",
      Hover(rig, player)
    );
  }

  [Fact]
  public void The_hover_over_a_running_last_pass_gives_the_finished_item() {
    var rig = new Rig("grooved");
    TestPlayer player = TestPlayer.Create(rig.World, "anna", "Anna");
    ItemStack piece = rig.Fresh(FormOf("rodpile"));
    player.Hold(piece);
    Assert.True(RollingMillFeedTests.ClickFeed(rig.World, rig.Mill, player));
    Assert.Contains("Finished: Iron rod", Hover(rig, player));
  }

  // Fails when the hover prints the notice's joined sentence, or drops either of its two.
  [Fact]
  public void The_hover_over_a_pass_to_a_rescue_cut_gives_the_cut_and_the_passes_a_line_each() {
    var rig = new Rig("grooved");
    TestPlayer player = TestPlayer.Create(rig.World, "anna", "Anna");
    (_, List<ItemStack> made) = Walk(
      rig,
      player,
      new Net(rig.World, player),
      "pile4"
    );

    player.Hold(made[1].Clone());
    Assert.True(RollingMillFeedTests.ClickFeed(rig.World, rig.Mill, player));
    Assert.True(rig.Mill.IsRolling);
    string[] lines = Hover(rig, player)
      .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);

    int cut = Array.IndexOf(lines, "The shear cuts 2 two-bar piles from it");
    Assert.True(cut >= 0, string.Join(" | ", lines));
    Assert.Equal(
      "1 more pass, then the shear cuts 4 square bars",
      lines[cut + 1]
    );
    Assert.All(
      lines,
      line => Assert.True(line.Length <= StatusLaw.MaxWidth, line)
    );
  }

  private static string Hover(Rig rig, TestPlayer player) {
    var text = new StringBuilder();
    rig.Mill.GetBlockInfo(player.Player, text);
    return text.ToString();
  }

  // Fails when a plural form is wrong in the shipped ru or uk text, by the game's own rule: the count indexes the forms,
  // and a count past the last form takes the last. No route needs more than ten passes.
  [Theory]
  [InlineData("ru", 1, "Ещё 1 проход, и получится: ")]
  [InlineData("ru", 2, "Ещё 2 прохода, и получится: ")]
  [InlineData("ru", 4, "Ещё 4 прохода, и получится: ")]
  [InlineData("ru", 5, "Ещё 5 проходов, и получится: ")]
  [InlineData("ru", 10, "Ещё 10 проходов, и получится: ")]
  [InlineData("uk", 1, "Ще 1 прохід, і вийде: ")]
  [InlineData("uk", 2, "Ще 2 проходи, і вийде: ")]
  [InlineData("uk", 4, "Ще 4 проходи, і вийде: ")]
  [InlineData("uk", 5, "Ще 5 проходів, і вийде: ")]
  [InlineData("uk", 10, "Ще 10 проходів, і вийде: ")]
  [InlineData("en", 1, "1 more pass to")]
  [InlineData("en", 2, "2 more passes to")]
  public void The_passes_line_takes_the_plural_form_of_the_count(
    string lang,
    int feeds,
    string start
  ) {
    var rig = new Rig("grooved");
    var text = new MillNoticeText(rig.World.World, lang);

    string line = text.Passes(
      new MillStop(MillStopKind.Claim, "game:rod-iron", 1, feeds)
    );

    Assert.StartsWith(start, line);
  }

  // Fails when a product's count is not worded by the language's own itemcount key (mutant: the key ignored and the
  // count joined to the full name), or when a code without a key loses its count.
  [Theory]
  [InlineData("en", "iiex:squarebar", 1, "square bar")]
  [InlineData("en", "iiex:squarebar", 4, "4 square bars")]
  [InlineData("ru", "iiex:squarebar", 1, "квадратная полоса")]
  [InlineData("ru", "iiex:squarebar", 2, "2 квадратные полосы")]
  [InlineData("ru", "iiex:squarebar", 5, "5 квадратных полос")]
  [InlineData("uk", "iiex:squarebar", 3, "3 квадратні смуги")]
  [InlineData("en", "iiex:nolangkey", 3, "3 x iiex:nolangkey")]
  [InlineData("en", "iiex:nolangkey", 1, "iiex:nolangkey")]
  public void A_product_is_worded_by_its_itemcount_key_else_by_name_and_count(
    string lang,
    string code,
    int count,
    string expected
  ) {
    var rig = new Rig("grooved");
    var text = new MillNoticeText(rig.World.World, lang);

    Assert.Equal(expected, text.Product(code, count));
  }
  #endregion
}
