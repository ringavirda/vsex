using System;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A block or item of another mod that throws at every ask gives its plain answer at each place exlib asks
/// it, and is logged once.</summary>
[Collection("WorldState")]
public class ForeignAskTests : IDisposable {
  /// <summary>Throws at every ask of <see cref="ForeignAsk"/>.</summary>
  internal sealed class HostileBlock : Block {
    private static Exception Broken => new InvalidOperationException("broken");

    public override string GetHeldItemName(ItemStack itemStack) => throw Broken;

    public override string GetPlacedBlockName(
      IWorldAccessor world,
      BlockPos pos
    ) => throw Broken;

    public override Cuboidf[] GetSelectionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => throw Broken;

    public override Cuboidf[] GetCollisionBoxes(
      IBlockAccessor blockAccessor,
      BlockPos pos
    ) => throw Broken;

    public override int GetColor(ICoreClientAPI capi, BlockPos pos) =>
      throw Broken;

    public override Vec4f GetSelectionColor(
      ICoreClientAPI capi,
      BlockPos pos
    ) => throw Broken;

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer
    ) => throw Broken;
  }

  internal sealed class HostileItem : Item, IContainedMeshSource {
    public Exception Broken = new InvalidOperationException("broken");

    public override string GetHeldItemName(ItemStack itemStack) => throw Broken;

    public override WorldInteraction[] GetHeldInteractionHelp(
      ItemSlot inSlot
    ) => throw Broken;

    public string GetMeshCacheKey(ItemSlot slot) => throw Broken;

    public MeshData GenMesh(
      ItemSlot slot,
      ITextureAtlasAPI targetAtlas,
      BlockPos atBlockPos
    ) => throw Broken;
  }

  private sealed class HostileHelp(CollectibleObject collectible)
    : CollectibleBehavior(collectible) {
    public override WorldInteraction[] GetHeldInteractionHelp(
      ItemSlot inSlot,
      ref EnumHandling handling
    ) => throw new InvalidOperationException("broken");
  }

  private const string Code = "othermod:thing";
  private static readonly BlockPos At = new(4, 5, 6);

  private readonly ILogger? _before = ExDefinitions.Logger;
  private readonly RecordingLogger _log = new();
  private readonly TestWorld _world = new();
  private readonly HostileBlock _block;
  private readonly HostileItem _item = new() {
    Code = new AssetLocation("othermod:item"),
    ItemId = 97,
  };

  public ForeignAskTests() {
    ForeignAsk.ResetForWorld();
    ExDefinitions.Logger = _log;
    _block = TestBlocks.Configure(new HostileBlock(), Code, 96);
    _block.CollisionBoxes = [new Cuboidf(0f, 0f, 0f, 1f, 0.75f, 1f)];
    _block.SelectionBoxes = [new Cuboidf(0f, 0f, 0f, 1f, 0.5f, 1f)];
    _world.Place(At, _block);
    _world.Register(_block);
  }

  public void Dispose() {
    ExDefinitions.Logger = _before;
    ForeignAsk.ResetForWorld();
  }

  private void AssertLogged(string code, string what) =>
    Assert.Single(
      _log.Errors,
      e => e.Contains($"The {what} of {code} ") && e.Contains("broken")
    );

  // Fails when Failed logs at every ask, or the reset of a world's load leaves the codes logged.
  [Fact]
  public void A_code_is_logged_once_and_again_in_the_next_world() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    for (int i = 0; i < 3; i++)
      Assert.Equal(Code, ForeignAsk.NameOf(_block));
    ForeignAsk.CollisionBoxes(_block, _world.Accessor, At);

    AssertLogged(Code, "name");
    AssertLogged(Code, "collision boxes");
    Assert.Equal(2, _log.Errors.Count());

    ExWorldState.ResetPlaced();
    ForeignAsk.NameOf(_block);
    Assert.Equal(3, _log.Errors.Count());
  }

  // Fails when the exception on which the game tesselates a chunk again is caught.
  [Fact]
  public void A_retry_of_the_tesselation_passes_through() {
    _item.Broken = new RetryTesselationException("again");
    var held = new DummySlot(new ItemStack(_item));

    Assert.Throws<RetryTesselationException>(() =>
      ForeignAsk.Mesh(_item, held, null!)
    );
    Assert.Empty(_log.Errors);
  }

  // Fails when a null answer of a block reaches the caller.
  [Fact]
  public void Null_boxes_are_none() {
    var block = TestBlocks.Configure(new Block(), "othermod:none", 98);
    block.CollisionBoxes = null;
    block.SelectionBoxes = null;

    Assert.Empty(ForeignAsk.CollisionBoxes(block, _world.Accessor, At));
    Assert.Empty(ForeignAsk.SelectionBoxes(block, _world.Accessor, At));
    Assert.Equal("", ForeignAsk.NameOf((ItemStack?)null));
  }

  // Each fails when its method lets the exception out.
  [Fact]
  public void Each_ask_has_its_plain_answer() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    ICoreClientAPI capi = _world.ClientApi;
    var held = new DummySlot(new ItemStack(_item));
    var tester = Substitute.For<IWorldIntersectionSupplier>();
    tester
      .GetBlockIntersectionBoxes(At)
      .Returns(_ => throw new InvalidOperationException("broken"));

    Assert.Equal(Code, ForeignAsk.NameAt(_world.World, At));
    Assert.Equal(Code, ForeignAsk.NameOf(new ItemStack(_block)));
    Assert.Same(
      _block.SelectionBoxes,
      ForeignAsk.SelectionBoxes(_block, _world.Accessor, At)
    );
    Assert.Same(
      _block.CollisionBoxes,
      ForeignAsk.CollisionBoxes(_block, _world.Accessor, At)
    );
    Assert.Empty(ForeignAsk.IntersectionBoxes(tester, _block, At));
    Assert.Null(ForeignAsk.Color(_block, capi, At));
    Vec4f plain = ForeignAsk.SelectionColor(_block, capi, At);
    Assert.Equal((0f, 0f, 0f, 0.5f), (plain.X, plain.Y, plain.Z, plain.W));
    Assert.Equal("othermod:item", ForeignAsk.MeshKey(_item, held));
    Assert.Null(ForeignAsk.Mesh(_item, held, null!));
    Assert.Empty(ForeignAsk.HeldHelp(new HostileHelp(_item), held));
    AssertLogged("othermod:item", "interaction help");
  }

  [Fact]
  public void A_drop_rises_out_of_the_boxes_the_json_gives() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    Vec3d at = _world.Accessor.OnTop(new Vec3d(4.5, 5.25, 6.5));

    Assert.InRange(at.Y, 5.75, 5.8);
    AssertLogged(Code, "collision boxes");
  }

  [Fact]
  public void A_belt_reads_the_boxes_the_json_gives() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    var from = new BeltPulley(At.AddCopy(-2, 0, 0), EnumAxis.Z, 1);
    var to = new BeltPulley(At.AddCopy(2, 0, 0), EnumAxis.Z, 1);

    Assert.True(BeltPath.Meets(_world.Accessor, At, from, to));
    AssertLogged(Code, "collision boxes");
  }

  [Fact]
  public void An_outline_is_drawn_from_the_boxes_the_json_gives() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    _block.Attributes = new JsonObject(
      JToken.Parse("""{"controls":[{"id":"valve","kind":"valve"}]}""")
    );

    Cuboidf box = Assert.Single(
      ControlOutline.Boxes(_world.Accessor, At, null, 0)!
    );

    Assert.Equal(0.5f, box.Y2);
    Assert.Empty(ControlOutline.Boxes(_world.Accessor, At, "valve") ?? []);
    AssertLogged(Code, "selection boxes");
  }

  [Fact]
  public void A_structure_without_controls_is_outlined_in_vanillas_colour() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    int drawn = 0;

    ControlOutline.Render(
      _block,
      _world.ClientApi,
      new BlockSelection { Position = At, Face = BlockFacing.UP },
      (box, _, color) => {
        drawn++;
        Assert.Equal(0.5f, box.Y2);
        Assert.Equal(0.5f, color.W);
      }
    );

    Assert.Equal(1, drawn);
    AssertLogged(Code, "selection colour");
  }

  [Fact]
  public void Bills_and_process_texts_name_it_by_its_code() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    var ingredient = new ExConstructionIngredient {
      Type = EnumItemClass.Block,
      Code = new AssetLocation(Code),
      Quantity = 1,
    };
    ingredient.Resolve(_world.World, "test");
    ProcessWords words = ProcessWords.Of(_world.World);

    Assert.Equal(Code, BillText.AnyName(_world.World, Code));
    Assert.Equal(
      Code,
      ExRightClickConstruction.IngredientName(_world.World, ingredient)
    );
    Assert.Equal(
      Code,
      ExRightClickConstruction.ExactName(_world.World, ingredient)
    );
    Assert.Equal(Code, words.ItemName(Code));
    Assert.Equal(Code, words.StackName(new ItemStack(_block)));
    AssertLogged(Code, "name");
  }

  [Fact]
  public void A_mounted_piece_that_cannot_be_drawn_is_left_out() {
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    var capi = Substitute.For<ICoreClientAPI>();
    ((ICoreAPI)capi).ObjectCache.Returns([]);
    var piece = new ItemStack(_item);

    Assert.Equal("othermod:item", MachineToolRenderer.PieceMeshKey(piece));
    Assert.Null(MachineToolRenderer.PieceMesh(capi, null!, piece));
    AssertLogged("othermod:item", "mesh key");
    AssertLogged("othermod:item", "mesh");
  }

  // Each fails when its site asks the item itself (mutants: the sites of ToolKindName and GivesPlaceLine).
  [Theory]
  [InlineData("tool kind")]
  [InlineData("one material")]
  [InlineData("bill station")]
  [InlineData("handbook makes")]
  [InlineData("held place line")]
  public void A_site_takes_the_plain_answer(string site) {
    TestLang.Init();
    _log.Expect(EnumLogType.Error, "a plain answer stands in");
    _world.Register(_item);
    string what = "name";

    switch (site) {
      case "tool kind":
        // The test lang has every key; the pattern's own kind name must be missing.
        TestLang
          .Service.HasTranslation(
            "othermod:construction-toolkind-item",
            Arg.Any<bool>()
          )
          .Returns(false);
        TestLang
          .Service.HasTranslation(
            "othermod:construction-toolkind-item",
            Arg.Any<bool>(),
            Arg.Any<bool>()
          )
          .Returns(false);
        Assert.Equal(
          "othermod:item",
          ExRightClickConstruction.ToolKindName(_world.World, "othermod:item")
        );
        break;
      case "one material":
        ConstructionPayment.Refuse(
          _world.ClientApi,
          this,
          ("metal", "othermod:item", "othermod:item")
        );
        break;
      case "bill station":
        Assert.Contains(
          BillText.Lines(
            _world.World,
            [
              new BillLine(
                BillDepartment.Mill,
                BillLineKind.Work,
                "othermod:thing",
                1,
                "othermod:item"
              ),
            ]
          ),
          line => line.Text.Contains("othermod:item")
        );
        break;
      case "handbook makes":
        Assert.NotNull(
          HandbookSections.Makes(_world.ClientApi, _block, MadeHere())
        );
        break;
      default:
        what = "interaction help";
        var rig = ExOrientableRig.Megablock("""[{ "x": 1, "y": 0, "z": 0 }]""");
        CollectibleBehaviorMegablockPreview.Attach(
          rig.Held,
          rig.World.ClientApi
        );
        var preview =
          rig.Held.GetCollectibleBehavior<CollectibleBehaviorMegablockPreview>(
            false
          );
        rig.Held.CollectibleBehaviors =
        [
          .. rig.Held.CollectibleBehaviors,
          new HostileHelp(_item),
        ];
        EnumHandling handling = EnumHandling.PassThrough;
        Assert.Contains(
          preview.GetHeldInteractionHelp(
            new DummySlot(new ItemStack(rig.Held)),
            ref handling
          ),
          line => line.ActionLangCode == "exlib:blockhelp-megablock-place"
        );
        break;
    }

    AssertLogged("othermod:item", what);
  }

  // The jobs of one machine, <see cref="_block"/>, which makes the hostile item of a blank.
  private JobRegistry MadeHere() {
    _world.RegisterItem("test:blank");
    var jobs = new JobRegistry();
    jobs.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [
          (
            "test:config/jobmachines/maker.json",
            """
            { "schema": 1, "machine": "test:maker", "name": "test:maker", "action": "test:maker",
              "blocks": ["othermod:thing"], "work": "machining",
              "data": { "ratedSpeed": 4, "steps": { "turn": { "motion": "rotary", "power": 1, "tooling": "bit" } } } }
            """
          ),
        ],
        [
          (
            "test:config/jobs/made.json",
            """
            { "schema": 1, "id": "test:maker/made", "machine": "test:maker",
              "inputs": [{ "code": "test:blank" }], "outputs": [{ "type": "item", "code": "othermod:item" }],
              "work": { "step": "turn" } }
            """
          ),
        ],
        out _,
        jobs
      )
    );
    return jobs;
  }
}
