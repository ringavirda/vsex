using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cored closed castings of the long flask, worked through its own boxes from the empty drag to the shake-out.</summary>
public partial class LongFlaskCopeTests {
  private const string CoredMetal = CastingCellScenes.Metal;
  private const string CoreSeatError = "iiex-flask-coreseat";
  private const string CoreClosedError = "iiex-longflask-coreclosed";

  public static TheoryData<string, string> CoredLongCasts() =>
    new()
    {
      { "castshaperram", "iiex:cast-shaper-ram" },
      { "castdrillpresscolumn", "iiex:cast-drillpress-column" },
    };

  private static string DryCoreOf(string type) =>
    $"iiex:{CoreItemDefinitions.DryPrefix}{type}";

  // The pattern item as iiex ships it, with its output and its dry core registered.
  private static ItemStack ShippedPattern(Rig rig, string type) {
    string code = $"iiex:pattern-{type}";
    if (rig.World.GetItem(new AssetLocation(code)) is { } known)
      return new ItemStack(known);
    JToken mold = CastingJobSpecs.Mold(type);
    Item item = rig.World.RegisterItem(code);
    item.Durability = 64;
    rig.World.RegisterItem((string)mold["output"]!["code"]!);
    CastingCellScenes.ShippedItem(rig.World, DryCoreOf(type));
    return new ItemStack(item);
  }

  private static string? Error(Rig rig) =>
    rig.Player.Player.ReceivedCalls()
      .LastOrDefault(c =>
        c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
      )
      ?.GetArguments()[0] as string;

  private static bool Use(Rig rig, string box, ItemStack? held) {
    rig.Player.Player.ClearReceivedCalls();
    Hold(rig);
    if (held != null)
      Put(rig, 0, held);
    return ClickBox(rig, box, Cell("n", 0, 0, 0));
  }

  private static bool Use(Rig rig, string box, string code) =>
    Use(rig, box, Stack(rig.World, code, 1));

  private static void Wedge(Rig rig, string cramp) {
    Hold(rig);
    Hammer(rig);
    ClickBox(rig, cramp, Cell("n", 0, 0, 0));
  }

  // A finished flask with its drag rammed and the pattern pressed, the cope thrown back.
  private static Rig PressedFlask(string type) {
    Rig rig = PayAll();
    Use(rig, "sand", "iiex:" + GreenSandItemDefinitions.Code);
    Use(rig, "sand", ShippedPattern(rig, type));
    Assert.Equal(1, rig.Flask.Pressed);
    return rig;
  }

  private static void ShutRamAndWedge(Rig rig) {
    Use(rig, "cope", (ItemStack?)null);
    Use(rig, "cope", "iiex:" + GreenSandItemDefinitions.Code);
    Wedge(rig, "cramp1");
    Wedge(rig, "cramp2");
    Assert.False(rig.Flask.CopeOpen);
    Assert.Equal(SandLevel.Full, rig.Flask.CopeSand);
    Assert.True(rig.Flask.Wedged);
  }

  private static void PourFull(Rig rig) {
    rig.World.RegisterItem(CoredMetal, 950f);
    rig.World.RegisterItem(
      MetalRegistry.SolidDropOf(new AssetLocation(CoredMetal)).ToString()
    );
    LaunderFace face = rig.Flask.LaunderFaces[0];
    BlockPos at = Origin
      .AddCopy(face.Offset.X, face.Offset.Y, face.Offset.Z)
      .Add(face.Facing);
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:molten-canal-straight-ns",
      9142,
      ("type", "straight"),
      ("orientation", "ns")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ns");
    var canal = new BlockEntityMoltenCanal { Pos = at, Block = block };
    rig.World.Place(at, block, canal);
    rig.World.Attach(canal);
    var cell = rig.Flask.GetBehavior<BEBehaviorMoltenCell>()!;
    for (int t = 0; t < 400 && cell.CellAmount < cell.MaxUnitCapacity; t++) {
      canal.PushMetalRaw(
        canal.MaxUnitCapacity - canal.CellAmount,
        CoredMetal,
        1500f,
        rig.World.World
      );
      Tick(rig);
    }
    Assert.Equal(cell.MaxUnitCapacity, cell.CellAmount);
  }

  private static void Tick(Rig rig) =>
    ReflectionHelpers.Invoke(rig.Flask, "OnServerTick", 1f);

  private static string[] Opened(Rig rig) {
    Tick(rig);
    rig.World.AdvanceHours(200);
    Tick(rig);
    Wedge(rig, "cramp1");
    Wedge(rig, "cramp2");
    Use(rig, "cope", (ItemStack?)null);
    Assert.True(rig.Flask.CopeOpen);
    return ShakenOut(rig);
  }

  // The codes an empty hand takes out of the set mould.
  private static string[] ShakenOut(Rig rig) {
    Tick(rig);
    rig.World.AdvanceHours(200);
    Tick(rig);
    rig.World.Drops.Clear();
    Use(rig, "sand", (ItemStack?)null);
    return
    [
      .. rig
        .World.Drops.Concat(
          rig.Player.Player.InventoryManager.ReceivedCalls()
            .Where(c =>
              c.GetMethodInfo().Name
              == nameof(IPlayerInventoryManager.TryGiveItemstack)
            )
            .Select(c => (ItemStack)c.GetArguments()[0]!)
        )
        .Concat(rig.Player.Hotbar.Select(s => s.Itemstack).OfType<ItemStack>())
        .Select(s => s.Collectible.Code.ToString())
        .Distinct(),
    ];
  }

  // Works a shipped pattern from the empty drag to the shake-out, its cores set by hand, and returns what comes out.
  private static string[] CastLong(string type, out string casting) {
    Rig rig = PayAll();
    Assert.True(
      CastingJobSeeds.TryFor(
        type,
        "longflask",
        out MoldSpec? spec,
        out string? error
      ),
      $"{type}: {error}"
    );
    MouldKind mould = spec!.Mould;
    casting = spec.Output.Code.ToString();
    if (mould == MouldKind.Open) {
      rig = Stand();
      ShippedPattern(rig, type);
    }
    Use(rig, "sand", "iiex:" + GreenSandItemDefinitions.Code);
    for (int piece = 0; piece < spec.Pieces; piece++)
      Use(rig, "sand", ShippedPattern(rig, type));
    if (spec.Core is { } core)
      for (int piece = 0; piece < spec.Pieces; piece++)
        Use(rig, "sand", core);
    if (mould == MouldKind.Closed)
      ShutRamAndWedge(rig);
    PourFull(rig);
    return mould == MouldKind.Closed ? Opened(rig) : ShakenOut(rig);
  }

  [Fact]
  // Fails when a pattern of the long flask cannot be worked into its casting by its clicks: the two cored ones pour scrap without a core verb.
  public void Every_long_flask_pattern_pours_its_casting() {
    string[] types = CastingJobSpecs.PatternTypesAt("longflask");
    Assert.NotEmpty(types);

    Assert.Empty(
      types
        .Select(t => (Type: t, Out: CastLong(t, out string casting), casting))
        .Where(c => !c.Out.Contains(c.casting))
        .Select(c => $"{c.Type}: {string.Join(", ", c.Out)}")
    );
  }

  private static string[] LinesOf(Rig rig) => Split(InfoOf(rig));

  private static string[] Split(string info) =>
    info.Split(
      '\n',
      StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
    );

  private static string InfoOf(Rig rig) {
    var dsc = new StringBuilder();
    rig.Flask.GetBlockInfo(rig.Player.Player, dsc);
    return dsc.ToString();
  }

  [Theory]
  [MemberData(nameof(CoredLongCasts))]
  // Fails when the open drag takes no dry core: the whole pour comes back as scrap.
  public void A_cored_closed_pattern_pours_its_casting(
    string type,
    string casting
  ) {
    Rig rig = PressedFlask(type);

    Use(rig, "sand", DryCoreOf(type));
    Assert.Null(Error(rig));
    Assert.Equal(1, rig.Flask.Cores);
    Assert.True(rig.Player.ActiveSlot.Empty);
    ShutRamAndWedge(rig);
    PourFull(rig);

    Assert.Equal([casting], Opened(rig));
    Assert.Equal(0, rig.Flask.Cores);
  }

  [Theory]
  [MemberData(nameof(CoredLongCasts))]
  // Fails when an empty print is refused at the close or the pour, pours the casting, or is not named once the cope is shut.
  public void An_empty_print_is_named_under_the_shut_cope_and_pours_scrap(
    string type,
    string casting
  ) {
    Rig rig = PressedFlask(type);

    ShutRamAndWedge(rig);
    Assert.Contains("exlib:sandstation-core", LinesOf(rig));
    PourFull(rig);

    string[] given = Opened(rig);
    Assert.DoesNotContain(casting, given);
    Assert.Equal(
      [MetalRegistry.SolidDropOf(new AssetLocation(CoredMetal)).ToString()],
      given
    );
  }

  [Theory]
  [InlineData("sand")]
  [InlineData("cope")]
  // Fails when a core goes in under the shut cope, or the click on the cope's own box says nothing.
  public void A_shut_cope_refuses_the_core_until_it_is_lifted(string box) {
    const string type = "castshaperram";
    Rig rig = PressedFlask(type);
    Use(rig, "cope", (ItemStack?)null);
    Assert.False(rig.Flask.CopeOpen);

    Assert.True(Use(rig, box, DryCoreOf(type)));
    Assert.Equal(CoreClosedError, Error(rig));
    Assert.Equal(0, rig.Flask.Cores);

    Use(rig, "cope", (ItemStack?)null);
    Use(rig, "sand", DryCoreOf(type));
    Assert.Equal(1, rig.Flask.Cores);
  }

  [Fact]
  // Fails when the flask takes a green core, another pattern's, a second one or one with nothing pressed.
  public void Other_cores_are_refused_as_the_pit_refuses_them() {
    Rig bare = PayAll();
    Use(bare, "sand", DryCoreOf("castshaperram"));
    Assert.Equal(CoreSeatError, Error(bare));

    Rig rig = PressedFlask("castshaperram");
    Use(rig, "sand", $"iiex:{CoreItemDefinitions.GreenPrefix}castshaperram");
    Assert.Equal("iiex-flask-greencore", Error(rig));
    Use(rig, "sand", DryCoreOf("castdrillpresscolumn"));
    Assert.Equal("iiex-flask-wrongcore", Error(rig));
    Assert.Equal(0, rig.Flask.Cores);

    Use(rig, "sand", DryCoreOf("castshaperram"));
    Use(rig, "sand", DryCoreOf("castshaperram"));
    Assert.Equal(CoreSeatError, Error(rig));
    Assert.False(rig.Player.ActiveSlot.Empty);
  }

  [Fact]
  // Fails when the info does not turn from the core wanted to the core set, or the core help shows over a seated core or a shut cope.
  public void The_info_counts_the_core_and_the_help_offers_it_while_it_is_wanted() {
    Rig rig = PressedFlask("castshaperram");
    RegisterBills(rig);
    Assert.Contains("exlib:sandstation-core", LinesOf(rig));
    Assert.Contains(Line("core"), HelpAt(rig, "sand"));
    Assert.DoesNotContain(Line("core"), HelpAt(rig, "cope"));

    Use(rig, "cope", (ItemStack?)null);
    Assert.DoesNotContain(Line("core"), HelpAt(rig, "sand"));
    Use(rig, "cope", (ItemStack?)null);
    Use(rig, "sand", DryCoreOf("castshaperram"));

    Assert.DoesNotContain(Line("core"), HelpAt(rig, "sand"));
    Assert.Contains("exlib:sandstation-cored", LinesOf(rig));
    Assert.DoesNotContain("exlib:sandstation-core", LinesOf(rig));
  }

  [Fact]
  // Fails when a broken flask hands back the core set in its print, which the pit flask loses.
  public void Breaking_the_flask_loses_the_seated_core() {
    Rig rig = PressedFlask("castshaperram");
    Use(rig, "sand", DryCoreOf("castshaperram"));
    Assert.Equal(1, rig.Flask.Cores);
    rig.World.Drops.Clear();

    rig.Block.OnBlockBroken(rig.World.World, Origin.Copy(), rig.Player.Player);

    Assert.DoesNotContain(
      rig.World.Drops,
      s => s.Collectible.Code.ToString() == DryCoreOf("castshaperram")
    );
  }

  [Theory]
  [InlineData("castshaperram")]
  [InlineData("castshaperram-right")]
  [InlineData("castdrillpresscolumn")]
  [InlineData("castdrillpresscolumn-right")]
  // Fails when a filling loses its Core1 element, or draws it with no core seated.
  public void The_core_is_drawn_in_the_print_once_seated(string filling) {
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"longflask-filling-{filling}.json"
        )
      )
    )!;

    Assert.DoesNotContain(
      "Core1",
      ExShapeElements.AllPaths(SandStationLogic.PrunedToPressed(shape, 1, 0))
    );
    Assert.Contains(
      "Core1",
      ExShapeElements.AllPaths(SandStationLogic.PrunedToPressed(shape, 1, 1))
    );
  }
}
